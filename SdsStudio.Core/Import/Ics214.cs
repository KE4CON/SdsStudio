using System.Globalization;
using System.Net;
using System.Text;

namespace SdsStudio.Core.Import;

/// <summary>Block 6 ("Resources Assigned") row of the ICS 214.</summary>
public sealed record Ics214Resource(string Name, string IcsPosition, string HomeAgency);

/// <summary>
/// Blocks 1-6 and 8 of the ICS 214. Dates are month/day/year and times 24-hour, as the form's
/// instructions ask; the strings are written to the form exactly as given.
/// </summary>
public sealed record Ics214Header
{
    /// <summary>The position the desktop window and <c>sds export-ics214</c> fill in by default (block 4).</summary>
    public const string DefaultIcsPosition = "Radio Operator";

    /// <summary>Block 1.</summary>
    public string IncidentName { get; init; } = "";
    /// <summary>Block 2, Date From (month/day/year).</summary>
    public string OperationalPeriodDateFrom { get; init; } = "";
    public string OperationalPeriodDateTo { get; init; } = "";
    /// <summary>Block 2, Time From (24-hour clock).</summary>
    public string OperationalPeriodTimeFrom { get; init; } = "";
    public string OperationalPeriodTimeTo { get; init; } = "";
    /// <summary>Block 3 — "the title of the organizational unit or resource designator".</summary>
    public string Name { get; init; } = "";
    /// <summary>Block 4.</summary>
    public string IcsPosition { get; init; } = DefaultIcsPosition;
    /// <summary>Block 5 — "Home Agency (and Unit)".</summary>
    public string HomeAgency { get; init; } = "";
    /// <summary>Block 6.</summary>
    public IReadOnlyList<Ics214Resource> ResourcesAssigned { get; init; } = Array.Empty<Ics214Resource>();
    /// <summary>Block 8, Name.</summary>
    public string PreparedByName { get; init; } = "";
    /// <summary>Block 8, Position/Title.</summary>
    public string PreparedByPositionTitle { get; init; } = "";
    /// <summary>Block 8, Date/Time (month/day/year and 24-hour time).</summary>
    public string PreparedDateTime { get; init; } = "";

    /// <summary>Block 2 filled from a [from, to) range: "To" shows the last minute inside the range (an end of 00:00 tomorrow prints as 23:59 today).</summary>
    public Ics214Header WithOperationalPeriod(DateTime from, DateTime to)
    {
        var last = to > from ? to.AddMinutes(-1) : to;
        if (last < from) last = from;
        return this with
        {
            OperationalPeriodDateFrom = Ics214.FormatDate(from),
            OperationalPeriodTimeFrom = Ics214.FormatTime(from),
            OperationalPeriodDateTo = Ics214.FormatDate(last),
            OperationalPeriodTimeTo = Ics214.FormatTime(last),
        };
    }
}

/// <summary>One logged transmission handed to <see cref="Ics214.BuildEntries"/> (built from the activity log's hits by the Services layer).</summary>
public sealed record Ics214Hit(
    DateTime Start, TimeSpan Duration, string System, string Department, string Channel,
    string Frequency, string Tgid, string? Transcript = null);

/// <summary>A block 7 row: Date/Time and Notable Activities.</summary>
public sealed record Ics214Entry(DateTime Time, string Activity, int HitCount = 1);

public sealed record Ics214Options
{
    /// <summary>Add each hit's speech-to-text transcript (when one was saved) after its line.</summary>
    public bool IncludeTranscripts { get; init; } = true;

    /// <summary>
    /// Hits on the same channel/talkgroup that start within this many minutes of the previous one
    /// become one row ("5 transmissions 14:02–14:09"). 0 = one row per hit.
    /// </summary>
    public int CollapseMinutes { get; init; }
}

