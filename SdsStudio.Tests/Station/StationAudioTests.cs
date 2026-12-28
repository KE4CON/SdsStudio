using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

using Microsoft.Extensions.Logging;

using SdsStudio.Protocol.Audio;
using SdsStudio.Server;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Station;
using SdsStudio.Tests.Audio;

namespace SdsStudio.Tests.Station;

/// <summary>
/// One scanner audio connection shared by many listeners, against <see cref="FakeScannerAudioServer"/>
/// (real RTSP/RTP on loopback) and, for the web side, a real Kestrel with real WebSocket clients.
/// </summary>
[Collection(SerialIoCollection.Name)]
public sealed class StationAudioTests : IAsyncLifetime
{
    private const string Token = "test-token-0123456789";
    private readonly FakeScannerAudioServer _radio = new()
    {
        Packets = FakeScannerAudioServer.MakePackets(3000, level: 1000),   // two minutes: outlasts every test
        PacketInterval = TimeSpan.FromMilliseconds(20),
    };

    public Task InitializeAsync() => Task.CompletedTask;
    public async Task DisposeAsync() => await _radio.DisposeAsync();

    private StationHostOptions Options(Dictionary<string, FakeScanner> fakes, TimeSpan? linger = null, int maxListeners = 20) =>
        StationHostTests.FastOptions(fakes) with
        {
            AudioLinger = linger ?? TimeSpan.FromMilliseconds(100),
            MaxAudioListeners = maxListeners,
            AudioOptionsFactory = _ => new ScannerAudioPlayerOptions
            {
                Stream = _radio.Options(), EnableOutput = false,
                InitialReconnectDelay = TimeSpan.FromMilliseconds(50), MaxReconnectDelay = TimeSpan.FromMilliseconds(200),
            },
        };

    private StationHost Host(TimeSpan? linger = null, int maxListeners = 20) =>
        new([StationHostTests.Udp("shack")], Options(new() { ["shack"] = new() }, linger, maxListeners));

