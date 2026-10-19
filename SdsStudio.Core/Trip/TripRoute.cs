using SdsStudio.Core.Geo;

namespace SdsStudio.Core.Trip;

/// <summary>A point on the route and how far along the route it is, in statute miles from the first stop.</summary>
public readonly record struct RouteSample(GeoPoint Point, double Mile);

/// <summary>
/// Route geometry for the trip planner: total length, evenly spaced samples along the route, and
/// track simplification. A route is a polyline of stops (or GPX track points) joined by great-circle
/// segments — "as the crow flies" between the points given, not along real roads. Typing more stops
/// (or importing a GPX track) makes it follow the roads.
/// </summary>
public static class TripRoute
{
    /// <summary>
    /// GPX tracks are thinned to one point per this many miles on import: far finer than the
    /// corridor sampling, so the route's shape is kept while a 10,000-point track shrinks to a few
    /// hundred points.
    /// </summary>
    public const double GpxSimplifyMiles = 0.1;

    /// <summary>Total great-circle length of the polyline, in miles.</summary>
    public static double LengthMiles(IReadOnlyList<GeoPoint> route)
    {
        var total = 0.0;
        for (var i = 1; i < route.Count; i++) total += Geodesy.DistanceMiles(route[i - 1], route[i]);
        return total;
    }

    /// <summary>
    /// Points every <paramref name="stepMiles"/> along the route (great-circle interpolation within
    /// each segment), always including the first and last point. A vertex (a stop or track point) is
    /// also included when it is at least half a step past the previous sample, so sharp turns are not
    /// cut off. A route of one point gives one sample at mile 0; an empty route gives none.
    /// </summary>
    public static IReadOnlyList<RouteSample> Sample(IReadOnlyList<GeoPoint> route, double stepMiles)
    {
        if (!(stepMiles > 0)) throw new ArgumentOutOfRangeException(nameof(stepMiles), "The sample step must be more than 0 miles.");
        var samples = new List<RouteSample>();
        if (route.Count == 0) return samples;
        samples.Add(new RouteSample(route[0], 0));

        var mileAtSegmentStart = 0.0;
        var nextMark = stepMiles;
        for (var i = 1; i < route.Count; i++)
        {
            var a = route[i - 1];
            var b = route[i];
            var len = Geodesy.DistanceMiles(a, b);
            var segmentEnd = mileAtSegmentStart + len;
            while (len > 0 && nextMark < segmentEnd)
            {
                samples.Add(new RouteSample(Intermediate(a, b, (nextMark - mileAtSegmentStart) / len), nextMark));
                nextMark += stepMiles;
            }
            var last = samples[^1].Mile;
            var isEnd = i == route.Count - 1;
            if (segmentEnd > last && (isEnd || segmentEnd - last >= stepMiles / 2))
            {
                samples.Add(new RouteSample(b, segmentEnd));
                nextMark = segmentEnd + stepMiles; // spacing restarts from this vertex
            }
            mileAtSegmentStart = segmentEnd;
        }
        return samples;
    }

    /// <summary>The point a <paramref name="fraction"/> (0–1) of the way from a to b along the great circle.</summary>
    public static GeoPoint Intermediate(GeoPoint a, GeoPoint b, double fraction)
    {
        const double deg = Math.PI / 180;
        var lat1 = a.Latitude * deg; var lon1 = a.Longitude * deg;
        var lat2 = b.Latitude * deg; var lon2 = b.Longitude * deg;
        var d = Geodesy.DistanceMiles(a, b) / Geodesy.EarthRadiusMiles; // angular distance
        if (d < 1e-12) return a;
        var sinD = Math.Sin(d);
        var fa = Math.Sin((1 - fraction) * d) / sinD;
        var fb = Math.Sin(fraction * d) / sinD;
        var x = fa * Math.Cos(lat1) * Math.Cos(lon1) + fb * Math.Cos(lat2) * Math.Cos(lon2);
        var y = fa * Math.Cos(lat1) * Math.Sin(lon1) + fb * Math.Cos(lat2) * Math.Sin(lon2);
        var z = fa * Math.Sin(lat1) + fb * Math.Sin(lat2);
        return new GeoPoint(Math.Atan2(z, Math.Sqrt(x * x + y * y)) / deg, WebMercator.WrapLongitude(Math.Atan2(y, x) / deg));
    }

    /// <summary>
    /// Drops points closer than <paramref name="minSpacingMiles"/> to the previous kept point (the
    /// last point is always kept). A GPS track logged every second has thousands of points a few
    /// yards apart; this keeps its shape at a fraction of the size.
    /// </summary>
    public static IReadOnlyList<GeoPoint> Simplify(IReadOnlyList<GeoPoint> points, double minSpacingMiles)
    {
        if (points.Count <= 2) return points.ToList();
        var kept = new List<GeoPoint> { points[0] };
        for (var i = 1; i < points.Count - 1; i++)
            if (Geodesy.DistanceMiles(kept[^1], points[i]) >= minSpacingMiles) kept.Add(points[i]);
        if (kept.Count > 1 && Geodesy.DistanceMiles(kept[^1], points[^1]) < minSpacingMiles / 2) kept.RemoveAt(kept.Count - 1);
        kept.Add(points[^1]);
        return kept;
    }

    /// <summary>The smallest latitude/longitude box holding every point (no antimeridian handling).</summary>
    public static GeoRect Bounds(IEnumerable<GeoPoint> points)
    {
        double n = -90, s = 90, w = 180, e = -180;
        var any = false;
        foreach (var p in points)
        {
            any = true;
            n = Math.Max(n, p.Latitude); s = Math.Min(s, p.Latitude);
            w = Math.Min(w, p.Longitude); e = Math.Max(e, p.Longitude);
        }
        if (!any) throw new ArgumentException("No points.", nameof(points));
        return new GeoRect(n, w, s, e);
    }
}
