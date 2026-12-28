using System.Globalization;

namespace SdsStudio.Protocol;

public sealed class ScannerCommandException(string command, ScannerResponse response)
    : Exception($"Scanner rejected '{command}': {response.Raw}")
{
    public ScannerResponse Response { get; } = response;
}

/// <summary>
/// The USB serial port reaches the scanner's helper (sub) processor, not the scanner itself.
/// NOT IN THE SPEC — found on Jim's SDS200 (firmware 1.27.00, 2026-11-08): the BACK USB port enumerates
/// as Uniden product 0019 and answers MDL with a bare "SDS100-SUB" (no "MDL," prefix, repeated four
/// times) and VER with the sub-CPU version (scanner.inf's SCPU_Ver, 1.03.15); it ignores STS/GSI.
/// The FRONT USB port (product 001A) is the remote-command port.
/// </summary>
public sealed class HelperProcessorPortException(string reply)
    : Exception($"This USB port reaches the scanner's helper chip (it answered \"{reply}\"), not the scanner itself. " +
                "On an SDS200, move the USB cable from the back port to the FRONT USB port, then press Connect again.")
{
    public string Reply { get; } = reply;
}

/// <summary>Key codes from "key code for KEY Command" (SDS100/SDS200 column).</summary>
public enum ScannerKey
{
    Menu, Func, Avoid, D1, D2, D3, D4, D5, D6, D7, D8, D9, D0, Dot, Enter,
    KnobRight, KnobLeft, KnobPush, VolumePush, SquelchPush, Replay, System, Department, Channel, Zip, ServiceType, Range,
}

