using System.Globalization;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Favorites;

/// <summary>
/// The location columns of a trunked [Site] or a department ([C-Group] / [T-Group]) plus any
/// [Rectangle] records under it, read and edited in place by column index.
/// Formats (SDS File Specification v2.00): latitude/longitude "DEGREE format, up to the sixth
/// decimal point figure"; Range "1=1mile, up to the 1 decimal point figure"; Location Type
/// "Circle/Rectangles"; [Rectangle] = MyId, Latitude 1, Longitude 1, Latitude 2, Longitude 2,
/// "addition information for Department or Site".
/// </summary>
public sealed class NodeLocation
{
    public const string RectangleKeyword = "Rectangle";
    public const string LocationTypeCircle = "Circle";
    public const string LocationTypeRectangles = "Rectangles";

    // [Rectangle] field indexes (after the keyword): MyId, Lat1, Lon1, Lat2, Lon2.
    private const int RectLat1 = 1, RectLon1 = 2, RectLat2 = 3, RectLon2 = 4;

    private const string LatLonFormat = "F6";
    private const string RangeFormat = "F1";

    /// <summary>Largest Range we will write. The spec gives no maximum; this is a sanity cap only.</summary>
    public const double MaxRangeMiles = 999.9;

    private NodeLocation(HpdNode node, SystemNode system)
    {
        Node = node;
        System = system;
    }

    public HpdNode Node { get; }
    public SystemNode System { get; }

    public bool IsSite => Node is Site;
    public string KindLabel => Node is Site ? "Site" : "Department";
    public string Name => Node.Name;

    private string LatitudeText { get => Node is Site s ? s.Latitude : ((GroupNode)Node).Latitude; set { if (Node is Site s) s.Latitude = value; else ((GroupNode)Node).Latitude = value; } }
    private string LongitudeText { get => Node is Site s ? s.Longitude : ((GroupNode)Node).Longitude; set { if (Node is Site s) s.Longitude = value; else ((GroupNode)Node).Longitude = value; } }
    private string RangeText { get => Node is Site s ? s.Range : ((GroupNode)Node).Range; set { if (Node is Site s) s.Range = value; else ((GroupNode)Node).Range = value; } }

    public string LocationType => Node is Site s ? s.LocationType : ((GroupNode)Node).LocationType;

    public bool IsRectangles => string.Equals(LocationType, LocationTypeRectangles, StringComparison.OrdinalIgnoreCase);

    /// <summary>The center point, or null when the columns are blank/unparseable or 0,0 (Uniden's "not set").</summary>
    public GeoPoint? Center =>
        GeoPoint.TryParse(LatitudeText, LongitudeText, out var p) && !p.IsUnset ? p : null;

    public double RangeMiles =>
        double.TryParse(RangeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0 ? r : 0;

    public IEnumerable<HpdRecord> RectangleRecords =>
        Node.RawChildren.Where(r => r.Keyword == RectangleKeyword);

    public IReadOnlyList<GeoRect> Rectangles => RectangleRecords
        .Select(r => GeoPoint.TryParse(r.Get(RectLat1), r.Get(RectLon1), out var a) &&
                     GeoPoint.TryParse(r.Get(RectLat2), r.Get(RectLon2), out var b)
            ? GeoRect.FromCorners(a, b) : (GeoRect?)null)
        .Where(r => r is not null).Select(r => r!.Value).ToList();

    /// <summary>True when there is anything to draw: a center point or at least one valid rectangle.</summary>
    public bool HasLocation => Center is not null || Rectangles.Count > 0;

    /// <summary>Writes only the Latitude and Longitude columns.</summary>
    public void SetCenter(GeoPoint p)
    {
        LatitudeText = Math.Round(Math.Clamp(p.Latitude, -90, 90), 6, MidpointRounding.AwayFromZero).ToString(LatLonFormat, CultureInfo.InvariantCulture);
        LongitudeText = Math.Round(WebMercator.WrapLongitude(p.Longitude), 6, MidpointRounding.AwayFromZero).ToString(LatLonFormat, CultureInfo.InvariantCulture);
    }

    /// <summary>Writes only the Range column, rounded to the spec's one decimal place.</summary>
    public void SetRange(double miles) =>
        RangeText = Math.Round(Math.Clamp(miles, 0, MaxRangeMiles), 1, MidpointRounding.AwayFromZero).ToString(RangeFormat, CultureInfo.InvariantCulture);

    /// <summary>Every site and department in the list, in file order, whether or not it has a location yet.</summary>
    public static IEnumerable<NodeLocation> All(FavoritesList list)
    {
        foreach (var system in list.Systems)
            foreach (var child in system.Children)
                if (child is Site or GroupNode)
                    yield return new NodeLocation((HpdNode)child, system);
    }
}
