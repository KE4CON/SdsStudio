using System.Globalization;
using System.Text.RegularExpressions;
using SdsStudio.Core.Favorites;

namespace SdsStudio.Core.Validation;

public enum Severity { Info, Warning, Error }

public sealed record ValidationIssue(Severity Severity, string Path, string Message, HpdNode? Node = null)
{
    public override string ToString() => $"{Severity,-7} {Path}: {Message}";
}

/// <summary>
/// Checks a favorites list against the value rules in the SDS File Specification before it goes
/// on the card. Sentinel silently accepts many of these; the scanner then skips or mis-scans them.
/// </summary>
public static partial class Validator
{
    public const int MaxNameLength = 64;
    private static readonly HashSet<string> Delays = new() { "30", "10", "5", "4", "3", "2", "1", "0", "-5", "-10" };
    private static readonly HashSet<string> ConvModulations = new(StringComparer.OrdinalIgnoreCase) { "AUTO", "AM", "NFM", "FM" };
    private static readonly HashSet<string> AudioTypes = new(StringComparer.OrdinalIgnoreCase) { "ALL", "ANALOG", "DIGITAL" };

    public static IReadOnlyList<ValidationIssue> Validate(FavoritesList list)
    {
        var issues = new List<ValidationIssue>();
        void Add(Severity s, string path, string msg, HpdNode? n = null) => issues.Add(new(s, path, msg, n));

        if (!list.Systems.Any()) Add(Severity.Info, "(list)", "List has no systems.");

        foreach (var sys in list.Systems)
        {
            var sp = sys.Name;
            CheckName(sys, sp, Add);
            CheckKey(sys.QuickKey, 99, "Quick Key", sp, sys, Add);
            CheckKey(sys.NumberTag, 99, "Number Tag", sp, sys, Add);

            if (sys is ConventionalSystem cs)
            {
                if (!cs.Groups.Any()) Add(Severity.Warning, sp, "Conventional system has no departments.", cs);
                var seen = new Dictionary<(long, string), string>();
                foreach (var g in cs.Groups)
                {
                    var gp = $"{sp} / {g.Name}";
                    CheckName(g, gp, Add);
                    CheckKey(g.QuickKey, 99, "Quick Key", gp, g, Add);
                    if (!g.Channels.Any()) Add(Severity.Info, gp, "Department has no channels.", g);
                    foreach (var c in g.Channels)
                    {
                        var cp = $"{gp} / {c.Name}";
                        CheckName(c, cp, Add);
                        CheckChannelCommon(c, cp, Add);
                        if (c.FrequencyHz <= 0) Add(Severity.Error, cp, $"Invalid frequency '{c.Record.Get(4)}'.", c);
                        else if (!Frequency.InSdsCoverage(c.FrequencyHz))
                            Add(Severity.Warning, cp, $"{c.FrequencyMHz} MHz is outside SDS100/SDS200 coverage.", c);
                        if (c.Modulation.Length > 0 && !ConvModulations.Contains(c.Modulation))
                            Add(Severity.Error, cp, $"Modulation '{c.Modulation}' must be AUTO, AM, NFM or FM.", c);
                        if (!AudioOption.IsValid(c.AudioOption))
                            Add(Severity.Error, cp, $"Audio option '{c.AudioOption}' is not a valid tone/NAC/color code.", c);
                        var key = (c.FrequencyHz, c.AudioOption.ToUpperInvariant());
                        if (c.FrequencyHz > 0 && seen.TryGetValue(key, out var first))
                            Add(Severity.Warning, cp, $"Duplicate of '{first}' (same frequency and tone) in this system.", c);
                        else seen[key] = cp;
                    }
                }
            }
            else if (sys is TrunkSystem ts)
            {
                if (!ts.Sites.Any()) Add(Severity.Error, sp, "Trunked system has no sites — the scanner cannot scan it.", ts);
                foreach (var site in ts.Sites)
                {
                    var p = $"{sp} / site {site.Name}";
                    CheckName(site, p, Add);
                    if (!site.Frequencies.Any()) Add(Severity.Error, p, "Site has no frequencies.", site);
                    CheckLatLon(site.Latitude, site.Longitude, p, site, Add);
                    foreach (var f in site.Frequencies.Where(f => f.FrequencyHz > 0 && !Frequency.InSdsCoverage(f.FrequencyHz)))
                        Add(Severity.Warning, p, $"Site frequency {Frequency.FormatMHz(f.FrequencyHz)} MHz is outside coverage.", f);
                }
                var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var g in ts.Groups)
                {
                    var gp = $"{sp} / {g.Name}";
                    CheckName(g, gp, Add);
                    CheckKey(g.QuickKey, 99, "Quick Key", gp, g, Add);
                    if (!g.Talkgroups.Any()) Add(Severity.Info, gp, "Department has no talkgroups.", g);
                    foreach (var t in g.Talkgroups)
                    {
                        var tp = $"{gp} / {t.Name}";
                        CheckName(t, tp, Add);
                        CheckChannelCommon(t, tp, Add);
                        if (!TgidFormat.IsValid(ts.SystemType, t.Tgid))
                            Add(Severity.Error, tp, $"TGID '{t.Tgid}' is not valid for a {ts.SystemType} system.", t);
                        if (t.AudioType.Length > 0 && !AudioTypes.Contains(t.AudioType))
                            Add(Severity.Error, tp, $"Audio type '{t.AudioType}' must be ALL, ANALOG or DIGITAL.", t);
                        if (seen.TryGetValue(t.Tgid, out var first))
                            Add(Severity.Warning, tp, $"TGID {t.Tgid} duplicates '{first}' in this system.", t);
                        else seen[t.Tgid] = tp;
                    }
                }
            }
        }
        return issues;
    }

    private static void CheckChannelCommon(ChannelNode c, string path, Action<Severity, string, string, HpdNode?> add)
    {
        if (c.FuncTagId.Length > 0 && !ServiceTypes.IsValidId(c.FuncTagId))
            add(Severity.Error, path, $"Service type id '{c.FuncTagId}' must be 1-37 or 208-218.", c);
        if (c.Delay.Length > 0 && !Delays.Contains(c.Delay))
            add(Severity.Error, path, $"Delay '{c.Delay}' must be one of 30,10,5,4,3,2,1,0,-5,-10.", c);
        CheckKey(c.NumberTag, 999, "Number Tag", path, c, add);
    }

    private static void CheckName(HpdNode n, string path, Action<Severity, string, string, HpdNode?> add)
    {
        if (string.IsNullOrWhiteSpace(n.Name)) add(Severity.Warning, path, "Name is empty.", n);
        if (n.Name.Length > MaxNameLength) add(Severity.Error, path, $"Name is {n.Name.Length} characters; max is {MaxNameLength}.", n);
        if (n.Name.Any(ch => ch < 0x20 || ch > 0x7E)) add(Severity.Error, path, "Name has characters the scanner can't display (ASCII 0x20-0x7E only).", n);
    }

    private static void CheckKey(string v, int max, string label, string path, HpdNode n, Action<Severity, string, string, HpdNode?> add)
    {
        if (v.Length == 0 || v.Equals("Off", StringComparison.OrdinalIgnoreCase)) return;
        if (!int.TryParse(v, out var k) || k < 0 || k > max) add(Severity.Error, path, $"{label} '{v}' must be Off or 0-{max}.", n);
    }

    private static void CheckLatLon(string lat, string lon, string path, HpdNode n, Action<Severity, string, string, HpdNode?> add)
    {
        static bool Ok(string s, double lim) => s.Length == 0 ||
            (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && Math.Abs(d) <= lim);
        if (!Ok(lat, 90) || !Ok(lon, 180)) add(Severity.Error, path, $"Location '{lat}, {lon}' is not valid decimal degrees.", n);
    }
}

