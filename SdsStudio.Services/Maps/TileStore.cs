using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SdsStudio.Core.Geo;

namespace SdsStudio.Services.Maps;

/// <summary>Where map tiles come from. Settings-driven so the server can change without a software update.</summary>
public sealed record TileServerOptions
{
    /// <summary>OpenStreetMap's standard tile layer. The policy requires this exact HTTPS host (no a/b/c subdomains).</summary>
    public const string OpenStreetMapUrl = "https://tile.openstreetmap.org/{z}/{x}/{y}.png";
    public const string OpenStreetMapAttribution = "© OpenStreetMap contributors";

    /// <summary>URL template with {z}, {x}, {y} placeholders.</summary>
    public string UrlTemplate { get; init; } = OpenStreetMapUrl;

    /// <summary>Attribution text the map must draw visibly (the OSM policy forbids hiding it).</summary>
    public string Attribution { get; init; } = OpenStreetMapAttribution;

    public int MaxZoom { get; init; } = WebMercator.MaxZoom;

    /// <summary>
    /// Freshness used when the server sends no usable caching headers. The OSM policy requires at
    /// least 7 days in that case.
    /// </summary>
    public TimeSpan FallbackFreshness { get; init; } = TimeSpan.FromDays(7);

    /// <summary>
    /// Floor on how long a downloaded tile is kept fresh, even when the server's Cache-Control/Expires
    /// say less (project decision, CLAUDE.md "Map (Phase 9)": "cache headers honored with a 7-day
    /// floor"). The OSM policy's own minimum is 7 days for clients that cannot read the headers; a
    /// longer local lifetime only ever reduces load on the volunteer-run servers, and the tile is
    /// revalidated with its ETag once the floor lapses.
    /// </summary>
    public TimeSpan MinimumFreshness { get; init; } = TimeSpan.FromDays(7);

    /// <summary>Maximum simultaneous downloads — kept small to be polite to a volunteer-run server.</summary>
    public int MaxConcurrentDownloads { get; init; } = 2;

    /// <summary>Set false to never touch the network (cache only, then the grid).</summary>
    public bool OnlineEnabled { get; init; } = true;

    /// <summary>
    /// Stable, distinct User-Agent naming the app and a contact URL, as the OSM tile policy requires
    /// (library default agents such as the bare .NET one are banned).
    /// </summary>
    public static string DefaultUserAgent
    {
        get
        {
            var v = typeof(TileServerOptions).Assembly.GetName().Version ?? new Version(0, 0);
            return $"SdsStudio/{v.Major}.{v.Minor}.{v.Build} (+https://github.com/KE4CON/SdsStudio)";
        }
    }

    public string UserAgent { get; init; } = DefaultUserAgent;

    public Uri BuildUri(TileId t) => new(UrlTemplate
        .Replace("{z}", t.Zoom.ToString(CultureInfo.InvariantCulture))
        .Replace("{x}", t.X.ToString(CultureInfo.InvariantCulture))
        .Replace("{y}", t.Y.ToString(CultureInfo.InvariantCulture)));
}

/// <summary>Supplies encoded tile images (PNG/JPEG bytes). Never throws for network/disk failures.</summary>
public interface ITileSource
{
    string Attribution { get; }
    int MaxZoom { get; }

    /// <summary>The tile's image bytes, or null if neither the cache nor the network has it.</summary>
    Task<byte[]?> GetTileAsync(TileId tile, CancellationToken ct);

    /// <summary>True after a network failure, until a download succeeds again.</summary>
    bool IsOffline { get; }

    /// <summary>The most recent failure, for a status line. Null when the last request succeeded.</summary>
    string? LastError { get; }
}

/// <summary>
/// Downloads raster tiles and keeps them in an on-disk cache, following the OpenStreetMap tile
/// usage policy (operations.osmfoundation.org/policies/tiles/):
/// - a distinct User-Agent with contact info; HTTPS only to the configured host;
/// - only tiles the map asks for (the caller requests the visible view — no prefetch/bulk);
/// - honours Cache-Control max-age / Expires, else caches 7 days; never sends no-cache;
/// - revalidates expired tiles with If-None-Match / If-Modified-Since (304 keeps the cached copy);
/// - offline: serves stale cache when the network fails, and reports the failure instead of throwing.
/// </summary>
public sealed class TileStore : ITileSource, IDisposable
{
    private const string MetaExtension = ".json";
    private const string TileExtension = ".tile";

