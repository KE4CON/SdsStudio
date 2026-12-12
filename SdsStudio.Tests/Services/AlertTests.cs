using System.Net;
using System.Text;
using System.Text.Json;

using SdsStudio.Protocol;
using SdsStudio.Services;
using SdsStudio.Services.Alerts;
using SdsStudio.Tests.Protocol;

namespace SdsStudio.Tests.Services;

public class AlertRuleTests
{
    private static readonly Hit Fire = H.Make(H.Monday.AddHours(8), 10, system: "Sample County", dept: "Fire",
        channel: "Fire Dispatch", tgid: "", freq: " 154.4150MHz", svc: "Fire Dispatch");
    private static readonly Hit Sheriff = H.Make(H.Monday.AddHours(9), 10, unit: 1205);

    [Fact]
    public void Empty_rule_matches_everything()
    {
        Assert.True(new AlertRule().Matches(Fire));
        Assert.True(new AlertRule().Matches(Sheriff));
    }

    [Theory]
    [InlineData("Fire*", true)]
    [InlineData("fire dispatch", true)]
    [InlineData("*Dispatch", true)]
    [InlineData("Fire?Dispatch", true)]
    [InlineData("EMS*|Fire*", true)]
    [InlineData("Fire", false)]
    [InlineData("Fire[", false)] // regex characters are literal
    public void Channel_wildcards(string pattern, bool expected) =>
        Assert.Equal(expected, new AlertRule { Channel = pattern }.Matches(Fire));

    [Theory]
    [InlineData("154.415", true)]
    [InlineData("154.4150MHz", true)]
    [InlineData("154.41504", true)]  // within 50 Hz
    [InlineData("154.4152", false)]
    [InlineData("154.*", true)]
    [InlineData("460.*|154.415", true)]
    public void Frequency_matching(string pattern, bool expected) =>
        Assert.Equal(expected, new AlertRule { Frequency = pattern }.Matches(Fire));

    [Theory]
    [InlineData("1001", true)]
    [InlineData("1000-1099", true)]
    [InlineData("10*", true)]
    [InlineData("2000-2999", false)]
    public void Tgid_matching(string pattern, bool expected) =>
        Assert.Equal(expected, new AlertRule { Tgid = pattern }.Matches(Sheriff));

    [Fact]
    public void Unit_id_and_combined_fields()
    {
        Assert.True(new AlertRule { UnitId = "1200-1299", System = "Sample P25", ServiceType = "Law*" }.Matches(Sheriff));
        Assert.False(new AlertRule { UnitId = "1200-1299" }.Matches(Fire)); // no unit id on the hit
        Assert.False(new AlertRule { UnitId = "1205", Department = "Fire" }.Matches(Sheriff));
    }
}

[Collection(SerialIoCollection.Name)]
public class AlertEngineTests
{
    private sealed class FakeSink(string name, bool succeed = true) : IAlertSink
    {
        public string Name => name;
        public string? LastError { get; private set; }
        public DateTime? LastErrorAt { get; private set; }
        public List<AlertEvent> Sent { get; } = new();
        public Task<bool> SendAsync(AlertEvent alert, CancellationToken ct = default)
        {
            lock (Sent) Sent.Add(alert);
            if (!succeed) { LastError = "nope"; LastErrorAt = DateTime.Now; }
            return Task.FromResult(succeed);
        }
    }

    private sealed class ThrowingSink : IAlertSink
    {
        public string Name => "bad";
        public string? LastError => null;
        public DateTime? LastErrorAt => null;
        public Task<bool> SendAsync(AlertEvent alert, CancellationToken ct = default) => throw new InvalidOperationException("broken");
    }

