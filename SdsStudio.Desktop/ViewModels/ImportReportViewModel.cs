using SdsStudio.Core.Import;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One line of an import report, ready to show: "Skipped · line 7 · reason".</summary>
public sealed record ImportReportRow(ImportIssueKind Kind, string KindText, string LineText, string Message)
{
    public bool IsSkipped => Kind == ImportIssueKind.Skipped;
    public bool IsWarning => Kind == ImportIssueKind.Warning;
    public override string ToString() =>
        LineText.Length > 0 ? $"{KindText} ({LineText}): {Message}" : $"{KindText}: {Message}";
}

/// <summary>
/// What an import did, in plain words, for the report panel every import window shows before it
/// closes: a one-line summary plus every skipped row (with its line number and reason), every
/// warning, and every note. Skipped rows are listed first because they are the ones the user
/// most needs to act on.
/// </summary>
public sealed class ImportReportViewModel
{
    /// <param name="attribution">A credit line the data source requires (e.g. RepeaterBook's), shown under the summary.</param>
    public ImportReportViewModel(ImportReport report, string? source = null, string? attribution = null)
    {
        Report = report;
        Attribution = attribution ?? "";
        var skipped = report.Skipped.Count();
        var warnings = report.Warnings.Count();
        // The credit line is shown once, under the summary — not again as a note row.
        bool IsCredit(ImportIssue i) => Attribution.Length > 0 && i.Kind == ImportIssueKind.Info && i.Message == Attribution;
        var notes = report.Issues.Count(i => i.Kind == ImportIssueKind.Info && !IsCredit(i));
        Summary = $"{Plural(report.Added, "channel/talkgroup", "channels/talkgroups")} added, " +
                  $"{Plural(skipped, "row", "rows")} skipped, {Plural(warnings, "warning", "warnings")}" +
                  (notes > 0 ? $", {Plural(notes, "note", "notes")}" : "") +
                  (source is { Length: > 0 } ? $" — from {source}" : "") + ".";
        Rows = report.Issues
            .Where(i => !IsCredit(i))
            .OrderBy(i => i.Kind switch { ImportIssueKind.Skipped => 0, ImportIssueKind.Warning => 1, _ => 2 })
            .ThenBy(i => i.Line ?? int.MaxValue)
            .Select(ToRow)
            .ToList();
    }

    public ImportReport Report { get; }
    public string Summary { get; }
    public string Attribution { get; }
    public bool HasAttribution => Attribution.Length > 0;
    public IReadOnlyList<ImportReportRow> Rows { get; }
    public bool HasRows => Rows.Count > 0;
    public bool NothingAdded => Report.Added == 0;

    /// <summary>The whole report as plain text (one line per row) — used by "Copy report".</summary>
    public string ToText() => string.Join(Environment.NewLine, new[] { Summary }.Concat(Rows.Select(r => r.ToString())));

    public static ImportReportRow ToRow(ImportIssue issue) => new(
        issue.Kind,
        issue.Kind switch { ImportIssueKind.Skipped => "Skipped", ImportIssueKind.Warning => "Warning", _ => "Note" },
        issue.Line is { } l ? $"line {l}" : "",
        issue.Message);

    /// <summary>
    /// Merges several reports (e.g. one per RadioReference system) into one, prefixing each row
    /// with the part it came from so the user can tell them apart.
    /// </summary>
    public static ImportReport Combine(IEnumerable<(string Part, ImportReport Report)> parts)
    {
        var all = new ImportReport();
        foreach (var (part, r) in parts)
        {
            all.CountAdded(r.Added);
            foreach (var i in r.Issues)
            {
                var msg = part.Length > 0 ? $"[{part}] {i.Message}" : i.Message;
                switch (i.Kind)
                {
                    case ImportIssueKind.Skipped: all.Skip(i.Line, msg); break;
                    case ImportIssueKind.Warning: all.Warn(i.Line, msg); break;
                    default: all.Note(i.Line, msg); break;
                }
            }
        }
        return all;
    }

    private static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}
