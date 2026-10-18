using System.Globalization;
using System.Net;
using System.Text;
using SdsStudio.Core.Csv;
using SdsStudio.Core.Favorites;

namespace SdsStudio.Core.Import;

/// <summary>
/// One line of block 4 ("Basic Radio Channel Use") of the ICS 205. Frequencies keep the form's
/// own text ("155.7525 N"); <see cref="RxWidth"/>/<see cref="TxWidth"/> carry the N/W letter when
/// the source had it in a separate column.
/// </summary>
public sealed record Ics205Row(
    string ZoneGroup, string Channel, string Function, string ChannelName, string Assignment,
    string RxFreq, string RxWidth, string RxToneNac, string TxFreq, string TxWidth, string TxToneNac,
    string Mode, string Remarks);

/// <summary>Blocks 1-3, 5 and 6 of the ICS 205, used only for the printable HTML page.</summary>
public sealed record Ics205Header
{
    public string IncidentName { get; init; } = "";
    public string DatePrepared { get; init; } = "";
    public string TimePrepared { get; init; } = "";
    public string OperationalPeriodDateFrom { get; init; } = "";
    public string OperationalPeriodDateTo { get; init; } = "";
    public string OperationalPeriodTimeFrom { get; init; } = "";
    public string OperationalPeriodTimeTo { get; init; } = "";
    public string SpecialInstructions { get; init; } = "";
    public string PreparedByName { get; init; } = "";
    public string PreparedDateTime { get; init; } = "";
    public string IapPage { get; init; } = "";
}

public sealed record Ics205ImportOptions
{
    /// <summary>Department used for rows with a blank Zone/Grp.</summary>
    public string DefaultDepartment { get; init; } = "ICS 205";
}

/// <summary>
/// ICS 205 Incident Radio Communications Plan — CSV import/export and a printable HTML page.
///
/// Form source (authoritative): FEMA "ICS Form 205, Incident Radio Communications Plan (v3.1)",
/// training.fema.gov/emiweb/is/icsresource/assets/ics forms/ics form 205, incident radio
/// communications plan (v3.1).pdf. Block 4 columns: Zone Grp. | Ch # | Function | Channel
/// Name/Trunked Radio System Talkgroup | Assignment | RX Freq N or W | RX Tone/NAC | TX Freq N or W
/// | TX Tone/NAC | Mode (A, D, or M) | Remarks. Per the form's instructions: frequencies are
/// "xxx.xxxx out to four decimal places, followed by an 'N' designating narrowband or a 'W'
/// designating wideband"; RX is "as the mobile or portable subscriber would be programmed" (the
/// frequency a scanner listens to); Mode is A analog, D digital, M mixed; for a trunked talkgroup
/// "the name of the specific trunked radio system ... may be entered across all fields normally
/// used for conventional channel programming", i.e. such rows have no RX frequency.
///
/// Import rules (each row → one conventional channel in department = Zone/Grp):
/// - RX Freq is the scanner frequency; N → NFM, W → FM, no letter → AUTO.
/// - RX Tone/NAC: CTCSS ("156.7", "156.7 PL") → Tone=C; DCS ("D023", "023 DPL") → Tone=D;
///   NAC ("NAC 293", "$293", "293h", or any bare value on a Mode D row) → NAC=; "CC n" → ColorCode;
///   "RAN n" → RAN; blank/"CSQ" → open.
/// - Mode M (mixed analog + digital) is left OPEN even if a tone or NAC is listed: a tone would
///   mute the digital traffic and a NAC the analog traffic.
/// - TX columns are ignored (a scanner never transmits).
/// - Rows with a name but no readable RX frequency are trunked talkgroups: reported as skipped
///   (they need a trunked system with sites, which an ICS 205 does not carry).
/// - Function → service type: Dispatch → Multi-Dispatch, Tactical → Multi-Tac, Air → Aircraft,
///   anything else → Interop.
/// </summary>
public static class Ics205
{
    /// <summary>System name used when the user doesn't name one — shared by the desktop window and <c>sds import-ics205</c>.</summary>
    public const string DefaultSystemName = "ICS 205";

