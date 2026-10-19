using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpdb;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>How the Database tab finds systems.</summary>
public enum DatabaseSearchMode
{
    ByCounty = 0,
    ByLocation = 1,
    ByName = 2,
}

/// <summary>
/// The Database tab (Phase 5): browse the HomePatrol database (HPDB) on the open SD card and copy
/// systems, departments and sites into the favorites list open in the Program tab.
///
/// All file reading is done by <see cref="HpdbCatalog"/> (Core) on a background thread; state files
/// can be tens of megabytes. Async methods are started from the UI thread, so their continuations
/// (which touch bound collections) resume there. Copying uses <see cref="HpdbFavorites.CopyToFavorites(Core.Favorites.FavoritesList, IEnumerable{HpdbSelection}, HpdbCopyOptions?)"/>
/// and only changes the in-memory list — nothing is written to the card until Save in the Program tab.
/// </summary>
public partial class DatabaseViewModel : ViewModelBase
{
    public const string NoDatabaseMessage =
        "This card has no database folder (BCDx36HP/HPDB). Use Sentinel's database update once, or open a card that has it.";
    public const string NoCardMessage = "Open your scanner's SD card in the Program tab to browse its database.";
    public const string NoListMessage = "Open or create a favorites list in the Program tab first.";
    public const string NothingPickedMessage =
        "Nothing is picked yet. Use the \"Whole system\" button on a system, or the \"Pick\" button on individual departments and sites.";

    public const string AllStatesLabel = "All states (slower)";

    /// <summary>Radius used when profile.cfg gives no range.</summary>
    public const double DefaultRadiusMiles = 25;

    private readonly AppServices _app;
    private HpdbCatalog? _catalog;
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _searchCts;
    private bool _suppressAutoSearch;

    public DatabaseViewModel(AppServices app)
    {
        _app = app;
        _app.PropertyChanged += OnAppPropertyChanged;
        InitFreshness();
        UpdateListState();
        if (_app.Card is not null) LoadTask = LoadCatalogAsync(_app.Card);
        else Status = NoCardMessage;
    }

    // ---- Shared state ---------------------------------------------------------------------------

    /// <summary>The most recent catalog load (completed when idle). Tests await it.</summary>
    public Task LoadTask { get; private set; } = Task.CompletedTask;

