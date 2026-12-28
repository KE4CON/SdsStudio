using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using SdsStudio.Services.Station;

namespace SdsStudio.Server;

/// <summary>A finished hit as the web page / API sees it (flat, camelCase JSON).</summary>
public sealed record HitDto(
    string ScannerId, string ScannerName, DateTime Start, DateTime End, int Seconds, string FavoritesList,
    string System, string Department, string Channel, string Frequency, string Tgid, string ServiceType)
{
    public static HitDto From(StationHit h) => new(h.ScannerId, h.ScannerName, h.Hit.Start, h.Hit.End,
        (int)Math.Round(h.Hit.Duration.TotalSeconds), h.Hit.FavoritesList, h.Hit.System, h.Hit.Department,
        h.Hit.Channel, h.Hit.Frequency, h.Hit.Tgid, h.Hit.ServiceType);
}

public sealed record CommandResponse(bool Ok, string Outcome, string Message);

/// <summary>
/// The web side of the station: ASP.NET Core minimal APIs + WebSockets over a <see cref="StationHost"/>.
/// Serves the self-contained phone page, a small JSON API and a live WebSocket feed. Every API and
/// WebSocket request must carry the access token (<c>?token=</c> or <c>Authorization: Bearer</c>);
/// the page itself holds no data and is served to anyone so it can ask for the token.
/// This class never speaks the scanner protocol — commands go through <see cref="StationHost"/>.
/// </summary>
public sealed class StationServer : IAsyncDisposable
{
    /// <summary>State pushes per scanner are at most this often (~4 Hz).</summary>
    public static readonly TimeSpan PushInterval = TimeSpan.FromMilliseconds(250);
    public const int DefaultHitLimit = 50, MaxHitLimit = 500;
    private const int HitQueuePerClient = 100;
    private const long MaxRequestBodyBytes = 16 * 1024;
    private const int MaxIncomingWsMessageBytes = 4 * 1024;
    /// <summary>The only audio format sent: G.711 μ-law, mono (one byte per sample).</summary>
    public const string AudioCodec = "mulaw";
    private static readonly TimeSpan WebSocketKeepAlive = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(2);

    public static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private readonly ServerOptions _options;
    private readonly StationHost _host;
    private readonly WebApplication _app;
    private readonly ILogger _log;
    private readonly byte[] _tokenHash;
    private X509Certificate2? _certificate;
    private int _stopped;