    public const string HZone = "Zone/Grp", HChannel = "Ch #", HFunction = "Function",
        HName = "Channel Name/Trunked Radio System Talkgroup", HAssignment = "Assignment",
        HRxFreq = "RX Freq N or W", HRxTone = "RX Tone/NAC", HTxFreq = "TX Freq N or W",
        HTxTone = "TX Tone/NAC", HMode = "Mode (A, D, or M)", HRemarks = "Remarks";

    /// <summary>CSV header written by <see cref="ExportCsv"/> (form block 4 order).</summary>
    public static readonly string[] Header =
        { HZone, HChannel, HFunction, HName, HAssignment, HRxFreq, HRxTone, HTxFreq, HTxTone, HMode, HRemarks };

    // Service Type sheet ids (SDS File Specification).
    private const int SvcMultiDispatch = 1, SvcMultiTac = 6, SvcInterop = 11, SvcAircraft = 15;

    /// <summary>How far down a CSV to look for the header row (forms often have title rows above it).</summary>
    private const int MaxHeaderSearchRows = 30;

    private enum Field { None, Zone, Channel, Function, Name, Assignment, RxFreq, RxWidth, RxTone, TxFreq, TxWidth, TxTone, Mode, Remarks }

    // ---------------------------------------------------------------- reading

    /// <summary>
    /// Reads block-4 rows from a CSV. The header row is found by content (any row, within the first
    /// 30, that has an RX frequency column), so title/incident rows above it are fine. Common header
    /// variants are accepted ("Zone Grp.", "Zone/Group", "Ch#", "RX Freq", "RX Frequency (N or W)",
    /// separate "N/W" columns after RX/TX Freq, "Mode", "Notes", ...).
    /// </summary>
    public static IReadOnlyList<(Ics205Row Row, int Line)> ReadRows(string csv, ImportReport report)
    {
        var rows = ChannelCsv.Parse(csv.TrimStart('﻿')).ToList();
        int headerIndex = -1;
        Field[] map = Array.Empty<Field>();
        for (int i = 0; i < Math.Min(rows.Count, MaxHeaderSearchRows) && headerIndex < 0; i++)
        {
            var m = MapHeader(rows[i]);
            if (m.Contains(Field.RxFreq)) { headerIndex = i; map = m; }
        }
        var result = new List<(Ics205Row, int)>();
        if (headerIndex < 0)
        {
            report.Skip(null, "No ICS 205 header row found (looked for an 'RX Freq' column in the first 30 rows).");
            return result;
        }

        for (int i = headerIndex + 1; i < rows.Count; i++)
        {
            var r = rows[i];
            if (r.All(string.IsNullOrWhiteSpace)) continue;
            string Get(Field f)
            {
                var idx = Array.IndexOf(map, f);
                return idx >= 0 && idx < r.Length ? r[idx].Trim() : "";
            }
            result.Add((new Ics205Row(Get(Field.Zone), Get(Field.Channel), Get(Field.Function), Get(Field.Name),
                Get(Field.Assignment), Get(Field.RxFreq), Get(Field.RxWidth), Get(Field.RxTone), Get(Field.TxFreq),
                Get(Field.TxWidth), Get(Field.TxTone), Get(Field.Mode), Get(Field.Remarks)), i + 1));
        }
        return result;
    }

    private static Field[] MapHeader(string[] row)
    {
        var map = new Field[row.Length];
        var last = Field.None;
        for (int i = 0; i < row.Length; i++)
        {
            var k = ImportText.HeaderKey(row[i]);
            var f = Classify(k, last);
            if (f != Field.None && Array.IndexOf(map, f) >= 0) f = Field.None; // first match wins
            map[i] = f;
            if (f != Field.None) last = f;
        }
        return map;
    }