    private static async Task<StationAudioChunk> NextSoundAsync(StationAudioListener l)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (true)
        {
            var c = await l.Reader.ReadAsync(cts.Token);
            if (c.MuLaw.Length > 0) return c;
        }
    }

    [Fact]
    public async Task Many_listeners_share_one_scanner_connection()
    {
        await using var host = Host();
        var audio = host.Scanners[0].Audio!;
        Assert.Equal(0, _radio.Connections);                      // nobody listening: the scanner is left alone

        using var a = audio.TryListen()!;
        using var b = audio.TryListen()!;
        var first = await NextSoundAsync(a);
        await NextSoundAsync(b);

        Assert.Equal(8000, first.SampleRate);
        Assert.All(first.MuLaw, m => Assert.Equal(G711.LinearToMuLaw(1000), m));
        Assert.Equal(2, audio.ListenerCount);
        Assert.Equal(1, _radio.Connections);
        Assert.Equal(1, _radio.Count("PLAY"));
    }

    [Fact]
    public async Task Connection_closes_after_the_last_listener_leaves_and_reopens_for_the_next()
    {
        await using var host = Host();
        var audio = host.Scanners[0].Audio!;
        var a = audio.TryListen()!;
        var b = audio.TryListen()!;
        await NextSoundAsync(a);

        a.Dispose();
        a.Dispose();                                              // leaving twice is harmless
        await NextSoundAsync(b);
        Assert.Equal(0, _radio.Count("TEARDOWN"));                // someone is still listening

        b.Dispose();
        await Wait.UntilAsync(() => audio.Status.State == AudioPlayerState.Stopped && _radio.Count("TEARDOWN") == 1, "the scanner's audio to be released");

        using var c = audio.TryListen()!;
        await NextSoundAsync(c);
        Assert.Equal(2, _radio.Connections);
    }

    [Fact]
    public async Task A_listener_who_returns_within_the_linger_time_keeps_the_same_connection()
    {
        await using var host = Host(linger: TimeSpan.FromMinutes(5));
        var audio = host.Scanners[0].Audio!;
        using (var a = audio.TryListen()!) await NextSoundAsync(a);
        using var b = audio.TryListen()!;
        await NextSoundAsync(b);
        Assert.Equal(1, _radio.Connections);
        Assert.Equal(0, _radio.Count("TEARDOWN"));
    }

    [Fact]
    public async Task Extra_listeners_are_refused_and_stopping_ends_everyone()
    {
        var host = Host(maxListeners: 1);
        var audio = host.Scanners[0].Audio!;
        using var a = audio.TryListen()!;
        Assert.Null(audio.TryListen());
        await NextSoundAsync(a);

        await host.DisposeAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (await a.Reader.WaitToReadAsync(cts.Token)) a.Reader.TryRead(out _);   // completes, not cancelled
        Assert.Null(audio.TryListen());
        await Wait.UntilAsync(() => _radio.Count("TEARDOWN") == 1, "the scanner session to be closed on shutdown");
    }

    [Fact]
    public void A_slow_listener_loses_its_oldest_sound_only()
    {
        var host = Host();
        using var l = new StationAudioListener(host.Scanners[0].Audio!);
        for (var i = 0; i < StationAudio.QueueChunksPerListener + 10; i++) l.Offer(new StationAudioChunk([(byte)i], 8000));
        Assert.True(l.Reader.TryRead(out var oldest));
        Assert.Equal(10, oldest.MuLaw[0]);
    }

    [Fact]
    public void Mu_law_survives_the_trip_through_pcm_unchanged()
    {
        for (var code = 0; code < 256; code++)
        {
            var pcm = G711.MuLawToLinear((byte)code);
            Assert.Equal(pcm, G711.MuLawToLinear(G711.LinearToMuLaw(pcm)));
        }
    }

    [Theory]
    [InlineData("""{ "id": "a", "udp": "192.0.2.1" }""", "192.0.2.1", 554)]
    [InlineData("""{ "id": "a", "udp": "192.0.2.1", "audio": false }""", null, 554)]
    [InlineData("""{ "id": "a", "serial": "/dev/ttyACM0" }""", null, 554)]
    [InlineData("""{ "id": "a", "serial": "/dev/ttyACM0", "audioHost": "192.0.2.7", "audioPort": 8554 }""", "192.0.2.7", 8554)]
    public void Audio_address_comes_from_the_settings_file(string json, string? host, int port)
    {
        var c = JsonSerializer.Deserialize<ScannerConfig>(json, StationConfigFile.JsonOptions)!;
        Assert.Empty(c.Validate());
        Assert.Equal(host, c.EffectiveAudioHost);
        Assert.Equal(port, c.AudioPort);
        Assert.Equal(host is not null, ScannerSnapshot.Initial(c).AudioAvailable);
        Assert.NotEmpty((c with { AudioPort = 0 }).Validate());
    }

    // ---- over the web -----------------------------------------------------------------------

    private async Task<(StationServer Server, Uri Base)> ServeAsync(int maxListeners = 20)
    {
        var host = new StationHost(
            [StationHostTests.Udp("shack"), new ScannerConfig { Id = "usb", Serial = "/dev/ttyACM0", PollIntervalMs = 100 }],
            Options(new() { ["shack"] = new(), ["usb"] = new(model: "SDS100") }, maxListeners: maxListeners));
        var server = StationServer.Create(new ServerOptions { Port = 0, Bind = "127.0.0.1", Token = Token }, host, l => l.ClearProviders());
        await server.StartAsync();
        return (server, new Uri(server.Urls.Single()));
    }

    private static async Task<ClientWebSocket> OpenAsync(Uri b, string scanner, string token = Token)
    {
        var ws = new ClientWebSocket();
        ws.Options.CollectHttpResponseDetails = true;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try { await ws.ConnectAsync(new Uri($"ws://{b.Authority}/ws/audio?scanner={scanner}&token={token}"), cts.Token); }
        catch (WebSocketException) { /* the caller checks HttpStatusCode */ }
        return ws;
    }

    private static async Task<(WebSocketMessageType Type, byte[] Data)> ReceiveAsync(ClientWebSocket ws)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var buffer = new byte[16 * 1024];
        var r = await ws.ReceiveAsync(buffer, cts.Token);
        Assert.True(r.EndOfMessage);
        return (r.MessageType, buffer[..r.Count]);
    }

    [Fact]
    public async Task WebSocket_announces_the_format_then_sends_sound_to_every_client()
    {
        var (server, b) = await ServeAsync();
        await using var _ = server;
        using var one = await OpenAsync(b, "shack");
        using var two = await OpenAsync(b, "shack");
        foreach (var ws in new[] { one, two })
        {
            var texts = new List<JsonElement>();
            byte[] sound;
            while (true)
            {
                var (type, data) = await ReceiveAsync(ws);
                if (type == WebSocketMessageType.Binary) { sound = data; break; }
                texts.Add(JsonDocument.Parse(Encoding.UTF8.GetString(data)).RootElement);
            }
            Assert.Equal("status", texts[0].GetProperty("type").GetString());
            var format = Assert.Single(texts, t => t.GetProperty("type").GetString() == "audio");
            Assert.Equal("mulaw", format.GetProperty("codec").GetString());
            Assert.Equal(8000, format.GetProperty("sampleRate").GetInt32());
            Assert.All(sound, m => Assert.Equal(G711.LinearToMuLaw(1000), m));
        }
        Assert.Equal(1, _radio.Connections);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await one.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "done", cts.Token);
        two.Abort();                                              // a phone that just vanishes
        await Wait.UntilAsync(() => _radio.Count("TEARDOWN") == 1, "the scanner's audio to be released");
    }

    [Fact]
    public async Task WebSocket_refuses_a_bad_token_an_unknown_scanner_and_one_without_audio()
    {
        var (server, b) = await ServeAsync(maxListeners: 1);
        await using var _ = server;
        using var bad = await OpenAsync(b, "shack", "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, bad.HttpStatusCode);
        using var unknown = await OpenAsync(b, "nope");
        Assert.Equal(HttpStatusCode.NotFound, unknown.HttpStatusCode);
        using var noAudio = await OpenAsync(b, "usb");
        Assert.Equal(HttpStatusCode.NotFound, noAudio.HttpStatusCode);
        Assert.Equal(0, _radio.Connections);

        using var ok = await OpenAsync(b, "shack");
        Assert.Equal(WebSocketState.Open, ok.State);
        using var extra = await OpenAsync(b, "shack");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, extra.HttpStatusCode);
    }

    [Fact]
    public async Task Server_shutdown_closes_listeners_promptly()
    {
        var (server, b) = await ServeAsync();
        using var ws = await OpenAsync(b, "shack");
        while ((await ReceiveAsync(ws)).Type != WebSocketMessageType.Binary) { }
        var stopping = server.StopAsync();
        try { while ((await ReceiveAsync(ws)).Type != WebSocketMessageType.Close) { } }
        catch (WebSocketException) { /* aborted instead of a clean close is acceptable */ }
        await stopping.WaitAsync(TimeSpan.FromSeconds(15));
        await server.DisposeAsync();
        Assert.Equal(1, _radio.Count("TEARDOWN"));
    }

    [Fact]
    public async Task Snapshot_json_says_which_scanners_can_be_heard()
    {
        var (server, b) = await ServeAsync();
        await using var _ = server;
        using var http = new HttpClient { BaseAddress = b };
        var list = JsonDocument.Parse(await http.GetStringAsync("/api/scanners?token=" + Token)).RootElement;
        Assert.True(list[0].GetProperty("audioAvailable").GetBoolean());
        Assert.False(list[1].GetProperty("audioAvailable").GetBoolean());
    }
}
