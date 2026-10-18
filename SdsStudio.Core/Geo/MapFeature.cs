namespace SdsStudio.Core.Geo;

/// <summary>
/// Something drawn on the map: a marker with a label, an optional range circle (miles), and any
/// number of rectangles. <see cref="Key"/> identifies the owner (e.g. the favorites node) for
/// selection; equality of keys is reference/Equals equality.
/// </summary>
public sealed record MapFeature(
    object Key,
    string Label,
    GeoPoint? Center,
    double RadiusMiles,
    IReadOnlyList<GeoRect> Rectangles,
    uint ColorArgb)
{
    public bool HasCircle => Center is not null && RadiusMiles > 0;
}

public enum MapHitPart
{
    /// <summary>The marker dot itself.</summary>
    Marker,
    /// <summary>On (within tolerance of) the edge of the range circle — used to drag the radius.</summary>
    CircleEdge,
    /// <summary>Inside the range circle.</summary>
    CircleInterior,
    /// <summary>Inside one of the rectangles.</summary>
    Rectangle,
}

public readonly record struct MapHit(MapFeature Feature, MapHitPart Part);

/// <summary>
/// Decides what a click/press at a screen point touches. Priority: a marker within tolerance
/// (nearest wins), then a circle edge within tolerance (nearest wins), then the smallest circle or
/// rectangle containing the point. Smallest-area-wins lets you pick a small department sitting
/// inside a big site's coverage.
/// </summary>
public static class MapHitTester
{
    public const double DefaultTolerancePx = 6;

    public static MapHit? HitTest(MapViewport view, IEnumerable<MapFeature> features, ScreenPoint p, double tolerancePx = DefaultTolerancePx)
    {
        var list = features as IReadOnlyCollection<MapFeature> ?? features.ToList();

        MapHit? best = null;
        var bestDist = double.MaxValue;
        foreach (var f in list)
        {
            if (f.Center is not { } c) continue;
            var d = view.ToScreen(c).DistanceTo(p);
            if (d <= tolerancePx && d < bestDist) { best = new MapHit(f, MapHitPart.Marker); bestDist = d; }
        }
        if (best is not null) return best;

        foreach (var f in list)
        {
            if (!f.HasCircle) continue;
            var d = Math.Abs(DistanceFromCenterPx(view, f, p) - RadiusPx(view, f, p));
            if (d <= tolerancePx && d < bestDist) { best = new MapHit(f, MapHitPart.CircleEdge); bestDist = d; }
        }
        if (best is not null) return best;

        var bestArea = double.MaxValue;
        var geo = view.ToGeo(p);
        foreach (var f in list)
        {
            if (f.HasCircle && Geodesy.DistanceMiles(f.Center!.Value, geo) <= f.RadiusMiles)
            {
                var area = Math.PI * f.RadiusMiles * f.RadiusMiles;
                if (area < bestArea) { best = new MapHit(f, MapHitPart.CircleInterior); bestArea = area; }
            }
            foreach (var r in f.Rectangles)
            {
                if (!r.Contains(geo)) continue;
                var area = ApproxAreaSqMiles(r);
                if (area < bestArea) { best = new MapHit(f, MapHitPart.Rectangle); bestArea = area; }
            }
        }
        return best;
    }

    /// <summary>Screen distance from the feature's center to <paramref name="p"/>.</summary>
    private static double DistanceFromCenterPx(MapViewport view, MapFeature f, ScreenPoint p) =>
        view.ToScreen(f.Center!.Value).DistanceTo(p);

    /// <summary>
    /// The circle's on-screen radius in the direction of <paramref name="p"/>. On Mercator the
    /// circle is not a perfect screen circle at large radii, so measure along the actual bearing.
    /// </summary>
    private static double RadiusPx(MapViewport view, MapFeature f, ScreenPoint p)
    {
        var c = f.Center!.Value;
        var sc = view.ToScreen(c);
        var bearing = BearingDegrees(c, view.ToGeo(p));
        var edge = view.ToScreen(Geodesy.Destination(c, bearing, f.RadiusMiles));
        return sc.DistanceTo(edge);
    }

    /// <summary>Initial great-circle bearing from a to b, degrees clockwise from north.</summary>
    public static double BearingDegrees(GeoPoint a, GeoPoint b)
    {
        var lat1 = a.Latitude * Math.PI / 180;
        var lat2 = b.Latitude * Math.PI / 180;
        var dLon = (b.Longitude - a.Longitude) * Math.PI / 180;
        var y = Math.Sin(dLon) * Math.Cos(lat2);
        var x = Math.Cos(lat1) * Math.Sin(lat2) - Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(dLon);
        return (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
    }

    private static double ApproxAreaSqMiles(GeoRect r)
    {
        var h = Geodesy.DistanceMiles(new GeoPoint(r.North, r.West), new GeoPoint(r.South, r.West));
        var mid = (r.North + r.South) / 2;
        var w = Geodesy.DistanceMiles(new GeoPoint(mid, r.West), new GeoPoint(mid, r.East));
        return h * w;
    }
}