/// <summary>
/// How the key is pressed. The spec leaves KEY_MODE undocumented; these are the values used by
/// existing SDS control software (Press, Long press, Hold, Release). Jim's SDS200 (1.27.00, 2026-11-29)
/// answers KEY,OK to all four; how long press and hold differ from a press is not yet confirmed.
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
/// PSI pushes, PWF waterfall FFT pushes and AST analyze data are raised as events (also when the
/// first frame of a stream completes the request that started it); anything else unrequested is
/// raised via <see cref="Unsolicited"/>.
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
        _framer.Overflowed += dropped => Faulted?.Invoke(new InvalidDataException(
            $"Discarded {dropped} characters of a scanner reply that never ended (limit {_framer.MaxBufferedChars})."));
    }

    public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(2);
    public string Description => _transport.Description;

    /// <summary>Raised for every PSI push (start with <see cref="StartPushAsync"/>).</summary>
    public event Action<ScannerInfo>? ScannerInfoPushed;
    /// <summary>Raised for every PWF data line (start with <see cref="StartWaterfallPushAsync"/>).</summary>
    public event Action<WaterfallFft>? WaterfallFftPushed;
    /// <summary>Raised for every AST XML frame (CURRENT_ACTIVITY, LCN_MONITOR, LCN_FINDER).</summary>
    public event Action<AnalyzeReport>? AnalyzeReportReceived;
    /// <summary>Raised for every AST,ACTIVITY_LOG line.</summary>
    public event Action<ActivityLogEntry>? ActivityLogReceived;
    /// <summary>Raised for every AST,BAND_SCOPE data line.</summary>
    public event Action<BandScopeSample>? BandScopeReceived;
    public event Action<ScannerResponse>? Unsolicited;
    /// <summary>
    /// Raised for EVERY complete reply, as received; the flag is true when it answered a request. For passing
    /// a scanner on to another computer (the station relay). Raised on the transport's thread: keep it quick.
    /// </summary>
    public event Action<ScannerResponse, bool>? ResponseReceived;
    public event Action<Exception>? Faulted;

    public Task OpenAsync(CancellationToken ct = default) => _transport.OpenAsync(ct);

    private void OnData(string chunk)
    {
        IReadOnlyList<ScannerResponse> responses;
        lock (_framer) responses = _framer.Feed(chunk);
        foreach (var r in responses) Dispatch(r);
    }

    /// <summary>The helper processor's bare model reply ends with this (see <see cref="HelperProcessorPortException"/>).</summary>
    public const string HelperProcessorModelSuffix = "-SUB";

    private static bool IsHelperProcessorReply(ScannerResponse r) =>
        r.Fields.Count == 0 && r.Xml is null && r.Command.EndsWith(HelperProcessorModelSuffix, StringComparison.Ordinal);

    private void Dispatch(ScannerResponse r)
    {
        if (IsHelperProcessorReply(r))
        {
            TaskCompletionSource<ScannerResponse>? waiting = null;
            lock (_pendingLock)
            {
                if (_pending is { } p && p.Code == ScannerCommands.Model) { waiting = p.Tcs; _pending = null; }
            }
            // The extra copies it repeats (and any unasked one) are dropped: they are not scanner replies.
            waiting?.TrySetException(new HelperProcessorPortException(r.Command));
            return;
        }

        TaskCompletionSource<ScannerResponse>? match = null;
        lock (_pendingLock)
        {
            if (_pending is { } p && (p.Code == r.Command || r.Command == ScannerCommands.Error))
            {
                match = p.Tcs;
                _pending = null;
            }
        }
        ResponseReceived?.Invoke(r, match is not null);
        match?.TrySetResult(r);

        bool handled = r.Command switch
        {
            ScannerCommands.PushScannerInfo when r.Xml is not null =>
                Raise(() => ScannerInfo.Parse(r.Xml), ScannerInfoPushed),
            ScannerCommands.PushWaterfallFft when WaterfallFft.IsData(r) =>
                Raise(() => WaterfallFft.Parse(r), WaterfallFftPushed),
            ScannerCommands.AnalyzeStart when r.Xml is not null =>
                Raise(() => AnalyzeParser.ParseXml(r.Xml), AnalyzeReportReceived),
            ScannerCommands.AnalyzeStart when r.Field(0) == ScannerCommands.AnalyzeModes.ActivityLog =>
                Raise(() => ActivityLogEntry.Parse(r), ActivityLogReceived),
            ScannerCommands.AnalyzeStart when r.Field(0) == ScannerCommands.AnalyzeModes.BandScope =>
                Raise(() => BandScopeSample.Parse(r), BandScopeReceived),
            _ => false,
        };
        if (!handled && match is null) Unsolicited?.Invoke(r);
    }

    /// <summary>Parses a push and raises its event; a parse failure is reported via <see cref="Faulted"/>, never thrown.</summary>
    private bool Raise<T>(Func<T> parse, Action<T>? handler)
    {
        T value;
        try { value = parse(); }
        catch (Exception ex) { Faulted?.Invoke(ex); return true; }
        handler?.Invoke(value);
        return true;
    }

    /// <summary>Sends a raw command (without the trailing CR) and waits for its reply.</summary>
    public async Task<ScannerResponse> SendAsync(string command, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var code = ScannerCommands.CodeOf(command);
        await _sendLock.WaitAsync(ct);
        try
        {
            var tcs = new TaskCompletionSource<ScannerResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_pendingLock) _pending = (code, tcs);
            await _transport.WriteAsync(command + ScannerCommands.Terminator, ct);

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

    public async Task<string> GetModelAsync(CancellationToken ct = default) => (await CheckedAsync(ScannerCommands.Model, ct: ct)).Field(0);
    public async Task<string> GetFirmwareAsync(CancellationToken ct = default) => (await CheckedAsync(ScannerCommands.Version, ct: ct)).Field(0);

    // ---- Status ---------------------------------------------------------------------------

    public async Task<ScannerInfo> GetScannerInfoAsync(CancellationToken ct = default)
    {
        var r = await CheckedAsync(ScannerCommands.GetScannerInfo, TimeSpan.FromSeconds(4), ct);
        return ScannerInfo.Parse(r.Xml ?? throw new FormatException($"GSI reply had no XML: {r.Raw}"));
    }

    /// <summary>
    /// Scanner pushes status every <paramref name="intervalMs"/> ms (raised via <see cref="ScannerInfoPushed"/>).
    /// The spec leaves the argument undocumented; milliseconds confirmed on Jim's SDS200 (1.27.00, 2026-11-29):
    /// PSI,1000 → PSI,OK then a push about every second; PSI,0 stops them.
    /// </summary>
    public Task StartPushAsync(int intervalMs = 500, CancellationToken ct = default) =>
        SendAsync(ScannerCommands.Build(ScannerCommands.PushScannerInfo, Inv(intervalMs)), TimeSpan.FromSeconds(4), ct);

    public Task StopPushAsync(CancellationToken ct = default) => SendAsync(ScannerCommands.Build(ScannerCommands.PushScannerInfo, Inv(ScannerCommands.PsiStopInterval)), ct: ct);

    // ---- Control --------------------------------------------------------------------------

    public Task PressKeyAsync(ScannerKey key, KeyMode mode = KeyMode.Press, CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.Key, KeyCode(key), ModeCode(mode)), ct: ct);

    public Task HoldAsync(string target, string index, string parentIndex = "", CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.Hold, target, index, parentIndex), ct: ct);

    public Task AvoidAsync(string target, string index, string parentIndex, AvoidMode mode, CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.Avoid, target, index, parentIndex, Inv((int)mode)), ct: ct);

    public Task NextAsync(string target, string index, string parentIndex = "", int count = 1, CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.Next, target, index, parentIndex, Inv(count)), ct: ct);

    public Task PreviousAsync(string target, string index, string parentIndex = "", int count = 1, CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.Previous, target, index, parentIndex, Inv(count)), ct: ct);

    public Task JumpNumberTagAsync(int favoritesTag, int systemTag, int channelTag, CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.JumpNumberTag, Inv(favoritesTag), Inv(systemTag), Inv(channelTag)), ct: ct);

    /// <summary>Resume scanning from the top (JPM,SCN_MODE,0xFFFFFFFF).</summary>
    public Task ScanAsync(CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.JumpMode, ScannerCommands.JumpModes.Scan, Inv(ScannerCommands.ScanFromTopIndex)), ct: ct);

    /// <summary>
    /// Quick Search Hold on a frequency, sent in 100 Hz units (the spec's AVD example; confirmed on Jim's
    /// SDS200, firmware 1.27.00, 2026-11-29: QSH,1542050 holds 154.205000 MHz).
    /// </summary>
    public Task QuickSearchHoldAsync(long hz, CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.QuickSearchHold, Inv(hz / 100)), ct: ct);

    public async Task<IReadOnlyList<InfoElement>> GetListAsync(string target, string parentIndex = "", CancellationToken ct = default)
    {
        var cmd = parentIndex.Length > 0
            ? ScannerCommands.Build(ScannerCommands.GetList, target, parentIndex)
            : ScannerCommands.Build(ScannerCommands.GetList, target);
        var r = await CheckedAsync(cmd, TimeSpan.FromSeconds(5), ct);
        return r.Xml is null ? Array.Empty<InfoElement>() : GltParser.Parse(r.Xml);
    }

    // ---- Clock & location -----------------------------------------------------------------

    public async Task<(DateTime Time, bool DaylightSaving, bool RtcOk)> GetDateTimeAsync(CancellationToken ct = default)
    {
        var r = await CheckedAsync(ScannerCommands.DateAndTime, ct: ct);
        var f = r.Fields.Select(x => int.TryParse(x, out var v) ? v : 0).ToArray();
        return (new DateTime(f[1], f[2], f[3], f[4], f[5], f[6]), f[0] == 1, r.Field(7) == "1");
    }

    public Task SetDateTimeAsync(DateTime local, bool daylightSaving, CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.DateAndTime, daylightSaving ? "1" : "0",
            Fmt(local, "yyyy"), Fmt(local, "MM"), Fmt(local, "dd"), Fmt(local, "HH"), Fmt(local, "mm"), Fmt(local, "ss")), ct: ct);

    public async Task<(double Latitude, double Longitude, string Range)> GetLocationAsync(CancellationToken ct = default)
    {
        var r = await CheckedAsync(ScannerCommands.LocationRange, ct: ct);
        return (double.Parse(r.Field(0), CultureInfo.InvariantCulture), double.Parse(r.Field(1), CultureInfo.InvariantCulture), r.Field(2));
    }

    public Task SetLocationAsync(double latitude, double longitude, double rangeMiles, CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.LocationRange,
            latitude.ToString("0.000000", CultureInfo.InvariantCulture), longitude.ToString("0.000000", CultureInfo.InvariantCulture),
            rangeMiles.ToString("0.0", CultureInfo.InvariantCulture)), ct: ct);

    // ---- Waterfall (GST / GWF / PWF, JPM WF_MODE) --------------------------------------------

    /// <summary>Switch the scanner to waterfall mode (JPM,WF_MODE,[INDEX]; INDEX is "Reserve" in the spec).</summary>
    public Task EnterWaterfallModeAsync(CancellationToken ct = default) =>
        CheckedAsync(ScannerCommands.Build(ScannerCommands.JumpMode, ScannerCommands.JumpModes.Waterfall, ScannerCommands.JumpModes.ReservedIndex), ct: ct);

    /// <summary>GST: display lines plus waterfall state (mode, marker, band edges, FFT size).</summary>
    public async Task<WaterfallStatus> GetWaterfallStatusAsync(CancellationToken ct = default) =>
        WaterfallStatus.Parse(await CheckedAsync(ScannerCommands.GetWaterfallStatus, ct: ct));

    /// <summary>
    /// GWF,[TYPE],[ON/OFF]: one FFT line (240 points for <see cref="FftType.DisplayedFft"/>).
    /// The spec shows an ON/OFF argument on this "get" command without explaining it or its values;
    /// "1" (On) is sent, using the 1=On/0=Off convention the spec defines for AST — unverified on hardware.
    /// </summary>
    public async Task<WaterfallFft> GetWaterfallFftAsync(FftType type = FftType.DisplayedFft, CancellationToken ct = default)
    {
        var r = await CheckedAsync(ScannerCommands.Build(ScannerCommands.GetWaterfallFft, Inv((int)type), ScannerCommands.Switch.On), ct: ct);
        return WaterfallFft.Parse(r);
    }

    /// <summary>
    /// PWF,[FFT_TYPE],1: start FFT pushes, raised via <see cref="WaterfallFftPushed"/>.
    /// The spec documents no acknowledgement for PWF, only the data lines, so this waits for the
    /// first PWF line of any kind and returns false if none arrives within the timeout (not an error).
    /// </summary>
    public Task<bool> StartWaterfallPushAsync(FftType type = FftType.DisplayedFft, TimeSpan? timeout = null, CancellationToken ct = default) =>
        SendStreamStartAsync(ScannerCommands.Build(ScannerCommands.PushWaterfallFft, Inv((int)type), ScannerCommands.Switch.On), timeout, ct);

    /// <summary>PWF,[FFT_TYPE],0: stop FFT pushes. Returns false when the scanner sends no reply (none is documented).</summary>
    public Task<bool> StopWaterfallPushAsync(FftType type = FftType.DisplayedFft, TimeSpan? timeout = null, CancellationToken ct = default) =>
        SendStreamStartAsync(ScannerCommands.Build(ScannerCommands.PushWaterfallFft, Inv((int)type), ScannerCommands.Switch.Off), timeout, ct);

    // ---- Analyze (AST / APR) ----------------------------------------------------------------
    // Spec: "Before sending AST command, please go to Scan Mode to load the hpdb data".

    /// <summary>
    /// AST,CURRENT_ACTIVITY,[Site Index]: XML every 200 ms, raised via <see cref="AnalyzeReportReceived"/>.
    /// Returns true when the first frame arrived within the timeout; throws on NG/ERR.
    /// </summary>
    public Task<bool> StartCurrentActivityAsync(string siteIndex, TimeSpan? timeout = null, CancellationToken ct = default) =>
        StartSiteAnalyzeAsync(AnalyzeMode.CurrentActivity, siteIndex, timeout, ct);

    /// <summary>AST,LCN_MONITOR,[Site Index]: XML every 1 s, raised via <see cref="AnalyzeReportReceived"/>.</summary>
    public Task<bool> StartLcnMonitorAsync(string siteIndex, TimeSpan? timeout = null, CancellationToken ct = default) =>
        StartSiteAnalyzeAsync(AnalyzeMode.LcnMonitor, siteIndex, timeout, ct);

    /// <summary>AST,LCN_FINDER,[Site Index]: XML every 500 ms, raised via <see cref="AnalyzeReportReceived"/>.</summary>
    public Task<bool> StartLcnFinderAsync(string siteIndex, TimeSpan? timeout = null, CancellationToken ct = default) =>
        StartSiteAnalyzeAsync(AnalyzeMode.LcnFinder, siteIndex, timeout, ct);

    /// <summary>
    /// AST,ACTIVITY_LOG,[Site Index]: one line per decoded control-channel message, raised via
    /// <see cref="ActivityLogReceived"/>. No acknowledgement is documented, so false (not an error)
    /// means nothing arrived yet — a quiet site sends nothing. NG if a temporary clock is set.
    /// </summary>
    public Task<bool> StartActivityLogAsync(string siteIndex, TimeSpan? timeout = null, CancellationToken ct = default) =>
        StartSiteAnalyzeAsync(AnalyzeMode.ActivityLog, siteIndex, timeout, ct);

    /// <summary>
    /// AST,SYSTEM_STATUS,[site_index] → AST,OK. The results arrive in the PSI/GSI SystemStatus
    /// element (<see cref="ScannerInfo.SystemStatus"/>), not on the AST line.
    /// </summary>
    public Task StartSystemStatusAsync(string siteIndex, CancellationToken ct = default) =>
        CheckedAsync(AnalyzeCommand(AnalyzeMode.SystemStatus, siteIndex), ct: ct);

    /// <summary>
    /// AST,RF_POWER_PLOT,[Frequency],[Modulation],[Sampling Rate] → AST,OK. Bars arrive in the PSI/GSI
    /// RfPowerPlot element (<see cref="ScannerInfo.RfPowerPlotLevels"/>).
    /// The frequency is converted to the spec's 250000-13000000 argument assuming 100 Hz units (unverified).
    /// </summary>
    public Task StartRfPowerPlotAsync(long hz, string modulation, int samplingRateMs, CancellationToken ct = default)
    {
        CheckOneOf(modulation, AnalyzeParser.Modulations, nameof(modulation));
        CheckOneOf(samplingRateMs, AnalyzeParser.RfPowerPlotSamplingRates, nameof(samplingRateMs));
        return CheckedAsync(AnalyzeCommand(AnalyzeMode.RfPowerPlot, FrequencyArgument(hz), modulation, Inv(samplingRateMs)), ct: ct);
    }

    /// <summary>
    /// AST,BAND_SCOPE,[Center frequency],[Span],[Step],[Modulation]: one line per frequency step,
    /// raised via <see cref="BandScopeReceived"/>. Span and step are the raw values from the spec's
    /// tables (<see cref="AnalyzeParser.BandScopeSpans"/>, <see cref="AnalyzeParser.BandScopeSteps"/>);
    /// their units are not stated. No acknowledgement is documented (returns false if nothing arrives).
    /// APR does not list BAND_SCOPE, so it cannot be paused.
    /// </summary>
    public Task<bool> StartBandScopeAsync(long centerHz, int span, int step, string modulation, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        CheckOneOf(span, AnalyzeParser.BandScopeSpans, nameof(span));
        CheckOneOf(step, AnalyzeParser.BandScopeSteps, nameof(step));
        CheckOneOf(modulation, AnalyzeParser.Modulations, nameof(modulation));
        return SendStreamStartAsync(AnalyzeCommand(AnalyzeMode.BandScope, FrequencyArgument(centerHz), Inv(span), Inv(step), modulation), timeout, ct);
    }

    // AST,RAW_DATA_OUTPUT is deliberately not offered: the radio then streams binary 10-bit
    // discriminator samples (USB only) whose byte layout is in a table missing from the spec text,
    // and the binary stream would corrupt this text framer. See the Phase 13 report.

    /// <summary>
    /// APR,[Analize Mode]: pause, or resume if paused (one command toggles). Only the modes the spec
    /// lists for APR are accepted (<see cref="AnalyzeParser.PausableModes"/>).
    /// </summary>
    public Task ToggleAnalyzePauseAsync(AnalyzeMode mode, CancellationToken ct = default)
    {
        if (!AnalyzeParser.PausableModes.Contains(mode))
            throw new ArgumentException($"APR does not list {AnalyzeParser.WireName(mode)} in the spec.", nameof(mode));
        return CheckedAsync(ScannerCommands.Build(ScannerCommands.AnalyzePauseResume, AnalyzeParser.WireName(mode)), ct: ct);
    }

    private Task<bool> StartSiteAnalyzeAsync(AnalyzeMode mode, string siteIndex, TimeSpan? timeout, CancellationToken ct) =>
        SendStreamStartAsync(AnalyzeCommand(mode, siteIndex), timeout, ct);

    private static string AnalyzeCommand(AnalyzeMode mode, params string[] args) =>
        ScannerCommands.Build(ScannerCommands.AnalyzeStart, new[] { AnalyzeParser.WireName(mode) }.Concat(args).ToArray());

    private static string FrequencyArgument(long hz)
    {
        var units = hz / AnalyzeParser.FrequencyArgumentUnitHz;
        if (units < AnalyzeParser.MinFrequencyArgument || units > AnalyzeParser.MaxFrequencyArgument)
            throw new ArgumentOutOfRangeException(nameof(hz), hz, "Outside the spec's 250000-13000000 frequency argument range.");
        return Inv(units);
    }

    private static void CheckOneOf<T>(T value, IReadOnlyList<T> allowed, string name)
    {
        if (!allowed.Contains(value))
            throw new ArgumentOutOfRangeException(name, value, $"Not one of the spec's values: {string.Join(", ", allowed)}.");
    }

    /// <summary>
    /// For commands that start a stream with no documented acknowledgement: waits for the first reply
    /// with the same code. Returns true if one arrived, false on timeout; throws on NG/ERR.
    /// </summary>
    private async Task<bool> SendStreamStartAsync(string command, TimeSpan? timeout, CancellationToken ct)
    {
        ScannerResponse r;
        try { r = await SendAsync(command, timeout, ct); }
        catch (TimeoutException) { return false; }
        return r.IsError ? throw new ScannerCommandException(command, r) : true;
    }

    private static string Inv(long v) => v.ToString(CultureInfo.InvariantCulture);
    private static string Fmt(DateTime d, string format) => d.ToString(format, CultureInfo.InvariantCulture);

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
