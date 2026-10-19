using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using SdsStudio.Core;
using SdsStudio.Core.CardFolders;
using SdsStudio.Services.Settings;

namespace SdsStudio.Desktop.ViewModels;

// The Database tab's freshness line: firmware, ZIP/City table versions and the database's age, with an
// amber warning past the Preferences threshold. Read from the card by CardInfo (Core); nothing is
// downloaded — Uniden's update service is undocumented, so the tip points to Uniden Sentinel.
public partial class DatabaseViewModel
{
    public const string SentinelTip =
        "Tip: update the database with Uniden Sentinel (its database update, then write to the card). " +
        "SDS Studio doesn't download it — Uniden's update service isn't documented.";

    private CancellationTokenSource? _freshnessCts;

    /// <summary>"Today" for the age calculation; tests replace it.</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    /// <summary>The card's details as last read (null before a card is open).</summary>
    [ObservableProperty] public partial CardInfo? CardDetails { get; set; }
    /// <summary>"SDS200 · firmware 1.26.01 · ZIP table 1.00.00 · City table 1.00.00 · database 14 days old".</summary>
    [ObservableProperty] public partial string FreshnessText { get; set; } = "";
    [ObservableProperty] public partial bool IsDatabaseOld { get; set; }
    /// <summary>"This database is 45 days old (older than 30 days)." — shown in amber with <see cref="SentinelTip"/>.</summary>
    [ObservableProperty] public partial string DatabaseOldText { get; set; } = "";

    /// <summary>The most recent freshness read (tests await it).</summary>
    public Task FreshnessTask { get; private set; } = Task.CompletedTask;

    /// <summary>Called once from the constructor.</summary>
    private void InitFreshness()
    {
        _app.PropertyChanged += OnAppCardChangedForFreshness;
        _app.Settings.Changed += _ => RefreshFreshnessOnUi();
        FreshnessTask = RefreshFreshnessAsync();
    }

    private void OnAppCardChangedForFreshness(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppServices.Card)) FreshnessTask = RefreshFreshnessAsync();
    }

    private void RefreshFreshnessOnUi()
    {
        if (Avalonia.Application.Current is null || Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) ApplyFreshness();
        else Avalonia.Threading.Dispatcher.UIThread.Post(ApplyFreshness);
    }

    /// <summary>Re-reads scanner.inf / hpdb.cfg / firmware from the open card and updates the line.</summary>
    public async Task RefreshFreshnessAsync()
    {
        _freshnessCts?.Cancel();
        var cts = _freshnessCts = new CancellationTokenSource();
        if (_app.Card is not { } card) { CardDetails = null; ApplyFreshness(); return; }
        try
        {
            var info = await Task.Run(() => CardInfo.Read(card, cts.Token), cts.Token);
            if (cts.IsCancellationRequested) return;
            CardDetails = info;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            CardDetails = null;
            FreshnessText = $"Couldn't read the card's version details: {ex.Message}";
            IsDatabaseOld = false;
            return;
        }
        ApplyFreshness();
    }

    /// <summary>Builds the line from <see cref="CardDetails"/> and the Preferences threshold.</summary>
    public void ApplyFreshness()
    {
        if (CardDetails is not { } info) { FreshnessText = ""; IsDatabaseOld = false; DatabaseOldText = ""; return; }
        var threshold = _app.Settings.Load().CardCheck.DatabaseWarningDays;
        var now = Clock();
        var parts = new List<string>();
        if (info.ModelName.Length > 0) parts.Add(info.ModelName);
        parts.Add(info.Firmware.Length > 0 ? $"firmware {info.Firmware}" : "firmware unknown (no scanner.inf)");
        if (info.ZipVersionDisplay.Length > 0) parts.Add($"ZIP table {info.ZipVersionDisplay}");
        if (info.CityVersionDisplay.Length > 0) parts.Add($"City table {info.CityVersionDisplay}");
        var age = info.HpdbAgeDays(now);
        if (age is { } a) parts.Add($"database {DaysText(a)} old");
        else if (info.HasHpdb) parts.Add($"database date unreadable (\"{info.HpdbDateText}\")");
        FreshnessText = string.Join(" · ", parts);

        IsDatabaseOld = threshold > 0 && info.IsHpdbStale(now, threshold);
        DatabaseOldText = IsDatabaseOld && age is { } old && info.HpdbDate is { } date
            ? $"This database is {DaysText(old)} old — dated {date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)}, " +
              $"older than the {DaysText(threshold)} set in Preferences. Systems and frequencies may have changed since."
            : "";
    }

    private static string DaysText(int d) => d == 1 ? "1 day" : $"{d} days";
}
