using System.Globalization;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;

namespace SdsStudio.Core.Import.RepeaterBook;

/// <summary>Amateur bands the RepeaterBook import can filter on.</summary>
public enum RbBand { TenMeters, SixMeters, TwoMeters, OneTwentyFiveCm, SeventyCm, Other }

/// <summary>Operating modes the SDS100/SDS200 can decode, as the import's mode filter offers them.</summary>
public enum RbMode { FmAnalog, Dmr, P25, Nxdn }

/// <summary>How imported repeaters are split into departments.</summary>
public enum RbGrouping { ByCounty, ByBand, OneDepartment }

/// <summary>Choices for <see cref="RepeaterBookMapper"/>.</summary>
public sealed record RbImportOptions
{
    public const string DefaultSystemName = "Ham Repeaters";
    public const string DefaultDepartmentName = "Repeaters";
    /// <summary>
    /// Default extra reach (miles) added around a department's repeaters for location control. This is
    /// SDS Studio's own starting value for the user to change — RepeaterBook's export has no coverage
    /// field (API page, Available Data), so there is no "real" value to read.
    /// </summary>
    public const double DefaultReachMiles = 25;

    public string SystemName { get; init; } = DefaultSystemName;
    public RbGrouping Grouping { get; init; } = RbGrouping.ByCounty;
    /// <summary>Department name when <see cref="Grouping"/> is <see cref="RbGrouping.OneDepartment"/>.</summary>
    public string DepartmentName { get; init; } = DefaultDepartmentName;

    /// <summary>
    /// When RepeaterBook lists no output (TSQ) tone but does list the access (PL, uplink) tone, use the
    /// access tone as the receive tone. RepeaterBook's own wiki (downlink_tone) warns that many repeaters
    /// do not transmit their access tone, which would keep the channel silent — so every channel this
    /// applies to gets a warning in the report. OFF by default (2026-10-18): with no tone the channel
    /// opens on any carrier, which is a better failure than a channel that never opens.
    /// </summary>
    public bool UseAccessToneWhenNoOutputTone { get; init; }

    /// <summary>Set each department's location and range from its repeaters' coordinates.</summary>
    public bool ApplyLocations { get; init; } = true;
    public double ReachMiles { get; init; } = DefaultReachMiles;

