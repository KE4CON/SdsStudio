using SdsStudio.Core.Geo;

namespace SdsStudio.Core.Trip;

/// <summary>
/// A spatial index over the scanner's ZIP table, used to answer "which state is this point in?"
/// along a route. The ZIP table holds only each code's CENTER point, not its boundary, so the answer
/// is "the state of the nearest ZIP center" — right except within a few miles of a state line, which
/// is why the planner also takes every state with a ZIP center near the corridor (see
/// <see cref="TripPlanner"/>). Points are bucketed into 0.5° cells so a query looks at a few hundred
/// codes instead of ~43,000.
/// </summary>
public sealed class ZipStateIndex
{
    private const double CellDegrees = 0.5;
    private const double MilesPerDegreeLatitude = Geodesy.EarthRadiusMiles * Math.PI / 180;

    private readonly Dictionary<(int Lat, int Lon), List<ZipEntry>> _cells = new();

    public ZipStateIndex(IEnumerable<ZipEntry> entries)
    {
        foreach (var e in entries)
        {
            var key = Cell(e.Location.Latitude, e.Location.Longitude);
            if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = new List<ZipEntry>();
            list.Add(e);
            Count++;
        }
    }

    public ZipStateIndex(ZipTable table) : this(table.Entries) { }

    public int Count { get; }

    private static (int, int) Cell(double lat, double lon) => ((int)Math.Floor(lat / CellDegrees), (int)Math.Floor(lon / CellDegrees));

    /// <summary>Every code whose center is within <paramref name="miles"/> of <paramref name="p"/>.</summary>
    public IEnumerable<ZipEntry> Within(GeoPoint p, double miles)
    {
        var dLat = miles / MilesPerDegreeLatitude;
        var maxAbsLat = Math.Min(89, Math.Max(Math.Abs(p.Latitude - dLat), Math.Abs(p.Latitude + dLat)));
        var dLon = Math.Min(180, dLat / Math.Cos(maxAbsLat * Math.PI / 180));
        var (lat0, lon0) = Cell(p.Latitude - dLat, p.Longitude - dLon);
        var (lat1, lon1) = Cell(p.Latitude + dLat, p.Longitude + dLon);
        for (var la = lat0; la <= lat1; la++)
        for (var lo = lon0; lo <= lon1; lo++)
        {
            if (!_cells.TryGetValue((la, lo), out var list)) continue;
            foreach (var e in list)
                if (Geodesy.DistanceMiles(p, e.Location) <= miles) yield return e;
        }
    }

    /// <summary>The code with the nearest center, searching out to <paramref name="maxMiles"/>; null when none is that close.</summary>
    public ZipEntry? Nearest(GeoPoint p, double maxMiles = 100)
    {
        // Widen the search until something is found, so a dense city answers from one or two cells.
        for (var r = Math.Min(10, maxMiles); ; r = Math.Min(r * 2, maxMiles))
        {
            ZipEntry? best = null;
            var bestD = double.MaxValue;
            foreach (var e in Within(p, r))
            {
                var d = Geodesy.DistanceMiles(p, e.Location);
                if (d < bestD) { best = e; bestD = d; }
            }
            if (best is not null || r >= maxMiles) return best;
        }
    }
}
