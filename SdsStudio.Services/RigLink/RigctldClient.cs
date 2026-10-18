using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace SdsStudio.Services.RigLink;

/// <summary>Outcome of a rig command. Never an exception — see <see cref="RigctldClient"/>.</summary>
/// <param name="HamlibCode">The "RPRT x" code when rigctld sent one (0 = success, negative = Hamlib error).</param>
public sealed record RigResult(bool Success, string? Error = null, int? HamlibCode = null)
{
    public static RigResult Ok { get; } = new(true, null, 0);
    public static RigResult Fail(string error, int? code = null) => new(false, error, code);
}

/// <summary>Outcome of a rig query, with the value on success.</summary>
public sealed record RigResult<T>(bool Success, T? Value, string? Error = null, int? HamlibCode = null);

/// <summary>What a link to a rig must do. Implemented by <see cref="RigctldClient"/>; faked in tests.</summary>
public interface IRigControl
{
    Task<RigResult> TrySetFrequencyAsync(long hz, CancellationToken ct = default);
    Task<RigResult> TrySetModeAsync(string mode, int passbandHz, CancellationToken ct = default);
}

/// <summary>
/// Client for Hamlib's rigctld network daemon ("default protocol", one command per line).
/// Syntax per the rigctld(1)/rigctl(1) manual pages (hamlib.sourceforge.net/html/rigctld.1.html):
/// <list type="bullet">
/// <item><c>F &lt;Hz&gt;</c> set frequency; <c>f</c> get frequency (integer Hz on one line).</item>
/// <item><c>M &lt;Mode&gt; &lt;Passband&gt;</c> set mode; passband in Hz, "0" = backend default, "-1" = no change.
/// <c>m</c> get mode: mode token and passband, each on its own line.</item>
/// <item>Set commands answer one line "RPRT x": 0 = success, negative = Hamlib error code.
/// Get commands answer their values, or "RPRT x" on error.</item>
/// <item>Each command is terminated with a newline. Default port 4532.</item>
/// </list>
/// The connection is opened on first use and re-opened after any failure. Commands are serialized.
/// The public Try* methods never throw: errors (including cancellation and timeouts) come back as a
/// failed result and are also recorded in <see cref="LastError"/>.
/// </summary>
public sealed class RigctldClient : IRigControl, IAsyncDisposable
{
    /// <summary>rigctld's default TCP port ("The default is 4532").</summary>
    public const int DefaultPort = 4532;
    public const string ReportPrefix = "RPRT";
    public const string SetFrequencyCommand = "F", GetFrequencyCommand = "f", SetModeCommand = "M", GetModeCommand = "m";
    public const char LineTerminator = '\n';

    private readonly SemaphoreSlim _lock = new(1, 1);
    private TcpClient? _tcp;
    private StreamReader? _reader;
    private Stream? _stream;

    public RigctldClient(string host, int port = DefaultPort)
    {
        Host = host;
        Port = port;
    }

    public string Host { get; }
    public int Port { get; }
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan CommandTimeout { get; set; } = TimeSpan.FromSeconds(5);
    public bool IsConnected => _tcp?.Connected == true;
    public string? LastError { get; private set; }
    public string Description => $"rigctld {Host}:{Port}";

    /// <summary>Raised (on a background thread) whenever the connection state or last error changes.</summary>
    public event Action<string>? StatusChanged;

