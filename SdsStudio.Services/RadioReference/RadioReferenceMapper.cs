using System.Globalization;
using System.Text.RegularExpressions;
using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Import;
using SdsStudio.Core.Validation;

namespace SdsStudio.Services.RadioReference;

public sealed record RrImportOptions
{
    /// <summary>
    /// Fully encrypted talkgroups/frequencies (RR enc = 2) can't be heard, so by default they are
    /// left out. When true they are imported with Avoid = On.
    /// </summary>
    public bool IncludeEncrypted { get; init; }

    /// <summary>Copy RR latitude/longitude/range onto departments and sites (used by the scanner's location control).</summary>
    public bool ApplyLocations { get; init; } = true;
}

/// <summary>A RadioReference subcategory with its frequencies, ready to map.</summary>
public sealed record RrSubcategoryFrequencies(RrSubcategory Subcategory, IReadOnlyList<RrFrequency> Frequencies);

/// <summary>
/// Turns RadioReference data into favorites-list nodes. Kept separate from the SOAP client so the
/// mapping rules (the part most likely to need correcting) live in one place and are tested
/// without a network.
///
/// Service type: RR tag ids are used directly as Uniden FuncTagIds when the id is on the spec's
/// "Service Type" sheet; anything else becomes Other (21). The two numbering schemes appear to be
/// the same table (Uniden's HomePatrol database is built from RadioReference): in the live SARA
/// capture "52 FIRE DISPATCH" carries RR tag 3 (Uniden 3 = Fire Dispatch) and "52 FIRE MUT AID+"
/// carries tag 11 (Uniden 11 = Interop). UNCONFIRMED beyond those samples — RR's getTag would list
/// its descriptions to confirm.
///
/// | RR tag id | Uniden FuncTagId | Name (spec "Service Type" sheet)            |
/// |-----------|------------------|---------------------------------------------|
/// | 1-37 listed on the sheet | same id | Multi-Dispatch, Law Dispatch, Fire Dispatch, ... Corrections |
/// | anything else / none     | 21      | Other                                       |
/// </summary>
public static partial class RadioReferenceMapper
{
    // [Site] columns without typed properties (SDS File Specification v2.00, "Site" format).
    private const int SiteMotBandTypeColumn = 8, SiteEdacsBandTypeColumn = 9;
    // [Trunk] column 20 "TGID Format" NEXEDGE/IDAS.
    private const int TrunkTgidFormatColumn = 20;
    // [T-Freq] column 6 "Color Code / RAN / Area".
    private const int TFreqColorCodeColumn = 6;
    private const string MotBandSplinter = "Sprinter"; // sic — the spec's spelling of "splinter"
    private const string EdacsNarrow = "Narrow";
    private const long MotorolaStandardBandLowHz = 806_000_000; // below this a Motorola site needs a custom band plan
    private const int EdacsMaxAfsDecimal = 2047; // spec: "AA-FFS ( decimal 1-2,047 )"

    // ---------------------------------------------------------------- conventional

    /// <summary>
    /// Adds RR subcategories as departments of conventional system <paramref name="systemName"/>
    /// (created if missing). <paramref name="modeNames"/> is getMode's id → name table.
    /// </summary>
    public static ImportReport AddConventional(FavoritesList list, string systemName, IEnumerable<RrSubcategoryFrequencies> subcategories,
        IReadOnlyDictionary<int, string> modeNames, RrImportOptions? options = null)
    {
        options ??= new RrImportOptions();
        var report = new ImportReport();
        foreach (var sub in subcategories)
        {
            var dept = ImportTargets.GetOrCreateDepartment(list, systemName, ImportText.CleanName(sub.Subcategory.Name, $"Subcategory {sub.Subcategory.Id}"));
            if (options.ApplyLocations) ApplyLocation(dept, sub.Subcategory.Latitude, sub.Subcategory.Longitude, sub.Subcategory.Range);
            foreach (var f in sub.Frequencies)
                AddFrequency(dept, f, modeNames, options, report);
        }
        return report;
    }

