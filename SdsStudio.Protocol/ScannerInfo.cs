using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace SdsStudio.Protocol;

/// <summary>One XML element from a GSI/PSI document, with attribute access.</summary>
public sealed class InfoElement
{
    public InfoElement(XElement e)
    {
        Element = e.Name.LocalName;
        Attributes = e.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.OrdinalIgnoreCase);
    }

    public string Element { get; }
    public IReadOnlyDictionary<string, string> Attributes { get; }
    public string this[string name] => Attributes.TryGetValue(name, out var v) ? v.Trim() : string.Empty;

    public string Name => this["Name"];
    public string Index => this["Index"];
    public bool Hold => this["Hold"] == "On";
    public string Avoid => this["Avoid"];

    public override string ToString() => $"{Element} {Name}";
}

/// <summary>
/// Parsed GSI / PSI reply: what the scanner is doing right now.
/// Which elements are present depends on the mode (see "PSI, GSI command Summary" in the spec).
/// </summary>
public sealed class ScannerInfo
{
    private static readonly string[] ChannelElements =
        { "ConvFrequency", "TGID", "SrchFrequency", "CcHitsChannel", "WxChannel", "ToneOutChannel" };

    private ScannerInfo(XElement root)
    {
        Root = root;
        Mode = (string?)root.Attribute("Mode") ?? "";
        Screen = (string?)root.Attribute("V_Screen") ?? "";
        InfoElement? Get(string name) => root.Element(name) is { } e ? new InfoElement(e) : null;
        MonitorList = Get("MonitorList");
        System = Get("System");
        Department = Get("Department");
        Site = Get("Site");
        SiteFrequency = Get("SiteFrequency");
        Channel = ChannelElements.Select(Get).FirstOrDefault(e => e is not null);
        Property = Get("Property");
        DisplayLines = root.Element("ViewDescription")?.Elements()
            .Select(e => (string?)e.Attribute("Text") ?? "").ToList() ?? new List<string>();
    }

    public XElement Root { get; }
    public string Mode { get; }
    public string Screen { get; }
    public InfoElement? MonitorList { get; }
    public InfoElement? System { get; }
    public InfoElement? Department { get; }
    public InfoElement? Site { get; }
    public InfoElement? SiteFrequency { get; }
    /// <summary>The current channel: ConvFrequency, TGID, SrchFrequency, ... whichever the mode has.</summary>
    public InfoElement? Channel { get; }
    public InfoElement? Property { get; }
    public IReadOnlyList<string> DisplayLines { get; }

    public string Frequency => Channel?["Freq"] is { Length: > 0 } f ? f : SiteFrequency?["Freq"] ?? "";
    /// <summary>TGID without the "TGID:" prefix the scanner adds.</summary>
    public string Tgid => Channel?.Element == "TGID" ? Channel["TGID"].Replace("TGID:", "").Trim() : "";
    public string ServiceType => Channel?["SvcType"] ?? "";
    public int? Volume => Int(Property?["VOL"]);
    public int? Squelch => Int(Property?["SQL"]);
    /// <summary>Signal bars 0-4.</summary>
    public int? Signal => Int(Property?["Sig"]);
    public double? Rssi => double.TryParse(Property?["Rssi"], NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : null;
    /// <summary>True when audio is open (a transmission is being heard).</summary>
    public bool IsReceiving => Property?["Mute"] == "Unmute";

    public string ChannelLabel => Channel is null ? "" :
        Channel.Name.Length > 0 ? Channel.Name : Tgid.Length > 0 ? $"TGID {Tgid}" : Frequency;

    private static int? Int(string? s) => int.TryParse(s, out var v) ? v : null;

    public static ScannerInfo Parse(string xml)
    {
        var settings = new XmlReaderSettings { CheckCharacters = false, DtdProcessing = DtdProcessing.Prohibit };
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        return new ScannerInfo(XDocument.Load(reader).Root ?? throw new FormatException("Empty scanner XML."));
    }

    public override string ToString() =>
        $"{Mode} | {System?.Name} / {Department?.Name} / {ChannelLabel} {Frequency}".Trim();
}

/// <summary>Rows from a GLT (Get List) reply — favorites lists, systems, departments, channels...</summary>
public static class GltParser
{
    public static IReadOnlyList<InfoElement> Parse(string xml)
    {
        var settings = new XmlReaderSettings { CheckCharacters = false, DtdProcessing = DtdProcessing.Prohibit };
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        var root = XDocument.Load(reader).Root;
        return root?.Elements().Select(e => new InfoElement(e)).ToList() ?? new List<InfoElement>();
    }
}
