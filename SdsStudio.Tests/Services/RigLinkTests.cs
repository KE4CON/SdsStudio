using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SdsStudio.Protocol;
using SdsStudio.Services;
using SdsStudio.Services.RigLink;
using SdsStudio.Tests.Protocol;

namespace SdsStudio.Tests.Services;

/// <summary>
/// In-process stand-in for rigctld on a loopback TcpListener. Replies come from <see cref="Responder"/>
/// (null = no reply). <see cref="DropAfterEachCommand"/> closes the connection after answering, so the
/// client's next command finds a dead socket and must reconnect.
/// </summary>
internal sealed class FakeRigctld : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;

    public FakeRigctld()
    {
        _listener.Start();
        _acceptLoop = Task.Run(AcceptLoop);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
    public ConcurrentQueue<string> Commands { get; } = new();
    public Func<string, string?> Responder { get; set; } = _ => "RPRT 0\n";
    public bool DropAfterEachCommand { get; set; }
    public int Connections;

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch { return; }
            Interlocked.Increment(ref Connections);
            _ = Task.Run(() => Serve(client));
        }
    }

    private async Task Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                while (!_cts.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(_cts.Token);
                    if (line is null) return;
                    Commands.Enqueue(line);
                    if (Responder(line) is { } reply)
                    {
                        var bytes = Encoding.ASCII.GetBytes(reply);
                        await stream.WriteAsync(bytes, _cts.Token);
                    }
                    if (DropAfterEachCommand) return;
                }
            }
            catch { /* test server: connection torn down */ }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        try { await _acceptLoop; } catch { }
        _cts.Dispose();
    }
}

[Collection(SerialIoCollection.Name)]
public class RigctldClientTests
{
    private static RigctldClient Client(FakeRigctld s) =>
        new("127.0.0.1", s.Port) { CommandTimeout = TimeSpan.FromSeconds(10), ConnectTimeout = TimeSpan.FromSeconds(10) };

    [Fact]
    public async Task Set_frequency_and_mode_wire_syntax()
    {
        await using var s = new FakeRigctld();
        await using var c = Client(s);
        Assert.True((await c.TrySetFrequencyAsync(146_520_000)).Success);
        Assert.True((await c.TrySetModeAsync("FM", 0)).Success);
        Assert.Equal(new[] { "F 146520000", "M FM 0" }, s.Commands);
        Assert.Null(c.LastError);
    }

    [Fact]
    public async Task Get_frequency_and_mode()
    {
        await using var s = new FakeRigctld { Responder = cmd => cmd switch { "f" => "146520000\n", "m" => "FM\n15000\n", _ => "RPRT -1\n" } };
        await using var c = Client(s);
        var f = await c.TryGetFrequencyAsync();
        Assert.True(f.Success);
        Assert.Equal(146_520_000, f.Value);
        var m = await c.TryGetModeAsync();
        Assert.True(m.Success);
        Assert.Equal(("FM", 15000), m.Value);
    }

    [Fact]
    public async Task Negative_rprt_is_a_failed_result()
    {
        await using var s = new FakeRigctld { Responder = _ => "RPRT -11\n" };
        await using var c = Client(s);
        var r = await c.TrySetFrequencyAsync(7_074_000);
        Assert.False(r.Success);
        Assert.Equal(-11, r.HamlibCode);
        var m = await c.TryGetModeAsync();         // error reply to a get: one RPRT line, not two
        Assert.False(m.Success);
        Assert.Equal(-11, m.HamlibCode);
        Assert.NotNull(c.LastError);
    }

