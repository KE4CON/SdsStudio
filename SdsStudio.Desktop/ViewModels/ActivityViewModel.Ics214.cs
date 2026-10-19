using SdsStudio.Services.Activity;

namespace SdsStudio.Desktop.ViewModels;

// The Activity tab's hand-off to the "Export ICS 214…" window: the filter the user is looking at.
public partial class ActivityViewModel
{
    /// <summary>The current Show/System/search filter as a query (the export reads every page of it).</summary>
    public HitQuery CurrentFilterQuery() => BuildQuery() with { Page = 0 };

    /// <summary>"Last 7 days (Oct 12 – Oct 18), all systems" — the filter in words, for the export window.</summary>
    public string CurrentFilterDescription()
    {
        var (from, to) = GetDateRange();
        var range = Range switch
        {
            ActivityRange.Today => "Today",
            ActivityRange.Last7Days => "Last 7 days",
            ActivityRange.Last30Days => "Last 30 days",
            _ => "Custom range",
        };
        var parts = new List<string> { $"{range} ({from:MMM d} – {to.AddDays(-1):MMM d})" };
        parts.Add(SystemFilter is { } s ? $"system \"{s}\"" : "all systems");
        if (!string.IsNullOrWhiteSpace(SearchText)) parts.Add($"search \"{SearchText.Trim()}\"");
        return string.Join(", ", parts);
    }
}
