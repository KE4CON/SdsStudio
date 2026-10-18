using System.Globalization;

namespace SdsStudio.Protocol;

public sealed class ScannerCommandException(string command, ScannerResponse response)
    : Exception($"Scanner rejected '{command}': {response.Raw}")
{
    public ScannerResponse Response { get; } = response;
}

/// <summary>Key codes from "key code for KEY Command" (SDS100/SDS200 column).</summary>
public enum ScannerKey
{
    Menu, Func, Avoid, D1, D2, D3, D4, D5, D6, D7, D8, D9, D0, Dot, Enter,
    KnobRight, KnobLeft, KnobPush, VolumePush, SquelchPush, Replay, System, Department, Channel, Zip, ServiceType, Range,
}

/// <summary>
/// How the key is pressed. The spec leaves KEY_MODE undocumented; these are the values used by
/// existing SDS control software (Press, Long press, Hold, Release).
/// </summary>
public enum KeyMode { Press, LongPress, Hold, Release }

/// <summary>Target keywords for HLD / AVD / NXT / PRV / GLT (sheet "tkd and 1st,2nd opt").</summary>
public static class Target
{
    public const string FavoritesList = "FL", System = "SYS", Department = "DEPT", Site = "SITE",
        ConventionalFrequency = "CFREQ", Tgid = "TGID", SearchTgid = "STGID", SiteFrequency = "SFREQ",
        AvoidedTgid = "ATGID", AvoidedFrequency = "AFREQ", CloseCall = "CC", Weather = "WX", ToneOut = "FTO",
        CustomSearchBank = "CS_BANK", QuickSearchFrequency = "QS_FREQ";
}

public enum AvoidMode { Permanent = 1, Temporary = 2, Stop = 3 }

/// <summary>
/// Remote control of an SDS100/SDS200 (Uniden "SDS100 SDS200 Remote Command Specification" v1.02).
/// Commands are sent one at a time; replies are matched by their 3-letter command code.
/// PSI pushes and anything unrequested are raised as events.
/// </summary>
public sealed class ScannerClient : IAsyncDisposable
{
    private readonly IScannerTransport _transport;
    private readonly ResponseFramer _framer = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly object _pendingLock = new();
    private (string Code, TaskCompletionSource<ScannerResponse> Tcs)? _pending;

    public ScannerClient(IScannerTransport transport)
    {
        _transport = transport;
        _transport.DataReceived += OnData;
        _transport.Faulted += ex => Faulted?.Invoke(ex);
    }

    public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(2);
    public string Description => _transport.Description;

    /// <summary>Raised for every PSI push (start with <see cref="StartPushAsync"/>).</summary>
    public event Action<ScannerInfo>? ScannerInfoPushed;
    public event Action<ScannerResponse>? Unsolicited;
    public event Action<Exception>? Faulted;

    public Task OpenAsync(CancellationToken ct = default) => _transport.OpenAsync(ct);

    private void OnData(string chunk)
    {
        IReadOnlyList<ScannerResponse> responses;
        lock (_framer) responses = _framer.Feed(chunk);
        foreach (var r in responses) Dispatch(r);
    }

    private void Dispatch(ScannerResponse r)
    {
        TaskCompletionSource<ScannerResponse>? match = null;
        lock (_pendingLock)
        {
            if (_pending is { } p && (p.Code == r.Command || r.Command == "ERR"))
            {
                match = p.Tcs;
                _pending = null;
            }
        }
        match?.TrySetResult(r);

        if (r.Command == "PSI" && r.Xml is not null)
        {
            ScannerInfo? info = null;
            try { info = ScannerInfo.Parse(r.Xml); } catch (Exception ex) { Faulted?.Invoke(ex); }
            if (info is not null) ScannerInfoPushed?.Invoke(info);
        }
        else if (match is null) Unsolicited?.Invoke(r);
    }