    [Fact]
    public async Task Nobody_listening_fails_without_throwing()
    {
        int port;
        using (var l = new TcpListener(IPAddress.Loopback, 0)) { l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); }
        await using var c = new RigctldClient("127.0.0.1", port) { ConnectTimeout = TimeSpan.FromSeconds(10) };
        var r = await c.TrySetFrequencyAsync(146_520_000);
        Assert.False(r.Success);
        Assert.False(c.IsConnected);
        Assert.False((await c.TryConnectAsync()).Success);
    }

    [Fact]
    public async Task Reconnects_after_the_server_drops_the_connection()
    {
        await using var s = new FakeRigctld { DropAfterEachCommand = true };
        await using var c = Client(s);
        Assert.True((await c.TrySetFrequencyAsync(146_520_000)).Success);
        // Give the server time to close its end so the next write/read sees a dead socket (polling, generous).
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (s.Connections < 1 && DateTime.UtcNow < deadline) await Task.Delay(20);
        await Task.Delay(100);
        Assert.True((await c.TrySetFrequencyAsync(146_540_000)).Success, c.LastError);
        Assert.True((await c.TrySetFrequencyAsync(146_560_000)).Success, c.LastError);
        Assert.True(s.Connections >= 2, $"expected a reconnect, saw {s.Connections} connection(s)");
        Assert.Contains("F 146560000", s.Commands);
    }

    [Fact]
    public async Task No_reply_times_out_as_a_failed_result()
    {
        await using var s = new FakeRigctld { Responder = _ => null };
        await using var c = new RigctldClient("127.0.0.1", s.Port) { CommandTimeout = TimeSpan.FromMilliseconds(300), ConnectTimeout = TimeSpan.FromSeconds(10) };
        var r = await c.TrySetFrequencyAsync(146_520_000);
        Assert.False(r.Success);
        Assert.Contains("No reply", r.Error);
    }

    [Fact]
    public async Task Cancellation_is_a_failed_result_not_an_exception()
    {
        await using var s = new FakeRigctld { Responder = _ => null };
        await using var c = Client(s);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var r = await c.TrySetFrequencyAsync(146_520_000, cts.Token);
        Assert.False(r.Success);
        var r2 = await c.TrySetModeAsync("AM", 0, new CancellationToken(canceled: true));
        Assert.False(r2.Success);
    }

    [Fact]
    public async Task Invalid_arguments_fail_without_sending()
    {
        await using var s = new FakeRigctld();
        await using var c = Client(s);
        Assert.False((await c.TrySetFrequencyAsync(0)).Success);
        Assert.False((await c.TrySetModeAsync("F M", 0)).Success);
        Assert.Empty(s.Commands);
    }

    [Theory]
    [InlineData("RPRT 0", true, 0)]
    [InlineData("RPRT -9", true, -9)]
    [InlineData("14250000", false, 0)]
    public void Parses_rprt(string line, bool ok, int code)
    {
        Assert.Equal(ok, RigctldClient.TryParseReport(line, out var c));
        Assert.Equal(code, c);
    }
}

public class HamlibModesTests
{
    [Theory]
    [InlineData("AM", "AM")]
    [InlineData("NFM", "FM")]
    [InlineData("FM", "FM")]
    [InlineData("WFM", "WFM")]
    [InlineData("FMB", "WFM")]
    [InlineData("Auto", null)]
    [InlineData(null, null)]
    public void Maps_scanner_modulation(string? scanner, string? hamlib)
    {
        var m = HamlibModes.FromScannerModulation(scanner);
        Assert.Equal(hamlib, m?.Mode);
        if (m is not null) Assert.Equal(HamlibModes.BackendDefaultPassband, m.PassbandHz);
    }

    [Theory]
    [InlineData(" 154.4150MHz", 154_415_000L)]
    [InlineData("851.0125", 851_012_500L)]
    [InlineData("", null)]
    [InlineData("None", null)]
    public void Parses_scanner_frequency(string text, long? hz) => Assert.Equal(hz, HamlibModes.ParseScannerFrequencyHz(text));
}

[Collection(SerialIoCollection.Name)]
public class RigLinkServiceTests
{
    private sealed class FakeRig : IRigControl
    {
        public List<string> Calls { get; } = new();
        public bool Throw { get; set; }
        public bool FailFrequency { get; set; }

        public Task<RigResult> TrySetFrequencyAsync(long hz, CancellationToken ct = default)
        {
            if (Throw) throw new InvalidOperationException("boom");
            Calls.Add($"F {hz}");
            return Task.FromResult(FailFrequency ? RigResult.Fail("nope", -9) : RigResult.Ok);
        }

        public Task<RigResult> TrySetModeAsync(string mode, int passbandHz, CancellationToken ct = default)
        {
            Calls.Add($"M {mode} {passbandHz}");
            return Task.FromResult(RigResult.Ok);
        }
    }

