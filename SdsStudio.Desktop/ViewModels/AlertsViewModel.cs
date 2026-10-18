using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Security.Cryptography;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Services;
using SdsStudio.Services.Alerts;
using SdsStudio.Services.Live;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// Alerts (Phase 11): the rule list and editor, phone push via ntfy, and Home Assistant via MQTT.
/// Rules are saved with <see cref="AlertRuleStore"/> and pushed straight into the running
/// <see cref="AlertEngine"/>; ntfy/MQTT settings are saved through the settings store (secrets via
/// <see cref="Services.Settings.SettingsStore.UpdateSecrets"/>) and applied by rebuilding the live session.
/// </summary>
public partial class AlertsViewModel : ViewModelBase
{
    /// <summary>Generous: a broker on a slow Pi or across a VPN can take a while to answer.</summary>
    public static readonly TimeSpan MqttTestTimeout = TimeSpan.FromSeconds(20);
    /// <summary>Length of the random part of a suggested ntfy topic.</summary>
    public const int SuggestedTopicRandomLength = 12;
    public const string SuggestedTopicPrefix = "sdsstudio-";

    private static readonly HttpClient SharedHttp = new();

    private readonly AppServices _app;
    private readonly string? _rulesPath;
    private readonly HttpClient _http;
    private readonly Func<MqttOptions, IMqttPublisher> _mqttFactory;
    private readonly Action<Action> _post;
    private LiveSession? _subscribed;
    private bool _loading;

    /// <summary>The app's constructor (default rules file, real network).</summary>
    public AlertsViewModel(AppServices app) : this(app, null, null, null, a => Dispatcher.UIThread.Post(a)) { }

    /// <summary>
    /// Test constructor: <paramref name="rulesPath"/> null = the default alert-rules.json;
    /// <paramref name="http"/> for a fake ntfy server; <paramref name="mqttFactory"/> for a fake broker.
    /// </summary>
    public AlertsViewModel(AppServices app, string? rulesPath, HttpClient? http = null,
        Func<MqttOptions, IMqttPublisher>? mqttFactory = null, Action<Action>? post = null)
    {
        _app = app;
        _rulesPath = rulesPath;
        _http = http ?? SharedHttp;
        _mqttFactory = mqttFactory ?? (o => new MqttNetPublisher(o));
        _post = post ?? (a => a());
        LoadSettings();
        Subscribe();
        _app.PropertyChanged += OnAppPropertyChanged;
        Initialization = LoadRulesAsync();
    }

    /// <summary>The first load of the rules file (tests await it).</summary>
    public Task Initialization { get; }

    public IReadOnlyList<string> TriggerNames => AlertRuleItem.TriggerNames;
    public IReadOnlyList<string> PriorityNames => AlertRuleItem.PriorityNames;
    public IReadOnlyList<string> ModelNames { get; } = new[] { "(not set)", "SDS100", "SDS200" };

    [ObservableProperty] public partial string Status { get; set; } = "";

    // ================================================================== rules

    public ObservableCollection<AlertRuleItem> Rules { get; } = new();
    [ObservableProperty] public partial AlertRuleItem? SelectedRule { get; set; }
    [ObservableProperty] public partial bool HasUnsavedRules { get; set; }
    public bool HasSelectedRule => SelectedRule is not null;
    partial void OnSelectedRuleChanged(AlertRuleItem? value) => OnPropertyChanged(nameof(HasSelectedRule));

    /// <summary>Where the rules are saved.</summary>
    public string RulesPath => _rulesPath ?? AlertRuleStore.DefaultPath;

    public async Task LoadRulesAsync()
    {
        try
        {
            var rules = await AlertRuleStore.LoadAsync(_rulesPath);
            _loading = true;
            Rules.Clear();
            foreach (var r in rules) Rules.Add(Track(new AlertRuleItem(r)));
            SelectedRule = Rules.FirstOrDefault();
            HasUnsavedRules = false;
        }
        catch (Exception ex) { Status = $"Couldn't read the alert rules ({RulesPath}): {ex.Message}"; }
        finally { _loading = false; }
    }

    private AlertRuleItem Track(AlertRuleItem item)
    {
        item.Edited += () => { if (!_loading) HasUnsavedRules = true; };
        return item;
    }