    /// <summary>Service type (FuncTagId) for every channel: "Ham" (13) on the spec's Service Type sheet.</summary>
    public string FuncTagId { get; init; } = ChirpImportOptions.HamServiceType.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// Which fetched repeaters to show/import. Empty <see cref="Bands"/> or <see cref="Modes"/> = all. The mode
/// filter applies to repeaters the scanner can decode; D-STAR/Fusion-only ones are kept (as "can't
/// import" rows) so the user can see why they are missing.
/// </summary>
public sealed record RbFilter
{
    public IReadOnlySet<RbBand> Bands { get; init; } = new HashSet<RbBand>();
    public IReadOnlySet<RbMode> Modes { get; init; } = new HashSet<RbMode>();
    /// <summary>Only "On-air" repeaters (RepeaterBook Operational Status). Default on.</summary>
    public bool OnAirOnly { get; init; } = true;
    /// <summary>With <see cref="RadiusMiles"/>: keep repeaters within this distance (those without coordinates are dropped).</summary>
    public GeoPoint? Near { get; init; }
    public double RadiusMiles { get; init; }
}

/// <summary>What one issue in a plan is: same three kinds as <see cref="ImportReport"/>.</summary>
public sealed record RbPlanNote(ImportIssueKind Kind, string Message);

/// <summary>
/// How one repeater will come across (or why it won't). Built by <see cref="RepeaterBookMapper.Plan"/>,
/// shown in the window's results list and used by the import itself, so what the user sees is what
/// is written.
/// </summary>
public sealed record RbPlan(
    RbRepeater Repeater,
    string Name,
    RbBand Band,
    IReadOnlyList<string> ModeLabels,
    bool CanImport,
    string? SkipReason,
    string Modulation,
    string AudioOption,
    string ToneSource,
    IReadOnlyList<RbPlanNote> Notes)
{
    /// <summary>Decodable modes this repeater has, for the mode filter.</summary>
    public IReadOnlySet<RbMode> DecodableModes { get; init; } = new HashSet<RbMode>();
}

/// <summary>
/// Turns RepeaterBook repeaters into conventional channels ([C-Freq]) in a conventional system /
/// department. Pure — no network; the HTTP client is in SdsStudio.Services.
///
/// Channel rules (SDS Series File Specification v2.00, [C-Freq]):
/// - Frequency = the repeater OUTPUT ("Frequency"), in Hz. The input is what users transmit on; a
///   scanner listens to the output.
/// - Modulation (AUTO/AM/NFM/FM): analog-only repeaters with "FM Bandwidth" 12.5 kHz → NFM, 25 kHz → FM,
///   unknown → AUTO (the scanner's band default). Any DMR/P25/NXDN repeater → AUTO, as the CHIRP and
///   RadioReference importers already do: the spec lists no digital modulation value and the
///   scanner detects digital voice itself.
/// - Audio Option ("Sub Audio" sheet): analog → the output tone (TSQ) as Tone=Cnnn.n / Tone=Dnnn; if only
///   the access tone (PL) is known, see <see cref="RbImportOptions.UseAccessToneWhenNoOutputTone"/>.
///   Digital-only with one mode → ColorCode= (DMR), NAC= (P25), RAN= (NXDN) when RepeaterBook gives it.
///   Mixed analog + digital (or several digital modes) → blank (hear all), because one channel can hold
///   only one Audio Option.
/// - FuncTagId 13 "Ham" (spec "Service Type" sheet).
/// - D-STAR, System Fusion, M17 and TETRA can't be decoded by the SDS100/SDS200: a repeater with only those
///   is skipped with a note; one that also has analog FM or DMR/P25/NXDN is imported with a note.
/// Tone text forms ("100.0", "D023", "CSQ", "Restricted") are those CHIRP's RepeaterBook source
/// parses (parse_tone in chirp/sources/repeaterbook.py); RepeaterBook does not document them.
/// </summary>
public static class RepeaterBookMapper
{
    // 47 CFR 97.301 (Region 2 / U.S.), via law.cornell.edu/cfr/text/47/97.301, read 2026-10-18.
    private static readonly (RbBand Band, long Low, long High)[] BandEdgesHz =
    {
        (RbBand.TenMeters, 28_000_000, 29_700_000),
        (RbBand.SixMeters, 50_000_000, 54_000_000),
        (RbBand.TwoMeters, 144_000_000, 148_000_000),
        (RbBand.OneTwentyFiveCm, 219_000_000, 220_000_000),
        (RbBand.OneTwentyFiveCm, 222_000_000, 225_000_000),
        (RbBand.SeventyCm, 420_000_000, 450_000_000),
    };

    private const decimal NarrowBandwidthKhz = 12.5m;
    private const decimal WideBandwidthMinKhz = 20m;
    private const string CarrierSquelch = "CSQ";
    private const string Restricted = "Restricted";

    public static RbBand BandOf(long hz)
    {
        foreach (var (band, low, high) in BandEdgesHz)
            if (hz >= low && hz <= high) return band;
        return RbBand.Other;
    }

    public static string BandLabel(RbBand band) => band switch
    {
        RbBand.TenMeters => "10 m",
        RbBand.SixMeters => "6 m",
        RbBand.TwoMeters => "2 m",
        RbBand.OneTwentyFiveCm => "1.25 m",
        RbBand.SeventyCm => "70 cm",
        _ => "Other band",
    };

    /// <summary>"2m", "2 m", "70cm", "1.25m", "222", "6m", "10m" → band. Null when not recognized.</summary>
    public static RbBand? ParseBand(string text) =>
        text.Replace(" ", "").Trim().ToLowerInvariant() switch
        {
            "10m" or "10" => RbBand.TenMeters,
            "6m" or "6" => RbBand.SixMeters,
            "2m" or "2" or "144" => RbBand.TwoMeters,
            "1.25m" or "125cm" or "1.25" or "220" or "222" => RbBand.OneTwentyFiveCm,
            "70cm" or "70" or "440" => RbBand.SeventyCm,
            _ => null,
        };