/// <summary>C-Freq "Audio Option" values (sheet "Sub Audio").</summary>
public static partial class AudioOption
{
    [GeneratedRegex(@"^(Tone=(Srch|C\d{2,3}\.\d|D\d{3})|NAC=(Srch|[0-9A-Fa-f]{1,3})|ColorCode=(Srch|\d{1,2})|RAN=(Srch|\d{1,2})|Area=(Srch|[01]))$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    public static bool IsValid(string value)
    {
        if (value.Length == 0) return true;
        if (!Pattern().IsMatch(value)) return false;
        var parts = value.Split('=');
        if (parts[1].Equals("Srch", StringComparison.OrdinalIgnoreCase)) return true;
        return parts[0].ToUpperInvariant() switch
        {
            "COLORCODE" => int.Parse(parts[1]) <= 15,
            "RAN" => int.Parse(parts[1]) <= 63,
            _ => true,
        };
    }

    /// <summary>Converts friendly input ("100.0", "CTCSS 100", "D023", "NAC 293", "") to file form.</summary>
    public static string FromUserInput(string? input)
    {
        var t = (input ?? "").Trim();
        if (t.Length == 0 || t.Equals("All", StringComparison.OrdinalIgnoreCase) || t.Equals("CSQ", StringComparison.OrdinalIgnoreCase)) return "";
        if (t.Contains('=')) return t;
        var u = t.ToUpperInvariant().Replace("CTCSS", "").Replace("HZ", "").Trim();
        if (u.StartsWith("NAC")) return "NAC=" + u[3..].Trim().TrimEnd('H');
        if (u.StartsWith("DCS")) u = "D" + u[3..].Trim();
        if (u.StartsWith('D') && u.Length == 4) return "Tone=" + u;
        if (decimal.TryParse(u.TrimStart('C'), NumberStyles.Float, CultureInfo.InvariantCulture, out var hz))
            return "Tone=C" + hz.ToString("0.0", CultureInfo.InvariantCulture);
        return t;
    }
}

/// <summary>TGID format rules per system type (SDS File Specification, "TGID").</summary>
public static partial class TgidFormat
{
    [GeneratedRegex(@"^(\d{2}-\d{2}\d|\d{2}----|\d{2}-\d{2}-)$")] private static partial Regex EdacsAfs();
    [GeneratedRegex(@"^[01]-\d{2}-(\d{3}|----)$|^[01]-\d{2}----$")] private static partial Regex Ltr();

    public static bool IsValid(string systemType, string tgid)
    {
        if (string.IsNullOrWhiteSpace(tgid)) return false;
        var icall = tgid.StartsWith('i');
        var num = icall ? tgid[1..] : tgid;
        bool InRange(long lo, long hi) => long.TryParse(num, out var v) && v >= lo && v <= hi && num.All(char.IsDigit);

        switch (systemType)
        {
            case "P25Standard" or "P25OneFrequency" or "P25X2_TDMA":
                return icall ? InRange(0, 16_777_215) : InRange(1, 65_535);
            case "MotoTrbo" or "DmrOneFrequency":
                return icall ? InRange(0, 16_777_215) : InRange(1, 16_777_215);
            case "Nxdn" or "NxdnOneFrequency":
                return InRange(0, 65_535);
            case "Edacs":
                return icall ? InRange(0, 1_048_575) : EdacsAfs().IsMatch(tgid) || InRange(1, 65_535);
            case "Ltr":
                return !icall && Ltr().IsMatch(tgid);
            case "Motorola":
                // Type II numeric IDs are checked; Type I fleet-map formats are "no check" per the spec.
                if (icall) return InRange(0, 65_535);
                return tgid.Contains('-') || InRange(1, 65_535);
            default:
                return true;
        }
    }
}
