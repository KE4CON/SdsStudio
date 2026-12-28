using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace SdsStudio.Protocol.Audio;

/// <summary>
/// SDS200 network-audio constants. Source: Uniden "RTSP.pdf"
/// (info.uniden.com/twiki/pub/UnidenMan4/SDS200FirmwareUpdate/RTSP.pdf) — RTSP/1.0 on TCP 554,
/// media <c>au:scanner.au</c>, G.711 μ-law, RTP/AVP unicast over UDP, session <c>timeout=60</c>.
/// Items marked "community" are NOT in Uniden's document (see CLAUDE.md "Unverified on hardware").
/// </summary>
public static class ScannerAudio
{
    /// <summary>RTSP control port (Uniden RTSP.pdf: "dst port=554(rtsp)").</summary>
    public const int DefaultRtspPort = 554;
    /// <summary>Media path (Uniden RTSP.pdf: <c>rtsp://ip/au:scanner.au</c>).</summary>
    public const string DefaultMediaPath = "/au:scanner.au";
    /// <summary>Session timeout the scanner advertises (Uniden RTSP.pdf: <c>Session: ...;timeout=60</c>).</summary>
    public const int DefaultSessionTimeoutSeconds = 60;
    /// <summary>
    /// Keepalive cadence when none is configured: a third of the session timeout (20 s for the
    /// SDS200). Uniden gives no interval; community clients use 15–20 s (unverified).
    /// </summary>
    public const int KeepAliveDivisor = 3;
    /// <summary>Non-RTP datagram sent to the scanner's RTP port to open stateful host firewalls
    /// (community practice from github.com/2E0LXY/SDS200; harmless if ignored — unverified).</summary>
    public static ReadOnlySpan<byte> FirewallPunchPayload => [0xCE, 0xFA, 0xED, 0xFE];
}

/// <summary>How RTP media travels from scanner to client.</summary>
public enum RtpTransportMode
{
    /// <summary>RTP over UDP to a client port (the only mode in Uniden's RTSP.pdf). Default.</summary>
    Udp,
    /// <summary>RTP inside the RTSP TCP connection (RFC 2326 §10.12). Not in Uniden's document —
    /// offered for firewalled/NAT setups; unverified on the SDS200.</summary>
    TcpInterleaved,
}

public sealed class RtspAudioStreamOptions
{
    public required string Host { get; init; }
    public int Port { get; init; } = ScannerAudio.DefaultRtspPort;
    public string Path { get; init; } = ScannerAudio.DefaultMediaPath;
    public RtpTransportMode Transport { get; init; } = RtpTransportMode.Udp;
    /// <summary>Local UDP port for RTP (0 = any free port). Fix it when a firewall/container needs a known port.</summary>
    public int LocalRtpPort { get; init; }
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(5);
    /// <summary>Null = session timeout ÷ <see cref="ScannerAudio.KeepAliveDivisor"/>.</summary>
    public TimeSpan? KeepAliveInterval { get; init; }
    /// <summary>
    /// Fault the stream when no RTP arrives for this long (null disables). Community reports say the
    /// SDS200 keeps sending μ-law silence while squelched, so a long silence means a dead stream —
    /// unverified on hardware, hence configurable.
    /// </summary>
    public TimeSpan? DataTimeout { get; init; } = TimeSpan.FromSeconds(15);
    public int ReorderWindow { get; init; } = 4;
    public bool SendFirewallPunch { get; init; } = true;
    public string UserAgent { get; init; } = RtspClient.DefaultUserAgent;
}

/// <summary>Decoded audio: 16-bit mono PCM. Concealment frames are silence standing in for lost packets.</summary>
public sealed record AudioFrame(short[] Samples, int SampleRate, bool IsConcealment);

/// <summary>
/// One live audio connection, whatever it comes through: straight from the scanner
/// (<see cref="RtspAudioStream"/>) or through a station server. One use only: start, listen, stop.
/// </summary>
public interface IScannerAudioStream : IAsyncDisposable
{
    /// <summary>Decoded audio, in order (raised on a background thread). Keep handlers quick.</summary>
    event Action<AudioFrame>? FrameReceived;
    /// <summary>Where the sound comes from, for status messages.</summary>
    string Url { get; }
    /// <summary>The format once started, e.g. "PCMU/8000 (Udp)".</summary>
    string FormatDescription { get; }
    int SampleRate { get; }
    /// <summary>Packet counters, when the source has them.</summary>
    RtpStatistics? Statistics { get; }
    /// <summary>Completes when the stream ends: successfully after Stop, faulted on an error.</summary>
    Task Completion { get; }
    /// <summary>Connects; throws with a plain-language message when that fails.</summary>
    Task StartAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
}

