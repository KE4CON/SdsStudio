using System.Net;
using System.Net.Sockets;
using SdsStudio.Desktop;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Live;
using SdsStudio.Services.Settings;
using SdsStudio.Tests.Protocol;
using SdsStudio.Tests.Station;

namespace SdsStudio.Tests.Desktop;

/// <summary>
/// The Live tab's view-models against a real <see cref="LiveSession"/> whose transport is the
/// <see cref="FakeScanner"/> (plus GST / PWF / AST answers for the waterfall and site analysis).
/// UI-thread posting is replaced by a direct call, so no Avalonia dispatcher is needed.
/// </summary>
[Collection(SerialIoCollection.Name)]
public sealed class LiveViewModelTests : IAsyncDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sdslive_" + Guid.NewGuid().ToString("N"));
    private readonly FakeScanner _fake = new("Engine 1", "301");
    private readonly SettingsStore _store;
    private readonly AppServices _app;
    private readonly LiveViewModel _vm;
    private readonly object _uiLock = new();

    public LiveViewModelTests()
    {
        _store = new SettingsStore(_dir);
        _store.Update(s => s with { Activity = new ActivitySettings { DatabasePath = Path.Combine(_dir, "activity.db") } });
        var options = StationHostTests.FastOptions(new()) with { TransportFactory = _ => NewTransport() };
        _app = new AppServices(_store, options);
        // Background events run the "UI" work inline, serialized like a UI thread would.
        _vm = new LiveViewModel(_app, a => { lock (_uiLock) a(); });
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch (IOException) { /* best effort */ }
    }

    /// <summary>FakeScanner's transport, also answering the waterfall and analyze commands.</summary>
    private FakeTransport NewTransport()
    {
        var t = _fake.NewTransport();
        var inner = t.Responder;
        t.Responder = cmd => (inner(cmd), cmd) switch   // inner() first so FakeScanner records every command
        {
            (_, "GST") => Phase13Samples.Gst(),
            (_, "PWF,1,1") => Phase13Samples.FftLine("PWF"),
            (_, "PWF,1,0") => "PWF,OK\r",
            (_, "AST,CURRENT_ACTIVITY,7") => Phase13Samples.Ast(Phase13Samples.CurrentActivityXml),
            (_, "AST,ACTIVITY_LOG,7") => "AST,ACTIVITY_LOG,10/18/2026 14:05:09,0x1A2/0/1001,Talkgroup Voice Channel Grant,Tid:1001,Uid:4321\r",
            var (reply, _) => reply,
        };
        return t;
    }

    private async Task ConnectAsync()
    {
        _vm.UseNetwork = true;
        _vm.Host = "192.0.2.10";
        await _vm.ConnectCommand.ExecuteAsync(null);
        Assert.True(_vm.IsConnected, _vm.Status);
        await Wait.UntilAsync(() => _vm.IsOnline && _vm.ChannelName == "Engine 1", "the status card to show the scanner");
    }

    private string[] Sent(string prefix) => _fake.ControlCommands.Where(c => c.StartsWith(prefix)).ToArray();

    [Fact]
    public async Task Connect_fills_the_card_logs_hits_and_remembers_the_connection()
    {
        await ConnectAsync();
        Assert.Equal("Connected", _vm.ConnectionText);
        Assert.Equal("SDS200  Version 1.23.04", _vm.Model);
        Assert.Equal("Calcasieu", _vm.SystemName);
        Assert.Equal("154.4150MHz", _vm.FrequencyText);
        Assert.Equal("Fire Dispatch", _vm.ServiceType);
        Assert.Contains("System HOLD", _vm.HoldText);

        var saved = new SettingsStore(_dir).Load().Connection;
        Assert.True(saved.UseNetwork);
        Assert.Equal("192.0.2.10", saved.Host);

        _fake.Mute = "Unmute";
        await Wait.UntilAsync(() => _vm.IsReceiving, "RX on the card");
        await Task.Delay(300);
        _fake.Mute = "Mute";
        await Wait.UntilAsync(() => { lock (_uiLock) return _vm.Hits.Count > 0; }, "the hit in Recent hits");
        var row = _vm.Hits[0];
        Assert.Equal("Engine 1", row.Channel);
        Assert.Equal("154.4150MHz", row.FrequencyText);
        Assert.False(row.HasRecording);

        await _vm.DisconnectCommand.ExecuteAsync(null);
        Assert.False(_vm.IsConnected);
        Assert.Equal("Not connected", _vm.ConnectionText);
        Assert.Equal("", _vm.ChannelName);
    }

    [Fact]
    public async Task Controls_go_through_station_commands_and_whole_department_avoid_asks_first()
    {
        await ConnectAsync();

        // The sample GSI has the channel held, so the button releases it: the same HLD again (an
        // on/off switch on the radio), NOT JPM, which leaves holds on (Jim's SDS200, 2026-11-29).
        Assert.Equal("Release channel", _vm.HoldButtonText);
        await _vm.HoldOrReleaseCommand.ExecuteAsync(null);
        Assert.Contains("HLD,CFREQ,301,\r", _fake.ControlCommands);   // this fake's channel index
        Assert.Empty(Sent("JPM,SCN_MODE"));

        _vm.LevelDepartment = true;
        Assert.Equal("Hold department", _vm.HoldButtonText);
        await _vm.HoldOrReleaseCommand.ExecuteAsync(null);
        Assert.Contains("HLD,DEPT,286,283\r", _fake.ControlCommands);

        await _vm.AvoidCommand.ExecuteAsync(null);
        Assert.True(_vm.HasPendingConfirm);
        Assert.Empty(Sent("AVD"));                       // nothing sent until confirmed
        _vm.CancelPendingCommand.Execute(null);
        Assert.False(_vm.HasPendingConfirm);
        Assert.Empty(Sent("AVD"));

        await _vm.AvoidCommand.ExecuteAsync(null);
        await _vm.ConfirmPendingCommand.ExecuteAsync(null);
        Assert.Contains("AVD,DEPT,286,,2\r", _fake.ControlCommands);   // 2 = temporary
        Assert.Contains("Temporarily avoiding", _vm.Status);

        _vm.LevelChannel = true;
        await _vm.AvoidCommand.ExecuteAsync(null);       // a channel avoid needs no confirmation
        Assert.False(_vm.HasPendingConfirm);
        Assert.Contains("AVD,CFREQ,301,,2\r", _fake.ControlCommands);

        await _vm.NextCommand.ExecuteAsync(null);
        Assert.Single(Sent("NXT,CFREQ,301"));
        await _vm.KeyCommand.ExecuteAsync("Menu");
        await _vm.KeyCommand.ExecuteAsync("KnobLeft");
        Assert.Contains("KEY,M,P\r", _fake.ControlCommands);
        Assert.Contains("KEY,<,P\r", _fake.ControlCommands);
        Assert.Equal("Pressed KnobLeft.", _vm.Status);
    }

    [Fact]
    public async Task Commands_before_connecting_report_it_in_plain_words()
    {
        await _vm.ResumeScanCommand.ExecuteAsync(null);
        Assert.Contains("Not connected", _vm.Status);

        _vm.UseNetwork = true;
        _vm.Host = "";
        await _vm.ConnectCommand.ExecuteAsync(null);
        Assert.False(_vm.IsConnected);
        Assert.Contains("IP address", _vm.Status);
    }

    [Fact]
    public async Task Waterfall_reads_band_edges_and_draws_pushed_lines()
    {
        await ConnectAsync();
        await Wait.UntilAsync(() => _app.Live.Scanner?.Client is not null, "the scanner client");

        await _vm.Waterfall.EnterWaterfallCommand.ExecuteAsync(null);
        Assert.Contains("JPM,WF_MODE", string.Join("", _fake.ControlCommands));
        Assert.Equal("153.9750 MHz", _vm.Waterfall.LowerLabel);
        Assert.Equal("154.4150 MHz", _vm.Waterfall.CenterLabel);
        Assert.Equal("154.8550 MHz", _vm.Waterfall.UpperLabel);
        Assert.StartsWith("Waterfall mode.", _vm.Waterfall.StatusText);

        await _vm.Waterfall.TogglePushCommand.ExecuteAsync(null);
        Assert.True(_vm.Waterfall.IsPushing);
        await Wait.UntilAsync(() => _vm.Waterfall.Buffer.Count > 0, "an FFT line in the waterfall buffer");
        Assert.Equal(240, _vm.Waterfall.Buffer.Snapshot()[0].Length);

        await _vm.Waterfall.TogglePushCommand.ExecuteAsync(null);
        Assert.False(_vm.Waterfall.IsPushing);
        Assert.Contains("PWF,1,0\r", _fake.ControlCommands);
    }

    [Fact]
    public async Task Waterfall_buffer_keeps_the_newest_lines_up_to_its_capacity()
    {
        var b = new WaterfallBuffer(capacity: 3);
        var changes = 0;
        b.Changed += () => changes++;
        for (var i = 0; i < 5; i++) b.Add([i, i]);
        Assert.Equal(3, b.Count);
        Assert.Equal(new[] { 4, 3, 2 }, b.Snapshot().Select(r => r[0]));
        Assert.Equal(5, changes);
        b.Clear();
        Assert.Equal(0, b.Count);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Site_analysis_shows_current_activity_rows_and_activity_log_lines()
    {
        await ConnectAsync();
        await Wait.UntilAsync(() => _app.Live.Scanner?.Client is not null, "the scanner client");

        await _vm.Analysis.StartCommand.ExecuteAsync(null);
        Assert.Contains("site index", _vm.Analysis.StatusText);   // no site typed yet

        _vm.Analysis.SiteIndex = "7";
        await _vm.Analysis.StartCommand.ExecuteAsync(null);
        await Wait.UntilAsync(() => { lock (_uiLock) return _vm.Analysis.Rows.Count == 4; }, "four Current Activity rows");
        var cc = _vm.Analysis.Rows[0];
        Assert.Equal("1", cc.Lcn);
        Assert.Equal("Control Channel", cc.Type);
        Assert.True(cc.Highlight);
        Assert.Contains(_vm.Analysis.Rows, r => r.Tgid == "16" && r.Unit == "32" && r.Modulation == "Analog");
        Assert.True(_vm.Analysis.CanPause);

        await _vm.Analysis.TogglePauseCommand.ExecuteAsync(null);
        Assert.True(_vm.Analysis.IsPaused);
        Assert.Contains("APR,CURRENT_ACTIVITY\r", _fake.ControlCommands);

        _vm.Analysis.SelectedMode = _vm.Analysis.Modes.Single(m => m.Name == "Activity Log");
        Assert.True(_vm.Analysis.ShowsLog);
        await _vm.Analysis.StartCommand.ExecuteAsync(null);
        await Wait.UntilAsync(() => { lock (_uiLock) return _vm.Analysis.LogLines.Count > 0; }, "an activity-log line");
        Assert.Contains("Talkgroup Voice Channel Grant", _vm.Analysis.LogLines[0]);
        Assert.Contains("Tid:1001", _vm.Analysis.LogLines[0]);

        _vm.Analysis.SelectedMode = _vm.Analysis.Modes.Single(m => m.Name == "LCN Finder");
        Assert.False(_vm.Analysis.CanPause);              // APR doesn't list LCN_FINDER
    }

    [Fact]
    public async Task A_replaced_live_session_is_resubscribed()
    {
        await ConnectAsync();
        await _app.ReloadLiveSessionAsync();
        Assert.False(_vm.IsConnected);
        Assert.Contains("restarted", _vm.Status);

        await ConnectAsync();                             // events from the NEW session reach the card
        _fake.Mute = "Unmute";
        // Keep transmitting until the card has SEEN it. A bare fixed delay raced the 100 ms status poll and
        // failed on a slow macOS CI runner (2026-12-12) — standard QA.md: wait for the observed state.
        await Wait.UntilAsync(() => _vm.IsReceiving, "RX on the card from the new session");
        _fake.Mute = "Mute";
        await Wait.UntilAsync(() => { lock (_uiLock) return _vm.Hits.Count > 0; }, "a hit from the new session");
    }

    [Fact]
    public async Task Rig_link_settings_persist_and_a_failed_tune_is_reported_not_thrown()
    {
        // A port nothing listens on: bind, note the port, close.
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();

        _vm.Rig.Host = "127.0.0.1";
        _vm.Rig.PortText = "not a port";
        await _vm.Rig.ToggleEnabledCommand.ExecuteAsync(null);
        Assert.False(_vm.Rig.IsEnabled);
        Assert.Contains("1 to 65535", _vm.Rig.LastResult);

        _vm.Rig.PortText = port.ToString();
        await _vm.Rig.ToggleEnabledCommand.ExecuteAsync(null);
        Assert.True(_vm.Rig.IsEnabled);
        Assert.NotNull(_app.Live.RigLink);
        _vm.Rig.ToggleFollowCommand.Execute(null);
        Assert.True(_app.Live.RigLink!.FollowScanner);

        var saved = new SettingsStore(_dir).Load().RigLink;
        Assert.Equal(port, saved.Port);
        Assert.True(saved.FollowScanner);

        var hit = new Hit(DateTime.Now.AddSeconds(-3), DateTime.Now, "", "Sys", "Dept", "Engine 1", "154.4150MHz", "", "");
        await _vm.TuneRigCommand.ExecuteAsync(new LiveHitRow(hit));
        await Wait.UntilAsync(() => _vm.Rig.LastResult.Contains("Couldn't tune"), "the failed tune in Last result");

        await _vm.Rig.ToggleEnabledCommand.ExecuteAsync(null);
        Assert.False(_vm.Rig.IsEnabled);
        Assert.Null(_app.Live.RigLink);
    }

    [Fact]
    public void Audio_choices_are_remembered()
    {
        _vm.Audio.Volume = 0.5;
        _vm.Audio.IsMuted = true;
        _vm.Audio.ToggleRecordCommand.Execute(null);

        var audio = new SettingsStore(_dir).Load().Audio;
        Assert.Equal(0.5, audio.Volume);
        Assert.True(audio.Muted);
        Assert.True(audio.RecordingEnabled);
        Assert.Equal("50%", _vm.Audio.VolumeText);

        // A new view-model (next app start) picks them up again.
        var again = new LiveViewModel(_app, a => a());
        Assert.Equal(0.5, again.Audio.Volume);
        Assert.True(again.Audio.IsMuted);
        Assert.True(again.Audio.RecordEach);
    }

    [Fact]
    public void Hit_rows_format_their_columns()
    {
        var start = new DateTime(2026, 10, 18, 14, 5, 9);
        var row = new LiveHitRow(new Hit(start, start.AddSeconds(4.4), "", "Sys", "Fire", "Engine 1", "154.4150MHz", "1001", "") { UnitId = 4321 });
        Assert.Equal("14:05:09", row.Time);
        Assert.Equal("TGID 1001", row.FrequencyText);
        Assert.Equal("4s", row.DurationText);
        Assert.Equal("Unit 4321", row.UnitText);
        Assert.False(row.HasTranscript);
        row.RecordingPath = "/rec/a.wav";
        row.Transcript = "Engine 1 responding";
        Assert.True(row.HasRecording);
        Assert.True(row.HasTranscript);
    }
}