    private static void AddFrequency(ChannelGroup dept, RrFrequency f, IReadOnlyDictionary<int, string> modeNames, RrImportOptions options, ImportReport report)
    {
        var label = FirstNonEmpty(f.Alpha, f.Description, f.Id.ToString(CultureInfo.InvariantCulture));
        if (f.OutputHz <= 0) { report.Skip(null, $"{dept.Name} / {label}: no usable frequency."); return; }
        var mhz = Frequency.FormatMHz(f.OutputHz);
        if (!Frequency.InSdsCoverage(f.OutputHz)) { report.Skip(null, $"{dept.Name} / {label}: {mhz} MHz is outside SDS100/SDS200 coverage."); return; }
        if (f.Encryption == 2 && !options.IncludeEncrypted) { report.Skip(null, $"{dept.Name} / {label}: fully encrypted."); return; }

        var modeName = int.TryParse(f.Mode, NumberStyles.Integer, CultureInfo.InvariantCulture, out var modeId) && modeNames.TryGetValue(modeId, out var n)
            ? n : f.Mode;
        var modulation = MapMode(modeName, out var modeNote);
        if (modulation is null) { report.Skip(null, $"{dept.Name} / {label}: mode '{modeName}' cannot be received by the SDS100/SDS200."); return; }

        var audio = ToneToAudioOption(f.Tone, f.ColorCode, out var toneProblem);
        var name = ImportText.CleanName(f.Alpha, ImportText.CleanName(f.Description, mhz));
        var ch = dept.AddChannel(name, f.OutputHz, modulation);
        ch.AudioOption = audio;
        ch.FuncTagId = FuncTagIdFor(f.Tags);
        if (f.Encryption == 2) ch.Avoid = true;
        report.CountAdded();
        if (modeNote is not null) report.Note(null, $"{dept.Name} / {name}: {modeNote}");
        if (toneProblem is not null) report.Warn(null, $"{dept.Name} / {name}: {toneProblem}");
        if (f.Encryption == 1) report.Note(null, $"{dept.Name} / {name}: partly encrypted.");
    }

    /// <summary>
    /// RR conventional mode name (getMode's modeName) → C-Freq Modulation (spec: AUTO/AM/NFM/FM).
    /// Names known from CHIRP's RadioReference source (MODES: FM, AM, FMN, D-STAR, USB, LSB, P25,
    /// DMR) and the RR wiki (v17 split NXDN into NXDN48/NXDN96). Null = not receivable.
    /// </summary>
    public static string? MapMode(string modeName, out string? note)
    {
        note = null;
        var m = modeName.Trim().ToUpperInvariant();
        switch (m)
        {
            case "FM": return "FM";
            case "FMN": return "NFM";
            case "AM": return "AM";
            case "": return "AUTO";
            case "P25" or "DMR" or "NXDN" or "NXDN48" or "NXDN96":
                note = $"{modeName} digital imported as AUTO; the scanner detects digital audio itself.";
                return "AUTO";
            case "USB" or "LSB" or "CW" or "D-STAR" or "DSTAR" or "YSF" or "TELM" or "TETRA" or "DPMR" or "PROVOICE":
                return null;
        }
        note = $"RadioReference mode '{modeName}' is not one SDS Studio knows; imported as AUTO.";
        return "AUTO";
    }

    [GeneratedRegex(@"^(\d{2,3}(?:\.\d)?)\s*(?:PL|HZ)?$")] private static partial Regex CtcssRx();
    [GeneratedRegex(@"^D?(\d{3})\s*[NI]?\s*(?:DPL|DCS)?$")] private static partial Regex DcsRx();
    [GeneratedRegex(@"^(?:NAC\s*)?\$?([0-9A-F]{1,3})\s*(?:NAC)?$")] private static partial Regex NacRx();
    [GeneratedRegex(@"\d+")] private static partial Regex NumberRx();