/// <summary>
/// Opens the SDS200 audio stream (OPTIONS → DESCRIBE → SETUP → PLAY), receives RTP over UDP or
/// TCP-interleaved, reorders it, decodes G.711 to PCM, and keeps the session alive with
/// GET_PARAMETER. <see cref="Completion"/> finishes when the stream stops (faulted on error).
/// This class throws from <see cref="StartAsync"/> when the handshake fails; the Services-layer
/// player wraps it so nothing ever throws into a caller's loop.
/// </summary>
public sealed class RtspAudioStream : IScannerAudioStream
{
    private readonly RtspAudioStreamOptions _options;
    private readonly RtspClient _rtsp;
    private readonly RtpDepacketizer _depacketizer;
    private readonly object _depacketizerLock = new();
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private CancellationTokenSource? _cts;
    private UdpClient? _udp;
    private Task? _udpLoop, _keepAliveLoop, _watchdogLoop;
    private long _lastPacketTicks;
    private int _stopped;

    public RtspAudioStream(RtspAudioStreamOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _rtsp = new RtspClient(options.Host, options.Port, options.Path, options.UserAgent, options.RequestTimeout);
        _depacketizer = new RtpDepacketizer(options.ReorderWindow);
    }

    /// <summary>Decoded audio, in order (raised on a background thread). Keep handlers quick.</summary>
    public event Action<AudioFrame>? FrameReceived;

    public string Url => _rtsp.PresentationUrl;
    public RtpMap? Format { get; private set; }
    public RtspTransportInfo? TransportInfo { get; private set; }
    public TimeSpan KeepAliveInterval { get; private set; }
    public string FormatDescription => $"{Format?.EncodingName}/{Format?.ClockRate}, {_options.Transport}";
    public int SampleRate => Format?.ClockRate ?? G711.SampleRate;
    RtpStatistics? IScannerAudioStream.Statistics => Statistics;
    public RtpStatistics Statistics { get { lock (_depacketizerLock) return _depacketizer.Statistics; } }
    /// <summary>Completes when the stream ends: successfully after Stop, faulted on an error.</summary>
    public Task Completion => _completion.Task;

    public async Task StartAsync(CancellationToken ct = default)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            await _rtsp.ConnectAsync(ct).ConfigureAwait(false);
            _rtsp.ConnectionLost += ex => Fail(ex);
            await _rtsp.OptionsAsync(ct).ConfigureAwait(false);
            var sdp = await _rtsp.DescribeAsync(ct).ConfigureAwait(false);
            var selected = sdp.SelectG711Audio()
                           ?? throw new RtspException("The scanner's session description has no G.711 (PCMU/PCMA) audio track.");
            Format = selected.Map;
            var controlUrl = _rtsp.ResolveControlUrl(selected.Media.Control);

            string transport;
            if (_options.Transport == RtpTransportMode.Udp)
            {
                _udp = new UdpClient(new IPEndPoint(IPAddress.Any, _options.LocalRtpPort));
                int port = ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
                // Uniden's trace requests a single client_port (no RTCP pair).
                transport = $"RTP/AVP;unicast;client_port={port.ToString(CultureInfo.InvariantCulture)}";
            }
            else
            {
                _rtsp.InterleavedFrameReceived += OnInterleaved;
                transport = "RTP/AVP/TCP;unicast;interleaved=0-1";
            }

            TransportInfo = await _rtsp.SetupAsync(controlUrl, transport, ct).ConfigureAwait(false);
            if (_options.Transport == RtpTransportMode.TcpInterleaved && !TransportInfo.IsInterleaved)
                throw new RtspException("The scanner did not accept RTP-over-TCP (interleaved). Use UDP transport.");

            Interlocked.Exchange(ref _lastPacketTicks, _clock.ElapsedTicks);
            if (_udp is not null)
            {
                _udpLoop = Task.Run(() => UdpLoopAsync(_cts.Token));
                if (_options.SendFirewallPunch) await PunchAsync().ConfigureAwait(false);
            }

            await _rtsp.PlayAsync(ct).ConfigureAwait(false);

