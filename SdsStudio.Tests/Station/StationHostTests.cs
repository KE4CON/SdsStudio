using System.Collections.Concurrent;

using SdsStudio.Protocol;
using SdsStudio.Services;
using SdsStudio.Services.Station;
using SdsStudio.Tests.Protocol;

namespace SdsStudio.Tests.Station;

/// <summary>
/// A scripted SDS scanner behind <see cref="FakeTransport"/>: answers MDL/VER/GSI, OKs everything
/// else, and records every command (thread-safe) so tests can assert exact wire strings.
/// </summary>
internal sealed class FakeScanner
{
    private readonly string _model;
    public FakeScanner(string channel = "DeQuincy Fire Department", string index = "290", string model = "SDS200")
    {
        Channel = channel;
        Index = index;
        _model = model;
    }

    public volatile string Channel;
    public volatile string Index;
    public volatile string Mute = "Mute";
    /// <summary>Replaces the whole GSI XML when set (e.g. a search-mode document).</summary>
    public volatile string? GsiOverride;
    public ConcurrentQueue<string> Commands { get; } = new();
    public List<FakeTransport> Transports { get; } = new();
    public FakeTransport Current => Transports[^1];

    /// <summary>Commands other than the polling/identity ones (MDL, VER, GSI).</summary>
    public string[] ControlCommands => Commands.Where(c => !c.StartsWith("GSI") && !c.StartsWith("MDL") && !c.StartsWith("VER")).ToArray();

    public FakeTransport NewTransport()
    {
        var t = new FakeTransport { Responder = Respond };
        lock (Transports) Transports.Add(t);
        return t;
    }

    private string? Respond(string cmd)
    {
        Commands.Enqueue(cmd + "\r");
        return cmd switch
        {
            "MDL" => $"MDL,{_model}\r",
            "VER" => "VER,Version 1.23.04\r",
            "GSI" => "GSI,<XML>,\r" + (GsiOverride ?? Samples.Gsi(Mute, Channel, Index)),
            _ => cmd[..3] + ",OK\r",
        };
    }
}

internal sealed class FakeSink : IHitSink
{
    public ConcurrentQueue<Hit> Hits { get; } = new();
    public void OnHitEnded(Hit hit) => Hits.Enqueue(hit);
}

internal sealed class ThrowingSink : IHitSink
{
    public int Calls;
    public void OnHitEnded(Hit hit) { Interlocked.Increment(ref Calls); throw new IOException("disk full"); }
}

[Collection(SerialIoCollection.Name)]
public class StationHostTests
{
    internal static StationHostOptions FastOptions(Dictionary<string, FakeScanner> fakes) => new()
    {
        ReconnectInitialDelay = TimeSpan.FromMilliseconds(50),
        ReconnectMaxDelay = TimeSpan.FromMilliseconds(200),
        CommandTimeout = TimeSpan.FromSeconds(5),
        MinimumHitDuration = TimeSpan.Zero,
        TransportFactory = c => fakes[c.Id].NewTransport(),
    };

    internal static ScannerConfig Udp(string id, string name = "") => new() { Id = id, Name = name, Udp = "192.0.2.10", PollIntervalMs = 100 };

