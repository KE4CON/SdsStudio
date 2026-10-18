using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;

namespace SdsStudio.Core.Hpdb;

/// <summary>
/// "Is this department/site near me?" for HPDB location searches.
///
/// What the spec gives: departments ([C-Group]/[T-Group]) and sites carry Latitude, Longitude,
/// Range ("1=1mile, up to the 1 decimal point figure") and Location Type ("Circle/Rectangles"), and
/// [Rectangle] records are "addition information for Department or Site". What it does NOT say — so
/// these are SDS Studio's own documented rules, not Uniden's:
///  - Location Type "Rectangles" with at least one valid [Rectangle] → the item covers those
///    rectangles; its circle is ignored. "Rectangles" with no valid rectangle falls back to the circle.
///  - Otherwise the item covers a circle of Range miles around its center. Range 0 (or blank or
///    unparseable) is treated as a point: it matches only when the center is inside the search circle.
///  - Latitude/longitude 0,0 or blank means "no location" (Uniden's new-record default). An item
///    with no location and no rectangles never matches a location search; find it by state, county
///    or name instead. There is no "statewide" flag in the spec — a statewide department is matched
///    purely by its own center/range like any other.
///  - Overlap = great-circle distance between centers ≤ search radius + item range (spherical Earth,
///    <see cref="Geodesy"/>). For a rectangle, the search center is clamped into the box in
///    latitude/longitude and the great-circle distance to that point is compared with the radius
///    (exact north/south of the box, slightly conservative east/west; boxes that cross the 180°
///    meridian are not handled).
/// </summary>
public static class HpdbLocationMatcher
{
    /// <summary>
    /// The departments/sites of <paramref name="system"/> that overlap the search circle, or null
    /// when none do. DistanceMiles is to the nearest matching item.
    /// </summary>
    public static HpdbMatch? Match(HpdbSystem system, GeoPoint center, double radiusMiles)
    {
        if (radiusMiles < 0 || double.IsNaN(radiusMiles)) throw new ArgumentOutOfRangeException(nameof(radiusMiles), "Search radius must be zero or more miles.");
        List<HpdNode>? items = null;
        var nearest = double.MaxValue;
        foreach (var loc in LocationsOf(system))
        {
            var d = DistanceIfOverlapping(loc, center, radiusMiles);
            if (d is null) continue;
            (items ??= new()).Add(loc.Node);
            nearest = Math.Min(nearest, d.Value);
        }
        return items is null ? null : new HpdbMatch(system, items, nearest);
    }

    /// <summary>
    /// The distance from the search center to the item (its center, or 0 / the nearest edge for a
    /// rectangle) when the item overlaps the search circle; null when it does not or has no location.
    /// </summary>
    public static double? DistanceIfOverlapping(NodeLocation item, GeoPoint center, double radiusMiles)
    {
        var rects = item.IsRectangles ? item.Rectangles : Array.Empty<GeoRect>();
        if (rects.Count > 0)
        {
            double? best = null;
            foreach (var r in rects)
            {
                var d = DistanceToRect(r, center);
                if (d <= radiusMiles) best = Math.Min(best ?? double.MaxValue, d);
            }
            return best;
        }

        if (item.Center is not { } c) return null;
        var dist = Geodesy.DistanceMiles(center, c);
        return dist <= radiusMiles + item.RangeMiles ? dist : null;
    }

    /// <summary>Great-circle miles from a point to the nearest point of a lat/lon box (0 inside).</summary>
    public static double DistanceToRect(GeoRect rect, GeoPoint p)
    {
        if (rect.Contains(p)) return 0;
        var clamped = new GeoPoint(Math.Clamp(p.Latitude, rect.South, rect.North), Math.Clamp(p.Longitude, rect.West, rect.East));
        return Geodesy.DistanceMiles(p, clamped);
    }

    private static IEnumerable<NodeLocation> LocationsOf(HpdbSystem system)
    {
        // NodeLocation.All walks a FavoritesList; wrap just this system so the same column rules apply.
        var one = new FavoritesList();
        one.Items.Add(system.Node);
        return NodeLocation.All(one);
    }
}