    private StationServer(ServerOptions options, StationHost host, WebApplication app, X509Certificate2? cert)
    {
        _options = options;
        _host = host;
        _app = app;
        _certificate = cert;
        _log = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Station");
        _tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(options.Token));
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return o;
    }

    /// <summary>Builds (but doesn't start) the web host. Refuses an empty token.</summary>
    public static StationServer Create(ServerOptions options, StationHost host, Action<ILoggingBuilder>? configureLogging = null)
    {
        if (string.IsNullOrWhiteSpace(options.Token))
            throw new ArgumentException("Refusing to run the web remote without an access token.", nameof(options));

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = [],
            ContentRootPath = AppContext.BaseDirectory,
            ApplicationName = typeof(StationServer).Assembly.GetName().Name,
        });

        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "yyyy-MM-dd HH:mm:ss "; });
        builder.Logging.SetMinimumLevel(LogLevel.Information);
        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.Logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Warning);
        configureLogging?.Invoke(builder.Logging);

        builder.Services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        });

        X509Certificate2? cert = options.Https ? SelfSignedCertificate.Create() : null;
        if (options.Https) builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
            void Configure(Microsoft.AspNetCore.Server.Kestrel.Core.ListenOptions lo) { if (cert is not null) lo.UseHttps(cert); }
            if (options.Bind == "localhost") k.ListenLocalhost(options.Port, Configure);
            else k.Listen(IPAddress.Parse(options.Bind), options.Port, Configure);
        });

        var app = builder.Build();
        var server = new StationServer(options, host, app, cert);
        server.MapRoutes();
        return server;
    }

    /// <summary>The addresses actually bound (port 0 resolves to the real port once started).</summary>
    public IReadOnlyList<string> Urls => _app.Urls.ToList();

    /// <summary>Starts the scanners' polling loops, then the web listener. Throws if the port can't be bound.</summary>
    public async Task StartAsync(CancellationToken ct = default)
    {
        _host.Start();
        await _app.StartAsync(ct);
    }

    /// <summary>Completes when the process is asked to stop (Ctrl+C, SIGTERM from systemd).</summary>
    public Task WaitForShutdownAsync(CancellationToken ct = default) => _app.WaitForShutdownAsync(ct);

    /// <summary>Closes web connections, then every scanner connection (ending open hits).</summary>
    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 1) return;
        try { await _app.StopAsync(); }
        catch (Exception ex) { _log.LogWarning("Web shutdown: {Message}", ex.Message); }
        await _host.StopAsync();
        _log.LogInformation("Station stopped; scanner connections closed.");
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        await _app.DisposeAsync();
        _certificate?.Dispose();
        _certificate = null;
    }

    // ---- routes ---------------------------------------------------------------------------

    private void MapRoutes()
    {
        var app = _app;
        app.Use(async (ctx, next) =>
        {
            var h = ctx.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["Referrer-Policy"] = "no-referrer";          // the page URL may carry ?token=
            h["X-Frame-Options"] = "DENY";
            h["Cache-Control"] = "no-store";
            var path = ctx.Request.Path;
            if ((path.StartsWithSegments("/api") || path.StartsWithSegments("/ws")) && !IsAuthorized(ctx.Request))
            {
                _log.LogWarning("Rejected {Method} {Path} from {Remote}: missing or wrong token.",
                    ctx.Request.Method, path.Value, ctx.Connection.RemoteIpAddress);
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                ctx.Response.Headers.WWWAuthenticate = "Bearer";
                await ctx.Response.WriteAsJsonAsync(new { error = "unauthorized", message = "Missing or wrong access token." }, JsonOptions);
                return;
            }
            await next(ctx);
        });
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = WebSocketKeepAlive });

        app.MapGet("/", (HttpContext ctx) =>
        {
            ctx.Response.Headers.ContentSecurityPolicy =
                "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; " +
                "connect-src 'self' ws: wss:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
            return Results.Content(WebRemotePage.Html, "text/html; charset=utf-8");
        });

        app.MapGet("/api/scanners", () => Results.Json(_host.Snapshots(), JsonOptions));

        app.MapGet("/api/scanners/{id}", (string id) =>
            _host.Find(id) is { } s ? Results.Json(s.Snapshot, JsonOptions)
                                    : Results.Json(new { error = "not_found", message = $"No scanner with id '{id}'." }, JsonOptions, statusCode: 404));

        app.MapPost("/api/scanners/{id}/command", async (string id, HttpContext ctx) =>
        {
            StationCommand? command;
            try { command = await ctx.Request.ReadFromJsonAsync<StationCommand>(JsonOptions, ctx.RequestAborted); }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or BadHttpRequestException)
            {
                return Results.Json(new CommandResponse(false, "invalid", $"Body must be JSON like {{\"action\":\"hold\"}}: {ex.Message}"), JsonOptions, statusCode: 400);
            }
            if (command is null || string.IsNullOrWhiteSpace(command.Action))
                return Results.Json(new CommandResponse(false, "invalid", "Missing \"action\"."), JsonOptions, statusCode: 400);

            var result = await _host.ExecuteAsync(id, command, ctx.RequestAborted);
            _log.Log(result.Ok ? LogLevel.Information : LogLevel.Warning,
                "Command {Action}{Level} on {Scanner} from {Remote}: {Outcome} — {Message}",
                command.Action, command.Level is null ? "" : $" ({command.Level})", id, ctx.Connection.RemoteIpAddress, result.Outcome, result.Message);
            var status = result.Outcome switch
            {
                CommandOutcome.Ok => 200,
                CommandOutcome.Invalid => 400,
                CommandOutcome.UnknownScanner => 404,
                CommandOutcome.NotConnected => 409,
                _ => 502,
            };
            return Results.Json(new CommandResponse(result.Ok, JsonNamingPolicy.CamelCase.ConvertName(result.Outcome.ToString()), result.Message),
                JsonOptions, statusCode: status);
        });

        app.MapGet("/api/hits", (int? limit, string? scanner) =>
        {
            var n = Math.Clamp(limit ?? DefaultHitLimit, 1, MaxHitLimit);
            return Results.Json(_host.RecentHits(n, scanner).Select(HitDto.From), JsonOptions);
        });

        app.Map("/ws", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                await ctx.Response.WriteAsync("WebSocket only.");
                return;
            }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            var remote = ctx.Connection.RemoteIpAddress;
            _log.LogInformation("Web remote connected from {Remote}.", remote);
            await RunSocketAsync(ws, ctx.RequestAborted, ct => SendStateAsync(ws, ct));
            _log.LogInformation("Web remote from {Remote} disconnected.", remote);
        });

        app.Map("/ws/scanner", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                await ctx.Response.WriteAsync("WebSocket only.");
                return;
            }
            var id = ctx.Request.Query["scanner"].ToString();
            var remote = ctx.Connection.RemoteIpAddress;
            if (_host.Find(id) is not { } scanner)
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                await ctx.Response.WriteAsJsonAsync(new { error = "not_found", message = $"No scanner with id '{id}'." }, JsonOptions);
                return;
            }
            using var relay = scanner.TryOpenRelay();
            if (relay is null)
            {
                _log.LogWarning("Refused SDS Studio at {Remote} for {Scanner}: too many computers already.", remote, id);
                ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await ctx.Response.WriteAsJsonAsync(new { error = "busy", message = "Too many computers are using this scanner already." }, JsonOptions);
                return;
            }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            _log.LogInformation("SDS Studio at {Remote} is using {Scanner}.", remote, id);
            await RunRelayAsync(ws, relay, ctx);
            _log.LogInformation("SDS Studio at {Remote} stopped using {Scanner}.", remote, id);
        });

        app.Map("/ws/audio", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                await ctx.Response.WriteAsync("WebSocket only.");
                return;
            }
            var id = ctx.Request.Query["scanner"].ToString();
            var remote = ctx.Connection.RemoteIpAddress;
            if (_host.Find(id)?.Audio is not { } audio)
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                await ctx.Response.WriteAsJsonAsync(new { error = "no_audio", message = $"No scanner '{id}' with network audio." }, JsonOptions);
                return;
            }
            using var listener = audio.TryListen();
            if (listener is null)
            {
                _log.LogWarning("Refused an audio listener from {Remote} for {Scanner}: too many already.", remote, id);
                ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await ctx.Response.WriteAsJsonAsync(new { error = "busy", message = "Too many people are listening already." }, JsonOptions);
                return;
            }
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
            _log.LogInformation("Audio listener for {Scanner} connected from {Remote}.", id, remote);
            await RunSocketAsync(ws, ctx.RequestAborted, ct => SendAudioAsync(ws, audio, listener, ct));
            _log.LogInformation("Audio listener for {Scanner} from {Remote} left.", id, remote);
        });
    }

    /// <summary>Token from "Authorization: Bearer …" or "?token=". Compared as SHA-256 hashes in constant time.</summary>
    private bool IsAuthorized(HttpRequest request)
    {
        string? presented = null;
        var auth = request.Headers.Authorization.ToString();
        const string bearer = "Bearer ";
        if (auth.StartsWith(bearer, StringComparison.OrdinalIgnoreCase)) presented = auth[bearer.Length..].Trim();
        else if (request.Query.TryGetValue("token", out var q)) presented = q.ToString();
        if (string.IsNullOrEmpty(presented)) return false;
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(presented)), _tokenHash);
    }

    // ---- WebSocket --------------------------------------------------------------------------

    /// <summary>
    /// SDS Studio on another computer, using the scanner through this station. Incoming text = one scanner
    /// command; outgoing {type:"data",text} = the scanner's words, {type:"error",message} = the station lost it.
    /// </summary>
    private async Task RunRelayAsync(WebSocket ws, StationRelay relay, HttpContext ctx) =>
        await RunSocketAsync(ws, ctx.RequestAborted, async ct =>
        {
            await foreach (var m in relay.Outgoing.ReadAllAsync(ct))
                await (m.IsError ? SendAsync(ws, new { type = "error", message = m.Text }, ct)
                                 : SendAsync(ws, new { type = "data", text = m.Text }, ct));
        }, async (command, ct) =>
        {
            var outcome = await relay.HandleAsync(command, ct);
            if (outcome is RelayOutcome.Refused)
                _log.LogWarning("Refused a scanner command from {Remote}: it is not one SDS Studio uses.", ctx.Connection.RemoteIpAddress);
        });

    /// <summary>
    /// Runs <paramref name="send"/> until the client leaves or the server stops, then closes the socket
    /// properly. Incoming text goes to <paramref name="receiveText"/>, or is ignored; a close ends the session.
    /// </summary>
    private async Task RunSocketAsync(WebSocket ws, CancellationToken aborted, Func<CancellationToken, Task> send,
        Func<string, CancellationToken, Task>? receiveText = null)
    {
        // The send loop stops on client abort or server shutdown. The receive side only stops on client
        // abort or a close frame, so on shutdown we can still send a proper close and wait for the reply.
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(aborted, _app.Lifetime.ApplicationStopping);
        using var receiveCts = CancellationTokenSource.CreateLinkedTokenSource(aborted);
        var receive = ReceiveUntilClosedAsync(ws, receiveCts.Token, cts, receiveText);
        try { await send(cts.Token); }
        catch (OperationCanceledException) { }
        catch (WebSocketException ex) { _log.LogDebug("WebSocket ended: {Message}", ex.Message); }
        finally
        {
            if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                var status = _app.Lifetime.ApplicationStopping.IsCancellationRequested
                    ? WebSocketCloseStatus.EndpointUnavailable : WebSocketCloseStatus.NormalClosure;
                using var closeCts = new CancellationTokenSource(CloseTimeout);
                try { await ws.CloseOutputAsync(status, "bye", closeCts.Token); }
                catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or ObjectDisposedException) { }
            }
            try { await receive.WaitAsync(CloseTimeout); }
            catch (TimeoutException) { receiveCts.Cancel(); }
            try { await receive; } catch (Exception ex) when (ex is WebSocketException or OperationCanceledException) { }
        }
    }

    /// <summary>
    /// Text messages {type:"audio",codec,sampleRate,channels} (before the first sound and whenever the rate
    /// changes) and {type:"status",state,error} (whenever the scanner's audio connection changes); every
    /// binary message is sound in that format.
    /// </summary>
    private static async Task SendAudioAsync(WebSocket ws, StationAudio audio, StationAudioListener listener, CancellationToken ct)
    {
        var rate = 0;
        SdsStudio.Services.Audio.AudioPlayerStatus? sent = null;
        async Task SendStatusIfChangedAsync()
        {
            var s = audio.Status;
            if (sent is not null && sent.State == s.State && sent.LastError == s.LastError) return;
            sent = s;
            await SendAsync(ws, new { type = "status", state = s.State, error = s.LastError }, ct);
        }

        await SendStatusIfChangedAsync();
        await foreach (var chunk in listener.Reader.ReadAllAsync(ct))
        {
            await SendStatusIfChangedAsync();
            if (chunk.MuLaw.Length == 0) continue;
            if (chunk.SampleRate != rate)
            {
                rate = chunk.SampleRate;
                await SendAsync(ws, new { type = "audio", codec = AudioCodec, sampleRate = rate, channels = 1 }, ct);
            }
            await ws.SendAsync(chunk.MuLaw, WebSocketMessageType.Binary, true, ct);
        }
    }

    /// <summary>
    /// Sends {type:"hello",scanners,hits} once, then {type:"state",scanner} whenever a scanner's
    /// snapshot changes (at most every <see cref="PushInterval"/>) and {type:"hit",hit} for each
    /// finished hit.
    /// </summary>
    private async Task SendStateAsync(WebSocket ws, CancellationToken ct)
    {
        var hits = Channel.CreateBounded<StationHit>(new BoundedChannelOptions(HitQueuePerClient) { FullMode = BoundedChannelFullMode.DropOldest });
        void OnHit(StationHit h) => hits.Writer.TryWrite(h);
        _host.HitLogged += OnHit;
        try
        {
            var snapshots = _host.Snapshots();
            await SendAsync(ws, new
            {
                type = "hello",
                pushIntervalMs = (int)PushInterval.TotalMilliseconds,
                scanners = snapshots,
                hits = _host.RecentHits(DefaultHitLimit).Select(HitDto.From),
            }, ct);
            var sent = snapshots.ToDictionary(s => s.Id, s => s.Version);

            while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                await Task.Delay(PushInterval, ct);
                while (hits.Reader.TryRead(out var h))
                    await SendAsync(ws, new { type = "hit", hit = HitDto.From(h) }, ct);
                foreach (var s in _host.Snapshots())
                {
                    if (sent.TryGetValue(s.Id, out var v) && v == s.Version) continue;
                    sent[s.Id] = s.Version;
                    await SendAsync(ws, new { type = "state", scanner = s }, ct);
                }
            }
        }
        finally { _host.HitLogged -= OnHit; }
    }

    private static async Task ReceiveUntilClosedAsync(WebSocket ws, CancellationToken ct, CancellationTokenSource session,
        Func<string, CancellationToken, Task>? receiveText)
    {
        var buffer = new byte[MaxIncomingWsMessageBytes];
        try
        {
            while (!ct.IsCancellationRequested && ws.State is WebSocketState.Open or WebSocketState.CloseSent)
            {
                var r = await ws.ReceiveAsync(buffer, ct);
                if (r.MessageType == WebSocketMessageType.Close) break;
                if (receiveText is null) continue;
                // Every valid message is one short text line; anything else isn't SDS Studio talking.
                if (!r.EndOfMessage || r.MessageType != WebSocketMessageType.Text) break;
                await receiveText(Encoding.UTF8.GetString(buffer, 0, r.Count), session.Token);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException) { }
        finally { try { session.Cancel(); } catch (ObjectDisposedException) { } }
    }

    private static Task SendAsync(WebSocket ws, object payload, CancellationToken ct) =>
        ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions), WebSocketMessageType.Text, true, ct);
}