/// <summary>
/// ICS 214 Activity Log — turns logged scanner hits into block 7 rows and writes them as CSV or as
/// a printable HTML page laid out like the form.
///
/// Form source (authoritative): FEMA "ICS Form 214, Activity Log (v3.1)",
/// https://training.fema.gov/emiweb/is/icsresource/assets/ics%20forms/ics%20form%20214,%20activity%20log%20(v3.1).pdf
/// (fetched 2026-10-18). Blocks, exactly as printed: 1. Incident Name; 2. Operational Period (Date
/// From, Date To, Time From, Time To); 3. Name; 4. ICS Position; 5. Home Agency (and Unit);
/// 6. Resources Assigned (Name | ICS Position | Home Agency (and Unit)); 7. Activity Log (Date/Time |
/// Notable Activities); 8. Prepared by (Name, Position/Title, Signature, Date/Time); footer
/// "ICS 214, Page n". Page 1 has 8 resource rows and 24 activity rows; the continuation page repeats
/// blocks 1-2 and 8 around "7. Activity Log (continuation):" with 36 rows (counted on the PDF).
/// Instructions used here: block 2 "month/day/year ... 24-hour clock"; block 7 "Enter the time
/// (24-hour clock) ... Note the date as well if the operational period covers more than one day";
/// "Use additional copies as continuation sheets as needed, and indicate pagination as used."
/// </summary>
public static class Ics214
{
    public const string FormTitle = "ACTIVITY LOG (ICS 214)";

    // Block labels as printed on the form.
    public const string B1 = "1. Incident Name:", B2 = "2. Operational Period:", B3 = "3. Name:", B4 = "4. ICS Position:",
        B5 = "5. Home Agency (and Unit):", B6 = "6. Resources Assigned:", B7 = "7. Activity Log:",
        B7Continued = "7. Activity Log (continuation):", B8 = "8. Prepared by:";

    public const string HDateTime = "Date/Time", HNotableActivities = "Notable Activities";

    /// <summary>Rows printed on the form (page 1: resources and activity; continuation pages: activity).</summary>
    public const int ResourceRows = 8, FirstPageActivityRows = 24, ContinuationActivityRows = 36;

    /// <summary>Roughly how many characters of Notable Activities fit on one printed row (for paging long rows).</summary>
    public const int CharactersPerRow = 95;

    /// <summary>Separator between the parts of one activity line.</summary>
    public const string Dash = " — ";

    /// <summary>CSV header: block 7's two columns.</summary>
    public static readonly string[] Header = { HDateTime, HNotableActivities };