    [Fact]
    public async Task Tracks_several_scanners_independently()
    {
        var fakes = new Dictionary<string, FakeScanner>
        {
            ["shack"] = new("DeQuincy Fire Department", "290", "SDS200"),
            ["mobile"] = new("Engine 1", "291", "SDS100"),
        };
        await using var host = new StationHost([Udp("shack", "Shack SDS200"), new ScannerConfig { Id = "mobile", Serial = "/dev/ttyACM0", PollIntervalMs = 100 }],
            FastOptions(fakes));
        var changes = new ConcurrentQueue<ScannerSnapshot>();
        host.StateChanged += changes.Enqueue;
        host.Start();

        await Wait.UntilAsync(() => host.Snapshots().All(s => s.Status == ScannerStatus.Connected), "both scanners connected");
        var shack = host.Find("shack")!.Snapshot;
        var mobile = host.Find("MOBILE")!.Snapshot;  // ids are case-insensitive
        Assert.Equal("Shack SDS200", shack.Name);
        Assert.Equal("SDS200", shack.Model);
        Assert.Equal("Version 1.23.04", shack.Firmware);
        Assert.Equal("DeQuincy Fire Department", shack.Channel);
        Assert.Equal("Calcasieu", shack.System);
        Assert.Equal("154.4150MHz", shack.Frequency);
        Assert.True(shack.SystemHold);
        Assert.Equal(3, shack.Signal);
        Assert.Equal("mobile", mobile.Name);                 // name defaults to id
        Assert.Equal("Serial /dev/ttyACM0", mobile.Connection);
        Assert.Equal("SDS100", mobile.Model);
        Assert.Equal("Engine 1", mobile.Channel);
        Assert.Null(shack.LastError);
        Assert.Contains(changes, c => c.Id == "shack");
        Assert.Contains(changes, c => c.Id == "mobile");

        await host.StopAsync();
        Assert.All(host.Snapshots(), s => Assert.Equal(ScannerStatus.Stopped, s.Status));
        Assert.All(host.Snapshots(), s => Assert.Equal("", s.Channel));
        Assert.All(fakes.Values, f => Assert.False(f.Current.IsOpen));   // connections closed on stop
    }

    [Fact]
    public async Task Reconnects_after_transport_fault()
    {
        var fakes = new Dictionary<string, FakeScanner> { ["a"] = new() };
        await using var host = new StationHost([Udp("a")], FastOptions(fakes));
        host.Start();
        var scanner = host.Find("a")!;
        await Wait.UntilAsync(() => scanner.Snapshot.Status == ScannerStatus.Connected, "first connection");

        var first = fakes["a"].Current;
        first.RaiseFault(new IOException("cable pulled"));

        await Wait.UntilAsync(() => scanner.ConnectAttempts >= 2 && scanner.Snapshot.Status == ScannerStatus.Connected, "reconnected on a new transport");
        Assert.False(first.IsOpen);
        Assert.NotSame(first, fakes["a"].Current);
        Assert.Equal("DeQuincy Fire Department", scanner.Snapshot.Channel);
    }

    [Fact]
    public async Task Helper_processor_port_reports_the_front_port_and_never_polls()
    {
        // The SDS200's back USB port: bare "SDS100-SUB" replies, nothing for GSI (seen 2026-11-08).
        var commands = new ConcurrentQueue<string>();
        var options = FastOptions(new()) with
        {
            TransportFactory = _ => new FakeTransport
            {
                Responder = cmd => { commands.Enqueue(cmd); return cmd == "MDL" ? "SDS100-SUB\rSDS100-SUB\r" : null; },
            },
        };
        await using var host = new StationHost([Udp("a")], options);
        host.Start();
        var scanner = host.Find("a")!;

        await Wait.UntilAsync(() => scanner.ConnectAttempts >= 2, "a second attempt after the wrong-port reply");
        Assert.Contains("FRONT USB port", scanner.Snapshot.LastError);
        Assert.NotEqual(ScannerStatus.Connected, scanner.Snapshot.Status);
        Assert.DoesNotContain(commands, c => c.StartsWith("GSI"));
    }

    [Fact]
    public async Task Reports_and_retries_when_the_transport_cannot_open()
    {
        var attempts = 0;
        var fake = new FakeScanner();
        var options = FastOptions(new()) with
        {
            TransportFactory = _ => Interlocked.Increment(ref attempts) <= 2 ? throw new UnauthorizedAccessException("port busy") : fake.NewTransport(),
        };
        await using var host = new StationHost([Udp("a")], options);
        var errors = new ConcurrentQueue<string>();
        host.StateChanged += s => { if (s.LastError is { } e) errors.Enqueue(e); };
        host.Start();

        await Wait.UntilAsync(() => host.Find("a")!.Snapshot.Status == ScannerStatus.Connected, "connected on third attempt");
        Assert.Contains(errors, e => e.Contains("port busy"));
        Assert.Null(host.Find("a")!.Snapshot.LastError);   // cleared once healthy
    }

