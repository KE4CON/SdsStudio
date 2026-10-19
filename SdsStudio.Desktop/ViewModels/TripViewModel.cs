using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpdb;
using SdsStudio.Core.Trip;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One entry in the route: a single stop (ZIP, lat,lon or a map click) or an imported GPX track.</summary>
public sealed partial class TripStopViewModel : ObservableObject
{
    public TripStopViewModel(string label, string detail, IReadOnlyList<GeoPoint> points, bool isTrack)
    {
        Label = label;
        Detail = detail;
        Points = points;
        IsTrack = isTrack;
    }

    public string Label { get; }
    public string Detail { get; }
    public IReadOnlyList<GeoPoint> Points { get; }
    public bool IsTrack { get; }
    [ObservableProperty] public partial int Number { get; set; }
}

/// <summary>A heading row in the results: one state leg of the route.</summary>
public sealed class TripGroupRow(TripGroup group)
{
    public TripGroup Group { get; } = group;
    public string Title => Group.Label;
    public string MilesText => TripResultRow.Miles(Group.StartMile, Group.EndMile);
    public string CountText => DatabaseNodeViewModel.Plural(Group.Hits.Count, "system", "systems");
}

/// <summary>One system found along the route, with its pick toggle.</summary>
public sealed partial class TripResultRow : ObservableObject
{
    public TripResultRow(TripHit hit) => Hit = hit;

    public TripHit Hit { get; }
    public string Name => Hit.Name;
    public string MilesText => Miles(Hit.FirstMile, Hit.LastMile);
    public string Detail => string.Create(CultureInfo.InvariantCulture,
        $"{(Hit.System.IsTrunked ? Hit.System.SystemType : "Conventional")} · {Hit.Items.Count} in reach");

    public string ToolTip =>
        $"{DatabaseNodeViewModel.Plural(Hit.Items.Count, "department/site", "departments/sites")} reach the corridor: " +
        string.Join(", ", Hit.Items.Take(8).Select(i => i.Name)) + (Hit.Items.Count > 8 ? ", …" : "") +
        string.Create(CultureInfo.InvariantCulture, $". Closest: {Hit.NearestMiles:0.0} mi from the route.");

    [ObservableProperty] public partial bool IsPicked { get; set; }

    public event Action? PickChanged;
    partial void OnIsPickedChanged(bool value) => PickChanged?.Invoke();

    /// <summary>"mile 0–35" (whole miles; a single mile shows as "mile 12").</summary>
    public static string Miles(double first, double last)
    {
        var a = Math.Floor(first);
        var b = Math.Ceiling(last);
        return a >= b
            ? string.Create(CultureInfo.InvariantCulture, $"mile {a:0}")
            : string.Create(CultureInfo.InvariantCulture, $"mile {a:0}–{b:0}");
    }
}

/// <summary>
/// The Map tab's Trip panel: build a route (typed stops, map clicks, or a GPX file), find every
/// HomePatrol database system whose coverage reaches a corridor around it (<see cref="TripPlanner"/>,
/// Core), list them in the order you will reach them, and write the picked ones to a NEW favorites
/// list on the card with location control on (<see cref="TravelList"/>, Core). File reading and the
/// search run on a background thread; this view-model only arranges the results.
/// </summary>
public partial class TripViewModel : ViewModelBase
{
    public const uint RouteColor = 0xFF7B2CBF;
    public const string NoCardMessage = "Open your scanner's SD card in the Program tab first — the trip planner reads its database and ZIP table.";
    public const string NoDatabaseMessage = "This card has no database folder (BCDx36HP/HPDB), so there is nothing to search.";
    public const string NeedStopsMessage = "Add at least two stops (or import a GPX track) to make a route.";
    public const string NothingPickedMessage = "Nothing is picked. Use Pick on the systems you want, or Pick all.";

    private readonly AppServices _app;
    private HpdbCatalog? _catalog;
    private ZipTable? _zipTable;
    private bool _zipTableLoaded;
    private CancellationTokenSource? _findCts;
    private TripPlan? _plan;

