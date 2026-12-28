using System.Net;
using System.Net.WebSockets;
using System.Text;

using Microsoft.Extensions.Logging;

using SdsStudio.Desktop;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Protocol;
using SdsStudio.Protocol.Audio;
using SdsStudio.Server;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Settings;
using SdsStudio.Services.Station;
using SdsStudio.Tests.Audio;
using SdsStudio.Tests.Protocol;

namespace SdsStudio.Tests.Station;

/// <summary>
/// SDS Studio using a scanner through a station server: a scripted scanner behind a real station (Kestrel on
/// loopback), and at the other end the real <see cref="ScannerClient"/>, audio player and Live tab.
/// </summary>
[Collection(SerialIoCollection.Name)]
public sealed class StationRelayTests : IAsyncLifetime
{
    private const string Token = "test-token-0123456789";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sdsrelay_" + Guid.NewGuid().ToString("N"));
    private readonly FakeScanner _fake = new("Engine 1", "301");
    private readonly FakeScanner _usb = new("Engine 2", "302", "SDS100");
    private readonly FakeScannerAudioServer _radio = new()
    {
        Packets = FakeScannerAudioServer.MakePackets(3000, level: 1000), PacketInterval = TimeSpan.FromMilliseconds(20),
    };
    private volatile bool _down;
    private StationHost _host = null!;
    private StationServer _server = null!;
    private Uri _base = null!;

    public async Task InitializeAsync() => await ServeAsync();

    private async Task ServeAsync(bool both = false, int maxRelays = 8)
    {
        if (_server is not null) await _server.DisposeAsync();
        var fakes = new Dictionary<string, FakeScanner> { ["shack"] = _fake, ["usb"] = _usb };
        var options = StationHostTests.FastOptions(fakes) with
        {
            MaxRelays = maxRelays,
            TransportFactory = c => _down ? throw new IOException("unplugged") : NewTransport(fakes[c.Id]),
            AudioLinger = TimeSpan.FromMilliseconds(100),
            AudioOptionsFactory = _ => new ScannerAudioPlayerOptions { Stream = _radio.Options(), EnableOutput = false },
        };
        List<ScannerConfig> configs = [StationHostTests.Udp("shack", "Shack SDS200")];
        if (both) configs.Add(new ScannerConfig { Id = "usb", Serial = "/dev/ttyACM0", PollIntervalMs = 100 });
        _host = new StationHost(configs, options);
        _server = StationServer.Create(new ServerOptions { Port = 0, Bind = "127.0.0.1", Token = Token }, _host, l => l.ClearProviders());
        await _server.StartAsync();
        _base = new Uri(_server.Urls.Single());
        await Wait.UntilAsync(() => _host.Snapshots().All(s => s.Status == ScannerStatus.Connected), "the station to reach its scanners");
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        await _radio.DisposeAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch (IOException) { /* best effort */ }
    }

    private static FakeTransport NewTransport(FakeScanner f)
    {
        var t = f.NewTransport();
        var inner = t.Responder;
        t.Responder = cmd => (inner(cmd), cmd) switch
        {
            (_, "PWF,1,1") => Phase13Samples.FftLine("PWF"),
            (_, "GST") => Phase13Samples.Gst(),
            (_, "AST,CURRENT_ACTIVITY,7") => null,      // never answers: the timeout case
            var (reply, _) => reply,
        };
        return t;
    }

    private StationLink Link(string id = "shack", string token = Token) => new(_base, token, id, "Shack");
    private async Task<ScannerClient> ConnectAsync(string id = "shack")
    {
        var c = new ScannerClient(new StationScannerTransport(Link(id)));
        await c.OpenAsync();
        return c;
    }

    private int Sent(string command) => _fake.Commands.Count(c => c == command + "\r");

    // ---- the relay --------------------------------------------------------------------------

    [Fact]
    public async Task Replies_come_back_exactly_as_the_scanner_sent_them()
    {
        await using var c = await ConnectAsync();
        Assert.Equal("MDL,SDS200", (await c.SendAsync("MDL")).Raw);
        Assert.Equal("HLD,OK", (await c.SendAsync("HLD,DEPT,286,283")).Raw);
        Assert.Contains("HLD,DEPT,286,283\r", _fake.Commands);
        Assert.StartsWith("GST,", (await c.SendAsync("GST")).Raw);
    }

