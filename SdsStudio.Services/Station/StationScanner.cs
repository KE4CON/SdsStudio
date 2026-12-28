using SdsStudio.Protocol;
using SdsStudio.Protocol.Audio;
using SdsStudio.Services.Audio;

namespace SdsStudio.Services.Station;

/// <summary>
/// One scanner inside a <see cref="StationHost"/>: owns its connection, polls GSI, reconnects with
/// backoff, feeds a <see cref="HitLogger"/>, and runs commands. Nothing here throws to callers —
/// every failure is recorded in <see cref="Snapshot"/>.<see cref="ScannerSnapshot.LastError"/>.
/// </summary>
public sealed class StationScanner
{
    private readonly StationHostOptions _options;
    private readonly Action<StationScanner> _stateChanged;
    private readonly Action<StationScanner, Hit> _hitEnded;
    private readonly HitLogger _hitLogger;
    private readonly object _stateLock = new();
    private ScannerSnapshot _snapshot;
    private long _version;
    private volatile ScannerClient? _client;
    private volatile ScannerInfo? _lastInfo;

    internal StationScanner(ScannerConfig config, StationHostOptions options,
        Action<StationScanner> stateChanged, Action<StationScanner, Hit> hitEnded)
    {
        Config = config;
        _options = options;
        _stateChanged = stateChanged;
        _hitEnded = hitEnded;
        _snapshot = ScannerSnapshot.Initial(config);
        _hitLogger = new HitLogger { MinimumDuration = options.MinimumHitDuration, ScannerId = Config.Id, ScannerName = Config.Name };
        _hitLogger.HitEnded += hit => _hitEnded(this, hit);
        if (config.EffectiveAudioHost is { } audioHost)
            Audio = new StationAudio(options.AudioOptionsFactory?.Invoke(config) ?? new ScannerAudioPlayerOptions
            {
                Stream = new RtspAudioStreamOptions { Host = audioHost, Port = config.AudioPort },
                EnableOutput = false,   // the station passes the sound on; it doesn't play it
            }, options.AudioLinger, options.MaxAudioListeners);
        Sinks = string.IsNullOrWhiteSpace(config.HitsCsv) ? [] : [new CsvHitSink(config.HitsCsv!)];
    }

    public ScannerConfig Config { get; }
    public string Id => Config.Id;
    public ScannerSnapshot Snapshot { get { lock (_stateLock) return _snapshot; } }
    /// <summary>The last parsed GSI reply (null until the first poll succeeds or after a disconnect).</summary>
    public ScannerInfo? LastInfo => _lastInfo;
    /// <summary>How many transports have been opened (1 = never reconnected).</summary>
    public int ConnectAttempts { get; private set; }
    /// <summary>This scanner's own sinks (its CSV file, when configured).</summary>
    internal IReadOnlyList<IHitSink> Sinks { get; }

    /// <summary>
    /// The live client while connected (null otherwise). For features beyond <see cref="StationCommand"/>
    /// (waterfall, analyze, raw commands): ScannerClient serializes requests, so sharing it with the
    /// polling loop is safe. Subscribe to its push events in <see cref="ClientConnected"/> — a new
    /// client is created on every reconnect.
    /// </summary>
    public ScannerClient? Client => _client;

    /// <summary>This scanner's shared network audio, or null when it has none. Idle until someone listens.</summary>
    public StationAudio? Audio { get; }

    /// <summary>This scanner's hit logger (e.g. for <c>HitRecorder</c>, which needs hit start/end events).</summary>
    public HitLogger HitLogger => _hitLogger;

    /// <summary>Raised (on the polling thread) after each connect, once model/firmware are read.</summary>
    public event Action<ScannerClient>? ClientConnected;

    /// <summary>Raised after a connection to the scanner has ended (it may come back).</summary>
    public event Action? ClientLost;

    /// <summary>Raised (on the polling thread) after every successful GSI poll.</summary>
    public event Action<ScannerInfo>? InfoPolled;

    private void Publish(Func<ScannerSnapshot, ScannerSnapshot> change)
    {
        lock (_stateLock)
            _snapshot = change(_snapshot) with { Version = ++_version, UpdatedAt = DateTime.Now };
        _stateChanged(this);
    }

    internal void RecordError(string message) => Publish(s => s with { LastError = message });

    // ---- polling loop ---------------------------------------------------------------------

