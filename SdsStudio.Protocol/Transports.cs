using System.IO.Ports;
using System.Net.Sockets;
using System.Text;

namespace SdsStudio.Protocol;

/// <summary>A byte pipe to the scanner. The client handles framing and request/response matching.</summary>
public interface IScannerTransport : IAsyncDisposable
{
    string Description { get; }
    bool IsOpen { get; }
    Task OpenAsync(CancellationToken ct = default);
    Task WriteAsync(string text, CancellationToken ct = default);
    /// <summary>Raised on a background thread with each chunk of text received.</summary>
    event Action<string>? DataReceived;
    event Action<Exception>? Faulted;
}

/// <summary>
/// USB serial (SDS100 and SDS200). Put the scanner's USB mode in "Serial Port" — in
/// mass-storage mode it appears as a drive instead. Shows up as /dev/ttyACM0 on Linux,
/// /dev/cu.usbmodem* on macOS, COMn on Windows. It is USB CDC, so the baud rate is nominal.
/// </summary>
public sealed class SerialScannerTransport : IScannerTransport
{
    private readonly SerialPort _port;

    public SerialScannerTransport(string portName, int baudRate = 115200)
    {
        _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
        {
            Encoding = Encoding.Latin1,
            NewLine = "\r",
            DtrEnable = true,
            RtsEnable = true,
            ReadTimeout = 500,
            WriteTimeout = 1000,
        };
        _port.DataReceived += (_, _) =>
        {
            try { var text = _port.ReadExisting(); if (text.Length > 0) DataReceived?.Invoke(text); }
            catch (Exception ex) { Faulted?.Invoke(ex); }
        };
        _port.ErrorReceived += (_, e) => Faulted?.Invoke(new IOException($"Serial error: {e.EventType}"));
    }

    public string Description => $"Serial {_port.PortName}";
    public bool IsOpen => _port.IsOpen;
    public event Action<string>? DataReceived;
    public event Action<Exception>? Faulted;

    public static string[] AvailablePorts() => SerialPort.GetPortNames().OrderBy(p => p).ToArray();

    public Task OpenAsync(CancellationToken ct = default) { _port.Open(); _port.DiscardInBuffer(); return Task.CompletedTask; }

    public Task WriteAsync(string text, CancellationToken ct = default) { _port.Write(text); return Task.CompletedTask; }

    public ValueTask DisposeAsync()
    {
        try { if (_port.IsOpen) _port.Close(); } catch { /* port vanished (cable pulled) */ }
        _port.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Network control for the SDS200 over Ethernet: same commands as serial, carried in UDP
/// datagrams to port 50536. Keep this on your LAN (or a VPN) — the protocol has no authentication.
/// </summary>
public sealed class UdpScannerTransport : IScannerTransport
{
    public const int DefaultPort = 50536;
    private readonly string _host;
    private readonly int _port;
    private UdpClient? _client;
    private CancellationTokenSource? _cts;
    private Task? _receiveLoop;

    public UdpScannerTransport(string host, int port = DefaultPort) { _host = host; _port = port; }

    public string Description => $"UDP {_host}:{_port}";
    public bool IsOpen => _client is not null;
    public event Action<string>? DataReceived;
    public event Action<Exception>? Faulted;

    public Task OpenAsync(CancellationToken ct = default)
    {
        _client = new UdpClient();
        _client.Connect(_host, _port);
        _cts = new CancellationTokenSource();
        _receiveLoop = Task.Run(() => ReceiveLoop(_cts.Token));
        return Task.CompletedTask;
    }

    private async Task ReceiveLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _client is not null)
        {
            try
            {
                var result = await _client.ReceiveAsync(ct);
                DataReceived?.Invoke(Encoding.Latin1.GetString(result.Buffer));
            }
            catch (OperationCanceledException) { break; }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
            {
                // ICMP port-unreachable: scanner not listening (yet). Keep waiting; the client times out.
            }
            catch (Exception ex) { Faulted?.Invoke(ex); await Task.Delay(500, ct).ConfigureAwait(false); }
        }
    }

    public async Task WriteAsync(string text, CancellationToken ct = default)
    {
        if (_client is null) throw new InvalidOperationException("Transport not open.");
        await _client.SendAsync(Encoding.Latin1.GetBytes(text), ct);
    }

    public async ValueTask DisposeAsync()
    {
        _cts?.Cancel();
        if (_receiveLoop is not null) { try { await _receiveLoop; } catch { } }
        _client?.Dispose();
        _client = null;
    }
}