    /// <summary>Sends a raw command (without the trailing CR) and waits for its reply.</summary>
    public async Task<ScannerResponse> SendAsync(string command, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var code = command.Split(',')[0].Trim().ToUpperInvariant();
        await _sendLock.WaitAsync(ct);
        try
        {
            var tcs = new TaskCompletionSource<ScannerResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_pendingLock) _pending = (code, tcs);
            await _transport.WriteAsync(command + "\r", ct);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout ?? DefaultTimeout);
            try { return await tcs.Task.WaitAsync(cts.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TimeoutException($"No reply to '{command}' from {_transport.Description}.");
            }
            finally { lock (_pendingLock) if (_pending?.Tcs == tcs) _pending = null; }
        }
        finally { _sendLock.Release(); }
    }

    private async Task<ScannerResponse> CheckedAsync(string command, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var r = await SendAsync(command, timeout, ct);
        return r.IsError ? throw new ScannerCommandException(command, r) : r;
    }

    // ---- Identity -------------------------------------------------------------------------

    public async Task<string> GetModelAsync(CancellationToken ct = default) => (await CheckedAsync("MDL", ct: ct)).Field(0);
    public async Task<string> GetFirmwareAsync(CancellationToken ct = default) => (await CheckedAsync("VER", ct: ct)).Field(0);

    // ---- Status ---------------------------------------------------------------------------

    public async Task<ScannerInfo> GetScannerInfoAsync(CancellationToken ct = default)
    {
        var r = await CheckedAsync("GSI", TimeSpan.FromSeconds(4), ct);
        return ScannerInfo.Parse(r.Xml ?? throw new FormatException($"GSI reply had no XML: {r.Raw}"));
    }

    /// <summary>Scanner pushes status every <paramref name="intervalMs"/> ms (raised via <see cref="ScannerInfoPushed"/>).</summary>
    public Task StartPushAsync(int intervalMs = 500, CancellationToken ct = default) =>
        SendAsync($"PSI,{intervalMs}", TimeSpan.FromSeconds(4), ct);

    public Task StopPushAsync(CancellationToken ct = default) => SendAsync("PSI,0", ct: ct);

    // ---- Control --------------------------------------------------------------------------

    public Task PressKeyAsync(ScannerKey key, KeyMode mode = KeyMode.Press, CancellationToken ct = default) =>
        CheckedAsync($"KEY,{KeyCode(key)},{ModeCode(mode)}", ct: ct);

    public Task HoldAsync(string target, string index, string parentIndex = "", CancellationToken ct = default) =>
        CheckedAsync($"HLD,{target},{index},{parentIndex}", ct: ct);

    public Task AvoidAsync(string target, string index, string parentIndex, AvoidMode mode, CancellationToken ct = default) =>
        CheckedAsync($"AVD,{target},{index},{parentIndex},{(int)mode}", ct: ct);

    public Task NextAsync(string target, string index, string parentIndex = "", int count = 1, CancellationToken ct = default) =>
        CheckedAsync($"NXT,{target},{index},{parentIndex},{count}", ct: ct);

    public Task PreviousAsync(string target, string index, string parentIndex = "", int count = 1, CancellationToken ct = default) =>
        CheckedAsync($"PRV,{target},{index},{parentIndex},{count}", ct: ct);

    public Task JumpNumberTagAsync(int favoritesTag, int systemTag, int channelTag, CancellationToken ct = default) =>
        CheckedAsync($"JNT,{favoritesTag},{systemTag},{channelTag}", ct: ct);

    /// <summary>Resume scanning from the top (JPM,SCN_MODE,0xFFFFFFFF).</summary>
    public Task ScanAsync(CancellationToken ct = default) => CheckedAsync("JPM,SCN_MODE,4294967295", ct: ct);

    /// <summary>Quick Search Hold on a frequency. Frequency is sent in 100 Hz units, as in the spec's AVD example.</summary>
    public Task QuickSearchHoldAsync(long hz, CancellationToken ct = default) => CheckedAsync($"QSH,{hz / 100}", ct: ct);

    public async Task<IReadOnlyList<InfoElement>> GetListAsync(string target, string parentIndex = "", CancellationToken ct = default)
    {
        var cmd = parentIndex.Length > 0 ? $"GLT,{target},{parentIndex}" : $"GLT,{target}";
        var r = await CheckedAsync(cmd, TimeSpan.FromSeconds(5), ct);
        return r.Xml is null ? Array.Empty<InfoElement>() : GltParser.Parse(r.Xml);
    }

    // ---- Clock & location -----------------------------------------------------------------

    public async Task<(DateTime Time, bool DaylightSaving, bool RtcOk)> GetDateTimeAsync(CancellationToken ct = default)
    {
        var r = await CheckedAsync("DTM", ct: ct);
        var f = r.Fields.Select(x => int.TryParse(x, out var v) ? v : 0).ToArray();
        return (new DateTime(f[1], f[2], f[3], f[4], f[5], f[6]), f[0] == 1, r.Field(7) == "1");
    }

    public Task SetDateTimeAsync(DateTime local, bool daylightSaving, CancellationToken ct = default) =>
        CheckedAsync($"DTM,{(daylightSaving ? 1 : 0)},{local:yyyy},{local:MM},{local:dd},{local:HH},{local:mm},{local:ss}", ct: ct);

    public async Task<(double Latitude, double Longitude, string Range)> GetLocationAsync(CancellationToken ct = default)
    {
        var r = await CheckedAsync("LCR", ct: ct);
        return (double.Parse(r.Field(0), CultureInfo.InvariantCulture), double.Parse(r.Field(1), CultureInfo.InvariantCulture), r.Field(2));
    }

    public Task SetLocationAsync(double latitude, double longitude, double rangeMiles, CancellationToken ct = default) =>
        CheckedAsync(string.Create(CultureInfo.InvariantCulture, $"LCR,{latitude:0.000000},{longitude:0.000000},{rangeMiles:0.0}"), ct: ct);

    // ---------------------------------------------------------------------------------------

    public static string KeyCode(ScannerKey key) => key switch
    {
        ScannerKey.Menu => "M", ScannerKey.Func => "F", ScannerKey.Avoid => "L",
        ScannerKey.D1 => "1", ScannerKey.D2 => "2", ScannerKey.D3 => "3", ScannerKey.D4 => "4", ScannerKey.D5 => "5",
        ScannerKey.D6 => "6", ScannerKey.D7 => "7", ScannerKey.D8 => "8", ScannerKey.D9 => "9", ScannerKey.D0 => "0",
        ScannerKey.Dot => ".", ScannerKey.Enter => "E", ScannerKey.KnobRight => ">", ScannerKey.KnobLeft => "<",
        ScannerKey.KnobPush => "^", ScannerKey.VolumePush => "V", ScannerKey.SquelchPush => "Q", ScannerKey.Replay => "Y",
        ScannerKey.System => "A", ScannerKey.Department => "B", ScannerKey.Channel => "C", ScannerKey.Zip => "Z",
        ScannerKey.ServiceType => "T", ScannerKey.Range => "R",
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    private static string ModeCode(KeyMode m) => m switch
    {
        KeyMode.Press => "P", KeyMode.LongPress => "L", KeyMode.Hold => "H", KeyMode.Release => "R", _ => "P",
    };

    public async ValueTask DisposeAsync()
    {
        _transport.DataReceived -= OnData;
        await _transport.DisposeAsync();
        _sendLock.Dispose();
    }
}
