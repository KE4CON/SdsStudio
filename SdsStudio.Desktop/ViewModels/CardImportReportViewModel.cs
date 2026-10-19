using SdsStudio.Services.Activity;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One number in the card-import report ("Activity logs read  3").</summary>
public sealed record CardImportCount(string Label, int Value)
{
    public string ValueText => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>One skipped item or note in the card-import report.</summary>
public sealed record CardImportReportRow(string KindText, string Where, string Message)
{
    public bool IsSkipped => KindText == "Skipped";
    public override string ToString() => Where.Length > 0 ? $"{KindText} — {Where}: {Message}" : $"{KindText} — {Message}";
}

/// <summary>The "Import from card" report: counts, then every skipped item with its reason, then notes.</summary>
public sealed class CardImportReportViewModel
{
    public CardImportReportViewModel(CardActivityImportResult result)
    {
        Result = result;
        Title = $"Imported from the {result.ScannerName}'s card" + (result.Esn.Length > 0 ? $" (ESN {result.Esn})" : "");
        Summary = result.Summary;
        Counts = new[]
        {
            new CardImportCount("Activity logs read", result.LogFiles),
            new CardImportCount("Calls imported from the logs", result.LogCallsImported),
            new CardImportCount("Calls already imported earlier", result.LogCallsAlreadyImported),
            new CardImportCount("Recordings found", result.RecordingsFound),
            new CardImportCount("Recordings imported (copied)", result.RecordingsImported),
            new CardImportCount("Recordings already imported earlier", result.RecordingsAlreadyImported),
            new CardImportCount("Skipped", result.SkippedCount),
        };
        Rows = result.Skipped.Select(s => new CardImportReportRow("Skipped", s.Where, s.Count > 1 ? $"{s.Count} lines — {s.Reason}" : s.Reason))
            .Concat(result.Notes.Select(n => new CardImportReportRow("Note", "", n)))
            .ToList();
        RecordingsText = result.RecordingsImported > 0 ? $"Recordings were copied to {result.RecordingsFolder}" : "";
    }

    public CardActivityImportResult Result { get; }
    public string Title { get; }
    public string Summary { get; }
    public IReadOnlyList<CardImportCount> Counts { get; }
    public IReadOnlyList<CardImportReportRow> Rows { get; }
    public bool HasRows => Rows.Count > 0;
    public string RecordingsText { get; }
    public bool HasRecordingsText => RecordingsText.Length > 0;

    public const string FormatNote =
        "The scanner's activity-log line format isn't published by Uniden, so SDS Studio reads talkgroup calls " +
        "(lines with a time and a Tid:/Gad: talkgroup) and skips everything else. Importing the same card again never adds duplicates.";

    public string ToText() => string.Join(Environment.NewLine,
        new[] { Title, Summary }.Concat(Counts.Select(c => $"{c.Label}: {c.Value}")).Concat(Rows.Select(r => r.ToString())));
}
