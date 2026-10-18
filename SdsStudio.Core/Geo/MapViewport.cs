namespace SdsStudio.Core.Geo;

/// <summary>A screen-space point in device-independent pixels (origin top-left of the map).</summary>
public readonly record struct ScreenPoint(double X, double Y)
{
    public double DistanceTo(ScreenPoint o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));
}

/// <summary>One tile to draw: which tile to fetch and where its top-left lands on screen, at what size.</summary>
public readonly record struct TilePlacement(TileId Tile, double ScreenX, double ScreenY, double Size);

/// <summary>
/// What part of the world a map of a given pixel size shows: a center point and a (fractional) zoom.
/// Converts between screen pixels and lat/lon, pans, zooms about a cursor, and lists the tiles the
/// current view needs. Pure math — no UI types — so it is unit-tested in SdsStudio.Tests.
/// </summary>
public sealed class MapViewport
{
    private double _zoom = 3;
    private GeoPoint _center = new(39.5, -98.35); // contiguous-US overview until something is loaded

    public double Width { get; set; }
    public double Height { get; set; }

    public double MinZoom { get; set; } = WebMercator.MinZoom;
    public double MaxZoom { get; set; } = WebMercator.MaxZoom;

    public double Zoom
    {
        get => _zoom;
        set => _zoom = Math.Clamp(value, MinZoom, MaxZoom);
    }

    public GeoPoint Center
    {
        get => _center;
        set => _center = new GeoPoint(WebMercator.ClampLatitude(value.Latitude), WebMercator.WrapLongitude(value.Longitude));
    }

    /// <summary>Integer zoom whose tiles are drawn (nearest level; tiles are scaled for the fraction).</summary>
    public int TileZoom => (int)Math.Clamp(Math.Round(Zoom), WebMercator.MinZoom, WebMercator.MaxZoom);

    public ScreenPoint ToScreen(GeoPoint p)
    {
        var (cx, cy) = WebMercator.ToWorldPixels(Center, Zoom);
        var (x, y) = WebMercator.ToWorldPixels(p, Zoom);
        // Take the copy of the point nearest the center so features near the antimeridian draw once, nearby.
        var world = WebMercator.WorldSize(Zoom);
        var dx = x - cx;
        if (dx > world / 2) dx -= world; else if (dx < -world / 2) dx += world;
        return new ScreenPoint(Width / 2 + dx, Height / 2 + (y - cy));
    }

    public GeoPoint ToGeo(ScreenPoint s)
    {
        var (cx, cy) = WebMercator.ToWorldPixels(Center, Zoom);
        var p = WebMercator.FromWorldPixels(cx + s.X - Width / 2, cy + s.Y - Height / 2, Zoom);
        return new GeoPoint(WebMercator.ClampLatitude(p.Latitude), WebMercator.WrapLongitude(p.Longitude));
    }

    /// <summary>Moves the map so the content follows a drag of (dx, dy) pixels.</summary>
    public void PanBy(double dx, double dy)
    {
        var (cx, cy) = WebMercator.ToWorldPixels(Center, Zoom);
        var world = WebMercator.WorldSize(Zoom);
        var ny = Math.Clamp(cy - dy, 0, world);
        Center = WebMercator.FromWorldPixels(cx - dx, ny, Zoom);
    }

    /// <summary>Changes zoom while keeping the geographic point under <paramref name="anchor"/> fixed on screen.</summary>
    public void ZoomAt(ScreenPoint anchor, double newZoom)
    {
        var geo = ToGeo(anchor);
        Zoom = newZoom;
        var after = ToScreen(geo);
        PanBy(anchor.X - after.X, anchor.Y - after.Y);
    }

    /// <summary>Centers and zooms so a lat/lon box fits with <paramref name="paddingPx"/> to spare on each side.</summary>
    public void FitBounds(GeoRect box, double paddingPx = 40)
    {
        Center = new GeoPoint((box.North + box.South) / 2, (box.West + box.East) / 2);
        var usableW = Math.Max(1, Width - 2 * paddingPx);
        var usableH = Math.Max(1, Height - 2 * paddingPx);
        var z = MaxZoom;
        for (; z > MinZoom; z -= 0.25)
        {
            var (x1, y1) = WebMercator.ToWorldPixels(new GeoPoint(box.North, box.West), z);
            var (x2, y2) = WebMercator.ToWorldPixels(new GeoPoint(box.South, box.East), z);
            if (Math.Abs(x2 - x1) <= usableW && Math.Abs(y2 - y1) <= usableH) break;
        }
        Zoom = z;
        // Re-center in Mercator space (the lat midpoint is not the Mercator midpoint).
        var (ax, ay) = WebMercator.ToWorldPixels(new GeoPoint(box.North, box.West), Zoom);
        var (bx, by) = WebMercator.ToWorldPixels(new GeoPoint(box.South, box.East), Zoom);
        Center = WebMercator.FromWorldPixels((ax + bx) / 2, (ay + by) / 2, Zoom);
    }

    /// <summary>
    /// The tiles covering the current view (and nothing more — no look-ahead, per the OpenStreetMap
    /// tile usage policy's ban on prefetching). X wraps around the antimeridian; rows outside the
    /// world are skipped.
    /// </summary>
    public IEnumerable<TilePlacement> VisibleTiles()
    {
        var tz = TileZoom;
        var scale = Math.Pow(2, Zoom - tz);
        var size = WebMercator.TileSize * scale;
        var (cx, cy) = WebMercator.ToWorldPixels(Center, Zoom);
        var left = cx - Width / 2;
        var top = cy - Height / 2;
        var n = WebMercator.TileCount(tz);
        var firstX = (int)Math.Floor(left / size);
        var lastX = (int)Math.Floor((left + Width - 1e-9) / size);
        var firstY = Math.Max(0, (int)Math.Floor(top / size));
        var lastY = Math.Min(n - 1, (int)Math.Floor((top + Height - 1e-9) / size));
        for (var ty = firstY; ty <= lastY; ty++)
            for (var tx = firstX; tx <= lastX; tx++)
            {
                var wrapped = ((tx % n) + n) % n;
                yield return new TilePlacement(new TileId(tz, wrapped, ty), tx * size - left, ty * size - top, size);
            }
    }

    /// <summary>Ground miles per screen pixel at the view's center.</summary>
    public double MilesPerPixel => WebMercator.MilesPerPixel(Center.Latitude, Zoom);
}
