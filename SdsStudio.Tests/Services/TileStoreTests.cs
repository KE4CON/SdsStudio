using System.Net;
using System.Net.Http.Headers;
using SdsStudio.Core.Geo;
using SdsStudio.Services.Maps;

namespace SdsStudio.Tests.Services;

public sealed class TileStoreTests : IDisposable
{
    private static readonly byte[] TileBytes = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];
    private static readonly TileId Tile = new(10, 260, 379);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sds-tiles-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    /// <summary>Records requests and answers with a programmable response.</summary>
    private sealed class FakeHandler : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => Ok();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(Respond(request));
        }

        public static HttpResponseMessage Ok(TimeSpan? maxAge = null, string? etag = "\"abc\"")
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(TileBytes) };
            if (maxAge is { } m) r.Headers.CacheControl = new CacheControlHeaderValue { MaxAge = m };
            if (etag is not null) r.Headers.ETag = EntityTagHeaderValue.Parse(etag);
            return r;
        }
    }

    private TileStore Store(FakeHandler h, TileServerOptions? o = null) =>
        new(o ?? new TileServerOptions(), _dir, h, () => _now);

    [Fact]
    public async Task Sends_identifying_user_agent_to_the_osm_https_url_without_no_cache()
    {
        var h = new FakeHandler();
        using var store = Store(h);
        var bytes = await store.GetTileAsync(Tile, CancellationToken.None);

        Assert.Equal(TileBytes, bytes);
        var req = Assert.Single(h.Requests);
        Assert.Equal("https://tile.openstreetmap.org/10/260/379.png", req.RequestUri!.ToString());
        var ua = string.Join(" ", req.Headers.UserAgent.Select(p => p.ToString()));
        Assert.StartsWith("SdsStudio/", ua);
        Assert.Contains("github.com/KE4CON/SdsStudio", ua);
        Assert.False(req.Headers.CacheControl?.NoCache ?? false);
        Assert.Empty(req.Headers.Pragma);
        Assert.Equal("© OpenStreetMap contributors", store.Attribution);
    }

    [Fact]
    public async Task Fresh_cached_tile_is_served_from_disk_without_a_request()
    {
        var h = new FakeHandler { Respond = _ => FakeHandler.Ok(TimeSpan.FromHours(1)) };
        using (var store = Store(h)) await store.GetTileAsync(Tile, CancellationToken.None);
        _now = _now.AddMinutes(30);
        using (var store = Store(h)) Assert.Equal(TileBytes, await store.GetTileAsync(Tile, CancellationToken.None));
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Without_cache_headers_tiles_are_kept_at_least_seven_days()
    {
        var h = new FakeHandler { Respond = _ => FakeHandler.Ok(maxAge: null, etag: null) };
        using var store = Store(h);
        await store.GetTileAsync(Tile, CancellationToken.None);
        _now = _now.AddDays(6.9);
        await store.GetTileAsync(Tile, CancellationToken.None);
        Assert.Single(h.Requests);
        _now = _now.AddDays(0.2);
        await store.GetTileAsync(Tile, CancellationToken.None);
        Assert.Equal(2, h.Requests.Count);
    }

    // Regression: a short server max-age (1 h) was used exactly; CLAUDE.md promises a 7-day floor.
    [Fact]
    public async Task Short_server_max_age_is_raised_to_the_seven_day_floor()
    {
        var h = new FakeHandler { Respond = _ => FakeHandler.Ok(TimeSpan.FromHours(1)) };
        using var store = Store(h);
        await store.GetTileAsync(Tile, CancellationToken.None);
        _now = _now.AddDays(6.9);
        await store.GetTileAsync(Tile, CancellationToken.None);
        Assert.Single(h.Requests);                 // still fresh, despite max-age=3600
        _now = _now.AddDays(0.2);
        await store.GetTileAsync(Tile, CancellationToken.None);
        Assert.Equal(2, h.Requests.Count);         // revalidated once the floor lapsed
    }

    [Fact]
    public async Task Longer_server_max_age_is_honored_beyond_the_floor()
    {
        var h = new FakeHandler { Respond = _ => FakeHandler.Ok(TimeSpan.FromDays(30)) };
        using var store = Store(h);
        await store.GetTileAsync(Tile, CancellationToken.None);
        _now = _now.AddDays(29);
        await store.GetTileAsync(Tile, CancellationToken.None);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Expired_tile_is_revalidated_with_etag_and_304_keeps_cached_copy()
    {
        var h = new FakeHandler { Respond = _ => FakeHandler.Ok(TimeSpan.FromHours(1), "\"v1\"") };
        using var store = Store(h);
        await store.GetTileAsync(Tile, CancellationToken.None);

        _now = _now.AddDays(8);                    // past the 7-day freshness floor
        h.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotModified)
        {
            Headers = { CacheControl = new CacheControlHeaderValue { MaxAge = TimeSpan.FromHours(1) } },
        };
        var bytes = await store.GetTileAsync(Tile, CancellationToken.None);

        Assert.Equal(TileBytes, bytes);
        var revalidate = h.Requests[1];
        Assert.Equal("\"v1\"", Assert.Single(revalidate.Headers.IfNoneMatch).ToString());

        // The 304 renewed freshness (max-age, raised to the floor): no request 30 minutes later.
        _now = _now.AddMinutes(30);
        await store.GetTileAsync(Tile, CancellationToken.None);
        Assert.Equal(2, h.Requests.Count);
    }

    [Fact]
    public async Task Network_failure_serves_stale_cache_and_reports_offline_without_throwing()
    {
        var h = new FakeHandler { Respond = _ => FakeHandler.Ok(TimeSpan.FromHours(1)) };
        using var store = Store(h);
        await store.GetTileAsync(Tile, CancellationToken.None);

        _now = _now.AddDays(30);
        h.Respond = _ => throw new HttpRequestException("No route to host");
        var bytes = await store.GetTileAsync(Tile, CancellationToken.None);

        Assert.Equal(TileBytes, bytes);
        Assert.True(store.IsOffline);
        Assert.Contains("No route to host", store.LastError);

        // Uncached tile while offline: null, not an exception.
        Assert.Null(await store.GetTileAsync(Tile with { X = 1 }, CancellationToken.None));

        // Recovery clears the offline flag.
        h.Respond = _ => FakeHandler.Ok();
        await store.GetTileAsync(Tile with { X = 2 }, CancellationToken.None);
        Assert.False(store.IsOffline);
        Assert.Null(store.LastError);
    }

    [Fact]
    public async Task Server_error_returns_null_and_records_status()
    {
        var h = new FakeHandler { Respond = _ => new HttpResponseMessage(HttpStatusCode.Forbidden) };
        using var store = Store(h);
        Assert.Null(await store.GetTileAsync(Tile, CancellationToken.None));
        Assert.Contains("403", store.LastError);
    }

    [Fact]
    public async Task Offline_option_never_touches_the_network()
    {
        var h = new FakeHandler();
        using var store = Store(h, new TileServerOptions { OnlineEnabled = false });
        Assert.Null(await store.GetTileAsync(Tile, CancellationToken.None));
        Assert.Empty(h.Requests);
        Assert.True(store.IsOffline);
    }

    [Fact]
    public async Task Custom_server_url_and_out_of_range_tiles()
    {
        var h = new FakeHandler();
        using var store = Store(h, new TileServerOptions { UrlTemplate = "https://tiles.example.org/osm/{z}/{x}/{y}.png", MaxZoom = 12 });
        await store.GetTileAsync(Tile, CancellationToken.None);
        Assert.Equal("https://tiles.example.org/osm/10/260/379.png", Assert.Single(h.Requests).RequestUri!.ToString());

        Assert.Null(await store.GetTileAsync(new TileId(13, 0, 0), CancellationToken.None)); // above MaxZoom
        Assert.Null(await store.GetTileAsync(new TileId(2, 4, 0), CancellationToken.None));  // x out of range
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Cache_lives_under_the_given_directory_per_server()
    {
        var h = new FakeHandler();
        using var store = Store(h);
        await store.GetTileAsync(Tile, CancellationToken.None);
        Assert.StartsWith(_dir, store.CacheDirectory);
        Assert.Contains("tile.openstreetmap.org", store.CacheDirectory);
        Assert.True(File.Exists(Path.Combine(store.CacheDirectory, "10", "260", "379.tile")));
    }
}