    public static string ModeLabel(RbMode mode) => mode switch
    {
        RbMode.FmAnalog => "FM analog",
        RbMode.Dmr => "DMR",
        RbMode.P25 => "P25",
        _ => "NXDN",
    };

    /// <summary>The channel name: "callsign city", cut to the scanner's name limit.</summary>
    public static string ChannelName(RbRepeater r) =>
        ImportText.CleanName($"{r.Callsign} {r.NearestCity}", Frequency.FormatMHz(r.OutputHz));

    /// <summary>Works out exactly what importing <paramref name="r"/> would write, or why it can't be imported.</summary>
    public static RbPlan Plan(RbRepeater r, RbImportOptions? options = null)
    {
        options ??= new RbImportOptions();
        var notes = new List<RbPlanNote>();
        var name = ChannelName(r);
        var band = BandOf(r.OutputHz);
        var mhz = Frequency.FormatMHz(r.OutputHz);

        var decodable = new HashSet<RbMode>();
        if (r.FmAnalog == true) decodable.Add(RbMode.FmAnalog);
        if (r.Dmr == true) decodable.Add(RbMode.Dmr);
        if (r.P25 == true) decodable.Add(RbMode.P25);
        if (r.Nxdn == true) decodable.Add(RbMode.Nxdn);
        var undecodable = new List<string>();
        if (r.DStar == true) undecodable.Add("D-STAR");
        if (r.Fusion == true) undecodable.Add("System Fusion");
        if (r.M17 == true) undecodable.Add("M17");
        if (r.Tetra == true) undecodable.Add("TETRA");

        var labels = decodable.Select(ModeLabel).Concat(undecodable).ToList();
        RbPlan Skip(string why) => new(r, name, band, labels, false, why, "", "", "", notes) { DecodableModes = decodable };

        if (!Frequency.InSdsCoverage(r.OutputHz)) return Skip($"{mhz} MHz is outside SDS100/SDS200 receive coverage.");

        if (decodable.Count == 0)
        {
            if (undecodable.Count > 0)
                return Skip($"{string.Join(" / ", undecodable)} only — the SDS100/SDS200 can't decode {(undecodable.Count == 1 ? "it" : "these modes")}.");
            if (r.FmAnalog == false)
                return Skip("RepeaterBook lists no operating mode the SDS100/SDS200 can decode.");
            // No mode keys at all in the reply: the export normally always sends "FM Analog" ([C]/[Q]/[P]).
            decodable.Add(RbMode.FmAnalog);
            labels.Insert(0, ModeLabel(RbMode.FmAnalog) + " (assumed)");
            notes.Add(new(ImportIssueKind.Warning, "RepeaterBook's reply gives no operating mode; imported as analog FM."));
        }
        if (undecodable.Count > 0)
            notes.Add(new(ImportIssueKind.Info, $"also carries {string.Join(" / ", undecodable)}, which the SDS100/SDS200 can't decode — only its {string.Join(" / ", decodable.Select(ModeLabel))} traffic will be heard."));

        var digital = decodable.Where(m => m != RbMode.FmAnalog).ToList();
        string modulation;
        string audio = "";
        string toneSource = "";
        if (digital.Count > 0)
        {
            modulation = "AUTO";
            notes.Add(new(ImportIssueKind.Info, $"{string.Join(" / ", digital.Select(ModeLabel))} digital imported as AUTO; the scanner detects digital voice itself."));
            if (digital.Any(m => m is RbMode.Dmr or RbMode.Nxdn))
                notes.Add(new(ImportIssueKind.Info, "DMR and NXDN reception may need the scanner's paid DMR/NXDN upgrade."));
            if (decodable.Count == 1)
                (audio, toneSource) = DigitalAudio(r, digital[0], notes);
            else
                notes.Add(new(ImportIssueKind.Info, "mixed-mode repeater: no tone, NAC or color code is set, so every mode on the frequency is heard."));
        }
        else
        {
            modulation = r.FmBandwidthKhz switch
            {
                NarrowBandwidthKhz => "NFM",
                >= WideBandwidthMinKhz => "FM",
                _ => "AUTO",
            };
            if (modulation == "AUTO")
                notes.Add(new(ImportIssueKind.Info, r.FmBandwidthKhz is null
                    ? "RepeaterBook gives no FM bandwidth; imported as AUTO (the scanner uses its band default)."
                    : $"FM bandwidth {r.FmBandwidthKhz.Value.ToString(CultureInfo.InvariantCulture)} kHz isn't 12.5 or 25; imported as AUTO."));
            (audio, toneSource) = AnalogTone(r, options, notes);
        }

        return new RbPlan(r, name, band, labels, true, null, modulation, audio, toneSource, notes) { DecodableModes = decodable };
    }

