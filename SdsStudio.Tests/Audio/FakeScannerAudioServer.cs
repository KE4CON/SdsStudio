using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

using SdsStudio.Protocol.Audio;

namespace SdsStudio.Tests.Audio;

/// <summary>
/// In-process stand-in for the SDS200's "Scanner Audio Server" on loopback. Replies mirror the
/// packet trace in Uniden's RTSP.pdf (including its "Cseq" spelling, Session ";timeout=60" on
/// DESCRIBE/SETUP, and the single client_port Transport). On PLAY it sends <see cref="Packets"/>
/// over UDP to the client's port, or '$'-framed over the TCP connection when interleaved.
/// </summary>
internal sealed class FakeScannerAudioServer : IAsyncDisposable
{
    public const string SessionId = "593922212";
    public const uint Ssrc = 0x1234ABCD;

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly UdpClient _udp = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;
    private int _connections;

    public FakeScannerAudioServer()
    {
        _listener.Start();
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public int RtpServerPort => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
    public string BaseUrl => $"rtsp://127.0.0.1:{Port}/au:scanner.au";

    /// <summary>RTP packets sent after each PLAY (in this order — tests may shuffle them).</summary>
    public List<RtpPacket> Packets { get; set; } = new();
    public bool SupportInterleaved { get; set; } = true;
    /// <summary>Close the TCP connection right after sending the packets (to exercise reconnect).</summary>
    public bool CloseAfterPackets { get; set; }
    /// <summary>Gap between packets (0 = burst).</summary>
    public TimeSpan PacketInterval { get; set; } = TimeSpan.Zero;

    public ConcurrentQueue<(string Method, string Url, Dictionary<string, string> Headers)> Requests { get; } = new();
    public int Connections => Volatile.Read(ref _connections);
    public int Count(string method) => Requests.Count(r => r.Method == method);

    public RtspAudioStreamOptions Options(RtpTransportMode mode = RtpTransportMode.Udp, TimeSpan? keepAlive = null, TimeSpan? dataTimeout = null) => new()
    {
        Host = "127.0.0.1",
        Port = Port,
        Transport = mode,
        RequestTimeout = TimeSpan.FromSeconds(10),
        KeepAliveInterval = keepAlive,
        DataTimeout = dataTimeout,
    };

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                Interlocked.Increment(ref _connections);
                _ = Task.Run(() => HandleAsync(client));
            }
        }
        catch (Exception) when (_cts.IsCancellationRequested) { }
        catch (ObjectDisposedException) { }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using var connection = client;
        var stream = client.GetStream();
        var writeLock = new SemaphoreSlim(1, 1);
        var buffer = new StringBuilder();
        var bytes = new byte[4096];
        IPEndPoint? rtpTarget = null;
        bool interleaved = false;
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                int n = await stream.ReadAsync(bytes, _cts.Token);
                if (n == 0) return;
                buffer.Append(Encoding.ASCII.GetString(bytes, 0, n));
                int end;
                while ((end = buffer.ToString().IndexOf("\r\n\r\n", StringComparison.Ordinal)) >= 0)
                {
                    var text = buffer.ToString(0, end);
                    buffer.Remove(0, end + 4);
                    var lines = text.Split("\r\n");
                    var start = lines[0].Split(' ');
                    var headers = lines.Skip(1).Select(l => l.Split(':', 2))
                        .ToDictionary(p => p[0].Trim(), p => p[1].Trim(), StringComparer.OrdinalIgnoreCase);
                    Requests.Enqueue((start[0], start[1], headers));
                    var cseq = headers["CSeq"];
                    string reply;
                    bool startPlay = false;
                    switch (start[0])
                    {
                        case "OPTIONS":
                            reply = Ok(cseq, "Supported: play.basic, con.persistent\r\nPublic: DESCRIBE, SETUP, TEARDOWN, PLAY, OPTIONS, GET_PARAMETER\r\n");
                            break;
                        case "DESCRIBE":
                            var sdp = "v=0\r\no=- 0000000000 IN IP4 127.0.0.1\r\ns=scanner.au\r\nc=IN IP4 0.0.0.0\r\nt=0 0\r\n" +
                                      "a=sdplang:en\r\na=control:*\r\nm=audio 0 RTP/AVP 0\r\na=control:trackID=1\r\n";
                            reply = Ok(cseq, $"Content-Base: {BaseUrl}/\r\nContent-Length: {sdp.Length}\r\nSession: {SessionId};timeout=60\r\nContent-Type: application/sdp\r\n", sdp);
                            break;
                        case "SETUP":
                            var t = headers["Transport"];
                            if (t.Contains("interleaved"))
                            {
                                if (!SupportInterleaved) { reply = Status(cseq, "461 Unsupported Transport"); break; }
                                interleaved = true;
                                reply = Ok(cseq, $"Transport: RTP/AVP/TCP;unicast;interleaved=0-1;ssrc={Ssrc:X8}\r\nSession: {SessionId};timeout=60\r\n");
                            }
                            else
                            {
                                var port = int.Parse(t.Split(';').First(f => f.StartsWith("client_port=")).Split('=')[1]);
                                rtpTarget = new IPEndPoint(IPAddress.Loopback, port);
                                reply = Ok(cseq, $"Transport: RTP/AVP;unicast;client_port={port};source=127.0.0.1;server_port={RtpServerPort};ssrc={Ssrc:X8}\r\nSession: {SessionId};timeout=60\r\n");
                            }
                            break;
                        case "PLAY":
                            reply = Ok(cseq, $"Range: npt=0.0-596.48\r\nSession: {SessionId};timeout=60\r\nRTP-Info: url={BaseUrl}/trackID=1;seq=1;rtptime=0\r\n");
                            startPlay = true;
                            break;
                        default: // GET_PARAMETER, TEARDOWN
                            reply = Ok(cseq, $"Session: {SessionId};timeout=60\r\n");
                            break;
                    }
                    await writeLock.WaitAsync();
                    try { await stream.WriteAsync(Encoding.ASCII.GetBytes(reply)); }
                    finally { writeLock.Release(); }

                    if (startPlay)
                    {
                        var packets = Packets.ToList();
                        var target = rtpTarget;
                        bool tcp = interleaved;
                        _ = Task.Run(async () =>
                        {
                            foreach (var p in packets)
                            {
                                if (PacketInterval > TimeSpan.Zero) await Task.Delay(PacketInterval);
                                var data = p.ToBytes();
                                if (tcp)
                                {
                                    var frame = new byte[4 + data.Length];
                                    frame[0] = (byte)'$'; frame[1] = 0;
                                    frame[2] = (byte)(data.Length >> 8); frame[3] = (byte)data.Length;
                                    data.CopyTo(frame, 4);
                                    await writeLock.WaitAsync();
                                    try { await stream.WriteAsync(frame); } catch (Exception) { return; }
                                    finally { writeLock.Release(); }
                                }
                                else if (target is not null)
                                {
                                    await _udp.SendAsync(data, target);
                                }
                            }
                            if (CloseAfterPackets) client.Close();
                        });
                    }
                }
            }
        }
        catch (Exception) { /* client went away */ }
    }

    // Uniden's replies spell the header "Cseq".
    private static string Ok(string cseq, string headers, string body = "") =>
        $"RTSP/1.0 200 OK\r\nCseq: {cseq}\r\nServer:Scanner Audio Server 0.0.1\r\nCache-Control: no-cache\r\n{headers}\r\n{body}";

    private static string Status(string cseq, string status) =>
        $"RTSP/1.0 {status}\r\nCseq: {cseq}\r\nServer:Scanner Audio Server 0.0.1\r\n\r\n";

    /// <summary>μ-law packets of a constant level, 320 samples (40 ms) each, as community captures report.</summary>
    public static List<RtpPacket> MakePackets(int count, ushort firstSeq = 1, short level = 1000, int samplesPerPacket = 320)
    {
        var list = new List<RtpPacket>();
        byte code = G711.LinearToMuLaw(level);
        for (int i = 0; i < count; i++)
        {
            var payload = Enumerable.Repeat(code, samplesPerPacket).ToArray();
            list.Add(new RtpPacket(false, G711.PayloadTypePcmu, (ushort)(firstSeq + i), (uint)(i * samplesPerPacket), Ssrc, payload));
        }
        return list;
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        _udp.Dispose();
        try { await _acceptLoop; } catch (Exception) { }
        _cts.Dispose();
    }
}

internal static class Poll
{
    /// <summary>Waits up to <paramref name="timeout"/> (default 10 s) for a condition, failing with a clear message.</summary>
    public static async Task UntilAsync(Func<bool> condition, string what, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out waiting for: {what}");
            await Task.Delay(20);
        }
    }
}