    /// <summary>The most recent search (completed when idle). Tests await it.</summary>
    public Task SearchTask { get; private set; } = Task.CompletedTask;

    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string BusyText { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";

    /// <summary>True when a database is loaded and searches can run.</summary>
    [ObservableProperty] public partial bool HasCatalog { get; set; }

    /// <summary>Shown instead of the search panel when the card has no HPDB folder.</summary>
    [ObservableProperty] public partial bool ShowNoDatabase { get; set; }

    /// <summary>"Database dated October 1, 2026 · 2 states · 3 counties".</summary>
    [ObservableProperty] public partial string DatabaseInfo { get; set; } = "";

    [ObservableProperty] public partial bool HasList { get; set; }
    [ObservableProperty] public partial string ListInfo { get; set; } = "";

    // ---- Search inputs --------------------------------------------------------------------------

    [ObservableProperty] public partial int SearchModeIndex { get; set; }
    public DatabaseSearchMode SearchMode { get => (DatabaseSearchMode)SearchModeIndex; set => SearchModeIndex = (int)value; }

    public ObservableCollection<DatabaseChoice> States { get; } = new();
    public ObservableCollection<DatabaseChoice> Counties { get; } = new();
    /// <summary>States for the location and name searches, with "All states" first.</summary>
    public ObservableCollection<DatabaseChoice> StateFilters { get; } = new();

    [ObservableProperty] public partial DatabaseChoice? SelectedState { get; set; }
    [ObservableProperty] public partial DatabaseChoice? SelectedCounty { get; set; }
    [ObservableProperty] public partial bool IncludeStatewide { get; set; } = true;

    [ObservableProperty] public partial string Latitude { get; set; } = "";
    [ObservableProperty] public partial string Longitude { get; set; } = "";
    [ObservableProperty] public partial string RadiusMiles { get; set; } = DefaultRadiusMiles.ToString(CultureInfo.InvariantCulture);
    [ObservableProperty] public partial DatabaseChoice? LocationStateFilter { get; set; }
    /// <summary>Where the default location came from ("Scanner's saved location (profile.cfg)") or empty.</summary>
    [ObservableProperty] public partial string LocationSource { get; set; } = "";
    private GeoPoint? _profileLocation;
    private double? _profileRange;

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial DatabaseChoice? NameStateFilter { get; set; }

    // ---- Results, details, copy -----------------------------------------------------------------

    [ObservableProperty] public partial ObservableCollection<DatabaseSystemViewModel> Results { get; set; } = new();
    [ObservableProperty] public partial string ResultsInfo { get; set; } = "Results appear here after a search.";
    [ObservableProperty] public partial DatabaseNodeViewModel? SelectedNode { get; set; }
    [ObservableProperty] public partial string DetailsTitle { get; set; } = "Select a system, department or site to see its channels.";
    public ObservableCollection<DatabaseChannelRow> DetailRows { get; } = new();

    [ObservableProperty] public partial string PickedInfo { get; set; } = "Nothing picked.";
    [ObservableProperty] public partial bool MergeIntoExisting { get; set; }
    public ObservableCollection<string> CopyReport { get; } = new();

    public string CopyNote =>
        "Copies are taken from the database as of its date. Nothing is written to the card until you click " +
        "\"Save to card\" in the Program tab.";

    // ---- Card / list changes --------------------------------------------------------------------

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppServices.Card):
                _zipTable = null;
                _zipTableLoaded = false;
                LoadTask = LoadCatalogAsync(_app.Card);
                break;
            case nameof(AppServices.CurrentList) or nameof(AppServices.CurrentEntry):
                UpdateListState();
                break;
        }
    }

    private void UpdateListState()
    {
        HasList = _app.CurrentList is not null;
        ListInfo = _app.CurrentList is null
            ? NoListMessage
            : $"Adds to: {_app.CurrentEntry?.UserName ?? "the open favorites list"}";
    }

    private async Task LoadCatalogAsync(SdCard? card)
    {
        _loadCts?.Cancel();
        _searchCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        ClearCatalog();

        if (card is null) { Status = NoCardMessage; return; }
        if (!card.HasHpdb)
        {
            ShowNoDatabase = true;
            Status = NoDatabaseMessage;
            return;
        }

        IsBusy = true;
        BusyText = "Reading the database index (hpdb.cfg)…";
        try
        {
            var (catalog, profile, profileError) = await Task.Run(() =>
            {
                var c = card.OpenHpdb(cts.Token);
                Core.Settings.ProfileConfig? p = null;
                string? error = null;
                // The location defaults are a convenience; a bad profile.cfg must not block browsing,
                // but the problem is still reported in the status line.
                try { p = card.LoadProfile(); }
                catch (Exception ex) { error = ex.Message; }
                return (c, p, error);
            }, cts.Token);
            if (cts.IsCancellationRequested) return;

            _catalog = catalog;
            FillChoices(catalog);
            ApplyProfileLocation(profile);
            HasCatalog = true;
            var date = catalog.DateModified is { } d
                ? d.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)
                : catalog.DateModifiedText ?? "unknown date";
            DatabaseInfo = $"Database dated {date} · {DatabaseNodeViewModel.Plural(catalog.SelectableStates.Count(), "state", "states")} · " +
                           DatabaseNodeViewModel.Plural(catalog.Counties.Count, "county", "counties");
            Status = profileError is null
                ? "Database loaded. Choose how to search, then click Search."
                : $"Database loaded. (The scanner's saved location could not be read from profile.cfg: {profileError})";
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // A newer card replaced this one.
        }
        catch (Exception ex)
        {
            Status = $"Could not read this card's database: {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_loadCts, cts)) IsBusy = false;
        }
    }

    private void ClearCatalog()
    {
        _catalog = null;
        HasCatalog = false;
        ShowNoDatabase = false;
        DatabaseInfo = "";
        _suppressAutoSearch = true;
        States.Clear(); Counties.Clear(); StateFilters.Clear();
        SelectedState = null; SelectedCounty = null; LocationStateFilter = null; NameStateFilter = null;
        _suppressAutoSearch = false;
        Results = new();
        ResultsInfo = "Results appear here after a search.";
        SelectedNode = null;
        CopyReport.Clear();
        UpdatePicked();
    }

    private void FillChoices(HpdbCatalog catalog)
    {
        _suppressAutoSearch = true;
        var all = new DatabaseChoice(null, AllStatesLabel);
        StateFilters.Add(all);
        foreach (var s in catalog.SelectableStates.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            var choice = new DatabaseChoice(s.Id, s.ToString());
            States.Add(choice);
            StateFilters.Add(choice);
        }
        LocationStateFilter = all;
        NameStateFilter = all;
        SelectedState = States.FirstOrDefault();
        _suppressAutoSearch = false;
    }

    private void ApplyProfileLocation(Core.Settings.ProfileConfig? profile)
    {
        _profileLocation = null;
        _profileRange = null;
        LocationSource = "";
        if (profile?.CurrentLocation is { } loc && GeoPoint.TryParse(loc.Latitude, loc.Longitude, out var p) && !p.IsUnset)
        {
            _profileLocation = p;
            if (double.TryParse(loc.RangeMiles, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0) _profileRange = r;
            LocationSource = "Filled in from the scanner's saved location (profile.cfg).";
            UseScannerLocation();
        }
    }

    /// <summary>The ZIP / postal code typed into the Location search.</summary>
    [ObservableProperty] public partial string ZipCode { get; set; } = "";

    private ZipTable? _zipTable;
    private bool _zipTableLoaded;

    /// <summary>
    /// Fills latitude/longitude from the scanner's own ZIP table on the open card (the table the radio
    /// itself uses when you enter a ZIP code) and narrows "Search in" to the code's state.
    /// </summary>
    [RelayCommand]
    private void UseZipCode()
    {
        if (_app.Card is not { } card)
        {
            Status = "Open an SD card first — the ZIP table comes from the card.";
            return;
        }
        if (!_zipTableLoaded)
        {
            _zipTableLoaded = true;
            try { _zipTable = card.LoadZipTable(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Status = $"Couldn't read the card's ZIP table: {ex.Message}";
                return;
            }
        }
        if (_zipTable is null)
        {
            Status = "This card has no ZIP table (BCDx36HP/firmware/ZipTable_….dat). Type a latitude and longitude instead.";
            return;
        }
        if (_zipTable.Find(ZipCode) is not { } entry)
        {
            Status = $"'{ZipCode.Trim()}' isn't in the scanner's ZIP table. Check the code, or type a latitude and longitude.";
            return;
        }
        Latitude = entry.Location.Latitude.ToString("0.000000", CultureInfo.InvariantCulture);
        Longitude = entry.Location.Longitude.ToString("0.000000", CultureInfo.InvariantCulture);
        if (_catalog?.FindState(entry.StateCode) is { } state && StateFilters.FirstOrDefault(f => f.Id == state.Id) is { } filter)
            LocationStateFilter = filter;
        LocationSource = $"ZIP {entry.Code} ({entry.StateCode}) — center point from the scanner's ZIP table.";
        Status = "";
    }

    /// <summary>Puts the scanner's saved location (profile.cfg) back into the latitude/longitude/radius boxes.</summary>
    [RelayCommand]
    private void UseScannerLocation()
    {
        if (_profileLocation is not { } p)
        {
            Status = "This card's profile.cfg has no saved location. Type a latitude and longitude instead.";
            return;
        }
        Latitude = p.Latitude.ToString("0.000000", CultureInfo.InvariantCulture);
        Longitude = p.Longitude.ToString("0.000000", CultureInfo.InvariantCulture);
        RadiusMiles = (_profileRange ?? DefaultRadiusMiles).ToString("0.0", CultureInfo.InvariantCulture);
    }

    partial void OnSelectedStateChanged(DatabaseChoice? value)
    {
        var suppress = _suppressAutoSearch;
        _suppressAutoSearch = true;
        Counties.Clear();
        if (value?.Id is int id && _catalog is not null)
        {
            Counties.Add(new DatabaseChoice(null, "Whole state (every system)"));
            foreach (var c in _catalog.CountiesIn(id).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
                Counties.Add(new DatabaseChoice(c.Id, c.Name));
        }
        SelectedCounty = Counties.FirstOrDefault();
        _suppressAutoSearch = suppress;
    }

    // County picks and the statewide toggle re-run the county search straight away.
    partial void OnSelectedCountyChanged(DatabaseChoice? value) => AutoSearch();
    partial void OnIncludeStatewideChanged(bool value) => AutoSearch();

    private void AutoSearch()
    {
        if (_suppressAutoSearch || !HasCatalog || SearchMode != DatabaseSearchMode.ByCounty || SelectedCounty is null) return;
        SearchTask = RunSearchAsync();
    }

    // ---- Search ---------------------------------------------------------------------------------

    [RelayCommand]
    private Task Search() => SearchTask = RunSearchAsync();

    private async Task RunSearchAsync()
    {
        if (_catalog is not { } catalog)
        {
            Status = _app.Card is null ? NoCardMessage : ShowNoDatabase ? NoDatabaseMessage : "The database is still loading.";
            return;
        }

        Func<CancellationToken, IReadOnlyList<HpdbMatch>> query;
        string what;
        switch (SearchMode)
        {
            case DatabaseSearchMode.ByCounty:
                if (SelectedState?.Id is not int stateId) { Status = "Pick a state first."; return; }
                if (SelectedCounty?.Id is int countyId)
                {
                    var statewide = IncludeStatewide;
                    query = ct => catalog.SystemsInCounty(countyId, statewide, ct).Select(Whole).ToList();
                    what = statewide ? $"in {SelectedCounty.Label} (with statewide systems)" : $"in {SelectedCounty.Label}";
                }
                else
                {
                    query = ct => catalog.SystemsInState(stateId, ct).Select(Whole).ToList();
                    what = $"in all of {SelectedState.Label}";
                }
                break;

            case DatabaseSearchMode.ByLocation:
                if (!GeoPoint.TryParse(Latitude.Trim(), Longitude.Trim(), out var center) || center.IsUnset)
                {
                    Status = "Type a latitude (-90 to 90) and longitude (-180 to 180) in decimal degrees, for example 42.3148 and -88.4481.";
                    return;
                }
                if (!double.TryParse(RadiusMiles.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var radius) || radius < 0)
                {
                    Status = "Type a radius in miles (0 or more), for example 25.";
                    return;
                }
                var nearStates = FilterStates(LocationStateFilter);
                query = ct => catalog.FindNear(center, radius, nearStates, ct);
                what = string.Create(CultureInfo.InvariantCulture, $"within {radius:0.#} miles of {center.Latitude:0.####}, {center.Longitude:0.####}");
                break;

            default:
                var text = SearchText.Trim();
                if (text.Length == 0) { Status = "Type part of a system, department or site name."; return; }
                var nameStates = FilterStates(NameStateFilter);
                query = ct => catalog.SearchByName(text, nameStates, ct);
                what = $"with names containing \"{text}\"";
                break;
        }

        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        IsBusy = true;
        BusyText = "Searching the database… (the first search in a state reads its file, which can take a few seconds)";
        try
        {
            var results = await Task.Run(() => query(cts.Token).Select(m => new DatabaseSystemViewModel(m)).ToList(), cts.Token);
            if (cts.IsCancellationRequested) return;
            foreach (var r in results) r.PickChanged += UpdatePicked;
            if (results.Count > 0) results[0].IsExpanded = true;
            Results = new ObservableCollection<DatabaseSystemViewModel>(results);
            SelectedNode = null;
            ResultsInfo = results.Count == 0
                ? $"No systems {what}."
                : $"{DatabaseNodeViewModel.Plural(results.Count, "system", "systems")} {what}.";
            Status = results.Count == 0
                ? "Nothing matched. Try a bigger radius, another state, or part of a name."
                : "Pick whole systems or individual departments/sites, then click \"Add to favorites list\".";
            UpdatePicked();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Superseded by a newer search or card.
        }
        catch (Exception ex)
        {
            Status = $"Search failed: {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts)) IsBusy = false;
        }
    }

    private static HpdbMatch Whole(HpdbSystem s) => new(s, Array.Empty<Core.Favorites.HpdNode>(), null);

    private List<int> FilterStates(DatabaseChoice? filter) =>
        filter?.Id is int id ? new List<int> { id } : _catalog?.StateIds.ToList() ?? new List<int>();

    // ---- Picking --------------------------------------------------------------------------------

    /// <summary>Picks exactly what the search found: whole systems for whole matches, else the matching parts.</summary>
    [RelayCommand]
    private void PickMatches()
    {
        foreach (var r in Results)
        {
            if (r.Match.IsWholeSystem) r.IsPicked = true;
            else foreach (var i in r.Items) i.IsPicked = i.IsMatch;
        }
    }

    [RelayCommand]
    private void ClearPicks()
    {
        foreach (var r in Results)
        {
            r.IsPicked = false;
            foreach (var i in r.Items) i.IsPicked = false;
        }
    }

    public IReadOnlyList<HpdbSelection> PickedSelections() =>
        Results.Select(r => r.ToSelection()).OfType<HpdbSelection>().ToList();

    private void UpdatePicked()
    {
        var whole = Results.Count(r => r.IsPicked);
        var parts = Results.Sum(r => r.IsPicked ? 0 : r.Items.Count(i => i.IsPicked));
        PickedInfo = whole == 0 && parts == 0
            ? "Nothing picked."
            : $"Picked: {DatabaseNodeViewModel.Plural(whole, "whole system", "whole systems")}, " +
              DatabaseNodeViewModel.Plural(parts, "department/site", "departments/sites");
    }

    // ---- Details --------------------------------------------------------------------------------

    partial void OnSelectedNodeChanged(DatabaseNodeViewModel? value)
    {
        DetailRows.Clear();
        if (value is null)
        {
            DetailsTitle = "Select a system, department or site to see its channels.";
            return;
        }
        foreach (var row in value.DetailRows()) DetailRows.Add(row);
        DetailsTitle = value switch
        {
            DatabaseSystemViewModel s => $"{s.Name} — {s.TypeText} · {s.CountsText}",
            DatabaseItemViewModel i => $"{i.Parent.Name} / {i.Name} — {i.KindText} · {i.CountsText}",
            _ => value.Name,
        };
    }

    // ---- Copy -----------------------------------------------------------------------------------

    /// <summary>Copies everything picked into the favorites list open in the Program tab.</summary>
    [RelayCommand]
    private void AddToFavorites()
    {
        CopyReport.Clear();
        if (_app.CurrentList is not { } list)
        {
            Status = NoListMessage;
            return;
        }
        var selections = PickedSelections();
        if (selections.Count == 0)
        {
            Status = NothingPickedMessage;
            return;
        }

        HpdbCopyResult result;
        try
        {
            result = HpdbFavorites.CopyToFavorites(list, selections, new HpdbCopyOptions { MergeIntoExistingSystem = MergeIntoExisting });
        }
        catch (Exception ex)
        {
            Status = $"Copy failed: {ex.Message}";
            return;
        }

        foreach (var s in result.AddedSystems) CopyReport.Add($"Added: {s.Name}");
        foreach (var s in result.MergedSystems) CopyReport.Add($"Merged into existing: {s.Name}");
        foreach (var s in result.Skipped) CopyReport.Add($"Skipped: {s}");

        var changed = result.AddedSystems.Count + result.MergedSystems.Count;
        Status = changed == 0
            ? "Nothing new was added — everything picked is already in the list."
            : $"{DatabaseNodeViewModel.Plural(result.AddedSystems.Count, "system", "systems")} added, " +
              $"{result.MergedSystems.Count} merged, {result.Skipped.Count} skipped. " +
              "The list is now unsaved — click \"Save to card\" in the Program tab to write it.";
        if (changed > 0)
        {
            ClearPicks();
            _app.NotifyListEdited(this);
        }
    }
}