    private static (string Audio, string Source) DigitalAudio(RbRepeater r, RbMode mode, List<RbPlanNote> notes)
    {
        switch (mode)
        {
            case RbMode.Dmr:
                if (r.DmrColorCode.Length == 0) { notes.Add(new(ImportIssueKind.Info, "no DMR color code listed; the channel hears every color code.")); return ("", ""); }
                if (int.TryParse(r.DmrColorCode, NumberStyles.None, CultureInfo.InvariantCulture, out var cc) && SubAudio.ColorCode(cc) is { } ccOpt)
                    return (ccOpt, $"DMR color code {cc}");
                notes.Add(new(ImportIssueKind.Warning, $"DMR color code '{r.DmrColorCode}' isn't 0-15; channel left open."));
                return ("", "");
            case RbMode.P25:
                if (r.P25Nac.Length == 0) { notes.Add(new(ImportIssueKind.Info, "no P25 NAC listed; the channel hears every NAC.")); return ("", ""); }
                if (SubAudio.Nac(r.P25Nac) is { } nac) return (nac, $"P25 NAC {r.P25Nac}");
                notes.Add(new(ImportIssueKind.Warning, $"P25 NAC '{r.P25Nac}' isn't a hex value 0-FFF; channel left open."));
                return ("", "");
            default:
                if (r.NxdnRan.Length == 0) { notes.Add(new(ImportIssueKind.Info, "RepeaterBook's reply gives no NXDN RAN; the channel hears every RAN.")); return ("", ""); }
                if (int.TryParse(r.NxdnRan, NumberStyles.None, CultureInfo.InvariantCulture, out var ran) && SubAudio.Ran(ran) is { } ranOpt)
                    return (ranOpt, $"NXDN RAN {ran}");
                notes.Add(new(ImportIssueKind.Warning, $"NXDN RAN '{r.NxdnRan}' isn't 0-63; channel left open."));
                return ("", "");
        }
    }

    private enum ToneKind { None, CarrierSquelch, Restricted, Ok, Unreadable }

    /// <summary>CHIRP parse_tone forms: "D023" → DCS, "100.0" → CTCSS, "CSQ"/"Restricted" → no tone.</summary>
    private static (ToneKind Kind, string Audio, string Display) ParseTone(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return (ToneKind.None, "", "");
        if (t.Equals(CarrierSquelch, StringComparison.OrdinalIgnoreCase)) return (ToneKind.CarrierSquelch, "", "");
        if (t.Equals(Restricted, StringComparison.OrdinalIgnoreCase)) return (ToneKind.Restricted, "", "");
        if (t.StartsWith('D') || t.StartsWith('d'))
            return int.TryParse(t[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var code) && SubAudio.Dcs(code) is { } dcs
                ? (ToneKind.Ok, dcs, "DCS " + t[1..])
                : (ToneKind.Unreadable, "", t);
        return decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var hz) && SubAudio.Ctcss(hz) is { } ctcss
            ? (ToneKind.Ok, ctcss, "CTCSS " + hz.ToString("0.0", CultureInfo.InvariantCulture) + " Hz")
            : (ToneKind.Unreadable, "", t);
    }