    private readonly TileServerOptions _options;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string _cacheDir;
    private readonly SemaphoreSlim _gate;
    private readonly ConcurrentDictionary<TileId, Task<byte[]?>> _inFlight = new();
    private readonly Func<DateTimeOffset> _now;

    public TileStore(TileServerOptions options, string cacheDirectory, HttpMessageHandler? handler = null, Func<DateTimeOffset>? clock = null)
    {
        _options = options;
        _now = clock ?? (() => DateTimeOffset.UtcNow);
        _ownsHttp = true;
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.DefaultRequestHeaders.UserAgent.Clear();
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", options.UserAgent);
        _http.DefaultRequestVersion = HttpVersion.Version20;
        _http.DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
        _http.Timeout = TimeSpan.FromSeconds(20);
        // Separate cache per tile server so switching servers never mixes imagery.
        _cacheDir = Path.Combine(cacheDirectory, SafeHostFolder(options.UrlTemplate));
        _gate = new SemaphoreSlim(Math.Max(1, options.MaxConcurrentDownloads));
    }

    /// <summary>The OS app-data folder for tiles: e.g. %APPDATA%\SdsStudio\tiles, ~/.config/SdsStudio/tiles, ~/Library/Application Support/SdsStudio/tiles.</summary>
    public static string DefaultCacheDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "SdsStudio", "tiles");

    public string Attribution => _options.Attribution;
    public int MaxZoom => _options.MaxZoom;
    public string CacheDirectory => _cacheDir;
    /// <summary>True when online tiles are turned off, or after a network failure until a download succeeds.</summary>
    public bool IsOffline => !_options.OnlineEnabled || _networkFailed;
    private volatile bool _networkFailed;
    public string? LastError { get; private set; }

    public Task<byte[]?> GetTileAsync(TileId tile, CancellationToken ct)
    {
        if (tile.Zoom < 0 || tile.Zoom > _options.MaxZoom) return Task.FromResult<byte[]?>(null);
        var n = WebMercator.TileCount(tile.Zoom);
        if (tile.X < 0 || tile.Y < 0 || tile.X >= n || tile.Y >= n) return Task.FromResult<byte[]?>(null);
        // Coalesce duplicate requests for the same tile (repaints ask again while a download runs).
        // The entry is removed before the result is published, so a later call always re-checks
        // the cache's freshness instead of reusing a finished task.
        var tcs = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var task = _inFlight.GetOrAdd(tile, tcs.Task);
        if (!ReferenceEquals(task, tcs.Task)) return task;
        _ = RunAsync();
        return task;

        async Task RunAsync()
        {
            byte[]? result = null;
            try { result = await FetchAsync(tile, ct).ConfigureAwait(false); }
            catch (Exception ex)
            {
                // FetchAsync handles expected failures; anything else is recorded, never thrown to the map.
                Record($"Unexpected tile error ({tile}): {ex.Message}");
            }
            finally
            {
                _inFlight.TryRemove(new KeyValuePair<TileId, Task<byte[]?>>(tile, tcs.Task));
                tcs.TrySetResult(result);
            }
        }
    }

    private async Task<byte[]?> FetchAsync(TileId tile, CancellationToken ct)
    {
        var (dataPath, metaPath) = Paths(tile);
        byte[]? cached = null;
        TileMeta? meta = null;
        try
        {
            if (File.Exists(dataPath))
            {
                cached = await File.ReadAllBytesAsync(dataPath, ct).ConfigureAwait(false);
                if (File.Exists(metaPath))
                    meta = JsonSerializer.Deserialize<TileMeta>(await File.ReadAllTextAsync(metaPath, ct).ConfigureAwait(false));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Record($"Tile cache read failed ({tile}): {ex.Message}");
            cached = null; meta = null;
        }

        if (cached is not null && meta is not null && meta.Expires > _now()) return cached;
        if (!_options.OnlineEnabled) return cached;

        try
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, _options.BuildUri(tile));
                if (cached is not null && meta is not null)
                {
                    if (!string.IsNullOrEmpty(meta.ETag) && EntityTagHeaderValue.TryParse(meta.ETag, out var etag))
                        req.Headers.IfNoneMatch.Add(etag);
                    if (meta.LastModified is { } lm) req.Headers.IfModifiedSince = lm;
                }
                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);

                if (resp.StatusCode == HttpStatusCode.NotModified && cached is not null && meta is not null)
                {
                    meta = meta with { Expires = ExpiryFrom(resp) };
                    await WriteMetaAsync(metaPath, meta, ct).ConfigureAwait(false);
                    MarkOnline();
                    return cached;
                }
                if (!resp.IsSuccessStatusCode)
                {
                    Record($"Tile server returned {(int)resp.StatusCode} {resp.ReasonPhrase} for {tile}.");
                    return cached;
                }

                var bytes = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                var newMeta = new TileMeta(
                    resp.Headers.ETag?.ToString(),
                    resp.Content.Headers.LastModified,
                    ExpiryFrom(resp));
                await WriteTileAsync(dataPath, metaPath, bytes, newMeta, ct).ConfigureAwait(false);
                MarkOnline();
                return bytes;
            }
            finally { _gate.Release(); }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return cached;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            _networkFailed = true;
            Record($"Map tiles unavailable ({ex.Message}). Showing cached tiles and the grid.");
            return cached; // stale-if-error: an old tile beats a blank square
        }
    }

    private DateTimeOffset ExpiryFrom(HttpResponseMessage resp)
    {
        var now = _now();
        var cc = resp.Headers.CacheControl;
        DateTimeOffset expires;
        if (cc?.MaxAge is { } maxAge) expires = now + maxAge;
        else if (resp.Content.Headers.Expires is { } exp) expires = exp;
        else expires = now + _options.FallbackFreshness;
        // Headers are read (max-age first, then Expires), then never allowed below the 7-day floor.
        var floor = now + _options.MinimumFreshness;
        return expires < floor ? floor : expires;
    }

    private async Task WriteTileAsync(string dataPath, string metaPath, byte[] bytes, TileMeta meta, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dataPath)!);
            var tmp = dataPath + ".part";
            await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
            File.Move(tmp, dataPath, overwrite: true);
            await WriteMetaAsync(metaPath, meta, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Record($"Tile cache write failed: {ex.Message}");
        }
    }

    private async Task WriteMetaAsync(string metaPath, TileMeta meta, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(metaPath)!);
            await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(meta), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Record($"Tile cache write failed: {ex.Message}");
        }
    }

    private (string Data, string Meta) Paths(TileId t)
    {
        var dir = Path.Combine(_cacheDir, t.Zoom.ToString(CultureInfo.InvariantCulture), t.X.ToString(CultureInfo.InvariantCulture));
        var name = t.Y.ToString(CultureInfo.InvariantCulture);
        return (Path.Combine(dir, name + TileExtension), Path.Combine(dir, name + MetaExtension));
    }

    private void MarkOnline() { _networkFailed = false; LastError = null; }

    private void Record(string message)
    {
        LastError = message;
        System.Diagnostics.Trace.WriteLine("[TileStore] " + message);
    }

    private static string SafeHostFolder(string template)
    {
        var host = Uri.TryCreate(template.Replace("{z}", "0").Replace("{x}", "0").Replace("{y}", "0"), UriKind.Absolute, out var u)
            ? u.Host : "custom";
        var safe = new string(host.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' ? c : '_').ToArray());
        // Different paths on the same host (e.g. two layers) must not share a folder.
        var hash = (uint)template.Aggregate(17, (h, c) => unchecked(h * 31 + c));
        return $"{safe}-{hash:x8}";
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
        _gate.Dispose();
    }

    private sealed record TileMeta(string? ETag, DateTimeOffset? LastModified, DateTimeOffset Expires);
}
