using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

using Microsoft.Extensions.Logging;

using SdsStudio.Server;
using SdsStudio.Services.Station;

namespace SdsStudio.Tests.Station;

[Collection(SerialIoCollection.Name)]
public class ServerOptionsTests
{
    private static string WriteConfig(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), $"station_{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        return path;
    }

    private const string TwoScanners = """
        {
          // comments are allowed
          "port": 9000,
          "https": true,
          "token": "from-file-token",
          "scanners": [
            { "id": "sds200", "name": "Shack SDS200", "udp": "192.168.1.50" },
            { "id": "sds100", "serial": "/dev/ttyACM0", "pollIntervalMs": 500, "hitsCsv": "/var/lib/sdsstudio/sds100.csv" },
          ]
        }
        """;

    [Fact]
    public void Refuses_to_start_without_a_token()
    {
        var path = WriteConfig("""{ "scanners": [ { "id": "a", "udp": "192.0.2.1" } ] }""");
        try
        {
            Assert.Null(ServerOptions.Parse(["--config", path], _ => null, out var error));
            Assert.Contains("No access token", error);
            Assert.Null(ServerOptions.Parse(["--config", path, "--token", "   "], _ => null, out _));
            Assert.Null(ServerOptions.Parse(["--config", path], _ => "", out _));
            Assert.Throws<ArgumentException>(() => StationServer.Create(new ServerOptions { Token = "" }, new StationHost([StationHostTests.Udp("a")])));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Reads_config_file_with_command_line_and_environment_overrides()
    {
        var path = WriteConfig(TwoScanners);
        try
        {
            var o = ServerOptions.Parse(["--config", path], _ => null, out var error)!;
            Assert.True(o is not null, error);
            Assert.Equal(9000, o.Port);
            Assert.True(o.Https);
            Assert.Equal("0.0.0.0", o.Bind);
            Assert.Equal("from-file-token", o.Token);
            Assert.Equal(2, o.Scanners.Count);
            Assert.Equal("UDP 192.168.1.50:50536", o.Scanners[0].ConnectionDescription);
            Assert.Equal(ScannerConfig.DefaultPollIntervalMs, o.Scanners[0].PollIntervalMs);
            Assert.Equal(500, o.Scanners[1].PollIntervalMs);
            Assert.Equal("/var/lib/sdsstudio/sds100.csv", o.Scanners[1].HitsCsv);

            var env = ServerOptions.Parse(["--config", path], n => n == ServerOptions.TokenEnvironmentVariable ? "env-token" : null, out _)!;
            Assert.Equal("env-token", env.Token);

            var cli = ServerOptions.Parse(["--config", path, "--port", "8600", "--bind", "127.0.0.1", "--token", "cli-token"], _ => "env-token", out _)!;
            Assert.Equal(8600, cli.Port);
            Assert.Equal("127.0.0.1", cli.Bind);
            Assert.Equal("cli-token", cli.Token);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Reports_config_mistakes_clearly()
    {
        var typo = WriteConfig("""{ "token": "t", "scanners": [ { "id": "a", "udpAddress": "192.0.2.1" } ] }""");
        var dup = WriteConfig("""{ "token": "t", "scanners": [ { "id": "a", "udp": "192.0.2.1" }, { "id": "a", "serial": "COM3" } ] }""");
        try
        {
            Assert.Null(ServerOptions.Parse(["--config", typo], _ => null, out var e1));
            Assert.Contains("udpAddress", e1);
            Assert.Null(ServerOptions.Parse(["--config", dup], _ => null, out var e2));
            Assert.Contains("used more than once", e2);
            Assert.Null(ServerOptions.Parse(["--config", dup, "--prot", "1"], _ => null, out var e3));
            Assert.Contains("Unknown option '--prot'", e3);
            Assert.Null(ServerOptions.Parse(["--token", "t"], _ => null, out var e4));
            Assert.Contains("No --config", e4);
            Assert.Null(ServerOptions.Parse(["--config", "/nonexistent/server.json", "--token", "t"], _ => null, out var e5));
            Assert.NotEmpty(e5);
        }
        finally { File.Delete(typo); File.Delete(dup); }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("65536")]
    public void Rejects_ports_outside_1_to_65535(string port)
    {
        var path = WriteConfig("""{ "token": "t", "scanners": [ { "id": "a", "udp": "192.0.2.1" } ] }""");
        try
        {
            Assert.Null(ServerOptions.Parse(["--config", path, "--port", port], _ => null, out var error));
            Assert.Contains("out of range (1-65535)", error);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Rejects_port_zero_from_the_config_file_and_accepts_the_range_ends()
    {
        var zero = WriteConfig("""{ "port": 0, "token": "t", "scanners": [ { "id": "a", "udp": "192.0.2.1" } ] }""");
        var ok = WriteConfig("""{ "token": "t", "scanners": [ { "id": "a", "udp": "192.0.2.1" } ] }""");
        try
        {
            Assert.Null(ServerOptions.Parse(["--config", zero], _ => null, out var error));
            Assert.Contains("Port 0 is out of range", error);
            Assert.Equal(1, ServerOptions.Parse(["--config", ok, "--port", "1"], _ => null, out _)!.Port);
            Assert.Equal(65535, ServerOptions.Parse(["--config", ok, "--port", "65535"], _ => null, out _)!.Port);
        }
        finally { File.Delete(zero); File.Delete(ok); }
    }

    [Fact]
    public void Generated_tokens_are_long_and_url_safe()
    {
        var a = ServerOptions.GenerateToken();
        Assert.Equal(43, a.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", a);
        Assert.NotEqual(a, ServerOptions.GenerateToken());
    }
}

/// <summary>Real Kestrel on a random loopback port, real HttpClient / ClientWebSocket, fake scanners.</summary>
[Collection(SerialIoCollection.Name)]
public sealed class StationServerTests : IAsyncLifetime
{
    private const string Token = "test-token-0123456789";
    private readonly Dictionary<string, FakeScanner> _fakes = new() { ["shack"] = new(), ["mobile"] = new("Engine 1", "291", "SDS100") };
    private StationHost _host = null!;
    private StationServer _server = null!;
    private HttpClient _http = null!;
    private Uri _base = null!;

    public async Task InitializeAsync()
    {
        _host = new StationHost([StationHostTests.Udp("shack", "Shack SDS200"), StationHostTests.Udp("mobile")], StationHostTests.FastOptions(_fakes));
        _server = StationServer.Create(new ServerOptions { Port = 0, Bind = "127.0.0.1", Token = Token }, _host, l => l.ClearProviders());
        await _server.StartAsync();
        _base = new Uri(_server.Urls.Single());
        _http = new HttpClient { BaseAddress = _base, Timeout = TimeSpan.FromSeconds(10) };
        await Wait.UntilAsync(() => _host.Snapshots().All(s => s.Status == ScannerStatus.Connected), "scanners connected");
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _server.DisposeAsync();
        Assert.All(_fakes.Values, f => Assert.False(f.Current.IsOpen));   // graceful shutdown closed scanner links
    }

    private HttpRequestMessage Authed(HttpMethod method, string path)
    {
        var req = new HttpRequestMessage(method, path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        return req;
    }

    [Fact]
    public async Task Rejects_missing_or_wrong_tokens()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.GetAsync("/api/scanners")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.GetAsync("/api/scanners?token=wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.GetAsync("/api/hits?token=" + Token[..^1])).StatusCode);
        var wrongBearer = new HttpRequestMessage(HttpMethod.Post, "/api/scanners/shack/command") { Content = JsonContent.Create(new { action = "scan" }) };
        wrongBearer.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "nope");
        var r = await _http.SendAsync(wrongBearer);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.Contains("unauthorized", await r.Content.ReadAsStringAsync());
        Assert.Empty(_fakes["shack"].ControlCommands);

        using var ws = new ClientWebSocket();
        await Assert.ThrowsAnyAsync<WebSocketException>(() => ws.ConnectAsync(new Uri($"ws://{_base.Authority}/ws?token=wrong"), CancellationToken.None));

        Assert.Equal(HttpStatusCode.OK, (await _http.GetAsync("/api/scanners?token=" + Uri.EscapeDataString(Token))).StatusCode);
    }

    [Fact]
    public async Task Serves_the_self_contained_page_without_a_token()
    {
        var r = await _http.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("text/html", r.Content.Headers.ContentType!.MediaType);
        var html = await r.Content.ReadAsStringAsync();
        Assert.Contains("<title>SDS Studio Station</title>", html);
        Assert.EndsWith("</html>", html.TrimEnd());
        Assert.DoesNotContain("http://", html);    // no external requests
        Assert.DoesNotContain("https://", html);
        Assert.DoesNotContain(Token, html);
        Assert.Contains("default-src 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("no-referrer", r.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task Lists_scanners_and_gets_one()
    {
        var list = await (await _http.SendAsync(Authed(HttpMethod.Get, "/api/scanners"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, list.GetArrayLength());
        var shack = list[0];
        Assert.Equal("shack", shack.GetProperty("id").GetString());
        Assert.Equal("Shack SDS200", shack.GetProperty("name").GetString());
        Assert.Equal("connected", shack.GetProperty("status").GetString());
        Assert.Equal("DeQuincy Fire Department", shack.GetProperty("channel").GetString());
        Assert.Equal("SDS200", shack.GetProperty("model").GetString());

        var one = await _http.SendAsync(Authed(HttpMethod.Get, "/api/scanners/mobile"));
        Assert.Equal("Engine 1", (await one.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("channel").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await _http.SendAsync(Authed(HttpMethod.Get, "/api/scanners/nope"))).StatusCode);
    }

    [Fact]
    public async Task Command_post_reaches_the_scanner()
    {
        var req = Authed(HttpMethod.Post, "/api/scanners/shack/command");
        req.Content = JsonContent.Create(new { action = "hold", level = "department" });
        var r = await _http.SendAsync(req);
        var body = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.True(body.GetProperty("ok").GetBoolean());
        Assert.Equal("ok", body.GetProperty("outcome").GetString());
        Assert.Equal(new[] { "HLD,DEPT,286,283\r" }, _fakes["shack"].ControlCommands);
        Assert.Empty(_fakes["mobile"].ControlCommands);

        var bad = Authed(HttpMethod.Post, "/api/scanners/shack/command");
        bad.Content = JsonContent.Create(new { action = "explode" });
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.SendAsync(bad)).StatusCode);

        var garbage = Authed(HttpMethod.Post, "/api/scanners/shack/command");
        garbage.Content = new StringContent("{not json", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.SendAsync(garbage)).StatusCode);

        var unknown = Authed(HttpMethod.Post, "/api/scanners/nope/command");
        unknown.Content = JsonContent.Create(new { action = "scan" });
        Assert.Equal(HttpStatusCode.NotFound, (await _http.SendAsync(unknown)).StatusCode);
    }

    [Fact]
    public async Task WebSocket_pushes_state_and_hits()
    {
        using var ws = new ClientWebSocket();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await ws.ConnectAsync(new Uri($"ws://{_base.Authority}/ws?token={Uri.EscapeDataString(Token)}"), cts.Token);

        var hello = await ReceiveJsonAsync(ws, cts.Token);
        Assert.Equal("hello", hello.GetProperty("type").GetString());
        Assert.Equal(2, hello.GetProperty("scanners").GetArrayLength());
        Assert.Equal(250, hello.GetProperty("pushIntervalMs").GetInt32());

        // Each poll bumps the snapshot version, so state pushes keep coming.
        var state = await ReceiveUntilAsync(ws, m => m.GetProperty("type").GetString() == "state", cts.Token);
        Assert.Contains(state.GetProperty("scanner").GetProperty("id").GetString(), new[] { "shack", "mobile" });

        // Receiving shows up live, then the finished hit arrives as its own message and in /api/hits.
        _fakes["mobile"].Mute = "Unmute";
        var rx = await ReceiveUntilAsync(ws, m => m.GetProperty("type").GetString() == "state"
            && m.GetProperty("scanner").GetProperty("id").GetString() == "mobile"
            && m.GetProperty("scanner").GetProperty("receiving").GetBoolean(), cts.Token);
        Assert.Equal("Engine 1", rx.GetProperty("scanner").GetProperty("channel").GetString());
        _fakes["mobile"].Mute = "Mute";
        var hit = await ReceiveUntilAsync(ws, m => m.GetProperty("type").GetString() == "hit", cts.Token);
        Assert.Equal("mobile", hit.GetProperty("hit").GetProperty("scannerId").GetString());
        Assert.Equal("Engine 1", hit.GetProperty("hit").GetProperty("channel").GetString());

        var hits = await (await _http.SendAsync(Authed(HttpMethod.Get, "/api/hits?limit=5"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Engine 1", hits[0].GetProperty("channel").GetString());

        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", cts.Token);
        Assert.Equal(WebSocketState.Closed, ws.State);
    }

    [Fact]
    public async Task Shutdown_closes_open_websockets()
    {
        using var ws = new ClientWebSocket();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await ws.ConnectAsync(new Uri($"ws://{_base.Authority}/ws?token={Uri.EscapeDataString(Token)}"), cts.Token);
        await ReceiveJsonAsync(ws, cts.Token);

        var stopping = _server.StopAsync();
        try
        {
            while (true)
            {
                var r = await ws.ReceiveAsync(new byte[64 * 1024], cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) break;
            }
            Assert.Equal(WebSocketCloseStatus.EndpointUnavailable, ws.CloseStatus);
        }
        catch (WebSocketException) { /* aborted instead of a clean close is acceptable */ }
        await stopping.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.All(_host.Snapshots(), s => Assert.Equal(ScannerStatus.Stopped, s.Status));
    }

    private static async Task<JsonElement> ReceiveJsonAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[64 * 1024];
        using var ms = new MemoryStream();
        WebSocketReceiveResult r;
        do
        {
            r = await ws.ReceiveAsync(buffer, ct);
            if (r.MessageType == WebSocketMessageType.Close) throw new InvalidOperationException("Server closed the socket.");
            ms.Write(buffer, 0, r.Count);
        } while (!r.EndOfMessage);
        return JsonDocument.Parse(ms.ToArray()).RootElement.Clone();
    }

    private static async Task<JsonElement> ReceiveUntilAsync(ClientWebSocket ws, Func<JsonElement, bool> match, CancellationToken ct)
    {
        while (true)
        {
            var m = await ReceiveJsonAsync(ws, ct);
            if (match(m)) return m;
        }
    }
}

[Collection(SerialIoCollection.Name)]
public class StationServerHttpsTests
{
    [Fact]
    public async Task Https_serves_page_and_api_with_a_generated_certificate()
    {
        var fakes = new Dictionary<string, FakeScanner> { ["a"] = new() };
        var host = new StationHost([StationHostTests.Udp("a")], StationHostTests.FastOptions(fakes));
        await using var server = StationServer.Create(new ServerOptions { Port = 0, Bind = "127.0.0.1", Token = "tls-token", Https = true }, host, l => l.ClearProviders());
        await server.StartAsync();
        var url = new Uri(server.Urls.Single());
        Assert.Equal("https", url.Scheme);

        using var handler = new HttpClientHandler
        {
            // Self-signed by design; the test accepts it the way a user taps "continue" once in the browser.
            ServerCertificateCustomValidationCallback = (_, cert, _, _) => cert!.Subject.Contains("SDS Studio Station"),
        };
        using var http = new HttpClient(handler) { BaseAddress = url, Timeout = TimeSpan.FromSeconds(10) };
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/scanners")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/scanners?token=tls-token")).StatusCode);
    }
}
