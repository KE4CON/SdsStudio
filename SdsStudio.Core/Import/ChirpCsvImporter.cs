using System.Globalization;
using SdsStudio.Core.Csv;
using SdsStudio.Core.Favorites;

namespace SdsStudio.Core.Import;

/// <summary>Choices for <see cref="ChirpCsvImporter"/>.</summary>
public sealed record ChirpImportOptions
{
    /// <summary>
    /// CHIRP tone mode "Tone" is ENCODE-ONLY: the radio sends rToneFreq on transmit and receives
    /// with carrier squelch. Most repeaters that require an input tone do not send one on their
    /// output, so by default the scanner channel is left open (no squelch tone). Set this to
    /// treat rToneFreq as the receive tone as well (only right for repeaters known to pass it).
    /// </summary>
    public bool TreatEncodeToneAsSquelch { get; init; }

    /// <summary>Rows with Skip = "S" (skipped while scanning in CHIRP) get Avoid = On.</summary>
    public bool SkipBecomesAvoid { get; init; } = true;

    /// <summary>Service type (FuncTagId) for every imported channel. Default: Ham (13).</summary>
    public string FuncTagId { get; init; } = HamServiceType.ToString(CultureInfo.InvariantCulture);

    /// <summary>"Ham" on the spec's Service Type sheet.</summary>
    public const int HamServiceType = 13;
}

/// <summary>Receive squelch derived from a CHIRP row. <see cref="AudioOption"/> is the C-Freq value ("" = open).</summary>
public sealed record ChirpSquelch(string AudioOption, string? Warning = null, string? Info = null);

/// <summary>
/// Imports CHIRP's generic CSV export into one conventional department.
///
/// Format source (authoritative): CHIRP source, kk7ds/chirp master —
///   chirp/chirp_common.py  Memory.CSV_FORMAT, TONE_MODES, CROSS_MODES, MODES, parse_freq(),
///                          split_tone_encode()
///   chirp/drivers/generic_csv.py  CSVRadio.ATTR_MAP, _clean_tmode(), _load()
///   https://github.com/kk7ds/chirp/blob/master/chirp/drivers/generic_csv.py
///   https://chirpmyradio.com/projects/chirp/wiki/DevelopersToneModes
/// Columns: Location, Name, Frequency, Duplex, Offset, Tone, rToneFreq, cToneFreq, DtcsCode,
/// DtcsPolarity, RxDtcsCode, CrossMode, Mode, TStep, Skip, Power, Comment, URCALL, RPT1CALL,
/// RPT2CALL, DVCODE. Columns are found by header name, so older files with fewer columns work.
/// Lines starting with '#' are comments (generic_csv._load).
///
/// What a scanner hears: the Frequency column is the radio's RECEIVE frequency (the repeater
/// OUTPUT). Duplex/Offset only describe the transmit side, so they are ignored.
/// </summary>
public static class ChirpCsvImporter
{
    /// <summary>System name used when the user doesn't name one — shared by the desktop window and <c>sds import-chirp</c>.</summary>
    public const string DefaultSystemName = "CHIRP Import";

    public const string ColLocation = "Location", ColName = "Name", ColFrequency = "Frequency",
        ColTone = "Tone", ColRTone = "rToneFreq", ColCTone = "cToneFreq", ColDtcs = "DtcsCode",
        ColDtcsPolarity = "DtcsPolarity", ColRxDtcs = "RxDtcsCode", ColCrossMode = "CrossMode",
        ColMode = "Mode", ColSkip = "Skip", ColComment = "Comment";

    /// <summary>CHIRP's default rToneFreq/cToneFreq (chirp_common.Memory defaults).</summary>
    private const string DefaultTone = "88.5";
    /// <summary>CHIRP's default DtcsCode/RxDtcsCode.</summary>
    private const string DefaultDtcs = "023";

