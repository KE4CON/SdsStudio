using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Import;
using SdsStudio.Core.Import.RepeaterBook;
using SdsStudio.Services.RepeaterBook;
using SdsStudio.Services.Updates;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>A band or mode in the filter row, with the user's pick.</summary>
public partial class RbFilterPick<T> : ObservableObject
{
    public RbFilterPick(T value, string label) { Value = value; Label = label; }
    public T Value { get; }
    public string Label { get; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public sealed class RbBandPick(RbBand band) : RbFilterPick<RbBand>(band, RepeaterBookMapper.BandLabel(band));
public sealed class RbModePick(RbMode mode) : RbFilterPick<RbMode>(mode, RepeaterBookMapper.ModeLabel(mode));

/// <summary>One repeater in the results list.</summary>
public partial class RbRepeaterRow : ObservableObject
{
    public RbRepeaterRow(RbPlan plan, double? distanceMiles)
    {
        Plan = plan;
        var r = plan.Repeater;
        var parts = new List<string> { $"{Frequency.FormatMHz(r.OutputHz)} MHz", RepeaterBookMapper.BandLabel(plan.Band) };
        if (plan.ModeLabels.Count > 0) parts.Add(string.Join(" / ", plan.ModeLabels));
        if (plan.CanImport) parts.Add(plan.ToneSource.Length > 0 ? plan.ToneSource : "no tone (hears all)");
        if (r.County.Length > 0) parts.Add(RepeaterBookMapper.CountyName(r.County));
        if (distanceMiles is { } d) parts.Add(d.ToString("0.0", CultureInfo.InvariantCulture) + " mi away");
        if (r.OperationalStatus.Length > 0) parts.Add(r.OperationalStatus);
        Detail = string.Join(" · ", parts);
        IsSelected = plan.CanImport;
    }

    public RbPlan Plan { get; }
    public string Title => Plan.Name;
    public string Detail { get; }
    public bool CanImport => Plan.CanImport;
    /// <summary>Why this repeater can't be imported ("" when it can).</summary>
    public string SkipReason => Plan.SkipReason ?? "";
    public bool HasSkipReason => SkipReason.Length > 0;
    public string? DetailUrl => Plan.Repeater.DetailUrl;
    public bool HasDetailUrl => DetailUrl is not null;
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>
/// "Import from RepeaterBook" window: token → search (state + county, city, or ZIP code + distance) →
/// filter by band / mode / on-air → pick repeaters → Import into the favorites list open in the Program
/// tab. One search is one request; changing a filter afterwards only re-filters what was downloaded.
///
/// RepeaterBook rules followed here (repeaterbook.com/wiki/doku.php?id=api): the user's own token
/// (kept in secrets.json only when "Remember on this computer" is on), the SDS Studio User-Agent,
/// "Data courtesy of RepeaterBook.com." shown in the window and in the import report, nothing cached
/// on disk, and a 429 stops all requests for the back-off time.
/// </summary>
public partial class ImportRepeaterBookViewModel : ViewModelBase
{
    public const string AttributionText = RepeaterBookAttribution.Text;
    public const string SiteUrl = RepeaterBookAttribution.SiteUrl;
    public const string TokenPageUrl = RepeaterBookClient.TokenPageUrl;
    public const string TokenNote =
        "RepeaterBook gives every user their own token for each approved app. Sign in at repeaterbook.com, open API Apps (Get a token…), " +
        "choose SDS Studio and generate a token, then paste it here. If SDS Studio isn't listed there, RepeaterBook hasn't enabled it yet.";

    public static readonly IReadOnlyList<string> SearchModes = new[] { "State and county", "City", "ZIP code and distance" };
    public static readonly IReadOnlyList<string> GroupingChoices = new[] { "One department per county", "One department per band", "All in one department" };

    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(60) };
    /// <summary>One back-off for the whole app, so a 429 in one window also stops the next window.</summary>
    private static readonly RbBackoff SharedBackoff = new();

    private readonly AppServices _app;
    private readonly HttpClient _http;
    private readonly RbBackoff _backoff;
    private readonly Func<Action, Task> _runOnUiThread;
    private readonly string _userAgent;
    private CancellationTokenSource? _cts;
    private IReadOnlyList<RbRepeater> _fetched = Array.Empty<RbRepeater>();
    private GeoPoint? _near;
    /// <summary>Repeaters the user deselected, kept across re-filtering so a filter change doesn't undo their picks.</summary>
    private readonly HashSet<RbRepeater> _deselected = new();

    /// <param name="handler">Tests pass a fake handler; the app uses one shared HTTPS client.</param>
    /// <param name="runOnUiThread">Runs the list change on the UI thread (default <see cref="Dispatcher.UIThread"/>); tests inject their own.</param>
    /// <param name="backoff">Tests pass their own; the app shares one.</param>
    public ImportRepeaterBookViewModel(AppServices app, HttpMessageHandler? handler = null, Func<Action, Task>? runOnUiThread = null,
        RbBackoff? backoff = null)
    {
        _app = app;
        _runOnUiThread = runOnUiThread ?? RunOnUiThread;
        _http = handler is null ? SharedHttp : new HttpClient(handler, disposeHandler: false);
        _backoff = backoff ?? SharedBackoff;
        _userAgent = RepeaterBookClient.UserAgentFor(UpdateChecker.GetCurrentVersion(typeof(ImportRepeaterBookViewModel).Assembly));

        var s = app.Settings.Load().RepeaterBook;
        var saved = app.Settings.LoadSecrets().RepeaterBookToken;
        Token = saved ?? "";
        RememberToken = !string.IsNullOrEmpty(saved);
        SelectedState = RbStates.Find(s.State);
        County = s.County;

        foreach (var b in new[] { RbBand.TenMeters, RbBand.SixMeters, RbBand.TwoMeters, RbBand.OneTwentyFiveCm, RbBand.SeventyCm })
            Bands.Add(Watch(new RbBandPick(b)));
        foreach (var m in new[] { RbMode.FmAnalog, RbMode.Dmr, RbMode.P25, RbMode.Nxdn })
            Modes.Add(Watch(new RbModePick(m) { IsSelected = true }));
    }

    private T Watch<T>(T pick) where T : ObservableObject
    {
        pick.PropertyChanged += (_, _) => Refilter();
        return pick;
    }

    public IReadOnlyList<RbState> States => RbStates.All;

    [ObservableProperty] public partial string Token { get; set; } = "";
    [ObservableProperty] public partial bool RememberToken { get; set; }

    /// <summary>0 = state and county, 1 = city, 2 = ZIP code and distance.</summary>
    [ObservableProperty] public partial int SearchMode { get; set; }
    [ObservableProperty] public partial RbState? SelectedState { get; set; }
    [ObservableProperty] public partial string County { get; set; } = "";
    [ObservableProperty] public partial string City { get; set; } = "";
    [ObservableProperty] public partial string ZipCode { get; set; } = "";
    [ObservableProperty] public partial string RadiusMiles { get; set; } = "25";

    public ObservableCollection<RbBandPick> Bands { get; } = new();
    public ObservableCollection<RbModePick> Modes { get; } = new();
    [ObservableProperty] public partial bool OnAirOnly { get; set; } = true;
    [ObservableProperty] public partial bool UseAccessTone { get; set; } = true;
    [ObservableProperty] public partial bool ApplyLocations { get; set; } = true;
    [ObservableProperty] public partial string ReachMiles { get; set; } = RbImportOptions.DefaultReachMiles.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty] public partial string SystemName { get; set; } = RbImportOptions.DefaultSystemName;
    /// <summary>0 = per county, 1 = per band, 2 = one department.</summary>
    [ObservableProperty] public partial int Grouping { get; set; }
    [ObservableProperty] public partial string DepartmentName { get; set; } = RbImportOptions.DefaultDepartmentName;

    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string BusyText { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial bool StatusIsError { get; set; }
    [ObservableProperty] public partial string ResultsTitle { get; set; } = "";

    public ObservableCollection<RbRepeaterRow> Results { get; } = new();
    public bool HasResults => Results.Count > 0;
    public bool HasSearched => ResultsTitle.Length > 0;
    public bool IsCountySearch => SearchMode == 0;
    public bool IsCitySearch => SearchMode == 1;
    public bool IsZipSearch => SearchMode == 2;
    public bool IsOneDepartment => Grouping == 2;
    public int SelectedCount => Results.Count(r => r.IsSelected && r.CanImport);

    [ObservableProperty] public partial ImportReportViewModel? Report { get; set; }

    public bool HasList => _app.CurrentList is not null;
    public string TargetListText => _app.CurrentEntry is { } e ? $"Into favorites list: {e.UserName}" :
        HasList ? "Into the favorites list open in the Program tab" : ImportChirpViewModel.NoListMessage;

    partial void OnSearchModeChanged(int value)
    {
        OnPropertyChanged(nameof(IsCountySearch));
        OnPropertyChanged(nameof(IsCitySearch));
        OnPropertyChanged(nameof(IsZipSearch));
    }
    partial void OnGroupingChanged(int value) => OnPropertyChanged(nameof(IsOneDepartment));
    partial void OnResultsTitleChanged(string value) => OnPropertyChanged(nameof(HasSearched));
    partial void OnOnAirOnlyChanged(bool value) => Refilter();
    partial void OnUseAccessToneChanged(bool value) => Refilter();

    public static string FriendlyError(RbErrorKind kind, string detail) => kind switch
    {
        RbErrorKind.Authentication =>
            "RepeaterBook didn't accept the token. Check you pasted all of it (it starts with \"rbuapp_\" and is shown only once — " +
            $"make a new one at {TokenPageUrl} if needed). ({detail})",
        RbErrorKind.Forbidden => $"RepeaterBook refused this program's access — the token may not be for SDS Studio, or SDS Studio's access was changed. ({detail})",
        RbErrorKind.RateLimited => detail,
        RbErrorKind.InvalidInput => detail,
        RbErrorKind.Network => $"Couldn't reach RepeaterBook — check your internet connection and try again. ({detail})",
        RbErrorKind.Timeout => "RepeaterBook didn't answer in time. Try again in a minute.",
        RbErrorKind.Cancelled => "Cancelled — nothing was changed.",
        RbErrorKind.Http or RbErrorKind.Parse => $"RepeaterBook sent an unexpected reply (it may be down for maintenance). {detail}",
        _ => detail,
    };

    private static Task RunOnUiThread(Action action)
    {
        if (Avalonia.Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }
        return Dispatcher.UIThread.InvokeAsync(action).GetTask();
    }

    /// <summary>Saves the last search, and the token only if Remember is on (otherwise removes any saved copy).</summary>
    public void SaveChoices()
    {
        var state = SelectedState?.Code ?? "";
        var county = County.Trim();
        _app.Settings.Update(s => s with { RepeaterBook = s.RepeaterBook with { State = state, County = county } });
        var remember = RememberToken;
        var token = Token.Trim();
        _app.Settings.UpdateSecrets(s => s with { RepeaterBookToken = remember && token.Length > 0 ? token : null });
    }

    [RelayCommand]
    public void Cancel() => _cts?.Cancel();

    private RbImportOptions Options() => new()
    {
        SystemName = string.IsNullOrWhiteSpace(SystemName) ? RbImportOptions.DefaultSystemName : SystemName.Trim(),
        Grouping = Grouping switch { 1 => RbGrouping.ByBand, 2 => RbGrouping.OneDepartment, _ => RbGrouping.ByCounty },
        DepartmentName = DepartmentName,
        UseAccessToneWhenNoOutputTone = UseAccessTone,
        ApplyLocations = ApplyLocations,
        ReachMiles = double.TryParse(ReachMiles, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m >= 0
            ? m : RbImportOptions.DefaultReachMiles,
    };

    private RbFilter Filter() => new()
    {
        Bands = Bands.Where(b => b.IsSelected).Select(b => b.Value).ToHashSet(),
        Modes = Modes.Where(m => m.IsSelected).Select(m => m.Value).ToHashSet(),
        OnAirOnly = OnAirOnly,
        Near = _near,
        RadiusMiles = _near is null ? 0 : ParseRadius() ?? 0,
    };

    private double? ParseRadius() =>
        double.TryParse(RadiusMiles, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0 ? r : null;

    [RelayCommand]
    public async Task SearchAsync()
    {
        if (IsBusy) return;
        if (!TryBuildQuery(out var query, out var near, out var problem))
        {
            Status = problem;
            StatusIsError = true;
            return;
        }
        SaveChoices();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        IsBusy = true;
        BusyText = $"Searching RepeaterBook ({query})…";
        Status = "";
        StatusIsError = false;
        try
        {
            var client = new RepeaterBookClient(_http, new RepeaterBookToken(Token), _userAgent, _backoff);
            var result = await client.SearchAsync(query, _cts.Token);
            if (!result.Success)
            {
                Status = FriendlyError(result.Error, result.Message);
                StatusIsError = true;
                return;
            }
            ShowResults(result.Value!, query.ToString() + (near is null ? "" : $" — within {RadiusMiles.Trim()} miles of ZIP {ZipCode.Trim()}"), near);
        }
        finally
        {
            IsBusy = false;
            BusyText = "";
        }
    }

    private bool TryBuildQuery(out RbQuery query, out GeoPoint? near, out string problem)
    {
        query = new RbQuery();
        near = null;
        problem = "";
        if (string.IsNullOrWhiteSpace(Token)) { problem = $"Paste your RepeaterBook token first (Get a token… opens {TokenPageUrl})."; return false; }
        switch (SearchMode)
        {
            case 2:
                var card = _app.Card;
                if (card is null) { problem = "Open an SD card first — the ZIP table comes from the card."; return false; }
                ZipTable? table;
                try { table = card.LoadZipTable(); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                { problem = $"Couldn't read the card's ZIP table: {ex.Message}"; return false; }
                if (table is null) { problem = "This card has no ZIP table (BCDx36HP/firmware/ZipTable_….dat). Search by state and county instead."; return false; }
                if (table.Find(ZipCode) is not { } entry) { problem = $"'{ZipCode.Trim()}' isn't in the scanner's ZIP table. Check the code."; return false; }
                if (RbStates.Find(entry.StateCode) is not { } zipState) { problem = $"ZIP {entry.Code} is in {entry.StateCode}, which RepeaterBook's U.S. search doesn't cover."; return false; }
                if (ParseRadius() is null) { problem = "Type a distance in miles, for example 25."; return false; }
                SelectedState = zipState;
                query = new RbQuery { State = zipState };
                near = entry.Location;
                return true;
            case 1:
                if (SelectedState is null) { problem = "Choose a state."; return false; }
                if (string.IsNullOrWhiteSpace(City)) { problem = "Type a city, for example Woodstock."; return false; }
                query = new RbQuery { State = SelectedState, City = City.Trim() };
                return true;
            default:
                if (SelectedState is null) { problem = "Choose a state."; return false; }
                if (string.IsNullOrWhiteSpace(County)) { problem = "Type a county, for example McHenry."; return false; }
                query = new RbQuery { State = SelectedState, County = County.Trim() };
                return true;
        }
    }

    /// <summary>Shows a downloaded export (public so the window can be previewed without a network).</summary>
    public void ShowResults(RbExport export, string title, GeoPoint? near = null)
    {
        _fetched = export.Repeaters;
        _near = near;
        _deselected.Clear();
        ResultsTitle = title;
        Refilter();
        var problems = export.Problems.Count > 0 ? $" {export.Problems.Count} result(s) couldn't be read." : "";
        Status = $"RepeaterBook found {export.Repeaters.Count} repeater(s); {Results.Count} match your filters, {SelectedCount} selected.{problems}";
        StatusIsError = false;
    }

    private void Refilter()
    {
        if (!HasSearched) return;
        var options = Options();
        var plans = _fetched.Select(r => RepeaterBookMapper.Plan(r, options));
        var filter = Filter();
        foreach (var row in Results) row.PropertyChanged -= RowChanged;
        Results.Clear();
        foreach (var p in RepeaterBookMapper.Filter(plans, filter))
        {
            double? dist = filter.Near is { } n && p.Repeater.HasLocation
                ? Geodesy.DistanceMiles(n, new GeoPoint(p.Repeater.Latitude!.Value, p.Repeater.Longitude!.Value)) : null;
            var row = new RbRepeaterRow(p, dist);
            if (_deselected.Contains(p.Repeater)) row.IsSelected = false;
            row.PropertyChanged += RowChanged;
            Results.Add(row);
        }
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(SelectedCount));
    }

    private void RowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(RbRepeaterRow.IsSelected) || sender is not RbRepeaterRow row) return;
        if (row.IsSelected) _deselected.Remove(row.Plan.Repeater); else _deselected.Add(row.Plan.Repeater);
        OnPropertyChanged(nameof(SelectedCount));
    }

    [RelayCommand]
    public void SelectAll() { foreach (var r in Results.Where(r => r.CanImport)) r.IsSelected = true; }

    [RelayCommand]
    public void SelectNone() { foreach (var r in Results) r.IsSelected = false; }

    /// <summary>Adds the selected repeaters to the current list (on the UI thread). Shown-but-undecodable ones are listed as skipped.</summary>
    [RelayCommand]
    public async Task ImportAsync()
    {
        if (IsBusy) return;
        var list = _app.CurrentList;
        if (list is null) { Status = ImportChirpViewModel.NoListMessage; StatusIsError = true; return; }
        var chosen = Results.Where(r => r.CanImport && r.IsSelected).Select(r => r.Plan.Repeater).ToList();
        if (chosen.Count == 0)
        {
            Status = "Nothing is selected. Click Select beside each repeater you want (or Select all).";
            StatusIsError = true;
            return;
        }
        var skipped = Results.Where(r => !r.CanImport).Select(r => r.Plan.Repeater);
        var options = Options();
        ImportReport? report = null;
        await _runOnUiThread(() => report = RepeaterBookMapper.Import(list, chosen.Concat(skipped), options));
        if (report is null) throw new InvalidOperationException("The UI-thread runner did not run the import.");
        if (report.Added > 0) _app.NotifyListEdited(this);
        Report = new ImportReportViewModel(report, "RepeaterBook", RepeaterBookAttribution.Line);
        Status = report.Added > 0
            ? $"Done — {report.Added} repeater(s) added to \"{options.SystemName}\". Review them on the Program tab, then Save to card."
            : "Nothing was added — see the report below.";
        StatusIsError = report.Added == 0;
    }
}