    [Fact]
    public async Task Commands_produce_exact_wire_strings()
    {
        var fakes = new Dictionary<string, FakeScanner> { ["a"] = new() };
        await using var host = new StationHost([Udp("a")], FastOptions(fakes));
        host.Start();
        await Wait.UntilAsync(() => host.Find("a")!.LastInfo is not null, "first GSI");

        var results = new List<CommandResult>
        {
            await host.ExecuteAsync("a", new StationCommand { Action = "hold" }),
            await host.ExecuteAsync("a", new StationCommand { Action = "hold", Level = "department" }),
            await host.ExecuteAsync("a", new StationCommand { Action = "hold", Level = "system" }),
            await host.ExecuteAsync("a", new StationCommand { Action = "avoid" }),
            await host.ExecuteAsync("a", new StationCommand { Action = "avoid", Level = "department", Permanent = true }),
            await host.ExecuteAsync("a", new StationCommand { Action = "unavoid" }),
            await host.ExecuteAsync("a", new StationCommand { Action = "next" }),
            await host.ExecuteAsync("a", new StationCommand { Action = "previous", Level = "Department" }),
            await host.ExecuteAsync("a", new StationCommand { Action = "SCAN" }),
            await host.ExecuteAsync("a", new StationCommand { Action = "key", Key = "knobpush", Mode = "long" }),
            await host.ExecuteAsync("a", new StationCommand { Action = "jump", FavoritesTag = 1, SystemTag = 2, ChannelTag = 30 }),
        };

        Assert.All(results, r => Assert.True(r.Ok, r.Message));
        Assert.Equal(new[]
        {
            "HLD,CFREQ,290,\r", "HLD,DEPT,286,283\r", "HLD,SYS,283,\r",
            "AVD,CFREQ,290,,2\r", "AVD,DEPT,286,,1\r", "AVD,CFREQ,290,,3\r",
            "NXT,CFREQ,290,,1\r", "PRV,DEPT,286,283,1\r",
            // scan: the sample GSI has the channel and system held, so both are released first.
            "HLD,CFREQ,290,\r", "HLD,SYS,283,\r", "JPM,SCN_MODE,4294967295\r", "KEY,^,L\r", "JNT,1,2,30\r",
        }, fakes["a"].ControlCommands);
        Assert.Equal("Holding channel 'DeQuincy Fire Department'.", results[0].Message);
    }

    /// <summary>
    /// GSI shaped like Jim's SDS200 reply (2026-11-29): McHenry system 4, department 11, channel 13,
    /// with the given hold flags.
    /// </summary>
    private static string HeldGsi(bool system, bool department, bool channel = false) =>
        "<ScannerInfo Mode=\"Scan Mode\" V_Screen=\"conventional_scan\">" +
        $"<System Name=\"McHenry\" Index=\"4\" Avoid=\"Off\" SystemType=\"Conventional\" Hold=\"{OnOff(system)}\" />" +
        $"<Department Name=\"EMS Agencies and Hospitals\" Index=\"11\" Avoid=\"Off\" Hold=\"{OnOff(department)}\" />" +
        $"<ConvFrequency Name=\"McHenry County Flight-for-Life\" Index=\"13\" Avoid=\"Off\" Freq=\"  45.580000MHz\" Mod=\"FM\" Hold=\"{OnOff(channel)}\" />" +
        "<Property Mute=\"Unmute\" /></ScannerInfo>\r";

    private static string OnOff(bool on) => on ? "On" : "Off";

    [Fact]
    public async Task Release_sends_hld_again_only_for_a_held_level()
    {
        // On the radio HLD is an on/off switch: the same HLD again releases (seen 2026-11-29).
        var fakes = new Dictionary<string, FakeScanner> { ["a"] = new() { GsiOverride = HeldGsi(system: false, department: true) } };
        await using var host = new StationHost([Udp("a")], FastOptions(fakes));
        host.Start();
        await Wait.UntilAsync(() => host.Find("a")!.LastInfo is not null, "first GSI");

        var dept = await host.ExecuteAsync("a", new StationCommand { Action = "release", Level = "department" });
        var sys = await host.ExecuteAsync("a", new StationCommand { Action = "release", Level = "system" });

        Assert.True(dept.Ok, dept.Message);
        Assert.Equal("Released department 'EMS Agencies and Hospitals'.", dept.Message);
        Assert.True(sys.Ok, sys.Message);
        Assert.Equal("The system isn't held.", sys.Message);
        // Only the held department got a command; the un-held system was left alone (no accidental hold).
        Assert.Equal(new[] { "HLD,DEPT,11,4\r" }, fakes["a"].ControlCommands);
    }