    /// <summary>CHIRP modes the SDS100/SDS200 cannot receive (single sideband, CW, data, D-STAR, Fusion).</summary>
    private static readonly HashSet<string> Unreceivable = new(StringComparer.OrdinalIgnoreCase)
    {
        "DV", "DN", "USB", "LSB", "CW", "CWR", "NCW", "NCWR", "RTTY", "RTTYR", "DIG", "PKT", "FSK", "FSKR",
    };

    /// <summary>Imports into an existing department (C-Group).</summary>
    public static ImportReport Import(ChannelGroup target, string csv, ChirpImportOptions? options = null)
    {
        options ??= new ChirpImportOptions();
        var report = new ImportReport();
        var rows = ChannelCsv.Parse(csv.TrimStart('﻿')).Select((r, i) => (Row: r, Line: i + 1))
            .Where(x => !(x.Row.Length > 0 && x.Row[0].TrimStart().StartsWith('#'))).ToList();
        if (rows.Count == 0) { report.Skip(null, "The file is empty."); return report; }

        var header = rows[0].Row.Select(h => h.Trim()).ToArray();
        int Col(string name) => Array.FindIndex(header, h => h.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (Col(ColFrequency) < 0)
        {
            report.Skip(rows[0].Line, "This is not a CHIRP CSV export: there is no 'Frequency' column in the first row.");
            return report;
        }
        bool hasR = Col(ColRTone) >= 0, hasC = Col(ColCTone) >= 0;

        foreach (var (row, line) in rows.Skip(1))
        {
            if (row.All(string.IsNullOrWhiteSpace)) continue;
            string Get(string name, string dflt = "")
            {
                var i = Col(name);
                return i >= 0 && i < row.Length ? row[i].Trim() : dflt;
            }

            var freqText = Get(ColFrequency);
            if (!TryParseChirpFrequency(freqText, out var hz))
            {
                report.Skip(line, $"Frequency '{freqText}' could not be read.");
                continue;
            }
            if (hz == 0) continue; // CHIRP itself ignores rows with frequency 0 (generic_csv._load)
            var mhz = Frequency.FormatMHz(hz);
            if (!Frequency.InSdsCoverage(hz))
            {
                report.Skip(line, $"{mhz} MHz is outside SDS100/SDS200 receive coverage.");
                continue;
            }

            var mode = Get(ColMode);
            var modulation = MapMode(mode, out var modeNote);
            if (modulation is null)
            {
                report.Skip(line, $"{mhz} MHz: mode '{mode}' cannot be received by the SDS100/SDS200.");
                continue;
            }

            // CHIRP _clean_tmode: with only one of rToneFreq/cToneFreq present, it serves as both.
            var rtone = Get(ColRTone, DefaultTone);
            var ctone = Get(ColCTone, DefaultTone);
            if (hasR && !hasC) ctone = rtone;
            else if (hasC && !hasR) rtone = ctone;
            var dtcs = Get(ColDtcs, DefaultDtcs);
            var sq = ReceiveSquelch(Get(ColTone), rtone, ctone, dtcs, Get(ColRxDtcs, dtcs),
                Get(ColDtcsPolarity, "NN"), Get(ColCrossMode), options.TreatEncodeToneAsSquelch);

            var comment = Get(ColComment);
            var name = ImportText.CleanName(Get(ColName), ImportText.CleanName(comment, mhz));
            var ch = target.AddChannel(name, hz, modulation);
            ch.AudioOption = sq.AudioOption;
            ch.FuncTagId = options.FuncTagId;
            if (options.SkipBecomesAvoid && Get(ColSkip).Equals("S", StringComparison.OrdinalIgnoreCase)) ch.Avoid = true;
            report.CountAdded();

            if (modeNote is not null) report.Note(line, $"{name}: {modeNote}");
            if (sq.Warning is not null) report.Warn(line, $"{name}: {sq.Warning}");
            if (sq.Info is not null) report.Note(line, $"{name}: {sq.Info}");
        }
        return report;
    }

    /// <summary>Imports into system/department by name, creating either if missing.</summary>
    /// <remarks>
    /// When nothing is added, a system or department created for the import is removed again, so
    /// an import that brings in nothing leaves the list exactly as it was.
    /// </remarks>
    public static ImportReport Import(FavoritesList list, string systemName, string departmentName, string csv,
        ChirpImportOptions? options = null)
    {
        var systemsBefore = list.ConventionalSystems.ToHashSet();
        var departmentsBefore = list.ConventionalSystems.SelectMany(s => s.Groups).ToHashSet();
        var dept = ImportTargets.GetOrCreateDepartment(list, systemName, departmentName);
        var system = list.ConventionalSystems.First(s => s.Groups.Contains(dept));
        var report = Import(dept, csv, options);
        if (report.Added == 0)
        {
            if (!systemsBefore.Contains(system)) list.Remove(system);
            else if (!departmentsBefore.Contains(dept)) list.Remove(dept);
        }
        return report;
    }

    /// <summary>
    /// The scanner's receive squelch for a CHIRP memory. Rules follow CHIRP's own
    /// split_tone_encode() (chirp_common.py), taking only the RECEIVE half:
    /// <list type="bullet">
    /// <item>"" → no tone (open).</item>
    /// <item>"Tone" → transmit-only tone; receive is carrier squelch → open (unless
    ///   <paramref name="encodeToneAsSquelch"/>, then rToneFreq).</item>
    /// <item>"TSQL" → CTCSS on cToneFreq.</item>
    /// <item>"DTCS" → DCS on DtcsCode, receive polarity = 2nd letter of DtcsPolarity.</item>
    /// <item>"Cross" → CrossMode "tx->rx": rx "Tone" = cToneFreq, rx "DTCS" = RxDtcsCode, rx "" = open.</item>
    /// <item>"TSQL-R"/"DTCS-R" (reverse: mute when the tone IS present) → the scanner can't do
    ///   that, so open, with a warning.</item>
    /// </list>
    /// </summary>
    public static ChirpSquelch ReceiveSquelch(string tmode, string rtone, string ctone, string dtcs, string rxDtcs,
        string polarity, string crossMode, bool encodeToneAsSquelch = false)
    {
        switch (tmode.Trim())
        {
            case "":
                return new("");
            case "Tone":
                return encodeToneAsSquelch
                    ? Ctcss(rtone, "Tone (encode-only) treated as the receive tone by request.")
                    : new("", Info: $"Tone mode is transmit-only ({rtone} Hz); the repeater output usually carries no tone, so the channel is left open.");
            case "TSQL":
                return Ctcss(ctone);
            case "DTCS":
                return Dcs(dtcs, RxPolarity(polarity));
            case "TSQL-R":
            case "DTCS-R":
                return new("", Warning: $"{tmode} (reverse squelch: mute when the tone is present) has no scanner equivalent; channel left open.");
            case "Cross":
                var parts = crossMode.Split("->", 2);
                if (parts.Length != 2) return new("", Warning: $"Cross mode '{crossMode}' is not a CHIRP cross mode; channel left open.");
                return parts[1] switch
                {
                    "" => new(""),
                    "Tone" => Ctcss(ctone),
                    "DTCS" => Dcs(rxDtcs, RxPolarity(polarity)),
                    _ => new("", Warning: $"Cross mode '{crossMode}' is not a CHIRP cross mode; channel left open."),
                };
            default:
                return new("", Warning: $"Tone mode '{tmode}' is not a CHIRP tone mode; channel left open.");
        }
    }

    private static char RxPolarity(string polarity) => polarity.Length >= 2 ? char.ToUpperInvariant(polarity[1]) : 'N';

    private static ChirpSquelch Ctcss(string text, string? info = null)
    {
        if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var hz) && SubAudio.Ctcss(hz) is { } a)
            return new(a, Info: info);
        return new("", Warning: $"CTCSS tone '{text}' is not one the scanner supports; channel left open.");
    }

    private static ChirpSquelch Dcs(string text, char rxPolarity)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var code) || SubAudio.Dcs(code) is not { } a)
            return new("", Warning: $"DCS code '{text}' is not one the scanner supports; channel left open.");
        // The spec's Audio Option has no polarity field: "Tone=Dnnn" is normal (N) polarity.
        return rxPolarity == 'R'
            ? new(a, Warning: $"DCS {text} is received with REVERSE polarity in CHIRP; the scanner's file format has no DCS polarity setting, so check this channel.")
            : new(a);
    }

    /// <summary>
    /// CHIRP mode → C-Freq Modulation (spec: AUTO/AM/NFM/FM). Returns null when the scanner can't
    /// receive the mode. <paramref name="note"/> explains any conversion.
    /// </summary>
    public static string? MapMode(string chirpMode, out string? note)
    {
        note = null;
        switch (chirpMode.Trim().ToUpperInvariant())
        {
            case "FM": return "FM";
            case "NFM": return "NFM";
            case "AM": return "AM";
            case "NAM": note = "narrow AM imported as AM."; return "AM";
            case "": case "AUTO": return "AUTO";
            case "WFM": note = "wide (broadcast) FM imported as AUTO; the scanner picks its band default."; return "AUTO";
            case "P25": note = "P25 digital imported as AUTO; the scanner detects digital audio itself."; return "AUTO";
            case "DMR": note = "DMR imported as AUTO; DMR reception may need the scanner's DMR upgrade."; return "AUTO";
            case "NXDN": note = "NXDN imported as AUTO; NXDN reception may need the scanner's NXDN upgrade."; return "AUTO";
        }
        if (Unreceivable.Contains(chirpMode.Trim())) return null;
        note = $"unknown CHIRP mode '{chirpMode}' imported as AUTO.";
        return "AUTO";
    }

    /// <summary>CHIRP chirp_common.parse_freq(): "146.52" / "146.520000" / "146.52 MHz" / "500 kHz" / "146" (whole MHz).</summary>
    public static bool TryParseChirpFrequency(string text, out long hz)
    {
        hz = 0;
        var t = text.Trim();
        if (t.Length == 0) return true; // CHIRP: empty → 0 (row ignored)
        if (t.EndsWith(" MHz", StringComparison.Ordinal)) t = t[..^4].Trim();
        else if (t.EndsWith(" kHz", StringComparison.Ordinal))
        {
            if (!long.TryParse(t[..^4].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var k)) return false;
            hz = k * 1000;
            return true;
        }
        var dot = t.IndexOf('.');
        var mhzPart = dot < 0 ? t : t[..dot];
        var frac = dot < 0 ? "" : t[(dot + 1)..];
        if (mhzPart.Length == 0) mhzPart = "0";
        if (frac.Length > 6 || !mhzPart.All(char.IsAsciiDigit) || !frac.All(char.IsAsciiDigit)) return false;
        if (!long.TryParse(mhzPart, NumberStyles.None, CultureInfo.InvariantCulture, out var mhz)) return false;
        hz = mhz * 1_000_000 + (frac.Length == 0 ? 0 : long.Parse(frac.PadRight(6, '0'), CultureInfo.InvariantCulture));
        return true;
    }
}

/// <summary>Finds or creates the conventional system / department an import writes into.</summary>
public static class ImportTargets
{
    public static ChannelGroup GetOrCreateDepartment(FavoritesList list, string systemName, string departmentName)
    {
        var sysName = ImportText.CleanName(systemName, "Imported");
        var deptName = ImportText.CleanName(departmentName, "Imported");
        var sys = list.ConventionalSystems.FirstOrDefault(s => s.Name == sysName) ?? list.AddConventionalSystem(sysName);
        return sys.Groups.FirstOrDefault(g => g.Name == deptName) ?? sys.AddGroup(deptName);
    }
}