    public TripViewModel(AppServices app)
    {
        _app = app;
        _app.PropertyChanged += OnAppPropertyChanged;
        Stops.CollectionChanged += (_, _) => OnRouteChanged();
    }

    /// <summary>Asks the user for the travel list's name (the view shows a dialog); null = cancelled. Unset (tests): the default name is used.</summary>
    public Func<string, Task<string?>>? AskListName { get; set; }

    /// <summary>Asks the map to zoom to a box.</summary>
    public event EventHandler<GeoRect>? FitRequested;

    /// <summary>The most recent search (completed when idle). Tests await it.</summary>
    public Task FindTask { get; private set; } = Task.CompletedTask;

    public ObservableCollection<TripStopViewModel> Stops { get; } = new();

    /// <summary>Results: <see cref="TripGroupRow"/> headings followed by their <see cref="TripResultRow"/>s.</summary>
    public ObservableCollection<object> Rows { get; } = new();

    [ObservableProperty] public partial string NewStopText { get; set; } = "";
    [ObservableProperty] public partial string CorridorText { get; set; } = TripPlanOptions.DefaultCorridorMiles.ToString(CultureInfo.InvariantCulture);
    [ObservableProperty] public partial bool IsDrawing { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string Status { get; set; } = "Type ZIP codes or lat,lon stops, or click \"Click map to add stops\", then Find systems along the route.";
    [ObservableProperty] public partial string RouteInfo { get; set; } = "No route yet.";
    [ObservableProperty] public partial string ResultsInfo { get; set; } = "";
    [ObservableProperty] public partial string PickedInfo { get; set; } = "Nothing picked.";
    [ObservableProperty] public partial bool HasResults { get; set; }
    [ObservableProperty] public partial bool HasStops { get; set; }
    [ObservableProperty] public partial object? SelectedRow { get; set; }
    [ObservableProperty] public partial IReadOnlyList<MapRoute> Routes { get; set; } = Array.Empty<MapRoute>();
    [ObservableProperty] public partial IReadOnlyList<MapFeature> Features { get; set; } = Array.Empty<MapFeature>();
    [ObservableProperty] public partial object? SelectedKey { get; set; }

    /// <summary>The last search, for tests and the CLI-equivalent summary.</summary>
    public TripPlan? Plan => _plan;

    public IReadOnlyList<GeoPoint> RoutePoints => Stops.SelectMany(s => s.Points).ToList();

    public string LocationNote =>
        "The travel list has location control on, so the scanner only scans what is near it. That needs a GPS " +
        "receiver connected to the scanner, or you setting your location or ZIP code on the scanner as you go.";

    // ---- Card changes -----------------------------------------------------------------------------

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppServices.Card)) return;
        _findCts?.Cancel();
        _catalog = null;
        _zipTable = null;
        _zipTableLoaded = false;
        ClearResults();
    }

    private ZipTable? Zips(out string? error)
    {
        error = null;
        if (!_zipTableLoaded && _app.Card is { } card)
        {
            _zipTableLoaded = true;
            try { _zipTable = card.LoadZipTable(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                error = $"Couldn't read the card's ZIP table: {ex.Message}";
                System.Diagnostics.Trace.WriteLine("Trip: " + error);
            }
        }
        return _zipTable;
    }

    // ---- Route entry ------------------------------------------------------------------------------

    /// <summary>Adds the typed stop (a ZIP / postal code, or lat,lon). Several can be typed at once, comma-separated.</summary>
    [RelayCommand]
    private void AddStop()
    {
        var text = NewStopText.Trim();
        if (text.Length == 0) { Status = "Type a ZIP code (60098) or a latitude,longitude (42.3148,-88.4481)."; return; }
        var zips = Zips(out var zipError);
        var added = 0;
        foreach (var part in TripStops.SplitList(text))
        {
            if (TripStops.TryParse(part, zips, out var error) is not { } stop)
            {
                Status = zipError ?? error ?? "";
                if (added > 0) NewStopText = "";
                return;
            }
            Stops.Add(new TripStopViewModel(stop.Label, stop.IsPostalCode ? TripStop.FormatPoint(stop.Point) : "Position", new[] { stop.Point }, isTrack: false));
            added++;
        }
        NewStopText = "";
        Status = added == 1 ? $"Added {Stops[^1].Label}." : $"Added {added} stops.";
        FitRoute();
    }

    /// <summary>A map click while <see cref="IsDrawing"/>: adds the clicked point as the next stop.</summary>
    public void AddPoint(GeoPoint point)
    {
        var stop = TripStop.FromPoint(point);
        Stops.Add(new TripStopViewModel(stop.Label, "Clicked on the map", new[] { point }, isTrack: false));
        Status = $"Added stop {Stops.Count} at {stop.Label}. Keep clicking to add more, or click the button again to finish.";
    }

    /// <summary>Adds a GPX file's track (or route, or waypoints) as one entry in the route.</summary>
    public void ImportGpx(string path)
    {
        GpxData gpx;
        try { gpx = GpxReader.Load(path); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Status = $"Couldn't read {Path.GetFileName(path)}: {ex.Message}";
            return;
        }
        var points = TripRoute.Simplify(gpx.BestPath, TripRoute.GpxSimplifyMiles);
        if (points.Count == 0) { Status = $"{Path.GetFileName(path)} has no track, route or waypoints."; return; }
        var miles = TripRoute.LengthMiles(points);
        var name = gpx.Name ?? Path.GetFileNameWithoutExtension(path);
        Stops.Add(new TripStopViewModel($"GPX: {name}",
            string.Create(CultureInfo.InvariantCulture, $"{points.Count} points · {miles:0.0} mi"), points, isTrack: true));
        Status = string.Create(CultureInfo.InvariantCulture, $"Imported {name}: {miles:0.0} miles.");
        FitRoute();
    }

    [RelayCommand]
    private void RemoveStop(TripStopViewModel? stop)
    {
        if (stop is not null) Stops.Remove(stop);
    }

    [RelayCommand]
    private void MoveStopUp(TripStopViewModel? stop)
    {
        var i = stop is null ? -1 : Stops.IndexOf(stop);
        if (i > 0) Stops.Move(i, i - 1);
    }

    [RelayCommand]
    private void ClearRoute()
    {
        Stops.Clear();
        IsDrawing = false;
        ClearResults();
        Status = "Route cleared.";
    }

    [RelayCommand]
    private void ToggleDrawing()
    {
        IsDrawing = !IsDrawing;
        Status = IsDrawing
            ? "Click the map to add stops, in the order you'll drive them. Click the button again when you're done."
            : $"{DatabaseNodeViewModel.Plural(Stops.Count, "stop", "stops")} on the route.";
    }

    [RelayCommand]
    private void FitRoute()
    {
        var pts = RoutePoints;
        if (pts.Count == 0) return;
        var box = TripRoute.Bounds(pts);
        // Pad by the corridor so the band isn't cut off at the edges.
        var pad = Math.Max(TryCorridor(out var c) ? c : TripPlanOptions.DefaultCorridorMiles, 2);
        var n = Geodesy.Destination(new GeoPoint(box.North, box.West), 0, pad);
        var s = Geodesy.Destination(new GeoPoint(box.South, box.West), 180, pad);
        var w = Geodesy.Destination(new GeoPoint((box.North + box.South) / 2, box.West), 270, pad);
        var e = Geodesy.Destination(new GeoPoint((box.North + box.South) / 2, box.East), 90, pad);
        FitRequested?.Invoke(this, new GeoRect(n.Latitude, w.Longitude, s.Latitude, e.Longitude));
    }

    private bool TryCorridor(out double miles) =>
        (double.TryParse(CorridorText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out miles) ||
         double.TryParse(CorridorText.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out miles)) && miles >= 0;

    partial void OnCorridorTextChanged(string value) => RebuildRoute();

    private void OnRouteChanged()
    {
        for (var i = 0; i < Stops.Count; i++) Stops[i].Number = i + 1;
        HasStops = Stops.Count > 0;
        // Results belong to the route they were found for.
        if (_plan is not null) ClearResults();
        RebuildRoute();
        var pts = RoutePoints;
        RouteInfo = pts.Count switch
        {
            0 => "No route yet.",
            1 => "One stop — add another to make a route.",
            _ => string.Create(CultureInfo.InvariantCulture,
                $"{DatabaseNodeViewModel.Plural(Stops.Count, "entry", "entries")} · {TripRoute.LengthMiles(pts):0.0} miles (straight lines between the points)"),
        };
    }

    private void RebuildRoute()
    {
        var pts = RoutePoints;
        if (pts.Count == 0) { Routes = Array.Empty<MapRoute>(); return; }
        var corridor = TryCorridor(out var c) ? c : 0;
        var stopMarkers = Stops.Select(s => s.Points[0]).ToList(); // a GPX track is marked at its start
        Routes = new[] { new MapRoute(pts, corridor, stopMarkers, RouteColor) };
    }

    // ---- Search -----------------------------------------------------------------------------------

    [RelayCommand]
    private Task Find() => FindTask = FindCoreAsync();

    private async Task FindCoreAsync()
    {
        if (_app.Card is not { } card) { Status = NoCardMessage; return; }
        if (!card.HasHpdb) { Status = NoDatabaseMessage; return; }
        var route = RoutePoints;
        if (route.Count < 2) { Status = NeedStopsMessage; return; }
        if (!TryCorridor(out var corridor)) { Status = "Type the corridor width in miles (0 or more), for example 10."; return; }

        _findCts?.Cancel();
        var cts = _findCts = new CancellationTokenSource();
        IsBusy = true;
        IsDrawing = false;
        Status = "Searching the database along the route… (each state's file is read the first time, which can take a few seconds)";
        var zips = Zips(out var zipError);
        try
        {
            var catalog = _catalog;
            var plan = await Task.Run(() =>
            {
                catalog ??= card.OpenHpdb(cts.Token);
                return TripPlanner.Plan(catalog, route, new TripPlanOptions { CorridorMiles = corridor },
                    zips is null ? null : new ZipStateIndex(zips), cts.Token);
            }, cts.Token);
            if (cts.IsCancellationRequested) return;
            _catalog = catalog;
            ShowPlan(plan);
            Status = plan.Hits.Count == 0
                ? "Nothing found along the route. Try a wider corridor."
                : "Pick the systems you want (or Pick all), then click \"Create travel list…\"."
                  + (zipError is not null ? $" ({zipError})" : plan.UsedZipTable ? "" : " (This card has no ZIP table, so every state's file was searched.)");
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Superseded by a newer search or another card.
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            Status = $"Search failed: {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_findCts, cts)) IsBusy = false;
        }
    }

    private void ShowPlan(TripPlan plan)
    {
        _plan = plan;
        Rows.Clear();
        foreach (var g in plan.Groups())
        {
            Rows.Add(new TripGroupRow(g));
            foreach (var h in g.Hits)
            {
                var row = new TripResultRow(h);
                row.PickChanged += UpdatePicked;
                Rows.Add(row);
            }
        }
        HasResults = plan.Hits.Count > 0;
        var states = plan.Legs.Count > 0
            ? string.Join(" → ", plan.Legs.Select(l => l.State?.ShortName is { Length: > 0 } sn ? sn : l.StateCode))
            : DatabaseNodeViewModel.Plural(plan.SearchedStates.Count, "state", "states");
        ResultsInfo = string.Create(CultureInfo.InvariantCulture,
            $"{DatabaseNodeViewModel.Plural(plan.Hits.Count, "system", "systems")} within {plan.CorridorMiles:0.#} mi of the route · {plan.LengthMiles:0.0} miles · {states}");
        SelectedRow = null;
        UpdatePicked();
    }

    private void ClearResults()
    {
        _plan = null;
        Rows.Clear();
        HasResults = false;
        ResultsInfo = "";
        SelectedRow = null;
        Features = Array.Empty<MapFeature>();
        UpdatePicked();
    }

    // ---- Picking and the map ----------------------------------------------------------------------

    public IEnumerable<TripResultRow> ResultRows => Rows.OfType<TripResultRow>();

    [RelayCommand]
    private void PickAll() { foreach (var r in ResultRows) r.IsPicked = true; }

    [RelayCommand]
    private void PickNone() { foreach (var r in ResultRows) r.IsPicked = false; }

    private void UpdatePicked()
    {
        var picked = ResultRows.Count(r => r.IsPicked);
        PickedInfo = picked == 0 ? "Nothing picked." : $"Picked: {DatabaseNodeViewModel.Plural(picked, "system", "systems")}";
    }

    partial void OnSelectedRowChanged(object? value)
    {
        if (value is not TripResultRow row) { Features = Array.Empty<MapFeature>(); SelectedKey = null; return; }
        // Show the selected system's departments/sites that reach the corridor, with their coverage.
        var features = new List<MapFeature>();
        var one = new FavoritesList();
        one.Items.Add(row.Hit.System.Node);
        var inReach = row.Hit.Items.Select(i => i.Node).ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var loc in NodeLocation.All(one))
        {
            if (!inReach.Contains(loc.Node) || !loc.HasLocation) continue;
            var color = loc.IsSite ? MapViewModel.SiteColor : loc.System is ConventionalSystem ? MapViewModel.ConventionalDepartmentColor : MapViewModel.TrunkDepartmentColor;
            features.Add(new MapFeature(loc.Node, loc.Name, loc.Center, loc.IsRectangles ? 0 : loc.RangeMiles, loc.Rectangles, color));
        }
        Features = features;
        SelectedKey = null;
        Status = $"{row.Name}: {row.MilesText}. Its departments and sites in reach are drawn on the map.";
    }

    // ---- Travel list ------------------------------------------------------------------------------

    public string DefaultListName()
    {
        var first = Stops.FirstOrDefault();
        var last = Stops.Count > 1 ? Stops[^1] : null;
        static string Short(TripStopViewModel s) => s.IsTrack ? s.Label.Replace("GPX: ", "") : s.Label.Split(' ')[0];
        return first is null || last is null ? "Trip" : TravelList.DefaultName(Short(first), Short(last));
    }

    [RelayCommand]
    private async Task CreateTravelList()
    {
        if (_app.Card is not { } card) { Status = NoCardMessage; return; }
        var picks = ResultRows.Where(r => r.IsPicked).Select(r => r.Hit.ToSelection()).ToList();
        if (_plan is null) { Status = "Click \"Find systems along the route\" first."; return; }
        if (picks.Count == 0) { Status = NothingPickedMessage; return; }

        var name = AskListName is null ? DefaultListName() : await AskListName(DefaultListName());
        if (name is null) { Status = "Travel list not created."; return; }
        if (TravelList.CheckName(name) is { } problem) { Status = problem; return; }

        IsBusy = true;
        try
        {
            var result = await Task.Run(() => TravelList.Create(card, name, picks));
            _app.NotifyListCreatedOnCard(result.Entry);
            Status = $"Created \"{result.Entry.UserName}\" ({result.Entry.FileName}) with " +
                     $"{DatabaseNodeViewModel.Plural(result.Copy.AddedSystems.Count, "system", "systems")}, location control on. " +
                     (card.LastBackupPath is { } backup ? $"Backup: {SdCard.BackupFolderName}/{Path.GetFileName(backup)}. " : "") +
                     "On the scanner, location-based scanning needs GPS, or set your location or ZIP code as you travel.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            Status = $"Travel list not created: {ex.Message}";
        }
        finally { IsBusy = false; }
    }
}
