using System.Globalization;

namespace SdsStudio.Core.Geo;

/// <summary>A WGS-84 position in decimal degrees (north and east positive).</summary>
public readonly record struct GeoPoint(double Latitude, double Longitude)
{
    /// <summary>
    /// Parses the SDS file format's latitude/longitude columns ("DEGREE format, up to the sixth
    /// decimal point figure" — SDS File Specification v2.00, basic rules). Always invariant culture:
    /// the card format uses '.' regardless of the PC's locale.
    /// </summary>
    public static bool TryParse(string latitude, string longitude, out GeoPoint point)
    {
        point = default;
        if (!double.TryParse(latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
            !double.TryParse(longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
            return false;
        if (lat is < -90 or > 90 || lon is < -180 or > 180) return false;
        point = new GeoPoint(lat, lon);
        return true;
    }

    /// <summary>The scanner's "no location" value is 0.000000 / 0.000000 (Uniden's new-record default).</summary>
    public bool IsUnset => Latitude == 0 && Longitude == 0;

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Latitude:F6}, {Longitude:F6}");
}

/// <summary>An axis-aligned latitude/longitude box (a [Rectangle] record's two corners, normalized).</summary>
public readonly record struct GeoRect(double North, double West, double South, double East)
{
    public static GeoRect FromCorners(GeoPoint a, GeoPoint b) => new(
        Math.Max(a.Latitude, b.Latitude), Math.Min(a.Longitude, b.Longitude),
        Math.Min(a.Latitude, b.Latitude), Math.Max(a.Longitude, b.Longitude));

    public bool Contains(GeoPoint p) =>
        p.Latitude <= North && p.Latitude >= South && p.Longitude >= West && p.Longitude <= East;

    public GeoPoint Center => new((North + South) / 2, (West + East) / 2);
}