    internal async Task RunAsync(CancellationToken stop)
    {
        var delay = _options.ReconnectInitialDelay;
        var first = true;
        while (!stop.IsCancellationRequested)
        {
            Publish(s => s with { Status = first ? ScannerStatus.Connecting : ScannerStatus.Reconnecting });
            first = false;
            var healthy = await ConnectAndPollAsync(stop);
            if (stop.IsCancellationRequested) break;
            if (healthy) delay = _options.ReconnectInitialDelay;
            Publish(s => s.WithoutInfo() with { Status = ScannerStatus.Reconnecting, ConnectedSince = null });
            try { await Task.Delay(delay, stop); } catch (OperationCanceledException) { break; }
            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, _options.ReconnectMaxDelay.Ticks));
        }
        Publish(s => s.WithoutInfo() with { Status = ScannerStatus.Stopped, ConnectedSince = null });
    }

    /// <summary>One connection's lifetime. Returns true if at least one poll succeeded.</summary>
    private async Task<bool> ConnectAndPollAsync(CancellationToken stop)
    {
        ScannerClient? client = null;
        var healthy = false;
        var faulted = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            ConnectAttempts++;
            var transport = (_options.TransportFactory ?? (c => c.CreateTransport()))(Config);
            client = new ScannerClient(transport) { DefaultTimeout = _options.CommandTimeout };
            client.Faulted += ex => faulted.TrySetResult(ex);
            await client.OpenAsync(stop);

            // Identity is nice to show but not essential — a failure here is recorded, then GSI decides.
            string model = "", firmware = "";
            try { model = await client.GetModelAsync(stop); firmware = await client.GetFirmwareAsync(stop); }
            catch (HelperProcessorPortException ex)
            {
                // Wrong port: GSI can never work here, so don't poll (its timeouts would replace this
                // message with a misleading "no reply"). Back off and retry — the user may move the cable.
                RecordError(ex.Message);
                return false;
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { RecordError($"Identity: {ex.Message}"); }
            Publish(s => s with { Model = model.Length > 0 ? model : s.Model, Firmware = firmware.Length > 0 ? firmware : s.Firmware });
            _client = client;
            try { ClientConnected?.Invoke(client); }
            catch (Exception ex) { RecordError($"ClientConnected handler: {ex.Message}"); }

            var failures = 0;
            var interval = TimeSpan.FromMilliseconds(Math.Max(Config.PollIntervalMs, ScannerConfig.MinimumPollIntervalMs));
            while (!stop.IsCancellationRequested)
            {
                if (faulted.Task.IsCompleted) { RecordError($"Connection fault: {faulted.Task.Result.Message}"); break; }
                try
                {
                    var info = await client.GetScannerInfoAsync(stop);
                    failures = 0;
                    var wasHealthy = healthy;
                    healthy = true;
                    _lastInfo = info;
                    Publish(s => s.WithInfo(info) with
                    {
                        Status = ScannerStatus.Connected, LastError = wasHealthy ? s.LastError : null,
                        ConnectedSince = s.ConnectedSince ?? DateTime.Now,
                    });
                    ObserveHit(info);
                    try { InfoPolled?.Invoke(info); }
                    catch (Exception ex) { RecordError($"InfoPolled handler: {ex.Message}"); }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    failures++;
                    RecordError($"Poll: {ex.Message}");
                    if (failures >= _options.FailuresBeforeReconnect) break;
                }
                try { await Task.WhenAny(Task.Delay(interval, stop), faulted.Task); }
                catch (OperationCanceledException) { break; }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex) { RecordError($"Connect: {ex.Message}"); }
        finally
        {
            _client = null;
            _lastInfo = null;
            CloseHit();
            try { ClientLost?.Invoke(); }
            catch (Exception ex) { RecordError($"ClientLost handler: {ex.Message}"); }
            if (client is not null)
            {
                try { await client.DisposeAsync(); }
                catch (Exception ex) { RecordError($"Close: {ex.Message}"); }
            }
        }
        return healthy;
    }

    private void ObserveHit(ScannerInfo info)
    {
        try { _hitLogger.Observe(info); }
        catch (Exception ex) { RecordError($"Hit log: {ex.Message}"); }
    }

    private void CloseHit()
    {
        try { _hitLogger.Close(); }
        catch (Exception ex) { RecordError($"Hit log: {ex.Message}"); }
    }

    // ---- relays (SDS Studio on another computer) ------------------------------------------

    private readonly object _relayLock = new();
    private readonly List<StationRelay> _relays = new();

    /// <summary>
    /// Lets one other computer use this scanner through the station. Dispose the result to end it. Null when
    /// <see cref="StationHostOptions.MaxRelays"/> computers are connected already.
    /// </summary>
    public StationRelay? TryOpenRelay()
    {
        lock (_relayLock)
        {
            if (_relays.Count >= _options.MaxRelays) return null;
            var relay = new StationRelay(this);
            _relays.Add(relay);
            return relay;
        }
    }

    internal void RemoveRelay(StationRelay relay) { lock (_relayLock) _relays.Remove(relay); }

    /// <summary>True when a relay other than <paramref name="except"/> is showing the waterfall.</summary>
    internal bool AnotherRelayWatchesWaterfall(StationRelay except)
    {
        lock (_relayLock) return _relays.Any(r => r != except && r.WatchesWaterfall);
    }

    // ---- commands -------------------------------------------------------------------------

    public async Task<CommandResult> ExecuteAsync(StationCommand command, CancellationToken ct = default)
    {
        var client = _client;
        if (client is null)
            return new CommandResult(CommandOutcome.NotConnected, $"{Config.DisplayName} isn't connected right now.");
        try
        {
            return await CommandRouter.ExecuteAsync(client, _lastInfo, command, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new CommandResult(CommandOutcome.Failed, "Cancelled.");
        }
        catch (Exception ex)
        {
            // Scanner said NG/ERR, timed out, or the link dropped mid-command.
            RecordError($"Command '{command.Action}': {ex.Message}");
            return new CommandResult(CommandOutcome.Failed, ex.Message);
        }
    }
}