    private static Field Classify(string k, Field previous)
    {
        if (k.Length == 0) return Field.None;
        if (k is "nw" or "norw" or "width" or "bw" or "bandwidth" or "narrowwide")
            return previous == Field.RxFreq ? Field.RxWidth : previous == Field.TxFreq ? Field.TxWidth : Field.None;
        if (k.StartsWith("zone") || k is "grp" or "group") return Field.Zone;
        if (k is "ch" or "chno" or "chnum" or "chnumber" or "channel" or "channelno" or "channelnumber" or "no" or "number") return Field.Channel;
        if (k.StartsWith("channelname") || k.StartsWith("name") || k.Contains("talkgroup")) return Field.Name;
        if (k.StartsWith("function")) return Field.Function;
        if (k.StartsWith("assignment")) return Field.Assignment;
        foreach (var (prefix, isRx) in new[] { ("rx", true), ("receive", true), ("tx", false), ("transmit", false) })
        {
            if (!k.StartsWith(prefix)) continue;
            var rest = k[prefix.Length..];
            if (rest.StartsWith("freq")) return isRx ? Field.RxFreq : Field.TxFreq;
            if (rest.StartsWith("tone") || rest.StartsWith("nac") || rest.StartsWith("ctcss") || rest.StartsWith("pl") || rest.StartsWith("squelch"))
                return isRx ? Field.RxTone : Field.TxTone;
        }
        if (k.StartsWith("mode")) return Field.Mode;
        if (k.StartsWith("remark") || k.StartsWith("note") || k.StartsWith("comment")) return Field.Remarks;
        return Field.None;
    }

    // ---------------------------------------------------------------- import

    /// <summary>Imports conventional rows into <paramref name="systemName"/> (created if missing), one department per Zone/Grp.</summary>
    public static ImportReport Import(FavoritesList list, string systemName, string csv, Ics205ImportOptions? options = null)
    {
        options ??= new Ics205ImportOptions();
        var report = new ImportReport();
        foreach (var (row, line) in ReadRows(csv, report))
            ImportRow(list, systemName, row, line, options, report);
        return report;
    }

    private static void ImportRow(FavoritesList list, string systemName, Ics205Row row, int line, Ics205ImportOptions options, ImportReport report)
    {
        var label = FirstNonEmpty(row.ChannelName, row.Function, row.Channel.Length > 0 ? "Ch " + row.Channel : "");
        if (!TryParseFrequency(row.RxFreq, out var hz, out var width))
        {
            if (row.RxFreq.Length == 0 && label.Length == 0) return; // a blank / instructions line
            if (row.RxFreq.Length == 0 || !char.IsAsciiDigit(row.RxFreq[0]))
                report.Skip(line, $"'{label}' has no RX frequency — it looks like a trunked radio system talkgroup " +
                    $"({FirstNonEmpty(row.RxFreq, row.Remarks, "system not named")}). Add it to a trunked system that has sites.");
            else
                report.Skip(line, $"'{label}': RX frequency '{row.RxFreq}' could not be read.");
            return;
        }
        if (width == '\0' && row.RxWidth.Length > 0) width = char.ToUpperInvariant(row.RxWidth.Trim()[0]);
        var mhz = FormatMHz(hz);
        if (!Frequency.InSdsCoverage(hz)) { report.Skip(line, $"'{label}': {mhz} MHz is outside SDS100/SDS200 coverage."); return; }

        var mode = row.Mode.Length > 0 ? char.ToUpperInvariant(row.Mode.Trim()[0]) : '\0';
        var tone = ParseToneNac(row.RxToneNac, mode);

        var modulation = width switch { 'N' => "NFM", 'W' => "FM", _ => "AUTO" };
        var dept = ImportTargets.GetOrCreateDepartment(list, systemName, FirstNonEmpty(row.ZoneGroup, options.DefaultDepartment));
        var name = ImportText.CleanName(label, mhz);
        var ch = dept.AddChannel(name, hz, modulation);
        ch.AudioOption = tone.AudioOption ?? "";
        ch.FuncTagId = ServiceTypeFor(row.Function).ToString(CultureInfo.InvariantCulture);
        report.CountAdded();
        if (width == '\0') report.Note(line, $"{name}: no N/W given, modulation set to AUTO.");
        if (tone.Problem is not null) report.Warn(line, $"{name}: {tone.Problem}");
        if (tone.Info is not null) report.Note(line, $"{name}: {tone.Info}");
    }

    /// <summary>Result of reading an RX Tone/NAC cell. <see cref="AudioOption"/> null = could not use it (channel left open).</summary>
    public sealed record ToneResult(string? AudioOption, string? Problem = null, string? Info = null);