    [RelayCommand]
    private void AddRule()
    {
        var item = Track(new AlertRuleItem(new AlertRule { Name = $"New rule {Rules.Count + 1}" }));
        Rules.Add(item);
        SelectedRule = item;
        HasUnsavedRules = true;
        Status = "New rule added. Fill in what it should match, then click \"Save rules\".";
    }

    [RelayCommand]
    private void DeleteRule()
    {
        if (SelectedRule is not { } rule) return;
        var i = Rules.IndexOf(rule);
        Rules.Remove(rule);
        SelectedRule = Rules.Count == 0 ? null : Rules[Math.Min(i, Rules.Count - 1)];
        HasUnsavedRules = true;
        Status = $"Deleted \"{rule.DisplayName}\". Click \"Save rules\" to make it permanent.";
    }

    [RelayCommand]
    private async Task RevertRules()
    {
        await LoadRulesAsync();
        Status = "Rules reloaded from disk; unsaved changes were discarded.";
    }

    /// <summary>Validates, writes the rules file, and puts the rules into effect immediately.</summary>
    [RelayCommand]
    public async Task<bool> SaveRulesAsync()
    {
        if (Rules.Select(r => r.Validate()).FirstOrDefault(p => p is not null) is { } problem)
        {
            Status = problem;
            return false;
        }
        var rules = Rules.Select(r => r.ToRule()).ToList();
        try
        {
            await AlertRuleStore.SaveAsync(rules, _rulesPath);
            _app.Live.Alerts.Rules = rules;
            HasUnsavedRules = false;
            var on = rules.Count(r => r.Enabled);
            Status = $"Saved {rules.Count} rule{(rules.Count == 1 ? "" : "s")} ({on} turned on). They are in effect now.";
            return true;
        }
        catch (Exception ex)
        {
            Status = $"Couldn't save the rules: {ex.Message}";
            return false;
        }
    }

    // ================================================================== phone alerts (ntfy)

    [ObservableProperty] public partial bool NtfyEnabled { get; set; }
    [ObservableProperty] public partial string NtfyServerUrl { get; set; } = NtfyOptions.PublicServer;
    [ObservableProperty] public partial string NtfyTopic { get; set; } = "";
    [ObservableProperty] public partial string NtfyAccessToken { get; set; } = "";
    [ObservableProperty] public partial string NtfyUsername { get; set; } = "";
    [ObservableProperty] public partial string NtfyPassword { get; set; } = "";
    /// <summary>0…4 = priority 1…5.</summary>
    [ObservableProperty] public partial int NtfyPriorityIndex { get; set; } = 2;
    [ObservableProperty] public partial string NtfyLastError { get; set; } = "";
    [ObservableProperty] public partial string NtfyTestResult { get; set; } = "";
    [ObservableProperty] public partial bool IsTestingNtfy { get; set; }

    /// <summary>Plain-English topic check shown under the Topic box.</summary>
    public string NtfyTopicHint => string.IsNullOrWhiteSpace(NtfyTopic)
        ? "Pick a topic (or click \"Suggest a topic\")."
        : !NtfySink.IsValidTopic(NtfyTopic.Trim())
            ? "A topic can only use letters, numbers, - and _ (no spaces), up to 64 characters."
            : NtfyTopic.Trim().Length < 12
                ? "That topic is short and easy to guess. Anyone who guesses it can read your alerts on ntfy.sh — make it longer."
                : "Looks good. Subscribe to this exact topic in the ntfy app on your phone.";
    partial void OnNtfyTopicChanged(string value) => OnPropertyChanged(nameof(NtfyTopicHint));

    [RelayCommand]
    private void SuggestTopic()
    {
        const string alphabet = "abcdefghijkmnpqrstuvwxyz23456789"; // no look-alikes (l/1, o/0)
        NtfyTopic = SuggestedTopicPrefix + RandomNumberGenerator.GetString(alphabet, SuggestedTopicRandomLength);
    }

    public NtfyOptions BuildNtfyOptions(NtfyOptions? current = null) => (current ?? new NtfyOptions()) with
    {
        ServerUrl = string.IsNullOrWhiteSpace(NtfyServerUrl) ? NtfyOptions.PublicServer : NtfyServerUrl.Trim(),
        Topic = NtfyTopic.Trim(),
        DefaultPriority = Math.Clamp(NtfyPriorityIndex + 1, NtfySink.MinPriority, NtfySink.MaxPriority),
        AccessToken = Secret(NtfyAccessToken),
        Username = Secret(NtfyUsername),
        Password = Secret(NtfyPassword),
    };