    private static (string Audio, string Source) AnalogTone(RbRepeater r, RbImportOptions options, List<RbPlanNote> notes)
    {
        var output = ParseTone(r.DownlinkTone);
        if (output.Kind == ToneKind.Ok)
        {
            notes.Add(new(ImportIssueKind.Info, $"receive tone {output.Display} is the repeater's OUTPUT tone (RepeaterBook TSQ / downlink)."));
            return (output.Audio, $"{output.Display} (output tone)");
        }
        if (output.Kind == ToneKind.Unreadable)
            notes.Add(new(ImportIssueKind.Warning, $"output tone '{r.DownlinkTone}' isn't one the scanner supports."));

        var access = ParseTone(r.UplinkTone);
        switch (access.Kind)
        {
            case ToneKind.Ok when options.UseAccessToneWhenNoOutputTone:
                notes.Add(new(ImportIssueKind.Warning,
                    $"receive tone {access.Display} is the repeater's ACCESS tone (RepeaterBook PL / uplink) — RepeaterBook lists no output tone. " +
                    "Many repeaters don't transmit their access tone; if this channel stays silent while the repeater is busy, clear its tone."));
                return (access.Audio, $"{access.Display} (access tone)");
            case ToneKind.Ok:
                notes.Add(new(ImportIssueKind.Info, $"no output tone listed; the access tone ({access.Display}) is not used for receive, so the channel is open."));
                return ("", "");
            case ToneKind.Restricted:
                notes.Add(new(ImportIssueKind.Info, "the repeater's tone is not published (\"Restricted\"); channel left open."));
                return ("", "");
            case ToneKind.Unreadable:
                notes.Add(new(ImportIssueKind.Warning, $"access tone '{r.UplinkTone}' isn't one the scanner supports; channel left open."));
                return ("", "");
            default:
                return ("", "");
        }
    }

    /// <summary>Applies <paramref name="filter"/> to plans (see <see cref="RbFilter"/>), nearest first when a point is given.</summary>
    public static IReadOnlyList<RbPlan> Filter(IEnumerable<RbPlan> plans, RbFilter filter)
    {
        var kept = plans.Where(p =>
        {
            var r = p.Repeater;
            if (filter.OnAirOnly && !r.IsOnAir) return false;
            if (filter.Bands.Count > 0 && !filter.Bands.Contains(p.Band)) return false;
            if (p.CanImport && filter.Modes.Count > 0 && !p.DecodableModes.Overlaps(filter.Modes)) return false;
            if (filter.Near is { } near && filter.RadiusMiles > 0)
            {
                if (!r.HasLocation) return false;
                if (Geodesy.DistanceMiles(near, new GeoPoint(r.Latitude!.Value, r.Longitude!.Value)) > filter.RadiusMiles) return false;
            }
            return true;
        });
        if (filter.Near is { } n && filter.RadiusMiles > 0)
            kept = kept.OrderBy(p => Geodesy.DistanceMiles(n, new GeoPoint(p.Repeater.Latitude!.Value, p.Repeater.Longitude!.Value)));
        else
            kept = kept.OrderBy(p => p.Repeater.OutputHz);
        return kept.ToList();
    }

    /// <summary>Department name for a repeater under <paramref name="grouping"/>.</summary>
    public static string DepartmentFor(RbRepeater r, RbGrouping grouping, string singleName) => grouping switch
    {
        RbGrouping.ByBand => BandLabel(BandOf(r.OutputHz)),
        RbGrouping.OneDepartment => ImportText.CleanName(singleName, RbImportOptions.DefaultDepartmentName),
        _ => r.County.Length > 0 ? ImportText.CleanName(CountyName(r.County))
            : r.NearestCity.Length > 0 ? ImportText.CleanName(r.NearestCity)
            : "Other",
    };

    /// <summary>"McHenry" → "McHenry County"; names already ending in County/Parish/Borough are kept.</summary>
    public static string CountyName(string county)
    {
        var c = county.Trim();
        string[] suffixes = { "County", "Parish", "Borough", "Census Area", "Municipality", "City and Borough" };
        return suffixes.Any(s => c.EndsWith(s, StringComparison.OrdinalIgnoreCase)) ? c : c + " County";
    }