    /// <summary>Reads an RX Tone/NAC cell for the given Mode letter (A, D, M or '\0').</summary>
    public static ToneResult ParseToneNac(string text, char mode)
    {
        var t = text.Trim().ToUpperInvariant();
        if (t.Length == 0 || t is "CSQ" or "CS" or "NONE" or "N/A" or "NA" or "-" or "--" or "CARRIER" or "OPEN")
            return new("", Info: mode == 'D' ? "digital channel with no NAC listed; it will play any NAC." : null);
        if (mode == 'M')
            return new("", Info: $"mixed analog/digital channel; '{text.Trim()}' not applied so both kinds of traffic are heard.");

        string Strip(params string[] words)
        {
            var s = t;
            foreach (var w in words) s = s.Replace(w, " ");
            return s.Trim();
        }

        if (t.Contains("NAC") || t.StartsWith('$') || t.StartsWith("0X") || (t.EndsWith('H') && t.Length <= 4))
        {
            var v = Strip("NAC", ":", "=");
            return SubAudio.Nac(v) is { } nac ? new(nac) : new(null, $"NAC '{text.Trim()}' is not a 3-digit hex code (000-FFF); channel left open.");
        }
        if (t.StartsWith("CC") || t.StartsWith("COLOR"))
        {
            var v = Strip("COLOR", "CODE", "CC", ":", "=");
            return int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var cc) && SubAudio.ColorCode(cc) is { } a
                ? new(a) : new(null, $"color code '{text.Trim()}' must be 0-15; channel left open.");
        }
        if (t.StartsWith("RAN"))
        {
            var v = Strip("RAN", ":", "=");
            return int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var ran) && SubAudio.Ran(ran) is { } a
                ? new(a) : new(null, $"RAN '{text.Trim()}' must be 0-63; channel left open.");
        }
        if (t.Contains("DCS") || t.Contains("DPL") || (t.StartsWith('D') && t.Length >= 4 && char.IsAsciiDigit(t[1])))
        {
            var v = Strip("DCS", "DPL", ":", "=").TrimStart('D').Trim();
            var inverted = v.EndsWith('I') || v.EndsWith('R');
            v = v.TrimEnd('N', 'I', 'R').Trim();
            if (!int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var code) || SubAudio.Dcs(code) is not { } a)
                return new(null, $"DCS code '{text.Trim()}' is not one the scanner supports; channel left open.");
            return inverted ? new(a, "DCS listed as inverted; the scanner's file format has no DCS polarity setting.") : new(a);
        }
        if (mode == 'D')
            return SubAudio.Nac(t) is { } nac2 ? new(nac2) : new(null, $"'{text.Trim()}' on a digital row is not a NAC (000-FFF); channel left open.");

        var num = Strip("CTCSS", "PL", "HZ", "TONE", ":", "=");
        if (decimal.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var hz) && SubAudio.Ctcss(hz) is { } ctcss)
            return new(ctcss);
        return new(null, $"'{text.Trim()}' is not a CTCSS tone, DCS code or NAC the scanner supports; channel left open.");
    }

    /// <summary>Reads "155.7525", "155.7525 N", "155.7525N", "155.7525 MHz W". <paramref name="width"/> is 'N', 'W' or '\0'.</summary>
    public static bool TryParseFrequency(string text, out long hz, out char width)
    {
        hz = 0; width = '\0';
        var t = text.Trim().ToUpperInvariant();
        if (t.Length == 0) return false;
        if (t[^1] is 'N' or 'W' && t.Length > 1 && (char.IsAsciiDigit(t[^2]) || t[^2] == ' '))
        {
            width = t[^1];
            t = t[..^1].Trim();
        }
        t = t.Replace("MHZ", "").Trim();
        if (!decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var mhz) || mhz <= 0 || mhz >= 10_000m)
        {
            width = '\0';
            return false;
        }
        hz = (long)Math.Round(mhz * 1_000_000m);
        return true;
    }

    private static int ServiceTypeFor(string function)
    {
        var f = function.ToUpperInvariant();
        if (f.Contains("DISPATCH")) return SvcMultiDispatch;
        if (f.Contains("TAC")) return SvcMultiTac;
        if (f.Contains("AIR")) return SvcAircraft;
        return SvcInterop;
    }

    private static string FirstNonEmpty(params string[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";

    // ---------------------------------------------------------------- export

    /// <summary>Block-4 rows for every conventional channel (or only those in <paramref name="only"/>).</summary>
    public static IReadOnlyList<Ics205Row> RowsFrom(FavoritesList list, ConventionalSystem? only = null)
    {
        var rows = new List<Ics205Row>();
        int n = 0;
        foreach (var (s, g, c) in list.AllChannels())
        {
            if (only is not null && !ReferenceEquals(s, only)) continue;
            n++;
            var width = c.Modulation.ToUpperInvariant() switch { "NFM" => " N", "FM" => " W", _ => "" };
            var (toneText, digital) = ToneText(c.AudioOption);
            var mode = digital ? "D" : c.AudioOption.Length > 0 || c.Modulation.ToUpperInvariant() is "FM" or "NFM" or "AM" ? "A" : "";
            var remarks = "Receive only (scanner)" + (c.Modulation.Equals("AM", StringComparison.OrdinalIgnoreCase) ? "; AM" : "");
            rows.Add(new Ics205Row(g.Name, n.ToString(CultureInfo.InvariantCulture), FunctionFor(c.FuncTagId), c.Name, "",
                FormatMHz(c.FrequencyHz) + width, "", toneText, "", "", "", mode, remarks));
        }
        return rows;
    }

    public static string ExportCsv(FavoritesList list, ConventionalSystem? only = null)
    {
        var sb = new StringBuilder();
        WriteCsvRow(sb, Header);
        foreach (var r in RowsFrom(list, only))
            WriteCsvRow(sb, new[] { r.ZoneGroup, r.Channel, r.Function, r.ChannelName, r.Assignment, r.RxFreq, r.RxToneNac,
                r.TxFreq, r.TxToneNac, r.Mode, r.Remarks });
        return sb.ToString();
    }

    /// <summary>A self-contained printable page laid out like the FEMA ICS 205 (no external assets).</summary>
    public static string ExportHtml(FavoritesList list, Ics205Header header, ConventionalSystem? only = null)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n");
        sb.Append("<title>ICS 205 - ").Append(E(header.IncidentName.Length > 0 ? header.IncidentName : "Incident Radio Communications Plan")).Append("</title>\n");
        sb.Append("""
            <style>
            @page { size: landscape; margin: 0.4in; }
            body { font-family: Arial, Helvetica, sans-serif; font-size: 9pt; color: #000; background: #fff; margin: 0; }
            table { border-collapse: collapse; width: 100%; }
            td, th { border: 1px solid #000; padding: 2px 4px; vertical-align: top; }
            th { font-weight: bold; text-align: center; font-size: 8pt; background: #fff; }
            .title { text-align: center; font-weight: bold; font-size: 12pt; padding: 4px; }
            .lbl { font-weight: bold; }
            .blk td { height: 1.6em; }
            .ch td { height: 1.5em; }
            .ch td.c { text-align: center; }
            .instr td { height: 5em; }
            .foot td { font-weight: bold; }
            </style>

            """);
        sb.Append("</head>\n<body>\n<table>\n");
        sb.Append("<tr><td colspan=\"3\" class=\"title\">INCIDENT RADIO COMMUNICATIONS PLAN (ICS 205)</td></tr>\n");
        sb.Append("<tr class=\"blk\"><td><span class=\"lbl\">1. Incident Name:</span> ").Append(E(header.IncidentName)).Append("</td>");
        sb.Append("<td><span class=\"lbl\">2. Date/Time Prepared:</span><br>Date: ").Append(E(header.DatePrepared))
          .Append("<br>Time: ").Append(E(header.TimePrepared)).Append("</td>");
        sb.Append("<td><span class=\"lbl\">3. Operational Period:</span><br>Date From: ").Append(E(header.OperationalPeriodDateFrom))
          .Append(" &nbsp; Date To: ").Append(E(header.OperationalPeriodDateTo))
          .Append("<br>Time From: ").Append(E(header.OperationalPeriodTimeFrom))
          .Append(" &nbsp; Time To: ").Append(E(header.OperationalPeriodTimeTo)).Append("</td></tr>\n");
        sb.Append("</table>\n<table>\n<tr><td colspan=\"11\" class=\"lbl\">4. Basic Radio Channel Use:</td></tr>\n");
        sb.Append("<tr><th>Zone<br>Grp.</th><th>Ch<br>#</th><th>Function</th><th>Channel<br>Name/Trunked Radio<br>System Talkgroup</th>")
          .Append("<th>Assignment</th><th>RX Freq<br>N or W</th><th>RX<br>Tone/NAC</th><th>TX Freq<br>N or W</th><th>TX<br>Tone/NAC</th>")
          .Append("<th>Mode<br>(A, D, or M)</th><th>Remarks</th></tr>\n");
        foreach (var r in RowsFrom(list, only))
        {
            sb.Append("<tr class=\"ch\"><td>").Append(E(r.ZoneGroup)).Append("</td><td class=\"c\">").Append(E(r.Channel))
              .Append("</td><td>").Append(E(r.Function)).Append("</td><td>").Append(E(r.ChannelName))
              .Append("</td><td>").Append(E(r.Assignment)).Append("</td><td>").Append(E(r.RxFreq))
              .Append("</td><td>").Append(E(r.RxToneNac)).Append("</td><td>").Append(E(r.TxFreq))
              .Append("</td><td>").Append(E(r.TxToneNac)).Append("</td><td class=\"c\">").Append(E(r.Mode))
              .Append("</td><td>").Append(E(r.Remarks)).Append("</td></tr>\n");
        }
        sb.Append("</table>\n<table>\n");
        sb.Append("<tr class=\"instr\"><td colspan=\"3\"><span class=\"lbl\">5. Special Instructions:</span><br>")
          .Append(E(header.SpecialInstructions).Replace("\n", "<br>")).Append("</td></tr>\n");
        sb.Append("<tr class=\"blk\"><td colspan=\"2\"><span class=\"lbl\">6. Prepared by (Communications Unit Leader)</span> Name: ")
          .Append(E(header.PreparedByName)).Append("</td><td>Signature:</td></tr>\n");
        sb.Append("<tr class=\"foot\"><td>ICS 205</td><td>IAP Page ").Append(header.IapPage.Length > 0 ? E(header.IapPage) : "_____")
          .Append("</td><td>Date/Time: ").Append(E(header.PreparedDateTime)).Append("</td></tr>\n");
        sb.Append("</table>\n</body>\n</html>\n");
        return sb.ToString();
    }

    /// <summary>"xxx.xxxx" per the form (four decimals), with more digits only when the channel needs them (e.g. 769.24375).</summary>
    public static string FormatMHz(long hz) =>
        (hz / 1_000_000m).ToString("0.0000##", CultureInfo.InvariantCulture);

    private static (string Text, bool Digital) ToneText(string audioOption)
    {
        var parts = audioOption.Split('=', 2);
        if (parts.Length != 2) return ("", false);
        var v = parts[1];
        return parts[0].ToUpperInvariant() switch
        {
            "TONE" when v.StartsWith('C') => (v[1..], false),
            "TONE" when v.StartsWith('D') => (v, false),
            "NAC" => ("NAC " + v, true),
            "COLORCODE" => ("CC " + v, true),
            "RAN" => ("RAN " + v, true),
            "AREA" => ("Area " + v, true),
            _ => (audioOption, false),
        };
    }

    private static string FunctionFor(string funcTagId) =>
        int.TryParse(funcTagId, out var id) ? id switch
        {
            >= 1 and <= 4 => "Dispatch",
            >= 6 and <= 9 => "Tactical",
            SvcAircraft => "Air",
            _ => "",
        } : "";

    private static void WriteCsvRow(StringBuilder sb, IEnumerable<string> cells)
    {
        sb.AppendJoin(',', cells.Select(c => c.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + c.Replace("\"", "\"\"") + "\"" : c));
        sb.Append("\r\n");
    }
}
