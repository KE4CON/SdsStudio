using SdsStudio.Services;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Alerts;
using SdsStudio.Services.Live;
using SdsStudio.Services.Settings;
using SdsStudio.Services.Station;
using SdsStudio.Tests.Station;

namespace SdsStudio.Tests.Services;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sdsset_" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var s = new SettingsStore(_dir).Load();
        Assert.False(s.Connection.UseNetwork);
        Assert.Equal(50536, s.Connection.UdpPort);
        Assert.Equal("https://ntfy.sh", s.Ntfy.ServerUrl);
    }

    [Fact]
    public void Update_is_load_then_modify_so_other_sections_survive()
    {
        var store = new SettingsStore(_dir);
        store.Update(s => s with { Connection = s.Connection with { Host = "192.168.1.50", UseNetwork = true } });
        store.Update(s => s with { RigLink = s.RigLink with { Port = 4533 } }); // a different "window"
        var loaded = new SettingsStore(_dir).Load();
        Assert.Equal("192.168.1.50", loaded.Connection.Host);
        Assert.True(loaded.Connection.UseNetwork);
        Assert.Equal(4533, loaded.RigLink.Port);
    }

    [Fact]
    public void Secrets_never_appear_in_settings_json_and_are_owner_only()
    {
        var store = new SettingsStore(_dir);
        store.Update(s => s with { Mqtt = s.Mqtt with { Host = "ha.local", Password = "hunter2", Username = "sds" } });
        store.UpdateSecrets(x => x with { MqttPassword = "hunter2", RadioReferenceAppKey = "key-123" });

        Assert.DoesNotContain("hunter2", File.ReadAllText(store.SettingsPath));
        Assert.Equal("hunter2", new SettingsStore(_dir).LoadSecrets().MqttPassword);
        Assert.Equal("AppSecrets(hidden)", store.LoadSecrets().ToString());
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(store.SecretsPath));
    }

    // Regression: the secrets temp file used to be written with default permissions (0644 under
    // the usual umask) and only then chmod-ed — readable by other users in between.
    [Fact]
    public void Secrets_temp_file_is_owner_only_from_creation()
    {
        if (OperatingSystem.IsWindows()) return; // Unix permissions only
        Directory.CreateDirectory(_dir);
        var store = new SettingsStore(_dir);
        // A stale temp file left by a crash, world-readable: must not keep its permissions.
        File.WriteAllText(store.SecretsPath + ".tmp", "stale");
        File.SetUnixFileMode(store.SecretsPath + ".tmp",
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        UnixFileMode? seen = null;
        store.TempFileWritten = tmp => { if (!OperatingSystem.IsWindows()) seen = File.GetUnixFileMode(tmp); };
        store.UpdateSecrets(x => x with { NtfyPassword = "s3cret" });

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, seen);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(store.SecretsPath));
        Assert.Equal("s3cret", new SettingsStore(_dir).LoadSecrets().NtfyPassword);
    }

    [Fact]
    public void Corrupt_file_falls_back_to_defaults_and_is_kept()
    {
        Directory.CreateDirectory(_dir);
        var store = new SettingsStore(_dir);
        File.WriteAllText(store.SettingsPath, "{ this is not json");
        var s = store.Load();
        Assert.NotNull(s);
        Assert.NotNull(store.LastError);
        Assert.True(File.Exists(store.SettingsPath + ".bad"));
    }
}

[Collection(SerialIoCollection.Name)]
public sealed class LiveSessionTests : IAsyncDisposable
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), $"live_{Guid.NewGuid():N}.db");

    public ValueTask DisposeAsync()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _db, _db + "-wal", _db + "-shm" }) if (File.Exists(f)) File.Delete(f);
        return ValueTask.CompletedTask;
    }

    private sealed class CaptureSink : IAlertSink
    {
        public List<AlertEvent> Events { get; } = new();
        public string Name => "capture";
        public string? LastError => null;
        public DateTime? LastErrorAt => null;
        public Task<bool> SendAsync(AlertEvent alert, CancellationToken ct = default) { lock (Events) Events.Add(alert); return Task.FromResult(true); }
    }

    [Fact]
    public async Task Hits_reach_the_activity_store_and_alerts_and_commands_work()
    {
        var fake = new FakeScanner("Engine 1", "301");
        var options = StationHostTests.FastOptions(new() { [LiveSession.DesktopScannerId] = fake });
        var settings = new AppSettings { Activity = new ActivitySettings { DatabasePath = _db } };
        await using var session = new LiveSession(settings, new AppSecrets(), hostOptions: options);
        var capture = new CaptureSink();
        session.Alerts.Sinks.Add(capture);
        session.Alerts.Rules = [new AlertRule { Name = "Engines", Channel = "Engine*", Trigger = AlertTrigger.HitStart }];

        await session.ConnectAsync(new ConnectionSettings { UseNetwork = true, Host = "192.0.2.10" }, "Shack SDS200");
        await Wait.UntilAsync(() => session.Scanner?.Snapshot.Status == ScannerStatus.Connected, "connection");

        fake.Mute = "Unmute";                                  // a transmission starts...
        await Wait.UntilAsync(() => { lock (capture.Events) return capture.Events.Count > 0; }, "the HitStart alert");
        await Task.Delay(300);
        fake.Mute = "Mute";                                    // ...and ends
        await Wait.UntilAsync(() => session.Activity.RecentAsync().Result.TotalCount > 0, "the hit in SQLite");

        var stored = (await session.Activity.RecentAsync()).Items.Single();
        Assert.Equal("Engine 1", stored.Channel);
        Assert.Equal(LiveSession.DesktopScannerId, stored.Hit.ScannerId);
        Assert.Equal("Shack SDS200", stored.Hit.ScannerName);

        var result = await session.ExecuteAsync(new StationCommand { Action = "hold", Level = "channel" });
        Assert.Equal(CommandOutcome.Ok, result.Outcome);
        Assert.Contains("HLD,CFREQ,301,\r", fake.ControlCommands);

        // A recording saved after the hit was inserted still finds its row.
        var hit = new Hit(stored.Start, stored.End, "", stored.System, stored.Department, "Engine 1", stored.Frequency, "", "")
            { ScannerId = LiveSession.DesktopScannerId };
        Assert.Equal(stored.Id, await session.Activity.AttachRecordingAsync(hit, "/rec/a.wav"));
        await session.Activity.AttachTranscriptByRecordingAsync("/rec/a.wav", "Engine 1 responding");
        var updated = await session.Activity.GetAsync(stored.Id);
        Assert.Equal("/rec/a.wav", updated!.Hit.RecordingPath);
        Assert.Equal("Engine 1 responding", updated.Hit.Transcript);
    }

    [Fact]
    public async Task Commands_before_connect_report_not_connected()
    {
        var settings = new AppSettings { Activity = new ActivitySettings { DatabasePath = _db } };
        await using var session = new LiveSession(settings, new AppSecrets());
        var r = await session.ExecuteAsync(new StationCommand { Action = "scan" });
        Assert.Equal(CommandOutcome.NotConnected, r.Outcome);
    }

    [Fact]
    public async Task Invalid_connection_is_rejected_up_front()
    {
        var settings = new AppSettings { Activity = new ActivitySettings { DatabasePath = _db } };
        await using var session = new LiveSession(settings, new AppSecrets());
        await Assert.ThrowsAsync<ArgumentException>(() => session.ConnectAsync(new ConnectionSettings { UseNetwork = false, SerialPort = "" }));
    }
}