    /// <summary>Sends one test push with the settings as typed (saved or not).</summary>
    [RelayCommand]
    public async Task<bool> SendTestNotificationAsync()
    {
        var options = BuildNtfyOptions();
        if (!NtfySink.IsValidTopic(options.Topic))
        {
            NtfyTestResult = "Can't send: " + NtfyTopicHint;
            return false;
        }
        IsTestingNtfy = true;
        NtfyTestResult = "Sending…";
        try
        {
            var sink = new NtfySink(_http, options);
            var now = DateTime.Now;
            var hit = new Hit(now, now, "", "SDS Studio", "", "Test notification", "", "", "");
            var ok = await sink.SendAsync(new AlertEvent(new AlertRule { Name = "SDS Studio test", Priority = options.DefaultPriority }, hit,
                AlertTrigger.HitStart, now));
            NtfyTestResult = ok
                ? $"Sent at {now:HH:mm:ss}. It should appear on your phone within a few seconds."
                : $"Failed: {sink.LastError}";
            if (!ok) NtfyLastError = $"{now:HH:mm:ss} (test) {sink.LastError}";
            return ok;
        }
        finally { IsTestingNtfy = false; }
    }

    [RelayCommand]
    private Task SaveNtfy() => SaveConnectionSettingsAsync("Phone alert (ntfy)");

    // ================================================================== Home Assistant (MQTT)

    [ObservableProperty] public partial bool MqttEnabled { get; set; }
    [ObservableProperty] public partial string MqttHost { get; set; } = "";
    [ObservableProperty] public partial decimal? MqttPort { get; set; } = MqttOptions.DefaultPort;
    [ObservableProperty] public partial bool MqttUseTls { get; set; }
    [ObservableProperty] public partial string MqttUsername { get; set; } = "";
    [ObservableProperty] public partial string MqttPassword { get; set; } = "";
    [ObservableProperty] public partial string MqttBaseTopic { get; set; } = MqttOptions.DefaultBaseTopic;
    [ObservableProperty] public partial string MqttDiscoveryPrefix { get; set; } = MqttOptions.DefaultDiscoveryPrefix;
    [ObservableProperty] public partial bool MqttPublishDiscovery { get; set; } = true;
    [ObservableProperty] public partial string MqttScannerId { get; set; } = "scanner";
    [ObservableProperty] public partial string MqttScannerName { get; set; } = "SDS Scanner";
    [ObservableProperty] public partial int MqttModelIndex { get; set; }
    [ObservableProperty] public partial string MqttLastError { get; set; } = "";
    [ObservableProperty] public partial string MqttTestResult { get; set; } = "";
    [ObservableProperty] public partial bool IsTestingMqtt { get; set; }

    partial void OnMqttUseTlsChanged(bool value)
    {
        // Follow the usual port when it's still the other default.
        if (value && MqttPort == MqttOptions.DefaultPort) MqttPort = MqttOptions.DefaultTlsPort;
        else if (!value && MqttPort == MqttOptions.DefaultTlsPort) MqttPort = MqttOptions.DefaultPort;
    }

    partial void OnMqttScannerNameChanged(string value) => OnPropertyChanged(nameof(HomeAssistantExplanation));
    partial void OnMqttBaseTopicChanged(string value) => OnPropertyChanged(nameof(TopicsExplanation));
    partial void OnMqttScannerIdChanged(string value) => OnPropertyChanged(nameof(TopicsExplanation));

    /// <summary>One sentence: what Home Assistant shows (built from the entities the app really creates).</summary>
    public string HomeAssistantExplanation =>
        $"Home Assistant adds a device called \"{(string.IsNullOrWhiteSpace(MqttScannerName) ? "SDS Scanner" : MqttScannerName.Trim())}\" " +
        $"with sensors for {JoinAnd(MqttPayloads.Entities.Select(e => e.Name).ToList())} that update as the scanner hears traffic, " +
        "and every alert is also published so your automations can react to it.";

    public string TopicsExplanation
    {
        get
        {
            var root = MqttPayloads.Root(BuildMqttOptions());
            return $"Messages go to {root}/state, {root}/hit, {root}/alert and {root}/availability.";
        }
    }

    private static string JoinAnd(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Concat(items) : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];