    [Fact]
    public async Task Scan_releases_every_held_level_before_jumping_to_scan()
    {
        // JPM,SCN_MODE alone left system and department held on the real radio (2026-11-29).
        var fakes = new Dictionary<string, FakeScanner> { ["a"] = new() { GsiOverride = HeldGsi(system: true, department: true) } };
        await using var host = new StationHost([Udp("a")], FastOptions(fakes));
        host.Start();
        await Wait.UntilAsync(() => host.Find("a")!.LastInfo is not null, "first GSI");

        var scan = await host.ExecuteAsync("a", new StationCommand { Action = "scan" });

        Assert.True(scan.Ok, scan.Message);
        Assert.Equal("Released the hold — scanning.", scan.Message);
        Assert.Equal(new[] { "HLD,DEPT,11,4\r", "HLD,SYS,4,\r", "JPM,SCN_MODE,4294967295\r" }, fakes["a"].ControlCommands);
    }

    [Fact]
    public async Task Search_mode_avoid_uses_afreq_and_refuses_hold()
    {
        var fakes = new Dictionary<string, FakeScanner>
        {
            ["a"] = new() { GsiOverride = "<ScannerInfo Mode=\"Quick Search\" V_Screen=\"quick_search\"><SrchFrequency Freq=\" 406.0000MHz\" Mod=\"FM\" /><Property Mute=\"Mute\" /></ScannerInfo>\r" },
        };
        await using var host = new StationHost([Udp("a")], FastOptions(fakes));
        host.Start();
        await Wait.UntilAsync(() => host.Find("a")!.LastInfo is not null, "first GSI");

        var avoid = await host.ExecuteAsync("a", new StationCommand { Action = "avoid" });
        var hold = await host.ExecuteAsync("a", new StationCommand { Action = "hold" });

        Assert.True(avoid.Ok, avoid.Message);
        Assert.Equal(CommandOutcome.Invalid, hold.Outcome);
        Assert.Equal(new[] { "AVD,AFREQ,4060000,,2\r" }, fakes["a"].ControlCommands);   // spec Note 1 example
    }

    [Fact]
    public async Task Bad_commands_are_reported_not_thrown()
    {
        var fakes = new Dictionary<string, FakeScanner> { ["a"] = new() };
        await using var host = new StationHost([Udp("a")], FastOptions(fakes));

        Assert.Equal(CommandOutcome.NotConnected, (await host.ExecuteAsync("a", new StationCommand { Action = "scan" })).Outcome);
        Assert.Equal(CommandOutcome.UnknownScanner, (await host.ExecuteAsync("zzz", new StationCommand { Action = "scan" })).Outcome);

        host.Start();
        await Wait.UntilAsync(() => host.Find("a")!.LastInfo is not null, "first GSI");
        Assert.Equal(CommandOutcome.Invalid, (await host.ExecuteAsync("a", new StationCommand { Action = "explode" })).Outcome);
        Assert.Equal(CommandOutcome.Invalid, (await host.ExecuteAsync("a", new StationCommand { Action = "key", Key = "Nope" })).Outcome);
        Assert.Equal(CommandOutcome.Invalid, (await host.ExecuteAsync("a", new StationCommand { Action = "hold", Level = "site" })).Outcome);
        Assert.Equal(CommandOutcome.Invalid, (await host.ExecuteAsync("a", new StationCommand { Action = "jump", FavoritesTag = 100, SystemTag = 0, ChannelTag = 0 })).Outcome);
        Assert.Empty(fakes["a"].ControlCommands);

        // Scanner refuses (NG): reported as Failed, recorded on the snapshot, polling carries on.
        fakes["a"].GsiOverride = null;
        var refusing = fakes["a"].Current;
        refusing.Responder = cmd => cmd == "GSI" ? "GSI,<XML>,\r" + Samples.Gsi() : cmd[..3] + ",NG\r";
        var r = await host.ExecuteAsync("a", new StationCommand { Action = "scan" });
        Assert.Equal(CommandOutcome.Failed, r.Outcome);
        Assert.Contains("HLD,NG", r.Message);   // the first refused command: releasing the sample's held channel
        await Wait.UntilAsync(() => host.Find("a")!.Snapshot.Receiving, "polling continues after a refused command");
    }

