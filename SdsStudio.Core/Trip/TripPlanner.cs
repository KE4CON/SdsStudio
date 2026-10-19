using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpdb;

namespace SdsStudio.Core.Trip;

/// <summary>A department or site that reaches the corridor, and the stretch of the route where it does.</summary>
public sealed record TripItemHit(HpdNode Node, double FirstMile, double LastMile, double NearestMiles)
{
    public string Kind => Node is Site ? "Site" : "Department";
    public string Name => Node.Name;
}

/// <summary>
/// A database system with at least one department or site in reach of the corridor.
/// <see cref="FirstMile"/>/<see cref="LastMile"/> are the first and last route miles where any of
/// its <see cref="Items"/> reach the corridor. <see cref="UnlocatedDepartments"/> are departments
/// with no location at all (they can never match a location search, but belong with the system's
/// matched sites — see <see cref="ToSelection"/>).
/// </summary>
public sealed record TripHit(
    HpdbSystem System,
    IReadOnlyList<TripItemHit> Items,
    IReadOnlyList<GroupNode> UnlocatedDepartments,
    double FirstMile,
    double LastMile,
    double NearestMiles)
{
    public string Name => System.Name;

    /// <summary>
    /// What to copy for a travel list: the departments and sites that reach the corridor, plus (by
    /// default) the system's departments that have no location — SDS Studio's own rule, so a
    /// trunked system whose talkgroup departments carry no location still brings its talkgroups along
    /// with the matching sites. The spec does not say how the radio's location control treats a
    /// department with no location.
    /// </summary>
    public HpdbSelection ToSelection(bool includeUnlocatedDepartments = true)
    {
        var wanted = new HashSet<HpdNode>(Items.Select(i => i.Node), ReferenceEqualityComparer.Instance);
        if (includeUnlocatedDepartments) wanted.UnionWith(UnlocatedDepartments);
        // Keep file order so the copy reads like the database.
        return new HpdbSelection(System, System.Items.Where(wanted.Contains).ToList());
    }
}

/// <summary>A stretch of the route inside one state or province, by the nearest ZIP table center.</summary>
public sealed record TripStateLeg(string StateCode, HpdbState? State, double StartMile, double EndMile)
{
    public string Label => State?.Name ?? StateCode;
}

/// <summary>Results shown under one heading: a state leg of the route, with the systems first heard there.</summary>
public sealed record TripGroup(string Label, double StartMile, double EndMile, IReadOnlyList<TripHit> Hits);

public sealed class TripPlanOptions
{
    public const double DefaultCorridorMiles = 10;

    /// <summary>
    /// How far either side of the route counts as "along the route", in miles. A department or site
    /// is found when its coverage circle (center + Range) or rectangle comes within this distance of
    /// the route.
    /// </summary>
    public double CorridorMiles { get; init; } = DefaultCorridorMiles;

    /// <summary>
    /// Distance between route samples. Null picks half the corridor, kept between 0.5 and 2 miles.
    /// Between two samples s miles apart, a point exactly at the corridor edge is at most
    /// √(w² + (s/2)²) − w miles further from the nearest sample than from the route — under 0.05 mile
    /// for the default 10-mile corridor and 2-mile step.
    /// </summary>
    public double? SampleStepMiles { get; init; }

    /// <summary>
    /// When finding the states the route passes through, every state with a ZIP center within the
    /// corridor plus this many miles of a sample is searched. ZIP centers are points, and a rural ZIP
    /// can be 10–20 miles across, so this margin keeps a state whose land the corridor clips (but whose
    /// nearest ZIP center is just outside it) from being missed. A heuristic, not a Uniden value.
    /// </summary>
    public double StateMarginMiles { get; init; } = 15;

    public const double MinAutoStep = 0.5, MaxAutoStep = 2;

    public double EffectiveStepMiles => SampleStepMiles ?? Math.Clamp(CorridorMiles / 2, MinAutoStep, MaxAutoStep);
}