    [Fact]
    public void Cooldown_uses_hit_time()
    {
        var engine = new AlertEngine { Rules = new[] { new AlertRule { Id = "r", Channel = "Sheriff*", CooldownSeconds = 60 } } };
        var t = H.Monday;
        Assert.Single(engine.Evaluate(H.Make(t, 5), AlertTrigger.HitStart));
        Assert.Empty(engine.Evaluate(H.Make(t.AddSeconds(30), 5), AlertTrigger.HitStart));
        Assert.Single(engine.Evaluate(H.Make(t.AddSeconds(61), 5), AlertTrigger.HitStart));
        Assert.Empty(engine.Evaluate(H.Make(t.AddSeconds(62), 5, system: "x", channel: "Other"), AlertTrigger.HitStart));
    }

    [Fact]
    public void Disabled_trigger_and_minimum_duration()
    {
        var engine = new AlertEngine
        {
            Rules = new[]
            {
                new AlertRule { Id = "off", Enabled = false },
                new AlertRule { Id = "end", Trigger = AlertTrigger.HitEnd, MinimumDurationSeconds = 5, CooldownSeconds = 0 },
                new AlertRule { Id = "start", CooldownSeconds = 0 },
            },
        };
        Assert.Equal(new[] { "start" }, engine.Evaluate(H.Make(H.Monday, 2), AlertTrigger.HitStart).Select(e => e.Rule.Id));
        Assert.Empty(engine.Evaluate(H.Make(H.Monday, 2), AlertTrigger.HitEnd));
        Assert.Equal(new[] { "end" }, engine.Evaluate(H.Make(H.Monday, 6), AlertTrigger.HitEnd).Select(e => e.Rule.Id));
    }

