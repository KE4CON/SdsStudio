using SdsStudio.Protocol;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Alerts;
using SdsStudio.Services.Audio;
using SdsStudio.Services.RigLink;
using SdsStudio.Services.Settings;
using SdsStudio.Services.Station;

namespace SdsStudio.Services.Live;

/// <summary>
/// The desktop app's live-control composition: one scanner, polled and reconnected by the same
/// <see cref="StationHost"/> the headless server uses, with every hit going to the SQLite activity
/// store FIRST (the backup-of-record), then the alert engine and MQTT (best-effort extras), plus
/// optional SDS200 network audio, per-hit recordings, transcription, and the rig link.
/// Hosts (desktop view-models, CLI) talk to this class — never to the wire protocol directly.
/// Nothing here throws to callers after construction; problems surface via <see cref="Problem"/>.
/// </summary>
public sealed class LiveSession : IAsyncDisposable
{
    public const string DesktopScannerId = "desktop";

    private readonly List<IAsyncDisposable> _asyncOwned = new();
    private StationHost? _host;
    private ScannerAudioPlayer? _audio;
    private HitRecorder? _recorder;
    private TranscriptionQueue? _transcription;
    private RigctldClient? _rig;

    private readonly StationHostOptions? _hostOptions;

    /// <param name="hostOptions">Polling/reconnect tuning; tests pass a fake TransportFactory here.</param>
    public LiveSession(AppSettings settings, AppSecrets secrets, ActivityStore? activity = null, StationHostOptions? hostOptions = null)
    {
        Settings = settings;
        _hostOptions = hostOptions;
        Activity = activity ?? new ActivityStore(settings.Activity);

        var alertSinks = new List<IAlertSink>();
        if (settings.NtfyEnabled && !string.IsNullOrWhiteSpace(settings.Ntfy.Topic))
            alertSinks.Add(new NtfySink(new HttpClient(), settings.Ntfy with
            {
                AccessToken = secrets.NtfyAccessToken, Username = secrets.NtfyUsername, Password = secrets.NtfyPassword,
            }));
        if (settings.MqttEnabled && !string.IsNullOrWhiteSpace(settings.Mqtt.Host))
        {
            Mqtt = new MqttSink(settings.Mqtt with { Username = secrets.MqttUsername, Password = secrets.MqttPassword });
            alertSinks.Add(Mqtt);
            _asyncOwned.Add(Mqtt);
        }
        Alerts = new AlertEngine(alertSinks);
        Alerts.DeliveryFailed += (sink, msg) => Report($"Alert via {sink} failed: {msg}");
    }

    public AppSettings Settings { get; }
    public ActivityStore Activity { get; }
    public AlertEngine Alerts { get; }
    public MqttSink? Mqtt { get; }
    public RigLinkService? RigLink { get; private set; }

    /// <summary>The station the scanner is reached through, or null when connected directly (or not at all).</summary>
    public StationLink? Station { get; private set; }

    /// <summary>The connected scanner (null before <see cref="Connect"/>).</summary>
    public StationScanner? Scanner => _host?.Scanners.FirstOrDefault();
    public ScannerAudioPlayer? Audio => _audio;
    public HitRecorder? Recorder => _recorder;
    public bool IsConnected => _host is not null;

    /// <summary>Last background problem (alert delivery, recording, transcription...). Never fatal.</summary>
    public string? Problem { get; private set; }

    public event Action<ScannerSnapshot>? StateChanged;
    public event Action<StationHit>? HitLogged;
    public event Action<ScannerInfo>? InfoPolled;
    public event Action<ScannerClient>? ClientConnected;
    public event Action<string>? ProblemReported;
    public event Action<HitRecording>? RecordingSaved;
    public event Action<TranscriptResult>? TranscriptReady;

    private void Report(string message) { Problem = message; ProblemReported?.Invoke(message); }

    /// <summary>Loads saved alert rules into the engine (call once at startup).</summary>
    public async Task LoadAlertRulesAsync(CancellationToken ct = default)
    {
        try
        {
            Alerts.Rules = await AlertRuleStore.LoadAsync(ct: ct);
        }
        catch (Exception ex) { Report($"Couldn't load alert rules: {ex.Message}"); }
    }

    /// <summary>How long a command may take through a station: longer than the station's own wait for the scanner.</summary>
    private static readonly TimeSpan StationCommandTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Starts polling the scanner described by <paramref name="connection"/>, or the one behind
    /// <paramref name="station"/> when given. Safe to call again to reconnect elsewhere.
    /// </summary>
    public async Task ConnectAsync(ConnectionSettings connection, string? displayName = null, StationLink? station = null)
    {
        await DisconnectAsync();
        var hostOptions = _hostOptions;
        if (station is not null)
        {
            hostOptions ??= new StationHostOptions();
            if (hostOptions.CommandTimeout < StationCommandTimeout) hostOptions = hostOptions with { CommandTimeout = StationCommandTimeout };
        }
        var config = new ScannerConfig
        {
            Id = DesktopScannerId,
            Name = displayName ?? station?.ScannerName ?? (connection.UseNetwork ? "SDS200" : "Scanner"),
            Station = station,
            Serial = station is not null || connection.UseNetwork ? null : connection.SerialPort,
            Udp = station is null && connection.UseNetwork ? connection.Host : null,
            UdpPort = connection.UdpPort,
            HitsCsv = string.IsNullOrWhiteSpace(connection.HitLogCsv) ? null : connection.HitLogCsv,
        };
        var problems = StationHost.Validate([config]);
        if (problems.Count > 0) throw new ArgumentException(string.Join(" ", problems));

        // Order matters: the activity store (the record) first, then MQTT. The alert engine is attached
        // to the HitLogger itself (below) because rules can fire on hit START as well as end.
        var sinks = new List<IHitSink> { Activity };
        if (Mqtt is not null) sinks.Add(Mqtt);

        Station = station;
        _host = new StationHost([config], hostOptions, sinks);
        _host.StateChanged += s => StateChanged?.Invoke(s);
        _host.HitLogged += h => HitLogged?.Invoke(h);
        var scanner = _host.Scanners[0];
        scanner.ClientConnected += c => ClientConnected?.Invoke(c);
        scanner.InfoPolled += OnInfoPolled;
        scanner.HitLogger.Sinks.Add(Alerts); // HitLogger isolates sink exceptions (SinkFaulted)
        scanner.HitLogger.SinkFaulted += (sink, ex) => Report($"{sink?.GetType().Name ?? "Hit log"}: {ex.Message}");
        Mqtt?.Start();
        _host.Start();
    }

