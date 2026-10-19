using System.Globalization;
using System.Xml;
using SdsStudio.Core.Geo;

namespace SdsStudio.Core.Trip;

/// <summary>What a GPX file holds: track points (all segments joined), route points and waypoints, each in file order.</summary>
public sealed record GpxData(IReadOnlyList<GeoPoint> TrackPoints, IReadOnlyList<GeoPoint> RoutePoints, IReadOnlyList<GeoPoint> Waypoints, string? Name)
{
    /// <summary>The best path in the file: the track if it has one, else the route, else the waypoints in order.</summary>
    public IReadOnlyList<GeoPoint> BestPath =>
        TrackPoints.Count >= 2 ? TrackPoints : RoutePoints.Count >= 2 ? RoutePoints : Waypoints;
}

/// <summary>
/// Reads GPX 1.0 / 1.1 files (the GPS Exchange Format written by Garmin, Google-route exporters,
/// phone apps, etc.) with System.Xml only. Only the lat/lon attributes of &lt;trkpt&gt;, &lt;rtept&gt; and
/// &lt;wpt&gt; are used; elements are matched by local name so either GPX namespace (or none) works.
/// DTDs are refused and no external resource is ever fetched.
/// </summary>
public static class GpxReader
{
    private const string TrackPoint = "trkpt", RoutePoint = "rtept", Waypoint = "wpt", NameElement = "name";
    private const string Track = "trk", Route = "rte", Metadata = "metadata";
    private const string LatAttribute = "lat", LonAttribute = "lon";

    public static GpxData Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    public static GpxData Parse(string xml)
    {
        using var reader = new StringReader(xml);
        return Read(XmlReader.Create(reader, Settings()));
    }

    public static GpxData Read(Stream stream) => Read(XmlReader.Create(stream, Settings()));

    private static XmlReaderSettings Settings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreWhitespace = true,
    };

    private static GpxData Read(XmlReader xml)
    {
        var track = new List<GeoPoint>();
        var route = new List<GeoPoint>();
        var waypoints = new List<GeoPoint>();
        string? name = null;
        var sawGpx = false;
        var parents = new Stack<string>();
        try
        {
            using (xml)
            {
                var capturingName = false;
                while (xml.Read())
                {
                    if (xml.NodeType == XmlNodeType.EndElement) { if (parents.Count > 0) parents.Pop(); capturingName = false; continue; }
                    if (xml.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
                    {
                        if (capturingName && name is null) name = xml.Value.Trim();
                        continue;
                    }
                    if (xml.NodeType != XmlNodeType.Element) continue;
                    var local = xml.LocalName;
                    if (parents.Count == 0)
                    {
                        if (!string.Equals(local, "gpx", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"Not a GPX file: the first element is <{local}>, not <gpx>.");
                        sawGpx = true;
                    }
                    switch (local)
                    {
                        case TrackPoint: track.Add(ReadPoint(xml)); break;
                        case RoutePoint: route.Add(ReadPoint(xml)); break;
                        case Waypoint: waypoints.Add(ReadPoint(xml)); break;
                        case NameElement when name is null && parents.Count > 0 && parents.Peek() is Track or Route or Metadata:
                            capturingName = !xml.IsEmptyElement;
                            break;
                    }
                    if (!xml.IsEmptyElement) parents.Push(local);
                }
            }
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"The GPX file isn't valid XML: {ex.Message}", ex);
        }
        if (!sawGpx) throw new InvalidDataException("The file is empty — it has no <gpx> element.");
        return new GpxData(track, route, waypoints, string.IsNullOrEmpty(name) ? null : name);
    }

    private static GeoPoint ReadPoint(XmlReader xml)
    {
        var lat = xml.GetAttribute(LatAttribute);
        var lon = xml.GetAttribute(LonAttribute);
        if (lat is null || lon is null || !GeoPoint.TryParse(lat, lon, out var p))
        {
            var info = xml as IXmlLineInfo;
            var where = info?.HasLineInfo() == true ? string.Create(CultureInfo.InvariantCulture, $" on line {info.LineNumber}") : "";
            throw new InvalidDataException($"A <{xml.LocalName}>{where} has a missing or invalid lat/lon.");
        }
        return p;
    }
}