    /// <summary>
    /// Adds <paramref name="repeaters"/> to <paramref name="list"/> (system/departments created as needed).
    /// The report's first row is RepeaterBook's attribution. A repeater that can't be imported is a
    /// Skipped row. When nothing is added, any system or department created here is removed again.
    /// </summary>
    public static ImportReport Import(FavoritesList list, IEnumerable<RbRepeater> repeaters, RbImportOptions? options = null)
    {
        options ??= new RbImportOptions();
        var report = new ImportReport();
        report.Note(null, RepeaterBookAttribution.Line);

        var systemsBefore = list.ConventionalSystems.ToHashSet();
        var departmentsBefore = list.ConventionalSystems.SelectMany(s => s.Groups).ToHashSet();
        var created = new Dictionary<ChannelGroup, List<RbRepeater>>();

        foreach (var r in repeaters)
        {
            var plan = Plan(r, options);
            var label = $"{plan.Name} ({Frequency.FormatMHz(r.OutputHz)} MHz)";
            if (!plan.CanImport) { report.Skip(null, $"{label}: {plan.SkipReason}"); continue; }

            var dept = ImportTargets.GetOrCreateDepartment(list, options.SystemName, DepartmentFor(r, options.Grouping, options.DepartmentName));
            var ch = dept.AddChannel(plan.Name, r.OutputHz, plan.Modulation);
            ch.AudioOption = plan.AudioOption;
            ch.FuncTagId = options.FuncTagId;
            report.CountAdded();
            foreach (var n in plan.Notes)
            {
                var msg = $"{label}: {n.Message}";
                if (n.Kind == ImportIssueKind.Warning) report.Warn(null, msg); else report.Note(null, msg);
            }
            if (!created.TryGetValue(dept, out var members)) created[dept] = members = new List<RbRepeater>();
            members.Add(r);
        }

        if (options.ApplyLocations)
            foreach (var (dept, members) in created)
                ApplyLocation(dept, members, options.ReachMiles, report);

        if (report.Added == 0)
        {
            var system = list.ConventionalSystems.FirstOrDefault(s => s.Name == ImportText.CleanName(options.SystemName, "Imported"));
            foreach (var d in system?.Groups.Where(g => !departmentsBefore.Contains(g)).ToList() ?? new List<ChannelGroup>()) list.Remove(d);
            if (system is not null && !systemsBefore.Contains(system)) list.Remove(system);
        }
        return report;
    }

    /// <summary>
    /// Sets a department's location to the middle of its repeaters and its range to their spread plus
    /// <paramref name="reachMiles"/> (spec C-Group: Latitude/Longitude in degrees to 6 decimals, Range in
    /// miles to 1 decimal, Location Type Circle). Only repeaters RepeaterBook gives coordinates for count.
    /// A department that already had a location before this import is left alone.
    /// </summary>
    public static void ApplyLocation(ChannelGroup dept, IReadOnlyList<RbRepeater> members, double reachMiles, ImportReport report)
    {
        var points = members.Where(m => m.HasLocation).Select(m => new GeoPoint(m.Latitude!.Value, m.Longitude!.Value)).ToList();
        if (points.Count == 0)
        {
            report.Note(null, $"Department {dept.Name}: RepeaterBook gave no coordinates, so no location was set (location control won't switch it).");
            return;
        }
        if (GeoPoint.TryParse(dept.Latitude, dept.Longitude, out var existing) && !existing.IsUnset)
        {
            report.Note(null, $"Department {dept.Name}: already had a location; left as it was.");
            return;
        }
        var center = new GeoPoint(points.Average(p => p.Latitude), points.Average(p => p.Longitude));
        var spread = points.Max(p => Geodesy.DistanceMiles(center, p));
        var range = (decimal)Math.Max(0.1, spread + Math.Max(0, reachMiles));
        dept.Latitude = ImportText.Degrees((decimal)center.Latitude);
        dept.Longitude = ImportText.Degrees((decimal)center.Longitude);
        dept.Range = ImportText.Miles(range);
        dept.LocationType = "Circle";
        var missing = members.Count - points.Count;
        report.Note(null,
            $"Department {dept.Name}: location set to the middle of its {points.Count} repeater(s), range {dept.Range} miles " +
            $"({spread.ToString("0.0", CultureInfo.InvariantCulture)} miles of spread plus the {reachMiles.ToString("0.#", CultureInfo.InvariantCulture)}-mile reach you chose)." +
            (missing > 0 ? $" {missing} repeater(s) had no coordinates." : ""));
    }
}