    public MqttOptions BuildMqttOptions(MqttOptions? current = null) => (current ?? new MqttOptions()) with
    {
        Host = MqttHost.Trim(),
        Port = (int)Math.Clamp(MqttPort ?? (MqttUseTls ? MqttOptions.DefaultTlsPort : MqttOptions.DefaultPort), 1, 65535),
        UseTls = MqttUseTls,
        BaseTopic = string.IsNullOrWhiteSpace(MqttBaseTopic) ? MqttOptions.DefaultBaseTopic : MqttBaseTopic.Trim().Trim('/'),
        DiscoveryPrefix = string.IsNullOrWhiteSpace(MqttDiscoveryPrefix) ? MqttOptions.DefaultDiscoveryPrefix : MqttDiscoveryPrefix.Trim().Trim('/'),
        PublishDiscovery = MqttPublishDiscovery,
        ScannerId = string.IsNullOrWhiteSpace(MqttScannerId) ? "scanner" : MqttScannerId.Trim(),
        ScannerName = string.IsNullOrWhiteSpace(MqttScannerName) ? "SDS Scanner" : MqttScannerName.Trim(),
        Model = MqttModelIndex > 0 && MqttModelIndex < ModelNames.Count ? ModelNames[MqttModelIndex] : "",
        Username = Secret(MqttUsername),
        Password = Secret(MqttPassword),
    };

    /// <summary>
    /// Connects to the broker with the settings as typed, publishes this scanner's availability, and
    /// disconnects. Uses its own client id so it never kicks the running session off the broker.
    /// </summary>
    [RelayCommand]
    public async Task<bool> TestMqttAsync()
    {
        var options = BuildMqttOptions();
        if (options.Host.Length == 0)
        {
            MqttTestResult = "Enter the broker's address first (for example 192.168.1.20 or homeassistant.local).";
            return false;
        }
        options = options with { ClientId = $"sdsstudio-test-{RandomNumberGenerator.GetHexString(8, lowercase: true)}" };
        IsTestingMqtt = true;
        MqttTestResult = $"Connecting to {options.Host}:{options.Port}…";
        try
        {
            using var cts = new CancellationTokenSource(MqttTestTimeout);
            await using var publisher = _mqttFactory(options);
            await publisher.ConnectAsync(new MqttMessage(MqttPayloads.Root(options) + "/test", "test ended", false), cts.Token);
            await publisher.PublishAsync(MqttPayloads.Availability(options, online: true), cts.Token);
            // Leave the retained availability truthful: only the running session may say "online".
            if (_app.Live.Mqtt is not { IsConnected: true })
                await publisher.PublishAsync(MqttPayloads.Availability(options, online: false), cts.Token);
            await publisher.DisconnectAsync(cts.Token);
            MqttTestResult = $"Success: connected to {options.Host}:{options.Port}{(options.UseTls ? " (TLS)" : "")} and published to {MqttPayloads.AvailabilityTopic(options)}.";
            return true;
        }
        catch (OperationCanceledException)
        {
            MqttTestResult = $"Failed: no answer from {options.Host}:{options.Port} within {MqttTestTimeout.TotalSeconds:0} seconds. Check the address, port and firewall.";
        }
        catch (Exception ex)
        {
            MqttTestResult = $"Failed: {ex.GetBaseException().Message}";
        }
        finally { IsTestingMqtt = false; }
        MqttLastError = $"{DateTime.Now:HH:mm:ss} (test) {MqttTestResult}";
        return false;
    }

    [RelayCommand]
    private Task SaveMqtt() => SaveConnectionSettingsAsync("Home Assistant (MQTT)");

    // ================================================================== saving ntfy + MQTT settings

    /// <summary>True after the first Save click while the scanner is connected (the second click confirms).</summary>
    [ObservableProperty] public partial bool IsConfirmingReload { get; set; }

    public string ReloadWarning =>
        "Saving restarts the alert connections. If the scanner is connected on the Live tab it is disconnected — click Connect there again afterward.";