    private void OnInfoPolled(ScannerInfo info)
    {
        try { Mqtt?.OnStatus(info); } catch (Exception ex) { Report($"MQTT: {ex.Message}"); }
        if (RigLink is { FollowScanner: true } rig)
            _ = rig.ObserveAsync(info).ContinueWith(t => { if (t.Exception is { } e) Report($"Rig link: {e.GetBaseException().Message}"); },
                TaskScheduler.Default);
        InfoPolled?.Invoke(info);
    }

    public Task<CommandResult> ExecuteAsync(StationCommand command, CancellationToken ct = default) =>
        _host is null
            ? Task.FromResult(new CommandResult(CommandOutcome.NotConnected, "Not connected."))
            : _host.ExecuteAsync(DesktopScannerId, command, ct);

    // ---- SDS200 network audio + recording + transcription (Phase 12) --------------------------

    /// <summary>Starts SDS200 network audio, through the station when connected to one. Recording/transcription follow <see cref="AudioSettings"/>.</summary>
    public async Task StartAudioAsync(AudioSettings audio)
    {
        await StopAudioAsync();
        var station = Station;
        if (station is null && string.IsNullOrWhiteSpace(audio.ScannerHost)) { Report("Network audio needs the SDS200's IP address."); return; }

        _audio = new ScannerAudioPlayer(new ScannerAudioPlayerOptions
        {
            Stream = station is null ? audio.ToStreamOptions() : null,
            StreamFactory = station is null ? null : () => new StationAudioStream(station),
            OutputDevice = string.IsNullOrWhiteSpace(audio.OutputDevice) ? null : audio.OutputDevice,
        });
        _audio.Volume = audio.Volume;
        _audio.IsMuted = audio.Muted;

        if (audio.RecordingEnabled && Scanner is { } scanner)
        {
            var transcriber = audio.CreateTranscriber();
            if (transcriber is not NullTranscriber)
            {
                _transcription = new TranscriptionQueue(transcriber);
                _transcription.TranscriptReady += r =>
                {
                    // Deferred by the store if the recording isn't linked to its row yet — never lost.
                    Observe(Activity.AttachTranscriptByRecordingAsync(r.RecordingPath, r.Text), "Transcript link");
                    TranscriptReady?.Invoke(r);
                };
                _transcription.TranscriptionFailed += (path, msg) => Report($"Transcription failed for {Path.GetFileName(path)}: {msg}");
            }
            _recorder = new HitRecorder(scanner.HitLogger, _audio, audio.ToRecorderOptions(), _transcription);
            _recorder.RecordingSaved += r =>
            {
                // The hit row may not be inserted yet (the host's sink pump runs in the background and the
                // recorder can finish at once with no post-roll); the store then applies it on insert.
                Observe(Activity.AttachRecordingAsync(r.Hit, r.Path), "Recording link");
                RecordingSaved?.Invoke(r);
            };
            _recorder.Error += msg => Report($"Recording: {msg}");
        }
        _audio.Start();
    }

    private void Observe(Task task, string what) =>
        _ = task.ContinueWith(t => Report($"{what}: {t.Exception!.GetBaseException().Message}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    public async Task StopAudioAsync()
    {
        _recorder?.Dispose(); _recorder = null;
        if (_audio is not null) { await _audio.DisposeAsync(); _audio = null; }
        if (_transcription is not null) { await _transcription.DisposeAsync(); _transcription = null; }
    }

    // ---- rig link (Phase 15) -------------------------------------------------------------------

    public async Task EnableRigLinkAsync(RigLinkSettings rig)
    {
        await DisableRigLinkAsync();
        _rig = new RigctldClient(rig.Host, rig.Port);
        RigLink = new RigLinkService(_rig) { FollowScanner = rig.FollowScanner };
    }

    public async Task DisableRigLinkAsync()
    {
        RigLink = null;
        if (_rig is not null) { await _rig.DisposeAsync(); _rig = null; }
    }

    // ---------------------------------------------------------------------------------------------

    public async Task DisconnectAsync()
    {
        await StopAudioAsync();
        if (_host is not null) { await _host.DisposeAsync(); _host = null; }
        Station = null;
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        await DisableRigLinkAsync();
        foreach (var d in _asyncOwned) { try { await d.DisposeAsync(); } catch { /* shutting down */ } }
        Activity.Dispose();
    }
}
