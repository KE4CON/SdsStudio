namespace SdsStudio.Core.Geo;

/// <summary>
/// Great-circle math on a spherical Earth. A sphere is accurate to about 0.5% — far better than a
/// scanner's 0.1-mile Range column needs — and matches how the scanner itself is commonly assumed to
/// test "am I within range" (the File Specification does not say which Earth model the radio uses).
/// </summary>
public static class Geodesy
{
    /// <summary>IUGG mean Earth radius, 6371.0088 km, in statute miles.</summary>
    public const double EarthRadiusMiles = 3958.7613;

    private const double DegToRad = Math.PI / 180;
    private const double RadToDeg = 180 / Math.PI;

    /// <summary>Haversine great-circle distance in statute miles.</summary>
    public static double DistanceMiles(GeoPoint a, GeoPoint b)
    {
        var dLat = (b.Latitude - a.Latitude) * DegToRad;
        var dLon = (b.Longitude - a.Longitude) * DegToRad;
        var h = Math.Pow(Math.Sin(dLat / 2), 2) +
                Math.Cos(a.Latitude * DegToRad) * Math.Cos(b.Latitude * DegToRad) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * EarthRadiusMiles * Math.Asin(Math.Min(1, Math.Sqrt(h)));
    }

    /// <summary>The point reached by travelling <paramref name="miles"/> from a start along an initial bearing (degrees from north).</summary>
    public static GeoPoint Destination(GeoPoint start, double bearingDegrees, double miles)
    {
        var d = miles / EarthRadiusMiles;
        var brg = bearingDegrees * DegToRad;
        var lat1 = start.Latitude * DegToRad;
        var lon1 = start.Longitude * DegToRad;
        var lat2 = Math.Asin(Math.Sin(lat1) * Math.Cos(d) + Math.Cos(lat1) * Math.Sin(d) * Math.Cos(brg));
        var lon2 = lon1 + Math.Atan2(Math.Sin(brg) * Math.Sin(d) * Math.Cos(lat1), Math.Cos(d) - Math.Sin(lat1) * Math.Sin(lat2));
        return new GeoPoint(lat2 * RadToDeg, WebMercator.WrapLongitude(lon2 * RadToDeg));
    }

    /// <summary>
    /// A closed ring of points exactly <paramref name="radiusMiles"/> from the center (great-circle).
    /// In degrees the ring is wider than tall away from the equator — its east-west half-width is about
    /// the north-south one divided by cos(latitude) — and Mercator's matching east-west stretch makes
    /// it draw as a (nearly) true circle on screen. The first point is due north; the ring is not
    /// repeated at the end.
    /// </summary>
    public static IReadOnlyList<GeoPoint> CirclePolygon(GeoPoint center, double radiusMiles, int segments = 72)
    {
        if (segments < 3) throw new ArgumentOutOfRangeException(nameof(segments), "A circle needs at least 3 segments.");
        var pts = new GeoPoint[segments];
        for (var i = 0; i < segments; i++)
            pts[i] = Destination(center, 360.0 * i / segments, radiusMiles);
        return pts;
    }
}
