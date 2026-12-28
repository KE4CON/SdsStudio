using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Protocol;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Live;
using SdsStudio.Services.Settings;
using SdsStudio.Services.Station;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// The Live tab: connect to the scanner (USB serial for SDS100/SDS200, network for SDS200), watch
/// what it is receiving, control it, and see recent hits. Everything goes through
/// <see cref="AppServices.Live"/> (<see cref="LiveSession"/>) — this class never speaks the wire
/// protocol. The audio, rig link, waterfall and site-analysis panels are child view-models that
/// share this one's session and status line.
/// </summary>
public partial class LiveViewModel : ViewModelBase
{
    public const int MaxHits = 500;

    private readonly AppServices? _app;
    private readonly Action<Action> _post;
    private LiveSession? _session;
    private ScannerClient? _client;
    private ScannerInfo? _lastInfo;

    public ObservableCollection<string> Ports { get; } = new();
    public ObservableCollection<LiveHitRow> Hits { get; } = new();
    public ObservableCollection<string> DisplayLines { get; } = new();

    // ---- connection bar -----------------------------------------------------------------
    // Three ways to connect, exactly one chosen: serial is "neither of the other two".
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(UseSerial))] public partial bool UseNetwork { get; set; }
    /// <summary>Through a station server on another computer (for example a Raspberry Pi beside the scanner).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(UseSerial))] public partial bool UseStation { get; set; }
    public bool UseSerial
    {
        get => !UseNetwork && !UseStation;
        set { if (value) UseNetwork = UseStation = false; }
    }
    partial void OnUseNetworkChanged(bool value) { if (value) UseStation = false; }
    partial void OnUseStationChanged(bool value) { if (value) UseNetwork = false; }

    [ObservableProperty] public partial string StationAddress { get; set; } = "";
    [ObservableProperty] public partial string StationToken { get; set; } = "";
    public ObservableCollection<StationScannerInfo> StationScanners { get; } = new();
    [ObservableProperty] public partial StationScannerInfo? SelectedStationScanner { get; set; }
    /// <summary>True when the station has more than one scanner, so the user has to pick.</summary>
    [ObservableProperty] public partial bool HasStationChoice { get; set; }

    [ObservableProperty] public partial string? SelectedPort { get; set; }
    [ObservableProperty] public partial string Host { get; set; } = "";
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DisconnectCommand))]
    public partial bool IsConnected { get; set; }
    /// <summary>True only while the scanner is answering (the session can be started but reconnecting).</summary>
    [ObservableProperty] public partial bool IsOnline { get; set; }
    [ObservableProperty] public partial string ConnectionText { get; set; } = "Not connected";
    [ObservableProperty] public partial string ErrorText { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "Not connected.";

    // ---- status card ---------------------------------------------------------------------
    [ObservableProperty] public partial string Model { get; set; } = "";
    [ObservableProperty] public partial string Mode { get; set; } = "";
    [ObservableProperty] public partial string ListName { get; set; } = "";
    [ObservableProperty] public partial string SystemName { get; set; } = "";
    [ObservableProperty] public partial string DepartmentName { get; set; } = "";
    [ObservableProperty] public partial string SiteName { get; set; } = "";
    [ObservableProperty] public partial string ChannelName { get; set; } = "";
    [ObservableProperty] public partial string FrequencyText { get; set; } = "";
    [ObservableProperty] public partial string ServiceType { get; set; } = "";
    [ObservableProperty] public partial int Signal { get; set; }
    [ObservableProperty] public partial string VolumeText { get; set; } = "";
    [ObservableProperty] public partial bool IsReceiving { get; set; }
    [ObservableProperty] public partial string UnitIdText { get; set; } = "";
    [ObservableProperty] public partial string HoldText { get; set; } = "";

    // ---- controls ------------------------------------------------------------------------
    /// <summary>channel | department | system — which level Hold/Avoid/Next/Previous act on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LevelChannel), nameof(LevelDepartment), nameof(LevelSystem), nameof(HoldButtonText))]
    public partial string Level { get; set; } = StationLevels.Channel;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HoldButtonText))] public partial bool SystemHeld { get; set; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HoldButtonText))] public partial bool DepartmentHeld { get; set; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HoldButtonText))] public partial bool ChannelHeld { get; set; }

    /// <summary>Text of the pending "are you sure?" question (avoiding a whole department/system); empty = none.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPendingConfirm))] public partial string PendingConfirmText { get; set; } = "";
    public bool HasPendingConfirm => PendingConfirmText.Length > 0;
    private StationCommand? _pendingCommand;

    public bool LevelChannel { get => Level == StationLevels.Channel; set { if (value) Level = StationLevels.Channel; } }
    public bool LevelDepartment { get => Level == StationLevels.Department; set { if (value) Level = StationLevels.Department; } }
    public bool LevelSystem { get => Level == StationLevels.System; set { if (value) Level = StationLevels.System; } }

    private bool IsHeldAtLevel => Level switch
    {
        StationLevels.System => SystemHeld, StationLevels.Department => DepartmentHeld, _ => ChannelHeld,
    };

    public string HoldButtonText => IsHeldAtLevel ? $"Release {LevelName}" : $"Hold {LevelName}";
    private string LevelName => Level switch { StationLevels.System => "system", StationLevels.Department => "department", _ => "channel" };

    // ---- child panels ---------------------------------------------------------------------
    public LiveAudioViewModel Audio { get; }
    public LiveRigLinkViewModel Rig { get; }
    public LiveWaterfallViewModel Waterfall { get; }
    public LiveAnalysisViewModel Analysis { get; }

    /// <summary>Which panel tab is showing: 0 Audio, 1 Rig link, 2 Waterfall, 3 Site analysis.</summary>
    [ObservableProperty] public partial int SelectedPanelIndex { get; set; }

    /// <summary>Asks the view to play a saved recording in the computer's default audio player.</summary>
    public event Action<string>? PlayRecordingRequested;

    /// <param name="post">How events from background threads reach the UI thread. Null = Avalonia's
    /// dispatcher; tests pass <c>a =&gt; a()</c>.</param>
    public LiveViewModel(AppServices app, Action<Action>? post = null)
    {
        _app = app;
        _post = post ?? (a => Dispatcher.UIThread.Post(a));
        Audio = new LiveAudioViewModel(this);
        Rig = new LiveRigLinkViewModel(this);
        Waterfall = new LiveWaterfallViewModel(this);
        Analysis = new LiveAnalysisViewModel(this);

        var c = app.Settings.Load().Connection;
        UseNetwork = c.UseNetwork;
        UseStation = c.UseStation;
        Host = c.Host;
        StationAddress = c.StationAddress;
        StationToken = app.Settings.LoadSecrets().StationToken ?? "";
        RefreshPorts();
        if (c.SerialPort.Length > 0)
        {
            if (!Ports.Contains(c.SerialPort)) Ports.Add(c.SerialPort);
            SelectedPort = c.SerialPort;
        }

        Attach(app.Live);
        app.PropertyChanged += OnAppPropertyChanged;
    }

    /// <summary>Design-time / previewer constructor (no session).</summary>
    public LiveViewModel()
    {
        _post = a => a();
        Audio = new LiveAudioViewModel(this);
        Rig = new LiveRigLinkViewModel(this);
        Waterfall = new LiveWaterfallViewModel(this);
        Analysis = new LiveAnalysisViewModel(this);
    }

    internal AppServices? App => _app;
    internal LiveSession? Session => _session;
    internal ScannerClient? Client => _client;
    internal ScannerInfo? LastInfo => _lastInfo;
    internal void Post(Action action) => _post(action);
    internal void SetStatus(string message) => Status = message;

    // ---- session wiring --------------------------------------------------------------------

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppServices.Live) || _app is null) return;
        // ReloadLiveSessionAsync replaced the session (and disconnects the old one).
        _post(() =>
        {
            Attach(_app.Live);
            IsConnected = false;
            ShowSnapshot(null);
            Status = "Settings changed — the live session was restarted. Press Connect to reconnect.";
            Audio.OnSessionReplaced();
            Rig.OnSessionReplaced();
        });
    }

    private void Attach(LiveSession session)
    {
        if (_session is { } old)
        {
            old.StateChanged -= OnStateChanged;
            old.InfoPolled -= OnInfoPolled;
            old.HitLogged -= OnHitLogged;
            old.ClientConnected -= OnClientConnected;
            old.RecordingSaved -= OnRecordingSaved;
            old.TranscriptReady -= OnTranscriptReady;
            old.ProblemReported -= OnProblem;
        }
        SetClient(null);
        _session = session;
        session.StateChanged += OnStateChanged;
        session.InfoPolled += OnInfoPolled;
        session.HitLogged += OnHitLogged;
        session.ClientConnected += OnClientConnected;
        session.RecordingSaved += OnRecordingSaved;
        session.TranscriptReady += OnTranscriptReady;
        session.ProblemReported += OnProblem;
        if (session.Scanner?.Client is { } existing) SetClient(existing);
    }

    private void OnClientConnected(ScannerClient client) => SetClient(client);

    /// <summary>A new client is created on every (re)connect; push events are re-subscribed on it.</summary>
    private void SetClient(ScannerClient? client)
    {
        if (ReferenceEquals(_client, client)) return;
        if (_client is { } old)
        {
            Waterfall.Detach(old);
            Analysis.Detach(old);
        }
        _client = client;
        if (client is not null)
        {
            Waterfall.Attach(client);
            Analysis.Attach(client);
        }
    }

    private void OnStateChanged(ScannerSnapshot s) => _post(() => ShowSnapshot(s));
    private void OnProblem(string message) => _post(() => Status = message);

    private void OnInfoPolled(ScannerInfo info)
    {
        _lastInfo = info;
        _post(() =>
        {
            UnitIdText = info.UnitId is { } u ? $"Unit ID {u}" : "";
            DisplayLines.Clear();
            foreach (var l in info.DisplayLines.Where(l => l.Trim().Length > 0)) DisplayLines.Add(l);
            Analysis.OnInfo(info);
        });
    }

    private void OnHitLogged(StationHit h) => _post(() =>
    {
        Hits.Insert(0, new LiveHitRow(h.Hit));
        while (Hits.Count > MaxHits) Hits.RemoveAt(Hits.Count - 1);
    });

    private void OnRecordingSaved(HitRecording r) => _post(() =>
    {
        var row = Hits.FirstOrDefault(x => x.Hit == r.Hit)
                  ?? Hits.FirstOrDefault(x => x.Hit.Start == r.Hit.Start && x.Hit.Channel == r.Hit.Channel);
        if (row is not null) row.RecordingPath = r.Path;
    });

    private void OnTranscriptReady(TranscriptResult t) => _post(() =>
    {
        var row = Hits.FirstOrDefault(x => string.Equals(x.RecordingPath, t.RecordingPath, StringComparison.Ordinal));
        if (row is not null) row.Transcript = t.Text;
    });

    internal void ShowSnapshot(ScannerSnapshot? s)
    {
        var connected = s?.Status == ScannerStatus.Connected;
        if (connected && !IsOnline) Status = $"Connected to the {(s!.Model.Length > 0 ? s.Model : "scanner")} ({s.Connection}).";
        else if (!connected && IsOnline && IsConnected) Status = "Lost contact with the scanner — trying again…";
        IsOnline = connected;
        ConnectionText = s?.Status switch
        {
            ScannerStatus.Connecting => "Connecting…",
            ScannerStatus.Connected => "Connected",
            ScannerStatus.Reconnecting => "No connection — trying again…",
            _ => "Not connected",
        };
        ErrorText = s?.LastError is { Length: > 0 } e && !connected ? PlainError(e) : "";

        Model = s is null ? "" : $"{s.Model}  {s.Firmware}".Trim();
        Mode = s?.Mode ?? "";
        ListName = s?.FavoritesList ?? "";
        SystemName = s?.System ?? "";
        DepartmentName = s?.Department ?? "";
        SiteName = s?.Site is { Length: > 0 } site ? $"Site: {site}" : "";
        ChannelName = s?.Channel ?? "";
        FrequencyText = s is null ? "" : s.Tgid.Length > 0 ? $"TGID {s.Tgid}   {s.Frequency}".Trim() : s.Frequency;
        ServiceType = s?.ServiceType ?? "";
        Signal = s?.Signal ?? 0;
        VolumeText = s?.Volume is { } v ? $"Vol {v}  Sql {s.Squelch}" : "";
        IsReceiving = s?.Receiving ?? false;
        SystemHeld = s?.SystemHold ?? false;
        DepartmentHeld = s?.DepartmentHold ?? false;
        ChannelHeld = s?.ChannelHold ?? false;
        HoldText = string.Join("  ", new[]
        {
            SystemHeld ? "System HOLD" : null, DepartmentHeld ? "Dept HOLD" : null, ChannelHeld ? "Channel HOLD" : null,
            s?.ChannelAvoid is { Length: > 0 } a && a != "Off" ? a : null,
        }.Where(x => x is not null));
        if (!connected)
        {
            UnitIdText = "";
            DisplayLines.Clear();
        }
        if (s is not null) Audio.OnModelKnown(s.Model);
    }

    /// <summary>Turns a station error ("Connect: …") into words a non-technical user can act on.</summary>
    internal static string PlainError(string error)
    {
        var e = error;
        var colon = e.IndexOf(": ", StringComparison.Ordinal);
        if (colon is > 0 and < 20) e = e[(colon + 2)..];
        if (e.Contains("denied", StringComparison.OrdinalIgnoreCase) || e.Contains("busy", StringComparison.OrdinalIgnoreCase))
            return "The serial port is in use by another program, or you don't have permission to open it. Close Sentinel or other scanner software and try again.";
        if (e.Contains("No reply", StringComparison.OrdinalIgnoreCase) || e.Contains("timed out", StringComparison.OrdinalIgnoreCase))
            return "The scanner did not answer. Check that it is turned on, the cable or IP address is right, and (USB) its USB mode is set to Serial.";
        if (e.Contains("does not exist", StringComparison.OrdinalIgnoreCase) || e.Contains("not found", StringComparison.OrdinalIgnoreCase))
            return "That serial port isn't there any more. Plug the scanner in, press ↻ to refresh the list, and pick the port again.";
        return e;
    }

    // ---- connection ------------------------------------------------------------------------

    [RelayCommand]
    private void RefreshPorts()
    {
        var keep = SelectedPort;
        Ports.Clear();
        try
        {
            foreach (var p in SerialScannerTransport.AvailablePorts()) Ports.Add(p);
        }
        catch (Exception ex) { Status = $"Couldn't list serial ports: {ex.Message}"; }
        SelectedPort = keep is not null && Ports.Contains(keep)
            ? keep
            : Ports.FirstOrDefault(p => p.Contains("ACM") || p.Contains("usbmodem")) ?? Ports.FirstOrDefault();
    }

    private bool CanConnect() => !IsConnected;
    private bool CanDisconnect() => IsConnected;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task Connect()
    {
        if (_app is null || _session is null) return;
        if (UseStation) { await ConnectToStationAsync(); return; }
        if (UseNetwork && string.IsNullOrWhiteSpace(Host)) { Status = "Type the SDS200's IP address (for example 192.168.1.50) first."; return; }
        if (!UseNetwork && string.IsNullOrWhiteSpace(SelectedPort))
        {
            Status = "Pick a serial port (set the scanner's USB mode to Serial), or choose Network for an SDS200.";
            return;
        }

        var saved = _app.Settings.Update(s => s with
        {
            Connection = s.Connection with
            {
                UseNetwork = UseNetwork,
                UseStation = false,
                Host = UseNetwork ? Host.Trim() : s.Connection.Host,
                SerialPort = UseNetwork ? s.Connection.SerialPort : SelectedPort!.Trim(),
            },
        });
        try
        {
            await _session.ConnectAsync(saved.Connection);
            IsConnected = true;
            Status = UseNetwork ? $"Connecting to the SDS200 at {Host.Trim()}…" : $"Connecting on {SelectedPort}…";
            Audio.OnConnected(saved.Connection);
        }
        catch (Exception ex)
        {
            Status = $"Could not connect: {ex.Message}";
        }
    }

    /// <summary>
    /// Asks the station which scanners it has (which also proves the address and token), then connects to
    /// the chosen one. With several and none chosen yet, it fills the list and waits for the user.
    /// </summary>
    private async Task ConnectToStationAsync()
    {
        if (StationLink.ParseAddress(StationAddress) is not { } address)
        {
            Status = "Type the station's address (for example 192.168.1.40) first.";
            return;
        }
        var token = StationToken.Trim();
        if (token.Length == 0) { Status = "Type the station's access token first. It is the one you use for the web page."; return; }

        try
        {
            var link = new StationLink(address, token);
            Status = $"Contacting the station at {address.Authority}…";
            var scanners = await link.ListScannersAsync();
            var wanted = SelectedStationScanner?.Id ?? _app!.Settings.Load().Connection.StationScannerId;
            StationScanners.Clear();
            foreach (var s in scanners) StationScanners.Add(s);
            HasStationChoice = scanners.Count > 1;
            SelectedStationScanner = scanners.FirstOrDefault(s => string.Equals(s.Id, wanted, StringComparison.OrdinalIgnoreCase))
                                     ?? (scanners.Count == 1 ? scanners[0] : null);
            if (scanners.Count == 0) { Status = "That station has no scanners set up."; return; }

            // The station accepted the token, so remember it (in secrets.json, never in the settings file).
            _app!.Settings.UpdateSecrets(s => s with { StationToken = token });
            var saved = _app.Settings.Update(s => s with
            {
                Connection = s.Connection with
                {
                    UseNetwork = false, UseStation = true, StationAddress = StationAddress.Trim(),
                    StationScannerId = SelectedStationScanner?.Id ?? s.Connection.StationScannerId,
                },
            });
            if (SelectedStationScanner is not { } scanner)
            {
                Status = $"The station has {scanners.Count} scanners. Pick one from the list, then press Connect again.";
                return;
            }

            await _session!.ConnectAsync(saved.Connection, station: link with { ScannerId = scanner.Id, ScannerName = scanner.ToString() });
            IsConnected = true;
            Status = $"Connecting to {scanner} through the station at {address.Authority}…";
            Audio.OnConnectedToStation(scanner.AudioAvailable);
        }
        catch (Exception ex)
        {
            Status = $"Could not connect: {ex.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task Disconnect()
    {
        if (_session is null) return;
        await Waterfall.StopIfRunningAsync();
        await _session.DisconnectAsync();
        Audio.OnDisconnected();
        SetClient(null);
        IsConnected = false;
        ShowSnapshot(null);
        Status = "Disconnected.";
    }

    // ---- controls --------------------------------------------------------------------------

    internal async Task<CommandResult> RunAsync(StationCommand command)
    {
        if (_session is null) return new CommandResult(CommandOutcome.NotConnected, "Not connected.");
        CommandResult r;
        try { r = await _session.ExecuteAsync(command); }
        catch (Exception ex) { r = new CommandResult(CommandOutcome.Failed, ex.Message); }
        Status = r.Ok ? r.Message : $"Didn't work: {r.Message}";
        return r;
    }

    [RelayCommand]
    private Task HoldOrRelease() =>
        // HLD is an on/off switch on the radio; "release" sends it again for the held level. (Going back
        // to scanning with JPM does NOT clear a hold — found on Jim's SDS200, 2026-11-29.)
        IsHeldAtLevel ? RunAsync(new StationCommand { Action = StationActions.Release, Level = Level })
                      : RunAsync(new StationCommand { Action = StationActions.Hold, Level = Level });

    [RelayCommand]
    private async Task Avoid()
    {
        var cmd = new StationCommand { Action = StationActions.Avoid, Level = Level, Permanent = false };
        if (Level == StationLevels.Channel) { await RunAsync(cmd); return; }
        var name = Level == StationLevels.System ? SystemName : DepartmentName;
        _pendingCommand = cmd;
        PendingConfirmText = $"Avoid the whole {LevelName} \"{name}\" until the scanner is turned off?";
    }

    [RelayCommand]
    private async Task ConfirmPending()
    {
        var cmd = _pendingCommand;
        _pendingCommand = null;
        PendingConfirmText = "";
        if (cmd is not null) await RunAsync(cmd);
    }

    [RelayCommand]
    private void CancelPending()
    {
        _pendingCommand = null;
        PendingConfirmText = "";
        Status = "Nothing was avoided.";
    }

    [RelayCommand] private Task ResumeScan() => RunAsync(new StationCommand { Action = StationActions.Scan });
    [RelayCommand] private Task Next() => RunAsync(new StationCommand { Action = StationActions.Next, Level = Level });
    [RelayCommand] private Task Previous() => RunAsync(new StationCommand { Action = StationActions.Previous, Level = Level });
    [RelayCommand] private Task Key(string key) => RunAsync(new StationCommand { Action = StationActions.Key, Key = key });

    // ---- hits ------------------------------------------------------------------------------

    [RelayCommand]
    private async Task TuneRig(LiveHitRow? row)
    {
        if (row is null) return;
        await Rig.TuneToHitAsync(row.Hit);
    }

    [RelayCommand]
    private void PlayRecording(LiveHitRow? row)
    {
        if (row?.RecordingPath is not { Length: > 0 } path) return;
        if (!File.Exists(path)) { Status = $"The recording is gone (deleted by the size/age limit?): {path}"; return; }
        PlayRecordingRequested?.Invoke(path);
    }

    [RelayCommand] private void ClearHits() => Hits.Clear();
}