/// <summary>The trip planner's answer.</summary>
public sealed record TripPlan(
    IReadOnlyList<GeoPoint> Route,
    double LengthMiles,
    double CorridorMiles,
    IReadOnlyList<RouteSample> Samples,
    IReadOnlyList<TripStateLeg> Legs,
    IReadOnlyList<HpdbState> SearchedStates,
    IReadOnlyList<TripHit> Hits,
    bool UsedZipTable)
{
    /// <summary>The leg holding a route mile (the last leg for the end of the route); null without a ZIP table.</summary>
    public TripStateLeg? LegAt(double mile) =>
        Legs.FirstOrDefault(l => mile >= l.StartMile && mile < l.EndMile) ?? (Legs.Count > 0 && mile >= Legs[^1].StartMile ? Legs[^1] : null);

    /// <summary>
    /// Hits grouped by the state leg where each system is first heard, legs in route order, systems
    /// in order of first mile. Without a ZIP table (no legs), systems are grouped by the database
    /// state file they came from, multi-state systems under "Multiple states".
    /// </summary>
    public IReadOnlyList<TripGroup> Groups()
    {
        if (Legs.Count > 0)
        {
            var byLeg = Hits.GroupBy(h => LegAt(h.FirstMile) ?? Legs[0]).ToDictionary(g => g.Key, g => g.ToList());
            return Legs.Where(byLeg.ContainsKey)
                .Select(l => new TripGroup(l.Label, l.StartMile, l.EndMile, byLeg[l])).ToList();
        }
        return Hits.GroupBy(h => h.System.StateFileId)
            .Select(g => new TripGroup(
                g.Key == HpdbCatalog.MultipleStatesId ? MultipleStatesLabel : SearchedStates.FirstOrDefault(s => s.Id == g.Key)?.Name ?? $"State {g.Key}",
                g.Min(h => h.FirstMile), g.Max(h => h.LastMile), g.ToList()))
            .OrderBy(g => g.StartMile).ToList();
    }

    public const string MultipleStatesLabel = "Multiple states";
}

/// <summary>
/// "What will I hear along the way?" Samples a route, works out which states it passes through,
/// and finds every HomePatrol database department and site whose coverage reaches a corridor around
/// the route — using exactly the Database tab's location rules (<see cref="HpdbLocationMatcher"/>).
/// Results come back ordered by distance along the route, so the first system listed is the first
/// one you'll be in range of.
///
/// Which state files are searched:
///  - With the card's ZIP table: every state or province with a ZIP center within the corridor (plus
///    <see cref="TripPlanOptions.StateMarginMiles"/>) of any sample, plus the state of the nearest ZIP
///    center to each sample. The legs ("Illinois, mile 0–62") come from the nearest ZIP center.
///  - Without one: every state file (slower, but nothing is missed).
///  - Always: the multi-state file s_000000.hpd, keeping only systems whose [AreaState] names a
///    searched state (STARCOM21 lives there, not in Illinois' file).
/// </summary>
public static class TripPlanner
{
    private const double MilesPerDegreeLatitude = Geodesy.EarthRadiusMiles * Math.PI / 180;
    /// <summary>How far to look for the nearest ZIP center before calling a sample "no state" (offshore, outside the table).</summary>
    public const double NearestZipMaxMiles = 100;

    public static TripPlan Plan(HpdbCatalog catalog, IReadOnlyList<GeoPoint> route, TripPlanOptions? options = null,
        ZipStateIndex? zips = null, CancellationToken cancellationToken = default)
    {
        options ??= new TripPlanOptions();
        if (route.Count == 0) throw new ArgumentException("The route has no stops.", nameof(route));
        if (!(options.CorridorMiles >= 0)) throw new ArgumentOutOfRangeException(nameof(options), "The corridor width must be zero or more miles.");

        var samples = TripRoute.Sample(route, options.EffectiveStepMiles);
        var length = samples[^1].Mile;

        // ---- States along the route
        var legs = new List<TripStateLeg>();
        List<HpdbState> states;
        if (zips is not null)
        {
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var perSample = new string?[samples.Count];
            for (var i = 0; i < samples.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var p = samples[i].Point;
                perSample[i] = zips.Nearest(p, NearestZipMaxMiles)?.StateCode;
                if (perSample[i] is { } c) codes.Add(c);
                foreach (var e in zips.Within(p, options.CorridorMiles + options.StateMarginMiles)) codes.Add(e.StateCode);
            }
            legs = BuildLegs(catalog, samples, perSample, length);
            states = codes.Select(catalog.FindState).OfType<HpdbState>()
                .Where(s => s.Id != HpdbCatalog.MultipleStatesId).DistinctBy(s => s.Id).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        else states = catalog.SelectableStates.ToList();

        // ---- Systems whose coverage reaches the corridor
        var hits = new List<TripHit>();
        var stateIds = states.Select(s => s.Id).ToHashSet();
        var box = SampleBounds(samples);
        foreach (var s in states)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (catalog.LoadState(s.Id, cancellationToken) is { } file)
                foreach (var sys in file.Systems)
                    if (Match(sys, samples, options.CorridorMiles, box) is { } hit) hits.Add(hit);
        }
        if (stateIds.Count > 0 && catalog.LoadState(HpdbCatalog.MultipleStatesId, cancellationToken) is { } multi)
            foreach (var sys in multi.Systems)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (sys.StateIds.Any(stateIds.Contains) && Match(sys, samples, options.CorridorMiles, box) is { } hit) hits.Add(hit);
            }