    [Fact]
    public async Task Hits_reach_every_sink_even_when_one_fails()
    {
        var fakes = new Dictionary<string, FakeScanner> { ["a"] = new(), ["b"] = new("Engine 1", "291") };
        var good = new FakeSink();
        var bad = new ThrowingSink();
        var csv = Path.Combine(Path.GetTempPath(), $"station_hits_{Guid.NewGuid():N}.csv");
        try
        {
            await using var host = new StationHost([Udp("a", "Shack") with { HitsCsv = csv }, Udp("b")], FastOptions(fakes), [bad, good]);
            var events = new ConcurrentQueue<StationHit>();
            host.HitLogged += events.Enqueue;
            host.HitLogged += _ => throw new InvalidOperationException("bad subscriber");   // must not break anything
            host.Start();
            await Wait.UntilAsync(() => host.Snapshots().All(s => s.Status == ScannerStatus.Connected), "connected");

            fakes["a"].Mute = "Unmute";
            await Wait.UntilAsync(() => host.Find("a")!.Snapshot.Receiving, "scanner a receiving");
            fakes["a"].Mute = "Mute";
            await Wait.UntilAsync(() => good.Hits.Count == 1, "hit written to the good sink");

            var hit = Assert.Single(good.Hits);
            Assert.Equal("DeQuincy Fire Department", hit.Channel);
            Assert.Equal("Calcasieu", hit.System);
            var ev = Assert.Single(events);
            Assert.Equal("a", ev.ScannerId);
            Assert.Equal("Shack", ev.ScannerName);
            Assert.Single(host.RecentHits(10));
            Assert.Empty(host.RecentHits(10, "b"));
            Assert.Equal(1, bad.Calls);
            await Wait.UntilAsync(() => File.Exists(csv) && File.ReadAllLines(csv).Length == 2, "per-scanner CSV written");
            Assert.Contains("disk full", host.LastBackgroundError);
            Assert.Equal(ScannerStatus.Connected, host.Find("a")!.Snapshot.Status);   // polling unaffected

            // A hit still open at shutdown is closed and flushed to sinks.
            fakes["b"].Mute = "Unmute";
            await Wait.UntilAsync(() => host.Find("b")!.Snapshot.Receiving, "scanner b receiving");
            await host.StopAsync();
            Assert.Contains(good.Hits, h => h.Channel == "Engine 1");
        }
        finally { File.Delete(csv); }
    }

    [Fact]
    public void Rejects_bad_configs()
    {
        var problems = StationHost.Validate(new[]
        {
            new ScannerConfig { Id = "a", Udp = "192.0.2.1" },
            new ScannerConfig { Id = "A", Serial = "COM3" },
            new ScannerConfig { Id = "both", Udp = "192.0.2.1", Serial = "COM4" },
            new ScannerConfig { Id = "has space", Serial = "COM5" },
            new ScannerConfig { Id = "fast", Serial = "COM6", PollIntervalMs = 10 },
        });
        Assert.Contains(problems, p => p.Contains("'a' is used more than once"));
        Assert.Contains(problems, p => p.Contains("'both'") && p.Contains("exactly one connection"));
        Assert.Contains(problems, p => p.Contains("'has space'") && p.Contains("id must be"));
        Assert.Contains(problems, p => p.Contains("pollIntervalMs"));
        Assert.Contains("No scanners", Assert.Single(StationHost.Validate(Array.Empty<ScannerConfig>())));
        Assert.Throws<ArgumentException>(() => new StationHost(Array.Empty<ScannerConfig>()));
    }
}