    /// <summary>Runs posted callbacks inline — the worst case for code that "yields" via the context.</summary>
    private sealed class InlineSynchronizationContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => d(state);
    }

    /// <summary>A sink whose SendAsync blocks synchronously until released (a badly written network client).</summary>
    private sealed class BlockingSink : IAlertSink
    {
        public ManualResetEventSlim Release { get; } = new();
        public ManualResetEventSlim Entered { get; } = new();
        public string Name => "slow";
        public string? LastError => null;
        public DateTime? LastErrorAt => null;
        public Task<bool> SendAsync(AlertEvent alert, CancellationToken ct = default)
        {
            Entered.Set();
            Release.Wait(TimeSpan.FromSeconds(30));
            return Task.FromResult(true);
        }
    }

    // Regression: AlertEngine runs synchronously on the polling loop (it is a HitLogger sink). It
    // left the thread with Task.Yield, which posts back to the caller's SynchronizationContext — so a
    // send could still run, and block, on the polling loop.
    [Fact]
    public async Task Slow_sink_never_blocks_the_calling_thread_even_with_a_synchronization_context()
    {
        var slow = new BlockingSink();
        var engine = new AlertEngine(new IAlertSink[] { slow }) { Rules = new[] { new AlertRule { Id = "all", CooldownSeconds = 0 } } };
        try
        {
            var call = Task.Run(() =>
            {
                var previous = SynchronizationContext.Current;
                SynchronizationContext.SetSynchronizationContext(new InlineSynchronizationContext());
                try { engine.OnHitStarted(H.Make(H.Monday, 0)); }
                finally { SynchronizationContext.SetSynchronizationContext(previous); }
            });
            var finished = await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(10)));
            Assert.True(ReferenceEquals(finished, call), "OnHitStarted waited for a slow alert sink");
            Assert.True(slow.Entered.Wait(TimeSpan.FromSeconds(10)), "the send was never started");
        }
        finally { slow.Release.Set(); }
        await engine.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10));
    }

    private sealed class BadNameSink : IAlertSink
    {
        public string Name => throw new InvalidOperationException("no name");
        public string? LastError => null;
        public DateTime? LastErrorAt => null;
        public Task<bool> SendAsync(AlertEvent alert, CancellationToken ct = default) => Task.FromResult(true);
    }

    // Regression: the sink loop (rule-sink filter, sink.Name) ran outside any try, so a misbehaving
    // sink could throw straight back into the polling loop.
    [Fact]
    public async Task Misbehaving_sink_metadata_never_throws_to_the_caller()
    {
        var good = new FakeSink("ntfy");
        var engine = new AlertEngine(new IAlertSink[] { new BadNameSink(), good })
        {
            Rules = new[] { new AlertRule { Id = "phone", Sinks = new[] { "ntfy" }, Trigger = AlertTrigger.HitEnd, CooldownSeconds = 0 } },
        };
        var failures = new List<string>();
        engine.DeliveryFailed += (s, m) => { lock (failures) failures.Add(m); };

        var ex = Record.Exception(() => engine.OnHitEnded(H.Make(H.Monday, 5)));
        await engine.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Null(ex);
        Assert.Single(good.Sent);                    // the other sink still got it
        Assert.Contains(failures, m => m.Contains("no name"));
    }

    [Fact]
    public async Task Dispatches_to_named_sinks_and_survives_failures()
    {
        var ntfy = new FakeSink("ntfy");
        var mqtt = new FakeSink("mqtt", succeed: false);
        var engine = new AlertEngine(new IAlertSink[] { ntfy, mqtt, new ThrowingSink() })
        {
            Rules = new[]
            {
                new AlertRule { Id = "all", Name = "Everything", CooldownSeconds = 0 },
                new AlertRule { Id = "phone", Name = "Phone only", Sinks = new[] { "NTFY" }, CooldownSeconds = 0 },
            },
        };
        var failures = new List<string>();
        engine.DeliveryFailed += (s, _) => { lock (failures) failures.Add(s); };
        engine.OnHitStarted(H.Make(H.Monday, 0));
        await engine.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(2, ntfy.Sent.Count);
        Assert.Single(mqtt.Sent);
        Assert.Contains("mqtt", failures);
        Assert.Contains("bad", failures);
        Assert.NotNull(engine.LastError);
    }

    [Fact]
    public void Alert_text()
    {
        var e = new AlertEvent(new AlertRule { Name = "Sheriff" }, H.Make(H.Monday.AddHours(8), 12, unit: 7), AlertTrigger.HitEnd, H.Monday);
        Assert.Equal("Sheriff — Sheriff Dispatch", e.Title);
        Assert.Equal("Sample P25 / Law / Sheriff Dispatch\n851.0125MHz · TGID 1001 · UID 7 · Law Dispatch\n08:00:00 (12 s)\nSDS200", e.Body);
    }

    [Fact]
    public async Task Rules_round_trip_as_json_without_secrets()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sdsstudio-tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "alert-rules.json");
        try
        {
            var rules = new[]
            {
                new AlertRule { Id = "a", Name = "Fire", Channel = "Fire*", Trigger = AlertTrigger.HitEnd, Priority = 5, Tags = new[] { "fire" }, Sinks = new[] { "ntfy" } },
                new AlertRule { Id = "b", Name = "Unit", UnitId = "1200-1299", Enabled = false },
            };
            await AlertRuleStore.SaveAsync(rules, path);
            var json = await File.ReadAllTextAsync(path);
            Assert.Contains("\"trigger\": \"HitEnd\"", json);
            Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
            var back = await AlertRuleStore.LoadAsync(path);
            Assert.Equal(2, back.Count);
            Assert.Equal("Fire*", back[0].Channel);
            Assert.Equal(AlertTrigger.HitEnd, back[0].Trigger);
            Assert.Equal(new[] { "fire" }, back[0].Tags);
            Assert.False(back[1].Enabled);
            Assert.Empty(await AlertRuleStore.LoadAsync(Path.Combine(dir, "missing.json")));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}

