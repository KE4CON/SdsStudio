namespace SdsStudio.Core.Geo;

/// <summary>A slippy-map tile address (OpenStreetMap "z/x/y" scheme).</summary>
public readonly record struct TileId(int Zoom, int X, int Y)
{
    public override string ToString() => $"{Zoom}/{X}/{Y}";
}

/// <summary>
/// Spherical Web Mercator (EPSG:3857) as used by OpenStreetMap raster tiles. "World pixels" are
/// pixels of the whole world at a zoom level: the world is <see cref="TileSize"/> × 2^zoom pixels
/// square, x growing east from 180°W and y growing south from the top edge (≈85.0511°N).
/// Formulas: wiki.openstreetmap.org/wiki/Slippy_map_tilenames.
/// </summary>
public static class WebMercator
{
    /// <summary>Edge length of one raster tile in pixels.</summary>
    public const int TileSize = 256;

    /// <summary>Latitude at which the square Web Mercator world ends: atan(sinh(π)).</summary>
    public const double MaxLatitude = 85.0511287798066;

    public const int MinZoom = 0;

    /// <summary>Highest zoom served by tile.openstreetmap.org.</summary>
    public const int MaxZoom = 19;

    public static double WorldSize(double zoom) => TileSize * Math.Pow(2, zoom);

    public static int TileCount(int zoom) => 1 << zoom;

    public static double ClampLatitude(double lat) => Math.Clamp(lat, -MaxLatitude, MaxLatitude);

    /// <summary>Wraps a longitude into [-180, 180).</summary>
    public static double WrapLongitude(double lon)
    {
        var w = (lon + 180) % 360;
        if (w < 0) w += 360;
        return w - 180;
    }

    public static (double X, double Y) ToWorldPixels(GeoPoint p, double zoom)
    {
        var size = WorldSize(zoom);
        var latRad = ClampLatitude(p.Latitude) * Math.PI / 180;
        var x = (p.Longitude + 180) / 360 * size;
        var y = (1 - Math.Log(Math.Tan(latRad) + 1 / Math.Cos(latRad)) / Math.PI) / 2 * size;
        return (x, y);
    }

    public static GeoPoint FromWorldPixels(double x, double y, double zoom)
    {
        var size = WorldSize(zoom);
        var lon = x / size * 360 - 180;
        var n = Math.PI - 2 * Math.PI * y / size;
        var lat = 180 / Math.PI * Math.Atan(Math.Sinh(n));
        return new GeoPoint(lat, lon);
    }

    /// <summary>The tile containing a point (OSM wiki: lon/lat → tile numbers).</summary>
    public static TileId TileAt(GeoPoint p, int zoom)
    {
        var (x, y) = ToWorldPixels(p, zoom);
        var n = TileCount(zoom);
        var tx = Math.Clamp((int)Math.Floor(x / TileSize), 0, n - 1);
        var ty = Math.Clamp((int)Math.Floor(y / TileSize), 0, n - 1);
        return new TileId(zoom, tx, ty);
    }

    /// <summary>North-west corner of a tile (OSM wiki: tile numbers → lon/lat).</summary>
    public static GeoPoint TileNorthWest(TileId t) =>
        FromWorldPixels((double)t.X * TileSize, (double)t.Y * TileSize, t.Zoom);

    /// <summary>Ground distance covered by one screen pixel at a latitude, in miles.</summary>
    public static double MilesPerPixel(double latitude, double zoom) =>
        Math.Cos(ClampLatitude(latitude) * Math.PI / 180) * 2 * Math.PI * Geodesy.EarthRadiusMiles / WorldSize(zoom);
}
