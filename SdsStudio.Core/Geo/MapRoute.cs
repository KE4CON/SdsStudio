namespace SdsStudio.Core.Geo;

/// <summary>
/// A route drawn on the map: a polyline, an optional corridor band <see cref="CorridorMiles"/> wide
/// on each side, and numbered stop markers. Display only — the map never edits it.
/// </summary>
public sealed record MapRoute(
    IReadOnlyList<GeoPoint> Points,
    double CorridorMiles,
    IReadOnlyList<GeoPoint> Stops,
    uint ColorArgb)
{
    public bool HasCorridor => CorridorMiles > 0 && Points.Count > 0;
}
