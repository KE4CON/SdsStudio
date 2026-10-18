using System.Net;
using SdsStudio.Desktop;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Alerts;
using SdsStudio.Services.Settings;

namespace SdsStudio.Tests.Desktop;

/// <summary>Alerts tab view-model: rule editing round-trip, ntfy test via a fake HTTP handler, MQTT test via a fake publisher.</summary>
public sealed class AlertsViewModelTests : IAsyncLifetime
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "SdsStudioAlertsVm-" + Guid.NewGuid().ToString("N"));
    private SettingsStore _store = null!;
    private AppServices _app = null!;
    private string RulesPath => Path.Combine(_dir, "alert-rules.json");

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(_dir);
        _store = new SettingsStore(_dir);
        _store.Update(s => s with
        {
            LastCardPath = "/keep/me",
            Activity = new ActivitySettings { DatabasePath = Path.Combine(_dir, "activity.db") },
        });
        _app = new AppServices(_store);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    private async Task<AlertsViewModel> Vm(HttpMessageHandler? http = null, FakePublisher? mqtt = null)
    {
        var vm = new AlertsViewModel(_app, RulesPath, http is null ? null : new HttpClient(http),
            mqtt is null ? null : o => mqtt.Created(o));
        await vm.Initialization;
        return vm;
    }

    [Fact]
    public async Task Rules_round_trip_through_the_file_and_go_live()
    {
        var vm = await Vm();
        Assert.Empty(vm.Rules);
        vm.AddRuleCommand.Execute(null);
        var r = vm.SelectedRule!;
        Assert.True(vm.HasUnsavedRules);
        r.Name = "Structure fire";
        r.TriggerIndex = 1; // when they stop talking
        r.System = "County*";
        r.Department = "Fire";
        r.Channel = "Fire Dispatch|Fire Tac*";
        r.Tgid = "1000-1099";
        r.Frequency = "154.415";
        r.ServiceType = "Fire Dispatch";
        r.UnitId = "4500-4599";
        r.MinimumDurationSeconds = 4.5m;
        r.CooldownSeconds = 300;
        r.PriorityIndex = 4; // 5 — Urgent
        r.Tags = "fire, rotating_light";
        r.SendToMqtt = false;
        vm.AddRuleCommand.Execute(null);
        vm.SelectedRule!.Name = "Off rule";
        vm.SelectedRule.Enabled = false;

        Assert.True(await vm.SaveRulesAsync());
        Assert.False(vm.HasUnsavedRules);
        Assert.True(File.Exists(RulesPath));

        var live = _app.Live.Alerts.Rules;
        Assert.Equal(2, live.Count);
        var saved = live[0];
        Assert.Equal(r.Id, saved.Id);
        Assert.Equal(AlertTrigger.HitEnd, saved.Trigger);
        Assert.Equal(("County*", "Fire", "Fire Dispatch|Fire Tac*", "1000-1099", "154.415", "Fire Dispatch", "4500-4599"),
            (saved.System, saved.Department, saved.Channel, saved.Tgid, saved.Frequency, saved.ServiceType, saved.UnitId));
        Assert.Equal(4.5, saved.MinimumDurationSeconds);
        Assert.Equal(300, saved.CooldownSeconds);
        Assert.Equal(5, saved.Priority);
        Assert.Equal(new[] { "fire", "rotating_light" }, saved.Tags);
        Assert.Equal(new[] { NtfySink.SinkName }, saved.Sinks);
        Assert.False(live[1].Enabled);
        Assert.Empty(live[1].Sinks); // both outputs on = every output

        // A fresh view-model reads the same values back from the file.
        var again = await Vm();
        Assert.Equal(2, again.Rules.Count);
        var back = again.Rules[0];
        Assert.Equal(("Structure fire", 1, "County*", "4500-4599", 4.5m, 300m, 4, "fire, rotating_light", true, false),
            (back.Name, back.TriggerIndex, back.System, back.UnitId, back.MinimumDurationSeconds, back.CooldownSeconds,
             back.PriorityIndex, back.Tags, back.SendToNtfy, back.SendToMqtt));
        Assert.False(again.Rules[1].Enabled);
        Assert.False(again.HasUnsavedRules);
        Assert.Contains("TGID 1000-1099", back.Summary);
        Assert.EndsWith("→ phone", back.Summary);
    }

    [Fact]
    public async Task A_rule_that_sends_nowhere_is_not_saved()
    {
        var vm = await Vm();
        vm.AddRuleCommand.Execute(null);
        vm.SelectedRule!.SendToNtfy = false;
        vm.SelectedRule.SendToMqtt = false;
        Assert.False(await vm.SaveRulesAsync());
        Assert.Contains("doesn't send anywhere", vm.Status);
        Assert.False(File.Exists(RulesPath));
    }

    [Fact]
    public async Task Delete_and_undo_changes()
    {
        await AlertRuleStore.SaveAsync(new[] { new AlertRule { Name = "A" }, new AlertRule { Name = "B" } }, RulesPath);
        var vm = await Vm();
        vm.SelectedRule = vm.Rules[0];
        vm.DeleteRuleCommand.Execute(null);
        Assert.Equal("B", Assert.Single(vm.Rules).Name);
        Assert.Equal("B", vm.SelectedRule?.Name);
        Assert.True(vm.HasUnsavedRules);

        await vm.RevertRulesCommand.ExecuteAsync(null);
        Assert.Equal(new[] { "A", "B" }, vm.Rules.Select(r => r.Name));
        Assert.False(vm.HasUnsavedRules);
    }

    [Fact]
    public async Task Ntfy_test_posts_with_the_typed_settings()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var vm = await Vm(handler);
        vm.NtfyServerUrl = "http://192.168.1.50:8080/";
        vm.NtfyTopic = "sdsstudio-abcdefgh2345";
        vm.NtfyAccessToken = "tk_secret";
        vm.NtfyPriorityIndex = 3;

        Assert.True(await vm.SendTestNotificationAsync());
        var (req, body) = Assert.Single(handler.Requests);
        Assert.Equal("http://192.168.1.50:8080/sdsstudio-abcdefgh2345", req.RequestUri!.ToString());
        Assert.Equal("Bearer", req.Headers.Authorization!.Scheme);
        Assert.Equal("tk_secret", req.Headers.Authorization.Parameter);
        Assert.Equal("4", req.Headers.GetValues(NtfySink.PriorityHeader).Single());
        Assert.Contains("Test notification", body);
        Assert.StartsWith("Sent", vm.NtfyTestResult);
    }

    [Fact]
    public async Task Ntfy_test_failure_is_reported_and_a_bad_topic_is_never_sent()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("forbidden") });
        var vm = await Vm(handler);

        vm.NtfyTopic = "has spaces";
        Assert.False(await vm.SendTestNotificationAsync());
        Assert.Empty(handler.Requests);
        Assert.Contains("letters, numbers", vm.NtfyTestResult);

        vm.NtfyTopic = "sdsstudio-abcdefgh2345";
        Assert.False(await vm.SendTestNotificationAsync());
        Assert.Contains("403", vm.NtfyTestResult);
        Assert.Contains("403", vm.NtfyLastError);
    }

    [Fact]
    public async Task Suggested_topic_is_long_valid_and_random()
    {
        var vm = await Vm();
        vm.SuggestTopicCommand.Execute(null);
        var first = vm.NtfyTopic;
        vm.SuggestTopicCommand.Execute(null);
        Assert.NotEqual(first, vm.NtfyTopic);
        Assert.True(NtfySink.IsValidTopic(vm.NtfyTopic));
        Assert.Equal(AlertsViewModel.SuggestedTopicPrefix.Length + AlertsViewModel.SuggestedTopicRandomLength, vm.NtfyTopic.Length);
        Assert.StartsWith("Looks good", vm.NtfyTopicHint);
    }

    [Fact]
    public async Task Mqtt_test_connects_with_its_own_client_id_and_publishes_availability()
    {
        var fake = new FakePublisher();
        var vm = await Vm(mqtt: fake);
        vm.MqttHost = "192.168.1.20";
        vm.MqttScannerId = "sds200";
        vm.MqttUsername = "ha";
        vm.MqttPassword = "pw";

        Assert.True(await vm.TestMqttAsync());
        Assert.StartsWith("sdsstudio-test-", fake.Options!.ClientId);
        Assert.Equal(("ha", "pw"), (fake.Options.Username, fake.Options.Password));
        Assert.Equal("sdsstudio/sds200/availability", fake.Published[0].Topic);
        Assert.Equal(MqttPayloads.Online, fake.Published[0].Payload);
        // No live MQTT session is connected, so the retained availability is left "offline".
        Assert.Equal(MqttPayloads.Offline, fake.Published[^1].Payload);
        Assert.True(fake.Disconnected);
        Assert.StartsWith("Success", vm.MqttTestResult);
    }

    [Fact]
    public async Task Mqtt_test_failure_is_reported()
    {
        var fake = new FakePublisher { ConnectError = new InvalidOperationException("Connection refused") };
        var vm = await Vm(mqtt: fake);
        Assert.False(await vm.TestMqttAsync()); // no host yet
        Assert.Null(fake.Options);

        vm.MqttHost = "broker.local";
        Assert.False(await vm.TestMqttAsync());
        Assert.Contains("Connection refused", vm.MqttTestResult);
        Assert.Contains("Connection refused", vm.MqttLastError);
    }

    [Fact]
    public async Task Tls_toggle_follows_the_default_ports()
    {
        var vm = await Vm();
        Assert.Equal(MqttOptions.DefaultPort, vm.MqttPort);
        vm.MqttUseTls = true;
        Assert.Equal(MqttOptions.DefaultTlsPort, vm.MqttPort);
        vm.MqttPort = 9000;
        vm.MqttUseTls = false;
        Assert.Equal(9000, vm.MqttPort);
    }

    [Fact]
    public async Task Saving_connection_settings_keeps_secrets_out_of_settings_json_and_reloads_the_session()
    {
        var vm = await Vm();
        var oldLive = _app.Live;
        vm.NtfyEnabled = true;
        vm.NtfyTopic = "sdsstudio-abcdefgh2345";
        vm.NtfyAccessToken = "tk_topsecret";
        vm.MqttEnabled = true;
        vm.MqttHost = "192.168.1.20";
        vm.MqttUseTls = true;
        vm.MqttScannerName = "Kitchen SDS200";
        vm.MqttModelIndex = 2;
        vm.MqttPassword = "mqtt-pw";

        Assert.True(await vm.SaveConnectionSettingsAsync());

        var s = _store.Load();
        Assert.True(s.NtfyEnabled);
        Assert.Equal("sdsstudio-abcdefgh2345", s.Ntfy.Topic);
        Assert.True(s.MqttEnabled);
        Assert.Equal(("192.168.1.20", 8883, true, "Kitchen SDS200", "SDS200"), (s.Mqtt.Host, s.Mqtt.Port, s.Mqtt.UseTls, s.Mqtt.ScannerName, s.Mqtt.Model));
        Assert.Equal("/keep/me", s.LastCardPath); // load-then-modify: other settings untouched
        var json = await File.ReadAllTextAsync(_store.SettingsPath);
        Assert.DoesNotContain("tk_topsecret", json);
        Assert.DoesNotContain("mqtt-pw", json);
        var secrets = _store.LoadSecrets();
        Assert.Equal(("tk_topsecret", "mqtt-pw"), (secrets.NtfyAccessToken, secrets.MqttPassword));

        Assert.NotSame(oldLive, _app.Live);
        Assert.NotNull(_app.Live.Mqtt);
        Assert.Contains(_app.Live.Alerts.Sinks, x => x is NtfySink);

        // A new view-model shows what was saved, secrets included (masked in the view).
        var again = await Vm();
        Assert.Equal(("tk_topsecret", "mqtt-pw", 8883m, true, 2), (again.NtfyAccessToken, again.MqttPassword, again.MqttPort, again.MqttUseTls, again.MqttModelIndex));
    }

    [Fact]
    public async Task Home_assistant_explanation_names_the_real_entities()
    {
        var vm = await Vm();
        vm.MqttScannerName = "Den Scanner";
        Assert.Contains("\"Den Scanner\"", vm.HomeAssistantExplanation);
        foreach (var e in MqttPayloads.Entities) Assert.Contains(e.Name, vm.HomeAssistantExplanation);
        vm.MqttBaseTopic = "radio";
        vm.MqttScannerId = "sds100";
        Assert.Contains("radio/sds100/state", vm.TopicsExplanation);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return respond(request);
        }
    }

    private sealed class FakePublisher : IMqttPublisher
    {
        public MqttOptions? Options;
        public Exception? ConnectError;
        public readonly List<MqttMessage> Published = new();
        public bool Disconnected;
        public bool IsConnected { get; private set; }

        public IMqttPublisher Created(MqttOptions o) { Options = o; return this; }

        public Task ConnectAsync(MqttMessage will, CancellationToken ct)
        {
            if (ConnectError is not null) throw ConnectError;
            IsConnected = true;
            return Task.CompletedTask;
        }

        public Task PublishAsync(MqttMessage message, CancellationToken ct) { Published.Add(message); return Task.CompletedTask; }
        public Task DisconnectAsync(CancellationToken ct) { Disconnected = true; IsConnected = false; return Task.CompletedTask; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