            int timeout = _rtsp.SessionTimeoutSeconds ?? ScannerAudio.DefaultSessionTimeoutSeconds;
            KeepAliveInterval = _options.KeepAliveInterval
                                ?? TimeSpan.FromSeconds(Math.Max(1, timeout / ScannerAudio.KeepAliveDivisor));
            _keepAliveLoop = Task.Run(() => KeepAliveLoopAsync(_cts.Token));
            if (_options.DataTimeout is { } dt) _watchdogLoop = Task.Run(() => WatchdogLoopAsync(dt, _cts.Token));
        }
        catch
        {
            await ShutdownAsync(sendTeardown: true, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Sends TEARDOWN (best effort — a leaked session blocks the scanner for ~60 s) and closes.</summary>
    public Task StopAsync(CancellationToken ct = default) => ShutdownAsync(sendTeardown: true, ct);

    public async ValueTask DisposeAsync() => await ShutdownAsync(sendTeardown: true, CancellationToken.None).ConfigureAwait(false);

    private async Task ShutdownAsync(bool sendTeardown, CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 1) return;
        _cts?.Cancel();
        if (sendTeardown && _rtsp.IsConnected && _rtsp.SessionId is not null)
        {
            try { await _rtsp.TeardownAsync(ct).ConfigureAwait(false); }
            catch (Exception) { /* best effort: the scanner expires the session after its timeout */ }
        }
        try { _udp?.Dispose(); } catch (ObjectDisposedException) { }
        await _rtsp.DisposeAsync().ConfigureAwait(false);
        foreach (var t in new[] { _udpLoop, _keepAliveLoop, _watchdogLoop })
        {
            if (t is null) continue;
            try { await t.ConfigureAwait(false); } catch { /* loops report through Fail() */ }
        }
        lock (_depacketizerLock) Emit(_depacketizer.Flush());
        _completion.TrySetResult();
        _cts?.Dispose();
    }

    private void Fail(Exception ex)
    {
        if (Volatile.Read(ref _stopped) == 1) return;
        _completion.TrySetException(ex);
        // TEARDOWN only if the control connection is still up (e.g. the data watchdog fired).
        _ = ShutdownAsync(sendTeardown: _rtsp.IsConnected, CancellationToken.None);
    }

    private async Task PunchAsync()
    {
        if (_udp is null || TransportInfo?.ServerPort is not { } serverPort || _rtsp.RemoteAddress is null) return;
        try { await _udp.SendAsync(ScannerAudio.FirewallPunchPayload.ToArray(), new IPEndPoint(_rtsp.RemoteAddress, serverPort)).ConfigureAwait(false); }
        catch (SocketException) { /* optional nicety only */ }
    }

    private async Task UdpLoopAsync(CancellationToken ct)
    {
        var expected = Normalize(_rtsp.RemoteAddress);
        IPAddress? source = IPAddress.TryParse(TransportInfo?.Source, out var s) ? Normalize(s) : null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var result = await _udp!.ReceiveAsync(ct).ConfigureAwait(false);
                var from = Normalize(result.RemoteEndPoint.Address);
                if (!from.Equals(expected) && (source is null || !from.Equals(source))) continue; // not our scanner
                OnRtp(result.Buffer);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { Fail(new RtspException($"RTP receive failed: {ex.Message}", inner: ex)); }
    }

    private void OnInterleaved(RtspInterleavedFrame frame)
    {
        int rtpChannel = TransportInfo?.InterleavedRtpChannel ?? 0;
        if (frame.Channel == rtpChannel) OnRtp(frame.Data);
    }

    private void OnRtp(byte[] datagram)
    {
        if (!RtpPacket.TryParse(datagram, out var packet) || packet is null) return; // e.g. our own punch echo / RTCP
        Interlocked.Exchange(ref _lastPacketTicks, _clock.ElapsedTicks);
        int clock = Format?.ClockRate ?? G711.SampleRate;
        double arrival = _clock.Elapsed.TotalSeconds * clock;
        lock (_depacketizerLock) Emit(_depacketizer.Push(packet, arrival), packet.PayloadType);
    }

    private void Emit(IReadOnlyList<RtpFrame> frames, int? payloadType = null)
    {
        if (frames.Count == 0) return;
        int pt = payloadType ?? Format?.PayloadType ?? G711.PayloadTypePcmu;
        int rate = Format?.ClockRate ?? G711.SampleRate;
        foreach (var f in frames)
        {
            short[] pcm;
            if (f.IsConcealment) pcm = new short[f.SampleCount];
            else if (pt == G711.PayloadTypePcma || (pt != G711.PayloadTypePcmu && Format?.EncodingName == Sdp.EncodingPcma))
                pcm = G711.DecodeALaw(f.Payload.Span);
            else pcm = G711.DecodeMuLaw(f.Payload.Span);
            try { FrameReceived?.Invoke(new AudioFrame(pcm, rate, f.IsConcealment)); }
            catch { /* a subscriber's bug must not stop the stream; subscribers handle their own errors */ }
        }
    }

    private async Task KeepAliveLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(KeepAliveInterval, ct).ConfigureAwait(false);
                await _rtsp.GetParameterAsync(ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { Fail(new RtspException($"Keepalive failed: {ex.Message}", inner: ex)); }
    }

    private async Task WatchdogLoopAsync(TimeSpan timeout, CancellationToken ct)
    {
        var poll = TimeSpan.FromMilliseconds(Math.Clamp(timeout.TotalMilliseconds / 4, 50, 1000));
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(poll, ct).ConfigureAwait(false);
                var idle = TimeSpan.FromTicks((long)((_clock.ElapsedTicks - Interlocked.Read(ref _lastPacketTicks)) * (TimeSpan.TicksPerSecond / (double)Stopwatch.Frequency)));
                if (idle > timeout)
                {
                    Fail(new RtspException($"No audio packets from the scanner for {idle.TotalSeconds:0} s."));
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private static IPAddress Normalize(IPAddress? a) =>
        a is null ? IPAddress.None : a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a;
}
