using CommunityToolkit.Mvvm.ComponentModel;
using SdsStudio.Core;
using SdsStudio.Services.Activity;

namespace SdsStudio.Desktop.ViewModels;

// Activity tab → "Import from card…": the radio's own activity logs and recordings. The work is done by
// CardActivityImporter (Services); this part only runs it, reports progress, and refreshes the tab.
public partial class ActivityViewModel
{
    public const string NoCardForImportMessage = "Choose the SD card (the folder holding BCDx36HP) to import from.";

    [ObservableProperty] public partial bool IsImportingCard { get; set; }

    /// <summary>The card the import uses when the user doesn't pick one: the card open on the Program tab.</summary>
    public SdCard? OpenCard => _app.Card;

    /// <summary>
    /// Imports from <paramref name="card"/> into this tab's activity database, copying recordings into the
    /// recordings folder from Preferences. Returns the report (null if it failed — the reason is in Status).
    /// </summary>
    public async Task<CardImportReportViewModel?> ImportFromCardAsync(SdCard card, CancellationToken ct = default)
    {
        if (IsImportingCard) return null;
        IsImportingCard = true;
        Status = "Importing from the card…";
        try
        {
            var settings = _app.Settings.Load();
            var importer = new CardActivityImporter(Store, settings.Audio.EffectiveRecordingsFolder);
            var progress = new Progress<string>(m => { if (_post is not null) Status = m; });
            var result = await importer.ImportAsync(card, progress, ct);
            await RefreshAsync();
            Status = result.Summary + RangeHint(result);
            return new CardImportReportViewModel(result);
        }
        catch (OperationCanceledException) { Status = "Import cancelled."; return null; }
        catch (Exception ex)
        {
            // Never crash over a card's content: say what happened and keep the tab usable.
            Status = $"Import from the card failed: {ex.Message}";
            return null;
        }
        finally { IsImportingCard = false; }
    }

    /// <summary>Card history is usually older than the "Show" range; say how to see it.</summary>
    private string RangeHint(CardActivityImportResult result)
    {
        if (result.Earliest is not { } first || result.Latest is not { } last) return "";
        var (from, to) = GetDateRange();
        if (first >= from && last < to) return "";
        static string D(DateTime t) => t.ToString("MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        return $" The imported hits are from {D(first)} to {D(last)} — choose Show → Custom range (or Last 30 days) to see them all.";
    }
}