    [Fact]
    public async Task Status_requests_are_answered_from_the_stations_own_polling()
    {
        await using var c = await ConnectAsync();
        await Wait.UntilAsync(() => Sent("GSI") > 2, "the station to poll");
        var before = Sent("GSI");
        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 50; i++)
            Assert.Contains("Engine 1", (await c.SendAsync("GSI")).Raw);
        // Without sharing there would be 50 more; the station itself polls every 100 ms.
        Assert.InRange(Sent("GSI") - before, 0, (int)(timer.ElapsedMilliseconds / 100) + 10);
    }

    [Theory]
    [InlineData("MNU,TOP")]                       // the menus
    [InlineData("URC,1")]                         // recording on the card
    [InlineData("AST,RAW_DATA_OUTPUT,1")]         // binary, would garble everyone's replies
    [InlineData("AST, raw_data_output ,1")]
    [InlineData("mdl")]
    [InlineData("MDL\rMNU,TOP")]                  // a second command smuggled in
    [InlineData("MDL\nMNU")]
    [InlineData("KEY,é,P")]
    [InlineData("")]
    public void Commands_SDS_Studio_does_not_use_are_refused(string command) => Assert.False(StationRelay.IsAllowed(command));

    [Fact]
    public void Commands_SDS_Studio_uses_are_allowed_up_to_the_length_limit()
    {
        foreach (var code in StationRelay.AllowedCommands) Assert.True(StationRelay.IsAllowed(code));
        Assert.True(StationRelay.IsAllowed("AST,CURRENT_ACTIVITY,7"));
        Assert.True(StationRelay.IsAllowed("KEY," + new string('1', StationRelay.MaxCommandLength - 4)));
        Assert.False(StationRelay.IsAllowed("KEY," + new string('1', StationRelay.MaxCommandLength - 3)));
    }

    [Fact]
    public async Task A_refused_command_never_reaches_the_scanner_and_the_connection_lives_on()
    {
        await using var c = await ConnectAsync();
        Assert.Equal("ERR", (await c.SendAsync("MNU,TOP")).Raw);   // what the scanner says to a command it doesn't know
        Assert.DoesNotContain(_fake.Commands, x => x.StartsWith("MNU"));
        Assert.Equal("MDL,SDS200", (await c.SendAsync("MDL")).Raw);
    }

    [Fact]
    public async Task A_command_the_scanner_ignores_times_out_without_ending_the_connection()
    {
        await using var c = await ConnectAsync();
        await Assert.ThrowsAsync<TimeoutException>(() => c.SendAsync("AST,CURRENT_ACTIVITY,7", TimeSpan.FromMilliseconds(300)));
        Assert.Equal("MDL,SDS200", (await c.SendAsync("MDL", TimeSpan.FromSeconds(10))).Raw);
    }

    [Fact]
    public async Task Waterfall_lines_go_only_to_watchers_and_the_last_one_leaving_stops_it()
    {
        var a = await ConnectAsync();
        var b = await ConnectAsync();
        await using var idle = await ConnectAsync();
        int linesA = 0, linesB = 0, linesIdle = 0;
        a.WaterfallFftPushed += _ => Interlocked.Increment(ref linesA);
        b.WaterfallFftPushed += _ => Interlocked.Increment(ref linesB);
        idle.WaterfallFftPushed += _ => Interlocked.Increment(ref linesIdle);
        await a.SendAsync("PWF,1,1");
        await b.SendAsync("PWF,1,1");
        var (startA, startB) = (Volatile.Read(ref linesA), Volatile.Read(ref linesB));

        _fake.Current.Push(Phase13Samples.FftLine("PWF"));
        await Wait.UntilAsync(() => Volatile.Read(ref linesA) > startA && Volatile.Read(ref linesB) > startB, "both watchers to get the line");
        Assert.Equal(0, Volatile.Read(ref linesIdle));

        await a.SendAsync("PWF,1,0");                     // b still watches
        Assert.Equal(0, Sent("PWF,1,0"));
        await b.DisposeAsync();                           // gone without saying stop
        await Wait.UntilAsync(() => Sent("PWF,1,0") == 1, "the station to stop the waterfall");
        await a.DisposeAsync();
    }

    [Fact]
    public async Task Losing_the_scanner_or_the_station_is_reported_with_the_reason()
    {
        await using var c = await ConnectAsync();
        var faults = new System.Collections.Concurrent.ConcurrentQueue<string>();
        c.Faulted += ex => faults.Enqueue(ex.Message);
        _down = true;
        _fake.Current.RaiseFault(new IOException("cable"));
        await Wait.UntilAsync(() => faults.Any(f => f.Contains("lost contact with Shack SDS200")), "the reason to arrive");

        await using var late = await ConnectAsync();      // the station answers, but has no scanner to offer
        var reason = new TaskCompletionSource<string>();
        late.Faulted += ex => reason.TrySetResult(ex.Message);
        _ = late.SendAsync("MDL").ContinueWith(t => t.Exception, TaskScheduler.Default);
        Assert.Contains("isn't connected to Shack SDS200", await reason.Task.WaitAsync(TimeSpan.FromSeconds(10)));

        faults.Clear();
        await _server.StopAsync();
        await Wait.UntilAsync(() => !faults.IsEmpty, "the station's end to be noticed");
    }

    // ---- getting in -------------------------------------------------------------------------

    [Fact]
    public async Task Wrong_token_unknown_scanner_too_many_and_no_station_each_say_so()
    {
        await ServeAsync(maxRelays: 1);
        async Task<string> Refusal(StationLink link) =>
            (await Assert.ThrowsAsync<StationException>(() => new StationScannerTransport(link).OpenAsync())).Message;

        Assert.Contains("access token", await Refusal(Link(token: "wrong")));
        Assert.Contains("doesn't have that scanner", await Refusal(Link("nope")));
        Assert.Contains("access token", (await Assert.ThrowsAsync<StationException>(() => Link(token: "wrong").ListScannersAsync())).Message);
        Assert.Contains("no sound", (await Assert.ThrowsAsync<StationException>(() => new StationAudioStream(Link("nope")).StartAsync())).Message);

        var first = await ConnectAsync();
        Assert.Contains("Too many", await Refusal(Link()));
        await first.DisposeAsync();
        await Wait.UntilAsync(() => { using var r = _host.Find("shack")!.TryOpenRelay(); return r is not null; }, "the place to be free again");

        await _server.StopAsync();
        Assert.Contains("No station answered", await Refusal(Link()));
        Assert.Contains("No station answered", (await Assert.ThrowsAsync<StationException>(() => Link().ListScannersAsync())).Message);
        Assert.DoesNotContain(Token, Link().ToString());
    }

    [Theory]
    [InlineData("192.168.1.40", "http://192.168.1.40:8536/")]
    [InlineData(" raspberrypi.local:9000 ", "http://raspberrypi.local:9000/")]
    [InlineData("http://192.168.1.40:80", "http://192.168.1.40/")]
    [InlineData("https://pi:8536/?token=abc", "https://pi:8536/")]
    [InlineData("[fe80::1]", "http://[fe80::1]:8536/")]
    [InlineData("", null)]
    [InlineData("my pi", null)]
    [InlineData("ftp://pi", null)]
    [InlineData("http://user:pw@pi", null)]
    public void Station_address_as_people_type_it(string typed, string? expected) =>
        Assert.Equal(expected, StationLink.ParseAddress(typed)?.AbsoluteUri);

    [Fact]
    public async Task Works_with_the_certificate_a_station_makes_for_itself()
    {
        await _server.DisposeAsync();
        var fakes = new Dictionary<string, FakeScanner> { ["shack"] = _fake };
        _host = new StationHost([StationHostTests.Udp("shack")], StationHostTests.FastOptions(fakes));
        _server = StationServer.Create(new ServerOptions { Port = 0, Bind = "127.0.0.1", Token = Token, Https = true }, _host, l => l.ClearProviders());
        await _server.StartAsync();
        _base = new Uri(_server.Urls.Single());
        Assert.Equal("https", _base.Scheme);
        await Wait.UntilAsync(() => _host.Snapshots()[0].Status == ScannerStatus.Connected, "the scanner");
        Assert.Single(await Link().ListScannersAsync());
        await using var c = await ConnectAsync();
        Assert.Equal("MDL,SDS200", (await c.SendAsync("MDL")).Raw);
    }

    // ---- sound ------------------------------------------------------------------------------

    [Fact]
    public async Task Sound_arrives_through_the_station_and_is_released_afterwards()
    {
        await using var s = new StationAudioStream(Link());
        var frame = new TaskCompletionSource<AudioFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        s.FrameReceived += f => frame.TrySetResult(f);
        await s.StartAsync();
        var got = await frame.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(8000, got.SampleRate);
        Assert.All(got.Samples, x => Assert.Equal(G711.MuLawToLinear(G711.LinearToMuLaw(1000)), x));
        await s.StopAsync();
        await s.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        await Wait.UntilAsync(() => _radio.Count("TEARDOWN") == 1, "the station to let go of the scanner's audio");
    }

    // ---- the Live tab -----------------------------------------------------------------------

    private (LiveViewModel Vm, AppServices App, SettingsStore Store) NewLiveTab()
    {
        var store = new SettingsStore(_dir);
        store.Update(s => s with { Activity = new ActivitySettings { DatabasePath = Path.Combine(_dir, "activity.db") } });
        var app = new AppServices(store, new StationHostOptions { ReconnectInitialDelay = TimeSpan.FromMilliseconds(50) });
        var ui = new object();
        var vm = new LiveViewModel(app, a => { lock (ui) a(); }) { UseStation = true, StationAddress = _base.ToString(), StationToken = Token };
        return (vm, app, store);
    }

    [Fact]
    public async Task Live_tab_connects_controls_listens_and_remembers_the_station()
    {
        var (vm, app, store) = NewLiveTab();
        await using var _ = app;
        await vm.ConnectCommand.ExecuteAsync(null);
        Assert.True(vm.IsConnected, vm.Status);
        await Wait.UntilAsync(() => vm.IsOnline && vm.ChannelName == "Engine 1", "the status card");
        Assert.False(vm.HasStationChoice);

        vm.LevelDepartment = true;
        await vm.HoldOrReleaseCommand.ExecuteAsync(null);
        Assert.Equal(1, Sent("HLD,DEPT,286,283"));

        var saved = store.Load().Connection;
        Assert.True(saved.UseStation);
        Assert.Equal("shack", saved.StationScannerId);
        Assert.Equal(Token, store.LoadSecrets().StationToken);
        Assert.DoesNotContain(Directory.GetFiles(_dir, "settings*.json"), f => File.ReadAllText(f).Contains(Token));

        Assert.True(vm.Audio.ViaStation);
        Assert.True(vm.Audio.IsAvailable);
        await vm.DisconnectCommand.ExecuteAsync(null);
        Assert.False(vm.Audio.ViaStation);
        Assert.Null(app.Live.Station);
    }

    [Fact]
    public async Task Live_tab_asks_which_scanner_when_there_are_several()
    {
        await ServeAsync(both: true);
        var (vm, app, _) = NewLiveTab();
        await using var __ = app;
        await vm.ConnectCommand.ExecuteAsync(null);
        Assert.False(vm.IsConnected);
        Assert.True(vm.HasStationChoice);
        Assert.Contains("Pick one", vm.Status);

        vm.SelectedStationScanner = vm.StationScanners.Single(s => s.Id == "usb");
        await vm.ConnectCommand.ExecuteAsync(null);
        await Wait.UntilAsync(() => vm.IsOnline && vm.ChannelName == "Engine 2", "the second scanner");
        Assert.False(vm.Audio.IsAvailable);                // on USB: the station has no sound for it
        await vm.DisconnectCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task Live_tab_explains_what_is_missing_or_wrong()
    {
        var (vm, app, store) = NewLiveTab();
        await using var _ = app;
        vm.StationAddress = " ";
        await vm.ConnectCommand.ExecuteAsync(null);
        Assert.Contains("address", vm.Status);
        vm.StationAddress = _base.ToString();
        vm.StationToken = "";
        await vm.ConnectCommand.ExecuteAsync(null);
        Assert.Contains("access token", vm.Status);
        vm.StationToken = "wrong";
        await vm.ConnectCommand.ExecuteAsync(null);
        Assert.Contains("didn't accept the access token", vm.Status);
        Assert.False(vm.IsConnected);
        Assert.Null(store.LoadSecrets().StationToken);     // a rejected token isn't kept
    }

    [Fact]
    public void Exactly_one_way_to_connect_is_chosen()
    {
        var vm = new LiveViewModel();
        Assert.True(vm.UseSerial);
        vm.UseStation = true;
        Assert.False(vm.UseSerial);
        vm.UseNetwork = true;
        Assert.False(vm.UseStation);
        vm.UseSerial = true;
        Assert.False(vm.UseNetwork);
    }
}
