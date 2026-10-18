using System.Globalization;
using System.Xml.Linq;

namespace SdsStudio.Services.RadioReference;

// Data returned by the RadioReference SOAP service (version 18).
//
// Field names come from the live WSDL, fetched 2026-10-18 from
//   https://api.radioreference.com/soap2/?wsdl&v=latest   (identical to ...?wsdl&v=18)
// complexTypes ZipInfo, CountyInfo, cat, subcat, TrsListDef, Agency, freq, mode, Trs,
// trsSysidDef, TrsSite, TrsSiteFreq, TalkgroupCat, Talkgroup, tag, UserInfo.
// Wire behaviour (array members are <item>, xsi:nil is common, frequencies are plain MHz
// decimals with up to 5 fraction digits) was observed in the live v18 captures published by
// dsd-neo (github.com/arancormonk/dsd-neo, tests/fixtures/radioreference/NOTES.md, 2026-08-15).
// Only the fields SDS Studio uses are mapped; the rest are ignored.

public sealed record RrZipInfo(int ZipCode, decimal? Latitude, decimal? Longitude, string City, int StateId, int CountyId);

public sealed record RrSubcategory(int Id, string Name, decimal? Latitude, decimal? Longitude, decimal? Range);

public sealed record RrCategory(int Id, string Name, IReadOnlyList<RrSubcategory> Subcategories);

/// <summary>A trunked system listed for a county (TrsListDef). Type/Flavor/Voice are RR ids — see <see cref="RrSystemTypes"/>.</summary>
public sealed record RrTrsSummary(int SystemId, string Name, int Type, int Flavor, int Voice, string City);

public sealed record RrAgency(int Id, string Name, int Type);

public sealed record RrCountyInfo(
    int CountyId, string Name, string Header, int StateId, decimal? Latitude, decimal? Longitude, decimal? Range,
    IReadOnlyList<RrCategory> Categories, IReadOnlyList<RrTrsSummary> TrunkedSystems, IReadOnlyList<RrAgency> Agencies);

/// <summary>
/// One conventional frequency (WSDL "freq"). <see cref="Mode"/> is RR's mode id as text, resolved
/// to a name with getMode (CHIRP's chirp/sources/radioreference.py does the same).
/// <see cref="Tone"/> is RR's display text, e.g. "156.7 PL", "023 DPL", "CSQ", "293 NAC".
/// </summary>
public sealed record RrFrequency(
    int Id, long OutputHz, long InputHz, string Callsign, string Description, string Alpha, string Tone,
    string ColorCode, string Mode, int Encryption, IReadOnlyList<int> Tags, int SubcategoryId);

public sealed record RrMode(int Id, string Name);

public sealed record RrSysId(string SysId, string Wacn, string Model);

public sealed record RrTrsDetails(
    string Name, int Type, int Flavor, int Voice, string City, decimal? Latitude, decimal? Longitude, decimal? Range,
    IReadOnlyList<RrSysId> SystemIds);

/// <summary>One frequency of a trunked site. <see cref="Use"/> is "d" (primary control), "a" (alternate control) or "" (voice/unknown).</summary>
public sealed record RrSiteFrequency(int? Lcn, long FrequencyHz, string Use, string ColorCode, string ChannelId);

/// <summary>A trunked site. <see cref="SiteId"/> is RR's database row id; show <see cref="SiteNumber"/> to users.</summary>
public sealed record RrSite(
    int SiteId, int SiteNumber, string Description, int? ZoneNumber, string ZoneDescription, string Nac, int? Ran,
    string Modulation, decimal? Latitude, decimal? Longitude, decimal? Range, bool Splinter, bool TdmaControlChannel,
    IReadOnlyList<RrSiteFrequency> Frequencies);

public sealed record RrTalkgroupCategory(int Id, string Name, decimal? Latitude, decimal? Longitude, decimal? Range);

/// <summary>
/// A talkgroup. <see cref="Decimal"/> (tgDec) is the decimal talkgroup id; <see cref="Encryption"/>
/// is 0 clear, 1 partly encrypted, 2 fully encrypted (wiki, v15 notes).
/// </summary>
public sealed record RrTalkgroup(
    int Id, long Decimal, string Subfleet, string Slot, string Description, string Alpha, string Mode, int Encryption,
    IReadOnlyList<int> Tags, int CategoryId, int Sort);

public sealed record RrUserInfo(string Username, string SubscriptionExpires);

/// <summary>Reads the RPC/encoded shapes above from response XML. Namespace-agnostic on member names.</summary>
internal static class RrXml
{
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    public static XElement? Child(XElement? e, string name) => e?.Elements().FirstOrDefault(c => c.Name.LocalName == name);

    public static bool IsNil(XElement e) => (string?)e.Attribute(Xsi + "nil") is "true" or "1";

    public static string Str(XElement? e, string name)
    {
        var c = Child(e, name);
        return c is null || IsNil(c) ? "" : c.Value.Trim();
    }