public class NtfySinkTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Requests { get; } = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return respond(request);
        }
    }

    private static AlertEvent Event(int priority = 3) => new(
        new AlertRule { Name = "Fire", Priority = priority, Tags = new[] { "fire", "rotating_light" } },
        H.Make(H.Monday.AddHours(8), 5, channel: "Fire Dispatch"), AlertTrigger.HitStart, H.Monday);

    [Fact]
    public async Task Posts_to_topic_with_title_priority_and_tags()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var sink = new NtfySink(new HttpClient(handler), new NtfyOptions { Topic = "ke4con_scanner-1" });
        Assert.True(await sink.SendAsync(Event(priority: 5)));

        var (req, body) = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://ntfy.sh/ke4con_scanner-1", req.RequestUri!.ToString());
        Assert.Equal("Fire - Fire Dispatch", req.Headers.GetValues("Title").Single());
        Assert.Equal("5", req.Headers.GetValues("Priority").Single());
        Assert.Equal("radio,fire,rotating_light", req.Headers.GetValues("Tags").Single());
        Assert.Null(req.Headers.Authorization);
        Assert.StartsWith("Sample P25 / Law / Fire Dispatch", body);
        Assert.Null(sink.LastError);
    }

    [Fact]
    public void Self_hosted_server_and_auth_headers()
    {
        var token = new NtfySink(new HttpClient(), new NtfyOptions { ServerUrl = "http://192.168.1.50:8080/", Topic = "scanner", AccessToken = "tk_abc", DefaultPriority = 4 });
        using var r1 = token.BuildRequest(Event());
        Assert.Equal("http://192.168.1.50:8080/scanner", r1.RequestUri!.ToString());
        Assert.Equal("Bearer tk_abc", r1.Headers.Authorization!.ToString());
        Assert.Equal("4", r1.Headers.GetValues("Priority").Single());

        var basic = new NtfySink(new HttpClient(), new NtfyOptions { Topic = "scanner", Username = "testuser", Password = "fakepassword" });
        using var r2 = basic.BuildRequest(Event());
        Assert.Equal("Basic dGVzdHVzZXI6ZmFrZXBhc3N3b3Jk", r2.Headers.Authorization!.ToString()); // the ntfy docs' own example
    }

    [Fact]
    public void Secrets_are_not_serialized()
    {
        var json = JsonSerializer.Serialize(new NtfyOptions { Topic = "t", AccessToken = "tk_secret", Username = "u", Password = "p" });
        Assert.DoesNotContain("tk_secret", json);
        Assert.DoesNotContain("\"p\"", json);
        Assert.DoesNotContain("tk_secret", new NtfyOptions { Topic = "t", AccessToken = "tk_secret" }.ToString());
    }

    [Fact]
    public async Task Failures_are_recorded_never_thrown()
    {
        var bad = new NtfySink(new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)
        { Content = new StringContent("{\"error\":\"forbidden\"}") })), new NtfyOptions { Topic = "t" });
        Assert.False(await bad.SendAsync(Event()));
        Assert.Contains("403", bad.LastError);

        var down = new NtfySink(new HttpClient(new FakeHandler(_ => throw new HttpRequestException("no route"))), new NtfyOptions { Topic = "t" });
        Assert.False(await down.SendAsync(Event()));
        Assert.Contains("no route", down.LastError);

        var badTopic = new NtfySink(new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK))), new NtfyOptions { Topic = "has space" });
        Assert.False(await badTopic.SendAsync(Event()));
        Assert.NotNull(badTopic.LastErrorAt);
    }

    [Theory]
    [InlineData("abc_DEF-123", true)]
    [InlineData("", false)]
    [InlineData("a/b", false)]
    [InlineData("ünicode", false)]
    public void Topic_rules(string topic, bool ok) => Assert.Equal(ok, NtfySink.IsValidTopic(topic));
}

[Collection(SerialIoCollection.Name)]
public class MqttTests
{
    private static readonly MqttOptions Opts = new()
    {
        Host = "192.168.1.20", ScannerId = "SDS 200#1", ScannerName = "Shack SDS200", Model = "SDS200", Username = "ha", Password = "secret",
    };