        hits = hits.OrderBy(h => h.FirstMile).ThenBy(h => h.NearestMiles).ThenBy(h => h.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new TripPlan(route, length, options.CorridorMiles, samples, legs, states, hits, zips is not null);
    }

    private static List<TripStateLeg> BuildLegs(HpdbCatalog catalog, IReadOnlyList<RouteSample> samples, string?[] perSample, double length)
    {
        // Fill samples with no nearby ZIP center from their neighbors, so a lake crossing doesn't split a leg.
        var filled = (string?[])perSample.Clone();
        string? last = null;
        for (var i = 0; i < filled.Length; i++) { if (filled[i] is null) filled[i] = last; else last = filled[i]; }
        last = null;
        for (var i = filled.Length - 1; i >= 0; i--) { if (filled[i] is null) filled[i] = last; else last = filled[i]; }

        var legs = new List<TripStateLeg>();
        if (filled.Length == 0 || filled[0] is null) return legs;
        var start = 0.0;
        for (var i = 1; i <= filled.Length; i++)
        {
            if (i < filled.Length && string.Equals(filled[i], filled[i - 1], StringComparison.OrdinalIgnoreCase)) continue;
            // The boundary is halfway between the last sample in one state and the first in the next.
            var end = i < filled.Length ? (samples[i - 1].Mile + samples[i].Mile) / 2 : length;
            var code = filled[i - 1]!;
            legs.Add(new TripStateLeg(code, catalog.FindState(code), start, end));
            start = end;
        }
        return legs;
    }

    private static GeoRect SampleBounds(IReadOnlyList<RouteSample> samples) => TripRoute.Bounds(samples.Select(s => s.Point));

    private static TripHit? Match(HpdbSystem system, IReadOnlyList<RouteSample> samples, double corridor, GeoRect routeBox)
    {
        List<TripItemHit>? items = null;
        var unlocated = new List<GroupNode>();
        foreach (var loc in LocationsOf(system))
        {
            if (!loc.HasLocation)
            {
                if (loc.Node is GroupNode g) unlocated.Add(g);
                continue;
            }
            if (!MightReach(loc, routeBox, corridor)) continue;

            double first = -1, lastMile = -1, nearest = double.MaxValue;
            foreach (var s in samples)
            {
                if (HpdbLocationMatcher.DistanceIfOverlapping(loc, s.Point, corridor) is not { } d) continue;
                if (first < 0) first = s.Mile;
                lastMile = s.Mile;
                nearest = Math.Min(nearest, d);
            }
            if (first >= 0) (items ??= new()).Add(new TripItemHit(loc.Node, first, lastMile, nearest));
        }
        if (items is null) return null;
        items.Sort((a, b) => a.FirstMile != b.FirstMile ? a.FirstMile.CompareTo(b.FirstMile) : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return new TripHit(system, items, unlocated, items.Min(i => i.FirstMile), items.Max(i => i.LastMile), items.Min(i => i.NearestMiles));
    }

    /// <summary>
    /// A quick, conservative box test before the per-sample distance checks: can this item possibly
    /// come within the corridor of any sample? Saves testing every one of a state's thousands of
    /// departments against every sample.
    /// </summary>
    private static bool MightReach(NodeLocation loc, GeoRect routeBox, double corridor)
    {
        if (loc.IsRectangles && loc.Rectangles.Count > 0)
            return loc.Rectangles.Any(r => Overlaps(Expand(routeBox, corridor), r));
        if (loc.Center is not { } c) return false;
        return Expand(routeBox, corridor + loc.RangeMiles).Contains(c);
    }

    private static GeoRect Expand(GeoRect r, double miles)
    {
        var dLat = miles / MilesPerDegreeLatitude;
        var maxAbsLat = Math.Min(89, Math.Max(Math.Abs(r.North + dLat), Math.Abs(r.South - dLat)));
        var dLon = Math.Min(360, dLat / Math.Cos(maxAbsLat * Math.PI / 180));
        return new GeoRect(r.North + dLat, r.West - dLon, r.South - dLat, r.East + dLon);
    }

    private static bool Overlaps(GeoRect a, GeoRect b) =>
        a.South <= b.North && b.South <= a.North && a.West <= b.East && b.West <= a.East;

    private static IEnumerable<NodeLocation> LocationsOf(HpdbSystem system)
    {
        // Same wrapping as HpdbLocationMatcher: NodeLocation walks a FavoritesList.
        var one = new FavoritesList();
        one.Items.Add(system.Node);
        return NodeLocation.All(one);
    }
}