    public static int? IntN(XElement? e, string name) =>
        int.TryParse(Str(e, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

    public static int Int(XElement? e, string name) => IntN(e, name) ?? 0;

    public static long Long(XElement? e, string name) =>
        long.TryParse(Str(e, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

    public static decimal? Dec(XElement? e, string name) =>
        decimal.TryParse(Str(e, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    public static bool Bool(XElement? e, string name) => Str(e, name) is "1" or "true";

    /// <summary>Members of a SOAP-ENC:Array (RR names them "item"; any child element is accepted).</summary>
    public static IEnumerable<XElement> Items(XElement? array) =>
        array is null || IsNil(array) ? Enumerable.Empty<XElement>() : array.Elements();

    public static IEnumerable<XElement> Items(XElement? parent, string arrayName) => Items(Child(parent, arrayName));

    /// <summary>xsd:decimal MHz → Hz, exact (rejects more than 6 fraction digits). 0 when missing or invalid.</summary>
    public static long MHzToHz(string text)
    {
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var mhz) || mhz <= 0) return 0;
        var hz = mhz * 1_000_000m;
        return hz == decimal.Truncate(hz) ? (long)hz : 0;
    }

    public static IReadOnlyList<int> Tags(XElement e) =>
        Items(e, "tags").Select(t => IntN(t, "tagId")).Where(t => t is not null).Select(t => t!.Value).ToList();

    // ---- complex types ------------------------------------------------------------

    public static RrZipInfo ZipInfo(XElement r) => new(Int(r, "zipCode"), Dec(r, "lat"), Dec(r, "lon"), Str(r, "city"), Int(r, "stid"), Int(r, "ctid"));

    public static RrCountyInfo CountyInfo(XElement r) => new(
        Int(r, "ctid"), Str(r, "countyName"), Str(r, "countyHeader"), Int(r, "stid"), Dec(r, "lat"), Dec(r, "lon"), Dec(r, "range"),
        Items(r, "cats").Select(Category).ToList(),
        Items(r, "trsList").Select(TrsSummary).ToList(),
        Items(r, "agencyList").Select(a => new RrAgency(Int(a, "aid"), Str(a, "aName"), Int(a, "aType"))).ToList());

    public static RrCategory Category(XElement c) => new(Int(c, "cid"), Str(c, "cName"),
        Items(c, "subcats").Select(s => new RrSubcategory(Int(s, "scid"), Str(s, "scName"), Dec(s, "lat"), Dec(s, "lon"), Dec(s, "range"))).ToList());

    public static RrTrsSummary TrsSummary(XElement t) =>
        new(Int(t, "sid"), Str(t, "sName"), Int(t, "sType"), Int(t, "sFlavor"), Int(t, "sVoice"), Str(t, "sCity"));

    public static RrFrequency Freq(XElement f) => new(
        Int(f, "fid"), MHzToHz(Str(f, "out")), MHzToHz(Str(f, "in")), Str(f, "callsign"), Str(f, "descr"), Str(f, "alpha"),
        Str(f, "tone"), Str(f, "colorCode"), Str(f, "mode"), Int(f, "enc"), Tags(f), Int(f, "scid"));

    public static RrMode Mode(XElement m) => new(Int(m, "mode"), Str(m, "modeName"));

    public static RrTrsDetails TrsDetails(XElement r) => new(
        Str(r, "sName"), Int(r, "sType"), Int(r, "sFlavor"), Int(r, "sVoice"), Str(r, "sCity"), Dec(r, "lat"), Dec(r, "lon"), Dec(r, "range"),
        Items(r, "sysid").Select(s => new RrSysId(Str(s, "sysid"), Str(s, "wacn"), Str(s, "model"))).ToList());

    public static RrSite Site(XElement s) => new(
        Int(s, "siteId"), Int(s, "siteNumber"), Str(s, "siteDescr"), IntN(s, "zoneNumber"), Str(s, "zoneDescr"), Str(s, "nac"),
        IntN(s, "ran"), Str(s, "siteModulation"), Dec(s, "lat"), Dec(s, "lon"), Dec(s, "range"), Bool(s, "splinter"), Bool(s, "tdma_cc"),
        Items(s, "siteFreqs").Select(f => new RrSiteFrequency(IntN(f, "lcn"), MHzToHz(Str(f, "freq")), Str(f, "use"), Str(f, "colorCode"), Str(f, "ch_id"))).ToList());

    public static RrTalkgroupCategory TalkgroupCategory(XElement c) =>
        new(Int(c, "tgCid"), Str(c, "tgCname"), Dec(c, "lat"), Dec(c, "lon"), Dec(c, "range"));

    public static RrTalkgroup Talkgroup(XElement t) => new(
        Int(t, "tgId"), Long(t, "tgDec"), Str(t, "tgSubfleet"), Str(t, "tgSlot"), Str(t, "tgDescr"), Str(t, "tgAlpha"), Str(t, "tgMode"),
        Int(t, "enc"), Tags(t), Int(t, "tgCid"), Int(t, "tgSort"));

    public static RrUserInfo UserInfo(XElement r) => new(Str(r, "username"), Str(r, "subExpireDate"));
}