    [Fact]
    public void Topics_are_sanitized()
    {
        Assert.Equal("sdsstudio/SDS_200_1/state", MqttPayloads.StateTopic(Opts));
        Assert.Equal("sdsstudio/SDS_200_1/hit", MqttPayloads.HitTopic(Opts));
        Assert.Equal("sdsstudio/SDS_200_1/availability", MqttPayloads.AvailabilityTopic(Opts));
        Assert.Equal("homeassistant/binary_sensor/sdsstudio_SDS_200_1_receiving/config",
            MqttPayloads.DiscoveryTopic(Opts, "binary_sensor", "receiving"));
    }

    [Fact]
    public void State_payload_from_gsi()
    {
        var state = ScannerState.From(ScannerInfo.Parse(UnitIdParsingTests.GsiWithUnit("UID 99")));
        var msg = MqttPayloads.State(Opts, state);
        Assert.True(msg.Retain);
        using var doc = JsonDocument.Parse(msg.Payload);
        var r = doc.RootElement;
        Assert.Equal("Calcasieu", r.GetProperty("system").GetString());
        Assert.Equal("DeQuincy Fire Department", r.GetProperty("channel").GetString());
        Assert.Equal("154.4150MHz", r.GetProperty("frequency").GetString());
        Assert.Equal(99, r.GetProperty("unit_id").GetInt32());
        Assert.True(r.GetProperty("receiving").GetBoolean());
        Assert.Equal("Fire Dispatch", r.GetProperty("service_type").GetString());
    }

    [Fact]
    public void Hit_event_payload_is_not_retained()
    {
        var msg = MqttPayloads.HitEvent(Opts, H.Make(H.Monday.AddHours(8), 12.34, unit: 5));
        Assert.False(msg.Retain);
        using var doc = JsonDocument.Parse(msg.Payload);
        Assert.Equal("2026-10-12T08:00:00", doc.RootElement.GetProperty("start").GetString());
        Assert.Equal(12.3, doc.RootElement.GetProperty("duration").GetDouble());
        Assert.Equal("1001", doc.RootElement.GetProperty("tgid").GetString());
    }

    [Fact]
    public void Home_assistant_discovery_configs()
    {
        var msgs = MqttPayloads.Discovery(Opts, "1.0.0");
        Assert.Equal(MqttPayloads.Entities.Count, msgs.Count);
        Assert.All(msgs, m => Assert.True(m.Retain));
        Assert.All(msgs, m => Assert.Matches("^homeassistant/(sensor|binary_sensor)/[a-zA-Z0-9_-]+/config$", m.Topic));
        Assert.All(msgs, m => Assert.DoesNotContain("secret", m.Payload));

        var recv = msgs.Single(m => m.Topic.Contains("/binary_sensor/"));
        using var doc = JsonDocument.Parse(recv.Payload);
        var r = doc.RootElement;
        Assert.Equal("sdsstudio_SDS_200_1_receiving", r.GetProperty("unique_id").GetString());
        Assert.Equal("sdsstudio/SDS_200_1/state", r.GetProperty("state_topic").GetString());
        Assert.Equal("{{ 'ON' if value_json.receiving else 'OFF' }}", r.GetProperty("value_template").GetString());
        Assert.Equal("sdsstudio/SDS_200_1/availability", r.GetProperty("availability_topic").GetString());
        Assert.Equal("sdsstudio_SDS_200_1", r.GetProperty("device").GetProperty("identifiers")[0].GetString());
        Assert.Equal("Uniden", r.GetProperty("device").GetProperty("manufacturer").GetString());
        Assert.Equal("SDS200", r.GetProperty("device").GetProperty("model").GetString());
        Assert.Equal("SDS Studio", r.GetProperty("origin").GetProperty("name").GetString());

        var last = msgs.Single(m => m.Topic.Contains("_last_hit/"));
        Assert.Contains("\"json_attributes_topic\":\"sdsstudio/SDS_200_1/hit\"", last.Payload);
        Assert.All(MqttPayloads.RemoveDiscovery(Opts), m => Assert.Equal("", m.Payload));
    }