    private static ScannerInfo Info(string freq, string mute = "Unmute", string mod = "NFM") =>
        ScannerInfo.Parse(Samples.Gsi(mute).Replace("Freq=\" 154.4150MHz\"", $"Freq=\"{freq}\"").Replace("Mod=\"NFM\"", $"Mod=\"{mod}\""));

    [Fact]
    public async Task Tunes_to_scanner_info_with_mode()
    {
        var rig = new FakeRig();
        var svc = new RigLinkService(rig);
        var r = await svc.TuneToScannerInfoAsync(Info(" 154.4150MHz"));
        Assert.True(r.Success);
        Assert.Equal(new[] { "F 154415000", "M FM 0" }, rig.Calls);
    }

    [Fact]
    public async Task Tunes_to_hit_and_skips_auto_mode()
    {
        var rig = new FakeRig();
        var svc = new RigLinkService(rig);
        var hit = new Hit(DateTime.Now, DateTime.Now, "", "", "", "Ch", "462.5625MHz", "", "");
        Assert.True((await svc.TuneToHitAsync(hit, "Auto")).Success);
        Assert.Equal(new[] { "F 462562500" }, rig.Calls);
        Assert.False((await svc.TuneToHitAsync(hit with { Frequency = "" })).Success);
    }

    [Fact]
    public async Task Follow_mode_is_rate_limited_and_only_follows_hits()
    {
        var now = new DateTime(2026, 10, 18, 12, 0, 0);
        var rig = new FakeRig();
        var svc = new RigLinkService(rig, () => now) { MinFollowInterval = TimeSpan.FromSeconds(1) };

        Assert.Null(await svc.ObserveAsync(Info("154.4150MHz")));              // follow off
        svc.FollowScanner = true;
        Assert.NotNull(await svc.ObserveAsync(Info("154.4150MHz")));           // tunes
        Assert.Null(await svc.ObserveAsync(Info("154.4150MHz")));              // same frequency
        now = now.AddMilliseconds(300);
        Assert.Null(await svc.ObserveAsync(Info("155.0000MHz")));              // too soon
        now = now.AddSeconds(1);
        Assert.Null(await svc.ObserveAsync(Info("155.0000MHz", mute: "Mute"))); // not receiving
        Assert.NotNull(await svc.ObserveAsync(Info("155.0000MHz", mod: "AM")));
        Assert.Equal(new[] { "F 154415000", "M FM 0", "F 155000000", "M AM 0" }, rig.Calls);
    }

    [Fact]
    public async Task Failures_never_throw_and_retry_on_next_snapshot()
    {
        var now = new DateTime(2026, 10, 18, 12, 0, 0);
        var rig = new FakeRig { FailFrequency = true };
        var svc = new RigLinkService(rig, () => now) { FollowScanner = true };
        var r = await svc.ObserveAsync(Info("154.4150MHz"));
        Assert.False(r!.Success);
        Assert.Equal(new[] { "F 154415000" }, rig.Calls);                     // no mode after a failed tune
        now = now.AddSeconds(2);
        rig.FailFrequency = false;
        Assert.True((await svc.ObserveAsync(Info("154.4150MHz")))!.Success);   // same freq retried after failure

        rig.Throw = true;
        now = now.AddSeconds(2);
        var thrown = await svc.ObserveAsync(Info("160.0000MHz"));
        Assert.False(thrown!.Success);
        Assert.Equal("boom", svc.LastResult!.Error);
    }

    [Fact]
    public async Task End_to_end_against_fake_rigctld()
    {
        await using var s = new FakeRigctld();
        await using var c = new RigctldClient("127.0.0.1", s.Port) { CommandTimeout = TimeSpan.FromSeconds(10), ConnectTimeout = TimeSpan.FromSeconds(10) };
        var svc = new RigLinkService(c);
        Assert.True((await svc.TuneToScannerInfoAsync(Info(" 121.5000MHz", mod: "AM"))).Success);
        Assert.Equal(new[] { "F 121500000", "M AM 0" }, s.Commands);
    }
}