    public static string FormatDate(DateTime t) => t.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);
    public static string FormatTime(DateTime t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- hits → rows

    /// <summary>
    /// Block 7 rows, oldest first. Each hit becomes "Label — 154.2500 — 0:42" (or "TGID 1143" for a
    /// talkgroup), with its transcript added when <see cref="Ics214Options.IncludeTranscripts"/> is on.
    /// With <see cref="Ics214Options.CollapseMinutes"/> above 0, a run of hits on the same channel,
    /// each starting within that many minutes of the one before, becomes one row.
    /// </summary>
    public static IReadOnlyList<Ics214Entry> BuildEntries(IEnumerable<Ics214Hit> hits, Ics214Options? options = null)
    {
        options ??= new Ics214Options();
        var ordered = hits.OrderBy(h => h.Start).ToList();
        var window = TimeSpan.FromMinutes(Math.Max(0, options.CollapseMinutes));
        var groups = new List<List<Ics214Hit>>();
        var open = new Dictionary<string, List<Ics214Hit>>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in ordered)
        {
            var key = KeyOf(h);
            if (window > TimeSpan.Zero && open.TryGetValue(key, out var run) && h.Start - run[^1].Start <= window)
            {
                run.Add(h);
                continue;
            }
            var g = new List<Ics214Hit> { h };
            groups.Add(g);
            open[key] = g;
        }
        return groups.Select(g => ToEntry(g, options)).OrderBy(e => e.Time).ToList();
    }

    private static string KeyOf(Ics214Hit h) =>
        string.Join('\u001f', h.System.Trim(), h.Department.Trim(), h.Channel.Trim(), FrequencyText(h.Frequency), h.Tgid.Trim());

    private static Ics214Entry ToEntry(List<Ics214Hit> run, Ics214Options options)
    {
        var first = run[0];
        var parts = new List<string> { Label(first) };
        var where = Where(first);
        if (where.Length > 0) parts.Add(where);
        if (run.Count == 1) parts.Add(Clock(first.Duration));
        else
        {
            var last = run[^1];
            var total = TimeSpan.FromTicks(run.Sum(h => h.Duration.Ticks));
            parts.Add($"{run.Count} transmissions {FormatTime(first.Start)}–{FormatTime(last.Start)}, {Clock(total)} total");
        }
        var text = string.Join(Dash, parts);
        if (options.IncludeTranscripts)
        {
            var said = run.Select(h => Flatten(h.Transcript)).Where(s => s.Length > 0).Distinct().ToList(); // a repeated recording is quoted once
            if (said.Count > 0) text += ": \"" + string.Join(" / ", said) + "\"";
        }
        return new Ics214Entry(first.Start, text, run.Count);
    }

    /// <summary>"McHenry Fire: Dispatch" — system then channel; the department or frequency when there is no channel name.</summary>
    public static string Label(Ics214Hit h)
    {
        var system = h.System.Trim();
        var channel = FirstNonEmpty(h.Channel, h.Department);
        if (channel.Length == 0) return system.Length > 0 ? system : "Unknown channel";
        if (system.Length == 0 || channel.StartsWith(system, StringComparison.OrdinalIgnoreCase)) return channel;
        return system + " " + channel;
    }

    /// <summary>"TGID 1143" for a talkgroup hit, "154.2500" for a conventional one, "" when neither is known.</summary>
    public static string Where(Ics214Hit h) =>
        h.Tgid.Trim().Length > 0 ? "TGID " + h.Tgid.Trim() : FrequencyText(h.Frequency);

    /// <summary>The scanner's "0154.2500MHz" (or a plain MHz value) as "154.2500" — the ICS forms' four decimals, more only when needed.</summary>
    public static string FrequencyText(string frequency)
    {
        var t = frequency.Trim();
        if (t.EndsWith("MHz", StringComparison.OrdinalIgnoreCase)) t = t[..^3].Trim();
        return decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var mhz) && mhz > 0
            ? mhz.ToString("0.0000##", CultureInfo.InvariantCulture)
            : frequency.Trim();
    }

    /// <summary>"0:42", "12:05", "1:02:03".</summary>
    public static string Clock(TimeSpan t)
    {
        var s = (long)Math.Round(Math.Max(0, t.TotalSeconds));
        return s >= 3600
            ? string.Create(CultureInfo.InvariantCulture, $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{s / 60}:{s % 60:00}");
    }

    /// <summary>True when the rows need the date as well as the time (block 7: "if the operational period covers more than one day").</summary>
    public static bool SpansDays(IReadOnlyList<Ics214Entry> entries, Ics214Header? header = null)
    {
        if (header is not null && header.OperationalPeriodDateFrom.Length > 0 && header.OperationalPeriodDateTo.Length > 0
            && header.OperationalPeriodDateFrom != header.OperationalPeriodDateTo)
            return true;
        return entries.Select(e => e.Time.Date).Distinct().Skip(1).Any();
    }

    /// <summary>Block 7 Date/Time text: "14:02", or "10/18/2026 14:02" when <paramref name="withDate"/>.</summary>
    public static string DateTimeText(DateTime t, bool withDate) => withDate ? FormatDate(t) + " " + FormatTime(t) : FormatTime(t);

    // ---------------------------------------------------------------- resources (block 6) from text

    /// <summary>
    /// Reads block 6 from text: one resource per line, "Name, ICS Position, Home Agency" (CSV quoting
    /// allowed for a comma inside a value). Blank lines are skipped; missing columns are left empty.
    /// </summary>
    public static IReadOnlyList<Ics214Resource> ParseResources(string text)
    {
        var result = new List<Ics214Resource>();
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.Trim().Length == 0) continue;
            var cells = Csv.ChannelCsv.Parse(line).FirstOrDefault() ?? Array.Empty<string>();
            string At(int i) => i < cells.Length ? cells[i].Trim() : "";
            result.Add(new Ics214Resource(At(0), At(1), At(2)));
        }
        return result;
    }

    // ---------------------------------------------------------------- CSV

    /// <summary>
    /// The header blocks as "Block,Value" lines, then a blank line, then block 7 as
    /// "Date/Time,Notable Activities" rows — one file a spreadsheet opens directly.
    /// </summary>
    public static string ExportCsv(Ics214Header header, IReadOnlyList<Ics214Entry> entries)
    {
        var sb = new StringBuilder();
        void Row(params string[] cells) => WriteCsvRow(sb, cells);
        Row(FormTitle);
        Row(B1, header.IncidentName);
        Row(B2 + " Date From", header.OperationalPeriodDateFrom);
        Row(B2 + " Date To", header.OperationalPeriodDateTo);
        Row(B2 + " Time From", header.OperationalPeriodTimeFrom);
        Row(B2 + " Time To", header.OperationalPeriodTimeTo);
        Row(B3, header.Name);
        Row(B4, header.IcsPosition);
        Row(B5, header.HomeAgency);
        foreach (var r in header.ResourcesAssigned) Row(B6, r.Name, r.IcsPosition, r.HomeAgency);
        Row(B8 + " Name", header.PreparedByName);
        Row(B8 + " Position/Title", header.PreparedByPositionTitle);
        Row(B8 + " Date/Time", header.PreparedDateTime);
        sb.Append("\r\n");
        Row(Header);
        var withDate = SpansDays(entries, header);
        foreach (var e in entries) Row(DateTimeText(e.Time, withDate), e.Activity);
        return sb.ToString();
    }

    private static void WriteCsvRow(StringBuilder sb, IEnumerable<string> cells)
    {
        sb.AppendJoin(',', cells.Select(c => c.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + c.Replace("\"", "\"\"") + "\"" : c));
        sb.Append("\r\n");
    }

    // ---------------------------------------------------------------- HTML

    /// <summary>
    /// Splits block 7 rows into printed pages: page 1 holds <see cref="FirstPageActivityRows"/> rows,
    /// each continuation page <see cref="ContinuationActivityRows"/>. A long row counts as as many
    /// rows as it would wrap to, so a page never runs past the sheet.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<Ics214Entry>> Paginate(IReadOnlyList<Ics214Entry> entries)
    {
        var pages = new List<IReadOnlyList<Ics214Entry>>();
        var page = new List<Ics214Entry>();
        int used = 0, capacity = FirstPageActivityRows;
        foreach (var e in entries)
        {
            var rows = RowsFor(e);
            if (page.Count > 0 && used + rows > capacity)
            {
                pages.Add(page);
                page = new List<Ics214Entry>();
                used = 0;
                capacity = ContinuationActivityRows;
            }
            page.Add(e);
            used += rows;
        }
        pages.Add(page); // page 1 is always printed, even when empty
        return pages;
    }

    // LibreOffice's HTML import (the PDF route) ignores most CSS but honors the old HTML table
    // attributes, so every table carries both; browsers use the CSS.
    private const string Table = "<table border=\"1\" cellspacing=\"0\" cellpadding=\"3\" width=\"100%\">";

    private static int RowsFor(Ics214Entry e) => Math.Max(1, (e.Activity.Length + CharactersPerRow - 1) / CharactersPerRow);

    /// <summary>A self-contained printable page laid out like the FEMA ICS 214 (no external assets), one sheet per form page.</summary>
    public static string ExportHtml(Ics214Header header, IReadOnlyList<Ics214Entry> entries)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var withDate = SpansDays(entries, header);
        var pages = Paginate(entries);
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n");
        sb.Append("<title>ICS 214 - ").Append(E(header.IncidentName.Length > 0 ? header.IncidentName : "Activity Log")).Append("</title>\n");
        sb.Append("""
            <style>
            @page { size: letter portrait; margin: 0.5in; }
            body { font-family: Arial, Helvetica, sans-serif; font-size: 9pt; color: #000; background: #fff; margin: 0; }
            h1 { font-family: Arial, Helvetica, sans-serif; text-align: center; font-size: 13pt; margin: 0 0 4px 0; }
            table { border-collapse: collapse; width: 100%; table-layout: fixed; }
            td, th { border: 1px solid #000; padding: 2px 4px; vertical-align: top; }
            th { font-weight: normal; text-align: center; font-size: 8pt; }
            .lbl { font-weight: bold; }
            .sub { font-size: 8pt; }
            .blk td { height: 2.4em; }
            .row td { height: 1.35em; }
            .dt { width: 18%; white-space: nowrap; }
            .foot td { border: none; padding-top: 6px; }
            .line { display: inline-block; border-bottom: 1px solid #000; min-width: 1.6in; }
            .page { font-weight: bold; border: 1px solid #000 !important; width: 45%; }
            </style>

            """);
        sb.Append("</head>\n<body>\n");
        for (int p = 0; p < pages.Count; p++)
        {
            var first = p == 0;
            // page-break-before on the title: the one page-break form both browsers and LibreOffice obey.
            sb.Append("<div class=\"sheet\">\n<h1").Append(first ? "" : " style=\"page-break-before: always\"").Append(" align=\"center\">")
              .Append(FormTitle).Append("</h1>\n");
            // Blocks 1 and 2.
            sb.Append(Table).Append("\n<tr class=\"blk\"><td width=\"38%\" style=\"width:38%\"><span class=\"lbl\">").Append(B1).Append("</span><br>")
              .Append(E(header.IncidentName)).Append("</td>");
            sb.Append("<td width=\"62%\"><span class=\"lbl\">").Append(B2).Append("</span> Date From: ").Append(E(header.OperationalPeriodDateFrom))
              .Append(" &nbsp; Date To: ").Append(E(header.OperationalPeriodDateTo))
              .Append("<br>Time From: ").Append(E(header.OperationalPeriodTimeFrom))
              .Append(" &nbsp; Time To: ").Append(E(header.OperationalPeriodTimeTo)).Append("</td></tr>\n</table>\n");
            if (first)
            {
                // Blocks 3-5.
                sb.Append(Table).Append("\n<tr class=\"blk\"><td width=\"34%\"><span class=\"lbl\">").Append(B3).Append("</span><br>").Append(E(header.Name))
                  .Append("</td><td width=\"33%\"><span class=\"lbl\">").Append(B4).Append("</span><br>").Append(E(header.IcsPosition))
                  .Append("</td><td width=\"33%\"><span class=\"lbl\">5. Home Agency</span> (and Unit):<br>").Append(E(header.HomeAgency))
                  .Append("</td></tr>\n</table>\n");
                // Block 6.
                sb.Append(Table).Append("\n<colgroup><col width=\"34%\"><col width=\"33%\"><col width=\"33%\"></colgroup>\n<tr><td colspan=\"3\" class=\"lbl\">").Append(B6).Append("</td></tr>\n");
                sb.Append("<tr><th width=\"34%\">Name</th><th width=\"33%\">ICS Position</th><th width=\"33%\">Home Agency (and Unit)</th></tr>\n");
                var resources = header.ResourcesAssigned;
                for (int i = 0; i < Math.Max(ResourceRows, resources.Count); i++)
                {
                    var r = i < resources.Count ? resources[i] : new Ics214Resource("", "", "");
                    sb.Append("<tr class=\"row\" valign=\"top\"><td>").Append(Cell(r.Name)).Append("</td><td>").Append(Cell(r.IcsPosition))
                      .Append("</td><td>").Append(Cell(r.HomeAgency)).Append("</td></tr>\n");
                }
                sb.Append("</table>\n");
            }
            // Block 7.
            var title = first ? "<span class=\"lbl\">7. Activity Log:</span>"
                              : "<span class=\"lbl\">7. Activity Log</span> (continuation)<span class=\"lbl\">:</span>";
            sb.Append(Table).Append("\n<colgroup><col width=\"18%\"><col width=\"82%\"></colgroup>\n<tr><td colspan=\"2\">").Append(title).Append("</td></tr>\n");
            sb.Append("<tr><th class=\"dt\" width=\"18%\">").Append(HDateTime).Append("</th><th width=\"82%\" align=\"left\" style=\"text-align:left\">").Append(HNotableActivities).Append("</th></tr>\n");
            var rows = pages[p];
            foreach (var e in rows)
                sb.Append("<tr class=\"row\" valign=\"top\"><td class=\"dt\">").Append(E(DateTimeText(e.Time, withDate))).Append("</td><td>")
                  .Append(E(e.Activity)).Append("</td></tr>\n");
            var capacity = first ? FirstPageActivityRows : ContinuationActivityRows;
            for (int i = rows.Sum(RowsFor); i < capacity; i++) sb.Append("<tr class=\"row\"><td class=\"dt\">&nbsp;</td><td>&nbsp;</td></tr>\n");
            // Block 8 and the page footer.
            sb.Append("<tr><td colspan=\"2\"><span class=\"lbl\">").Append(B8).Append("</span> Name: <span class=\"line\">")
              .Append(E(header.PreparedByName)).Append("</span> &nbsp; Position/Title: <span class=\"line\">")
              .Append(E(header.PreparedByPositionTitle)).Append("</span> &nbsp; Signature: <span class=\"line\"></span></td></tr>\n");
            sb.Append("</table>\n<table class=\"foot\" border=\"0\" cellspacing=\"0\" cellpadding=\"3\" width=\"100%\">\n<tr><td class=\"page\" width=\"45%\">ICS 214, Page ").Append(p + 1)
              .Append("</td><td>Date/Time: <span class=\"line\">").Append(E(header.PreparedDateTime)).Append("</span></td></tr>\n</table>\n</div>\n");
        }
        sb.Append("</body>\n</html>\n");
        return sb.ToString();
    }

    /// <summary>Cell text, or a non-breaking space so an empty row keeps one line's height in every renderer.</summary>
    private static string Cell(string text) => text.Length > 0 ? WebUtility.HtmlEncode(text) : "&nbsp;";

    private static string Flatten(string? text) => (text ?? "").ReplaceLineEndings(" ").Trim();

    private static string FirstNonEmpty(params string[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? "";
}