    [Fact]
    public void Credentials_never_appear_in_serialized_options_or_ToString()
    {
        Assert.DoesNotContain("secret", JsonSerializer.Serialize(Opts));
        Assert.DoesNotContain("secret", Opts.ToString());
    }

    private sealed class FakePublisher : IMqttPublisher
    {
        public bool FailConnect { get; set; }
        public bool IsConnected { get; private set; }
        public MqttMessage? Will { get; private set; }
        public List<MqttMessage> Published { get; } = new();
        public int ConnectAttempts;

        public Task ConnectAsync(MqttMessage will, CancellationToken ct)
        {
            Interlocked.Increment(ref ConnectAttempts);
            if (FailConnect) throw new IOException("connection refused");
            Will = will;
            IsConnected = true;
            return Task.CompletedTask;
        }

        public Task PublishAsync(MqttMessage message, CancellationToken ct)
        {
            lock (Published) Published.Add(message);
            return Task.CompletedTask;
        }

        public Task DisconnectAsync(CancellationToken ct) { IsConnected = false; return Task.CompletedTask; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public MqttMessage[] Snapshot() { lock (Published) return Published.ToArray(); }
    }

    private static async Task WaitFor(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out after 10 s waiting for {what}.");
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task Sink_publishes_discovery_availability_state_and_hits_in_order()
    {
        var pub = new FakePublisher();
        var sink = new MqttSink(Opts, pub, "1.0.0");
        sink.Start();
        var hit = H.Make(H.Monday, 4, unit: 8);
        sink.OnHitStarted(hit with { End = hit.Start });
        sink.OnHitStarted(hit with { End = hit.Start }); // unchanged state → not republished
        sink.OnHitEnded(hit);
        var expected = MqttPayloads.Entities.Count + 1 + 1 + 2; // discovery, online, state(receiving), hit, state(idle)
        await WaitFor(() => pub.Snapshot().Length >= expected, "MQTT messages");

        var msgs = pub.Snapshot();
        Assert.Equal(expected, msgs.Length);
        Assert.Equal(MqttPayloads.Availability(Opts, false), pub.Will);
        Assert.All(msgs.Take(MqttPayloads.Entities.Count), m => Assert.EndsWith("/config", m.Topic));
        Assert.Equal(MqttPayloads.Availability(Opts, true), msgs[MqttPayloads.Entities.Count]);
        Assert.Contains("\"receiving\":true", msgs[^3].Payload);
        Assert.Equal(MqttPayloads.HitTopic(Opts), msgs[^2].Topic);
        Assert.Contains("\"receiving\":false", msgs[^1].Payload);

        await sink.DisposeAsync();
        Assert.Equal(MqttPayloads.Availability(Opts, false), pub.Snapshot()[^1]);
    }

    [Fact]
    public async Task Broker_down_records_error_and_never_throws()
    {
        var pub = new FakePublisher { FailConnect = true };
        var sink = new MqttSink(Opts, pub);
        sink.Start();
        sink.OnHitStarted(H.Make(H.Monday, 0));
        sink.OnHitEnded(H.Make(H.Monday, 3));
        Assert.True(await sink.SendAsync(new AlertEvent(new AlertRule(), H.Make(H.Monday, 3), AlertTrigger.HitEnd, H.Monday)));
        await WaitFor(() => sink.LastError is not null, "the connect failure to be recorded");
        Assert.Contains("connection refused", sink.LastError);
        Assert.DoesNotContain("secret", sink.LastError);
        Assert.Empty(pub.Snapshot());
        Assert.Equal(1, pub.ConnectAttempts); // back-off: later messages don't hammer the broker
        await sink.DisposeAsync();
    }
}