    /// <summary>
    /// RR tone text → C-Freq Audio Option. RR shows "156.7 PL" (CTCSS), "023 DPL" (DCS) and "CSQ"
    /// (carrier squelch) — the forms CHIRP's RadioReference source parses — and "293 NAC" for P25
    /// (seen on radioreference.com pages; the API form is UNCONFIRMED). The v13+ colorCode field,
    /// when present, wins (DMR). Unreadable values leave the channel open and set <paramref name="problem"/>.
    /// </summary>
    public static string ToneToAudioOption(string tone, string colorCode, out string? problem)
    {
        problem = null;
        if (int.TryParse(colorCode.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var cc) && SubAudio.ColorCode(cc) is { } ccOpt)
            return ccOpt;
        var t = tone.Trim().ToUpperInvariant();
        if (t.Length == 0 || t == "CSQ") return "";
        if (t.Contains("NAC"))
        {
            var m = NacRx().Match(t);
            if (m.Success && SubAudio.Nac(m.Groups[1].Value) is { } nac) return nac;
        }
        else if (t.Contains("DPL") || t.Contains("DCS") || (t.StartsWith('D') && t.Length >= 4))
        {
            var m = DcsRx().Match(t);
            if (m.Success && SubAudio.Dcs(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)) is { } dcs)
            {
                if (t.Contains('I')) problem = $"DCS '{tone}' is inverted; the scanner's file format has no DCS polarity setting.";
                return dcs;
            }
        }
        else if (t.StartsWith("RAN") && int.TryParse(NumberRx().Match(t).Value, NumberStyles.None, CultureInfo.InvariantCulture, out var ran) && SubAudio.Ran(ran) is { } ranOpt)
            return ranOpt;
        else if ((t.StartsWith("CC") || t.StartsWith("COLOR")) && int.TryParse(NumberRx().Match(t).Value, NumberStyles.None, CultureInfo.InvariantCulture, out var cc2) && SubAudio.ColorCode(cc2) is { } cc2Opt)
            return cc2Opt;
        else
        {
            var m = CtcssRx().Match(t);
            if (m.Success && decimal.TryParse(m.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var hz) && SubAudio.Ctcss(hz) is { } ctcss)
                return ctcss;
        }
        problem = $"tone '{tone}' could not be converted; channel left open (hears everything on the frequency).";
        return "";
    }

    /// <summary>RR tag ids → Uniden FuncTagId (identity for ids on the Service Type sheet, else Other). See class remarks.</summary>
    public static string FuncTagIdFor(IReadOnlyList<int> tags)
    {
        foreach (var id in tags)
            if (ServiceTypes.All.ContainsKey(id)) return id.ToString(CultureInfo.InvariantCulture);
        return ServiceTypes.Other.ToString(CultureInfo.InvariantCulture);
    }

    // ---------------------------------------------------------------- trunked

    /// <summary>
    /// Adds a RadioReference trunked system (details + sites + talkgroups) to the list:
    /// [Trunk] → [Site] + [T-Freq] per site → [T-Group] per talkgroup category → [TGID].
    /// Conventional-networked "systems" become a conventional system, one channel per site.
    /// Unsupported types add nothing and say why.
    /// </summary>
    public static ImportReport AddTrunkedSystem(FavoritesList list, RrTrsDetails details, IReadOnlyList<RrSite> sites,
        IReadOnlyList<RrTalkgroupCategory> categories, IReadOnlyList<RrTalkgroup> talkgroups, RrImportOptions? options = null)
    {
        options ??= new RrImportOptions();
        var report = new ImportReport();
        var mapping = RrSystemTypes.Map(details.Type, details.Flavor);
        var sysName = ImportText.CleanName(details.Name, "RadioReference system");
        switch (mapping.Kind)
        {
            case RrSystemKind.Unsupported:
                report.Skip(null, $"{sysName}: {mapping.Note ?? mapping.Description + " is not supported."}");
                return report;
            case RrSystemKind.ConventionalNetworked:
                AddConventionalNetworked(list, sysName, details, sites, options, report);
                return report;
        }
        if (mapping.Note is not null) report.Warn(null, $"{sysName}: {mapping.Note}");

        var sys = list.AddTrunkSystem(sysName, mapping.UnidenSystemType);
        if (mapping.UnidenSystemType == RrSystemTypes.UNxdn)
            sys.Record.Set(TrunkTgidFormatColumn, details.Flavor is RrSystemTypes.NxdnIdasC or RrSystemTypes.NxdnIdasD ? "IDAS" : "NEXEDGE");

        int siteCount = 0;
        foreach (var rs in sites)
            if (AddSite(sys, rs, details, mapping, options, report)) siteCount++;
        if (siteCount == 0) report.Warn(null, $"{sysName}: RadioReference lists no usable sites, so the scanner cannot scan this system until one is added.");

        AddTalkgroups(sys, details, categories, talkgroups, options, report);
        return report;
    }

    private static bool AddSite(TrunkSystem sys, RrSite rs, RrTrsDetails details, RrSystemMapping mapping, RrImportOptions options, ImportReport report)
    {
        var siteName = ImportText.CleanName(rs.Description, $"Site {rs.SiteNumber}");
        var freqs = rs.Frequencies.Where(f => f.FrequencyHz > 0).ToList();
        if (freqs.Count == 0) { report.Skip(null, $"{sys.Name} / site {siteName}: no frequencies listed."); return false; }

        var site = sys.AddSite(siteName);
        if (options.ApplyLocations) ApplyLocation(site, rs.Latitude, rs.Longitude, rs.Range);
        if (mapping.UnidenSystemType == RrSystemTypes.UMotorola && rs.Splinter) site.Record.Set(SiteMotBandTypeColumn, MotBandSplinter);
        if (mapping.UnidenSystemType == RrSystemTypes.UEdacs && details.Flavor is RrSystemTypes.EdacsNarrowband or RrSystemTypes.EdacsNarrowbandNetworked)
            site.Record.Set(SiteEdacsBandTypeColumn, EdacsNarrow);

        foreach (var f in freqs)
        {
            var tf = site.AddFrequency(f.FrequencyHz, Lcn(mapping.UnidenSystemType, f));
            if (mapping.UnidenSystemType == RrSystemTypes.UMotoTrbo &&
                int.TryParse(f.ColorCode, NumberStyles.None, CultureInfo.InvariantCulture, out var cc) && cc <= SubAudio.MaxColorCode)
                tf.ColorCodeRanArea = cc.ToString(CultureInfo.InvariantCulture);
            if (!Frequency.InSdsCoverage(f.FrequencyHz))
                report.Warn(null, $"{sys.Name} / site {siteName}: {Frequency.FormatMHz(f.FrequencyHz)} MHz is outside SDS100/SDS200 coverage.");
        }
        if (mapping.UnidenSystemType == RrSystemTypes.UMotorola && freqs.Any(f => f.FrequencyHz < MotorolaStandardBandLowHz))
            report.Warn(null, $"{sys.Name} / site {siteName}: VHF/UHF Motorola sites need a custom band plan (Mot Band Type = Custom); set it before scanning.");
        return true;
    }

    /// <summary>
    /// [T-Freq] LCN per spec ("number(0,1-30 / 1-20 / 1-4094 / 1-1023)"): EDACS and LTR need the
    /// RR channel number; DMR and NXDN prefer RR's ch_id (the real Tier III / NXDN channel number;
    /// RR's lcn is only a row index there, per dsd-neo's NOTES.md) and fall back to lcn; Motorola
    /// and P25 use 0.
    /// </summary>
    private static string Lcn(string unidenType, RrSiteFrequency f)
    {
        string Num(int? v) => v is > 0 ? v.Value.ToString(CultureInfo.InvariantCulture) : "0";
        return unidenType switch
        {
            RrSystemTypes.UEdacs or RrSystemTypes.ULtr => Num(f.Lcn),
            RrSystemTypes.UMotoTrbo or RrSystemTypes.UNxdn =>
                int.TryParse(f.ChannelId, NumberStyles.None, CultureInfo.InvariantCulture, out var ch) && ch > 0 ? Num(ch) : Num(f.Lcn),
            _ => "0",
        };
    }

    private static void AddTalkgroups(TrunkSystem sys, RrTrsDetails details, IReadOnlyList<RrTalkgroupCategory> categories,
        IReadOnlyList<RrTalkgroup> talkgroups, RrImportOptions options, ImportReport report)
    {
        var byCat = talkgroups.GroupBy(t => t.CategoryId).ToDictionary(g => g.Key, g => g.OrderBy(t => t.Sort).ThenBy(t => t.Decimal).ToList());
        var order = categories.Select(c => c.Id).Where(byCat.ContainsKey).Concat(byCat.Keys.Where(k => categories.All(c => c.Id != k))).ToList();
        int encryptedSkipped = 0, partly = 0;
        foreach (var cid in order)
        {
            var cat = categories.FirstOrDefault(c => c.Id == cid);
            TalkgroupGroup? group = null;
            foreach (var t in byCat[cid])
            {
                var label = FirstNonEmpty(t.Alpha, t.Description, t.Decimal.ToString(CultureInfo.InvariantCulture));
                if (t.Encryption == 2 && !options.IncludeEncrypted) { encryptedSkipped++; continue; }
                var tgid = Tgid(sys.SystemType, details.Flavor, t.Decimal);
                if (tgid is null)
                {
                    report.Skip(null, $"{sys.Name} / {label}: talkgroup {t.Decimal} can't be written as a {sys.SystemType} TGID.");
                    continue;
                }
                if (group is null)
                {
                    group = sys.AddGroup(ImportText.CleanName(cat?.Name, $"Category {cid}"));
                    if (options.ApplyLocations && cat is not null) ApplyLocation(group, cat.Latitude, cat.Longitude, cat.Range);
                }
                var tg = group.AddTalkgroup(ImportText.CleanName(t.Alpha, ImportText.CleanName(t.Description, tgid)), tgid);
                tg.FuncTagId = FuncTagIdFor(t.Tags);
                if (t.Slot is "1" or "2") tg.TdmaSlot = t.Slot;
                if (t.Encryption == 2) tg.Avoid = true;
                if (t.Encryption == 1) partly++;
                report.CountAdded();
            }
        }
        if (encryptedSkipped > 0) report.Skip(null, $"{sys.Name}: {encryptedSkipped} fully encrypted talkgroup(s) left out (they can't be heard).");
        if (partly > 0) report.Note(null, $"{sys.Name}: {partly} talkgroup(s) are partly encrypted; some of their traffic will be silent.");
    }

    /// <summary>
    /// RR decimal talkgroup → Uniden TGID text (spec "TGID" formats), or null if it doesn't fit.
    /// EDACS (not Extended Addressing) uses AA-FFS: agency 0-15, fleet 0-15, subfleet 0-7, i.e.
    /// decimal = A×128 + F×8 + S (the 4/4/3-bit split implied by the spec's ranges).
    /// LTR uses A-RR-NNN; RR's LTR decimal layout (A RR NNN as digits) is UNCONFIRMED.
    /// </summary>
    public static string? Tgid(string unidenType, int flavor, long dec)
    {
        string? text = unidenType switch
        {
            RrSystemTypes.UEdacs when flavor is not (RrSystemTypes.EdacsEa or RrSystemTypes.EdacsEaEsk) && dec is >= 1 and <= EdacsMaxAfsDecimal =>
                $"{dec >> 7:00}-{(dec >> 3) & 0xF:00}{dec & 0x7}",
            RrSystemTypes.ULtr => $"{dec / 100_000}-{dec / 1000 % 100:00}-{dec % 1000:000}",
            _ => dec.ToString(CultureInfo.InvariantCulture),
        };
        return TgidFormat.IsValid(unidenType, text) ? text : null;
    }

    private static void AddConventionalNetworked(FavoritesList list, string sysName, RrTrsDetails details, IReadOnlyList<RrSite> sites,
        RrImportOptions options, ImportReport report)
    {
        report.Note(null, $"{sysName}: conventional networked system — each RadioReference site is one repeater, imported as a conventional channel. " +
            "Its talkgroups can't be selected per channel, so all traffic on each repeater will be heard.");
        var dept = ImportTargets.GetOrCreateDepartment(list, sysName, "Repeaters");
        foreach (var rs in sites)
        {
            var name = ImportText.CleanName(rs.Description, $"Site {rs.SiteNumber}");
            var f = rs.Frequencies.FirstOrDefault(x => x.FrequencyHz > 0);
            if (f is null) { report.Skip(null, $"{sysName} / {name}: no frequency listed."); continue; }
            if (!Frequency.InSdsCoverage(f.FrequencyHz)) { report.Skip(null, $"{sysName} / {name}: {Frequency.FormatMHz(f.FrequencyHz)} MHz is outside coverage."); continue; }
            var audio = details.Type switch
            {
                RrSystemTypes.Dmr when int.TryParse(f.ColorCode, NumberStyles.None, CultureInfo.InvariantCulture, out var cc) => SubAudio.ColorCode(cc),
                RrSystemTypes.Project25 when rs.Nac.Length > 0 => SubAudio.Nac(rs.Nac),
                RrSystemTypes.Nxdn when rs.Ran is { } ran => SubAudio.Ran(ran), // site "ran" for NXDN: UNCONFIRMED in practice
                _ => null,
            };
            var ch = dept.AddChannel(name, f.FrequencyHz, "AUTO");
            ch.AudioOption = audio ?? "";
            report.CountAdded();
        }
    }

    // ---------------------------------------------------------------- helpers

    private static void ApplyLocation(HpdNode node, decimal? lat, decimal? lon, decimal? range)
    {
        // (0,0) is RR's "no position" placeholder (dsd-neo NOTES.md).
        // A position without a range would be meaningless to location control, so both are required.
        if (lat is not { } la || lon is not { } lo || (la == 0 && lo == 0) || Math.Abs(la) > 90 || Math.Abs(lo) > 180) return;
        if (range is not > 0) return;
        var r = ImportText.Miles(range.Value);
        switch (node)
        {
            case GroupNode g:
                g.Latitude = ImportText.Degrees(la); g.Longitude = ImportText.Degrees(lo);
                g.Range = r;
                break;
            case Site s:
                s.Latitude = ImportText.Degrees(la); s.Longitude = ImportText.Degrees(lo);
                s.Range = r;
                break;
        }
    }

    private static string FirstNonEmpty(params string[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";
}