    /// <summary>Saves both the ntfy and MQTT sections (load-then-modify) and rebuilds the live session.</summary>
    public async Task<bool> SaveConnectionSettingsAsync(string what = "Alert")
    {
        if (_app.Live.IsConnected && !IsConfirmingReload)
        {
            IsConfirmingReload = true;
            Status = "The scanner is connected. Saving will disconnect it. Click Save again to continue, or change a field to cancel.";
            return false;
        }
        IsConfirmingReload = false;
        var wasConnected = _app.Live.IsConnected;
        try
        {
            _app.Settings.Update(s => s with
            {
                NtfyEnabled = NtfyEnabled,
                Ntfy = BuildNtfyOptions(s.Ntfy) with { AccessToken = null, Username = null, Password = null },
                MqttEnabled = MqttEnabled,
                Mqtt = BuildMqttOptions(s.Mqtt) with { Username = null, Password = null },
            });
            _app.Settings.UpdateSecrets(s => s with
            {
                NtfyAccessToken = Secret(NtfyAccessToken),
                NtfyUsername = Secret(NtfyUsername),
                NtfyPassword = Secret(NtfyPassword),
                MqttUsername = Secret(MqttUsername),
                MqttPassword = Secret(MqttPassword),
            });
            await _app.ReloadLiveSessionAsync();
            RefreshLastErrors();
            Status = $"{what} settings saved and applied." +
                     (wasConnected ? " The scanner was disconnected — go to the Live tab and click Connect." : "");
            return true;
        }
        catch (Exception ex)
        {
            Status = $"Couldn't save the settings: {ex.Message}";
            return false;
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // Editing any connection field cancels a pending "click Save again".
        if (IsConfirmingReload && e.PropertyName is { } n && (n.StartsWith("Ntfy", StringComparison.Ordinal) || n.StartsWith("Mqtt", StringComparison.Ordinal))
            && !n.EndsWith("Result", StringComparison.Ordinal) && !n.EndsWith("Error", StringComparison.Ordinal) && !n.StartsWith("IsTesting", StringComparison.Ordinal))
            IsConfirmingReload = false;
    }

    private void LoadSettings()
    {
        var s = _app.Settings.Load();
        var secrets = _app.Settings.LoadSecrets();
        NtfyEnabled = s.NtfyEnabled;
        NtfyServerUrl = s.Ntfy.ServerUrl;
        NtfyTopic = s.Ntfy.Topic;
        NtfyPriorityIndex = Math.Clamp(s.Ntfy.DefaultPriority, NtfySink.MinPriority, NtfySink.MaxPriority) - 1;
        NtfyAccessToken = secrets.NtfyAccessToken ?? "";
        NtfyUsername = secrets.NtfyUsername ?? "";
        NtfyPassword = secrets.NtfyPassword ?? "";
        MqttEnabled = s.MqttEnabled;
        MqttHost = s.Mqtt.Host;
        MqttUseTls = s.Mqtt.UseTls;
        MqttPort = s.Mqtt.Port; // after UseTls so the TLS default-port swap doesn't override it
        MqttBaseTopic = s.Mqtt.BaseTopic;
        MqttDiscoveryPrefix = s.Mqtt.DiscoveryPrefix;
        MqttPublishDiscovery = s.Mqtt.PublishDiscovery;
        MqttScannerId = s.Mqtt.ScannerId;
        MqttScannerName = s.Mqtt.ScannerName;
        MqttModelIndex = Math.Max(0, ModelNames.ToList().IndexOf(s.Mqtt.Model));
        MqttUsername = secrets.MqttUsername ?? "";
        MqttPassword = secrets.MqttPassword ?? "";
        RefreshLastErrors();
    }

    /// <summary>Copies the running sinks' last errors into the "Last error" lines.</summary>
    private void RefreshLastErrors()
    {
        if (_app.Live.Alerts.Sinks.OfType<NtfySink>().FirstOrDefault() is { LastError: { } ne } ns)
            NtfyLastError = $"{ns.LastErrorAt:HH:mm:ss} {ne}";
        if (_app.Live.Mqtt is { LastError: { } me } ms)
            MqttLastError = $"{ms.LastErrorAt:HH:mm:ss} {me}";
    }

    private static string? Secret(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ================================================================== live session wiring

    private void Subscribe()
    {
        if (_subscribed is not null) _subscribed.ProblemReported -= OnProblem;
        _subscribed = _app.Live;
        _subscribed.ProblemReported += OnProblem;
    }

    /// <summary>Background thread: alert delivery problems update the "Last error" lines on the UI thread.</summary>
    private void OnProblem(string message) => _post(RefreshLastErrors);

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppServices.Live)) return;
        Subscribe(); // the new session loads the saved rules file itself (AppServices.ReloadLiveSessionAsync)
    }
}