    /// <summary>Connects now (otherwise the first command connects). Never throws.</summary>
    public async Task<RigResult> TryConnectAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(CancellationToken.None);
        try
        {
            if (IsConnected) return RigResult.Ok;
            try { await ConnectCoreAsync(ct); return RigResult.Ok; }
            catch (Exception ex) { return Failed(ex); }
        }
        finally { _lock.Release(); }
    }

    public async Task<RigResult> TrySetFrequencyAsync(long hz, CancellationToken ct = default)
    {
        if (hz <= 0) return Record(RigResult.Fail($"Invalid frequency {hz} Hz."));
        var r = await ExchangeAsync($"{SetFrequencyCommand} {hz.ToString(CultureInfo.InvariantCulture)}", 1, ct);
        return r.Success ? ReportResult(r.Value![0]) : RigResult.Fail(r.Error!);
    }

    public async Task<RigResult> TrySetModeAsync(string mode, int passbandHz, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(mode) || mode.Any(char.IsWhiteSpace))
            return Record(RigResult.Fail($"Invalid Hamlib mode token '{mode}'."));
        var r = await ExchangeAsync($"{SetModeCommand} {mode} {passbandHz.ToString(CultureInfo.InvariantCulture)}", 1, ct);
        return r.Success ? ReportResult(r.Value![0]) : RigResult.Fail(r.Error!);
    }

    public async Task<RigResult<long>> TryGetFrequencyAsync(CancellationToken ct = default)
    {
        var r = await ExchangeAsync(GetFrequencyCommand, 1, ct);
        if (!r.Success) return new(false, 0, r.Error);
        var line = r.Value![0];
        if (TryParseReport(line, out var code)) return new(false, 0, Record(RigResult.Fail($"rigctld error {code}", code)).Error, code);
        // rigctld documents an integer; some backends print a decimal point, so accept "14250000.000000".
        return double.TryParse(line, NumberStyles.Float, CultureInfo.InvariantCulture, out var hz)
            ? new(true, (long)Math.Round(hz))
            : new(false, 0, Record(RigResult.Fail($"Unexpected frequency reply '{line}'.")).Error);
    }

    public async Task<RigResult<(string Mode, int PassbandHz)>> TryGetModeAsync(CancellationToken ct = default)
    {
        // Two lines on success (mode, passband); a single "RPRT x" line on error.
        var r = await ExchangeAsync(GetModeCommand, 2, ct, stopEarly: l => TryParseReport(l, out _));
        if (!r.Success) return new(false, default, r.Error);
        var lines = r.Value!;
        if (TryParseReport(lines[0], out var code)) return new(false, default, Record(RigResult.Fail($"rigctld error {code}", code)).Error, code);
        if (lines.Count < 2 || !int.TryParse(lines[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pb))
            return new(false, default, Record(RigResult.Fail($"Unexpected mode reply '{string.Join("|", lines)}'.")).Error);
        return new(true, (lines[0], pb));
    }

    /// <summary>Parses "RPRT x".</summary>
    public static bool TryParseReport(string line, out int code)
    {
        code = 0;
        var t = line.Trim();
        return t.StartsWith(ReportPrefix + " ", StringComparison.Ordinal)
            && int.TryParse(t[(ReportPrefix.Length + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out code);
    }

    private RigResult ReportResult(string line)
    {
        if (!TryParseReport(line, out var code)) return Record(RigResult.Fail($"Unexpected reply '{line}'."));
        return code == 0 ? Record(RigResult.Ok) : Record(RigResult.Fail($"rigctld error {code}", code));
    }

    /// <summary>
    /// Sends one command and reads up to <paramref name="lines"/> reply lines. Reconnects first if the
    /// connection is down, and retries once on a fresh connection when an existing one turns out to be
    /// broken (the commands used are idempotent).
    /// </summary>
    private async Task<RigResult<IReadOnlyList<string>>> ExchangeAsync(string command, int lines, CancellationToken ct, Func<string, bool>? stopEarly = null)
    {
        try { await _lock.WaitAsync(ct); }
        catch (OperationCanceledException) { return new(false, null, "Canceled."); }
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                bool wasConnected = IsConnected;
                try
                {
                    if (!wasConnected) await ConnectCoreAsync(ct);
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    cts.CancelAfter(CommandTimeout);
                    var bytes = Encoding.ASCII.GetBytes(command + LineTerminator);
                    await _stream!.WriteAsync(bytes, cts.Token);
                    await _stream.FlushAsync(cts.Token);
                    var reply = new List<string>(lines);
                    while (reply.Count < lines)
                    {
                        var line = await _reader!.ReadLineAsync(cts.Token)
                            ?? throw new IOException("rigctld closed the connection.");
                        reply.Add(line);
                        if (stopEarly?.Invoke(line) == true) break;
                    }
                    if (LastError is not null) { LastError = null; RaiseStatus("Connected"); }
                    return new(true, reply);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    Disconnect();   // a reply may still be in flight; start clean next time
                    return new(false, null, "Canceled.");
                }
                catch (Exception ex) when (wasConnected && attempt == 0 && ex is IOException or SocketException or ObjectDisposedException)
                {
                    Disconnect();   // stale connection (rigctld restarted?) — reconnect and retry once
                }
                catch (OperationCanceledException)
                {
                    Disconnect();
                    var f = Record(RigResult.Fail($"No reply from {Description} within {CommandTimeout.TotalSeconds:0.#} s."));
                    return new(false, null, f.Error);
                }
                catch (Exception ex)
                {
                    var f = Failed(ex);
                    return new(false, null, f.Error);
                }
            }
        }
        finally { _lock.Release(); }
    }

    private async Task ConnectCoreAsync(CancellationToken ct)
    {
        Disconnect();
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(ConnectTimeout);
            try { await tcp.ConnectAsync(Host, Port, cts.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException($"Could not connect to {Description} within {ConnectTimeout.TotalSeconds:0.#} s.");
            }
        }
        catch { tcp.Dispose(); throw; }
        _tcp = tcp;
        _stream = tcp.GetStream();
        _reader = new StreamReader(_stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
        RaiseStatus("Connected");
    }

    private void Disconnect()
    {
        bool was = _tcp is not null;
        _reader?.Dispose();
        _stream?.Dispose();
        _tcp?.Dispose();
        _reader = null; _stream = null; _tcp = null;
        if (was) RaiseStatus("Disconnected");
    }

    private RigResult Failed(Exception ex)
    {
        Disconnect();
        return Record(RigResult.Fail($"{Description}: {ex.Message}"));
    }

    private RigResult Record(RigResult r)
    {
        if (!r.Success && r.Error != LastError)
        {
            LastError = r.Error;
            RaiseStatus(r.Error!);
        }
        return r;
    }

    /// <summary>A subscriber's exception must never escape a Try* method.</summary>
    private void RaiseStatus(string status)
    {
        try { StatusChanged?.Invoke(status); }
        catch (Exception ex) { LastError ??= $"StatusChanged handler failed: {ex.Message}"; }
    }

    public async ValueTask DisposeAsync()
    {
        await _lock.WaitAsync();
        try { Disconnect(); }
        finally { _lock.Release(); }
        _lock.Dispose();
    }
}
