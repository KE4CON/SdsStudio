using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Services.Maps;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One site or department in the map's side list.</summary>
public partial class MapItemViewModel : ObservableObject
{
    public MapItemViewModel(NodeLocation location) => Location = location;

    public NodeLocation Location { get; }
    public string Name => Location.Name;
    public string SystemName => Location.System.Name;
    public string Kind => Location.KindLabel;
    public bool HasLocation => Location.HasLocation;

    public string LocationText
    {
        get
        {
            if (Location.Center is { } c)
                return string.Create(CultureInfo.InvariantCulture,
                    $"{c.Latitude:F4}, {c.Longitude:F4} · {Location.RangeMiles:0.0} mi");
            var rects = Location.Rectangles.Count;
            return rects > 0 ? $"{rects} rectangle{(rects == 1 ? "" : "s")}" : "No location set";
        }
    }

    /// <summary>Re-read the node's columns after an edit.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(HasLocation));
        OnPropertyChanged(nameof(LocationText));
    }
}

/// <summary>
/// The map view: every site and department in one favorites list, drawn with range circles and
/// rectangles. Selecting an item and picking a point writes its Latitude/Longitude columns; dragging
/// the selected circle's edge (or typing a range) writes its Range column. Edits are made in place
/// on the list's records (no line is rebuilt). <see cref="Changed"/> tells the host to mark the list
/// dirty — this view-model never saves.
/// </summary>
public partial class MapViewModel : ViewModelBase
{
    // Colors (ARGB) per kind, readable on OSM's light basemap.
    public const uint SiteColor = 0xFF1F5FBF;
    public const uint ConventionalDepartmentColor = 0xFFC0392B;
    public const uint TrunkDepartmentColor = 0xFF1E8449;

    private FavoritesList? _list;

    public const int SitesPanel = 0, TripPanel = 1;

    public MapViewModel(ITileSource? tileSource = null, TripViewModel? trip = null)
    {
        TileSource = tileSource;
        Trip = trip;
        if (trip is not null)
        {
            trip.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(TripViewModel.Features) or nameof(TripViewModel.Routes) && IsTripMode) RebuildFeatures();
                if (e.PropertyName == nameof(TripViewModel.IsDrawing)) UpdateMapPicking();
            };
            trip.FitRequested += (_, box) => { if (IsTripMode) FitRequested?.Invoke(this, box); };
        }
    }

    /// <summary>The Trip panel (null when the host has no card services, e.g. the map preview).</summary>
    public TripViewModel? Trip { get; }

    public bool HasTrip => Trip is not null;

    /// <summary>Which side panel is showing: <see cref="SitesPanel"/> or <see cref="TripPanel"/>.</summary>
    [ObservableProperty] public partial int SidePanelIndex { get; set; }

    public bool IsTripMode => Trip is not null && SidePanelIndex == TripPanel;

    /// <summary>The trip route and corridor while the Trip panel is showing; empty otherwise.</summary>
    [ObservableProperty] public partial IReadOnlyList<MapRoute> Routes { get; set; } = Array.Empty<MapRoute>();

    /// <summary>
    /// The map's crosshair / "next click places something" state: Set location here on the Sites
    /// panel, or Click map to add stops on the Trip panel.
    /// </summary>
    [ObservableProperty] public partial bool IsMapPicking { get; set; }

    partial void OnIsPickingChanged(bool value) => UpdateMapPicking();

    private void UpdateMapPicking() => IsMapPicking = IsTripMode ? Trip!.IsDrawing : IsPicking;

    partial void OnSidePanelIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsTripMode));
        UpdateMapPicking();
        IsPicking = false;
        if (!IsTripMode && Trip is not null) Trip.IsDrawing = false;
        RebuildFeatures();
        if (IsTripMode && Trip!.RoutePoints.Count > 0) Trip.FitRouteCommand.Execute(null);
        else FitAll();
    }

    /// <summary>Raised after any location/range column is changed. The host should mark the list dirty.</summary>
    public event EventHandler? Changed;

    /// <summary>Asks the view to zoom to fit a box (set by commands; the view handles sizing).</summary>
    public event EventHandler<GeoRect>? FitRequested;

    public ITileSource? TileSource { get; }

    public ObservableCollection<MapItemViewModel> Items { get; } = new();

    [ObservableProperty] public partial IReadOnlyList<MapFeature> Features { get; set; } = Array.Empty<MapFeature>();
    [ObservableProperty] public partial MapItemViewModel? SelectedItem { get; set; }
    [ObservableProperty] public partial object? SelectedKey { get; set; }
    [ObservableProperty] public partial GeoPoint Center { get; set; } = new(39.5, -98.35);
    [ObservableProperty] public partial double Zoom { get; set; } = 4;
    [ObservableProperty] public partial bool IsPicking { get; set; }
    [ObservableProperty] public partial string RangeText { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "Open a favorites list to see its sites and departments.";

    public bool HasSelection => SelectedItem is not null;

    /// <summary>Shows a favorites list. Pass null to clear.</summary>
    public void Load(FavoritesList? list)
    {
        _list = list;
        Items.Clear();
        SelectedItem = null;
        IsPicking = false;
        if (list is not null)
            foreach (var loc in NodeLocation.All(list)) Items.Add(new MapItemViewModel(loc));
        RebuildFeatures();
        var placed = Items.Count(i => i.HasLocation);
        Status = list is null ? "No favorites list." :
            $"{Items.Count} sites/departments, {placed} with a location. Select one, then use Set location here or drag its circle edge.";
        FitAll();
    }

    public FavoritesList? List => _list;

    private void RebuildFeatures()
    {
        if (IsTripMode)
        {
            Features = Trip!.Features;
            Routes = Trip.Routes;
            return;
        }
        Routes = Array.Empty<MapRoute>();
        var features = new List<MapFeature>();
        foreach (var item in Items)
        {
            var loc = item.Location;
            if (!loc.HasLocation) continue;
            var color = loc.IsSite ? SiteColor : loc.System is ConventionalSystem ? ConventionalDepartmentColor : TrunkDepartmentColor;
            // A circle is drawn for Location Type "Circle" (the spec's other value is "Rectangles").
            var radius = loc.IsRectangles ? 0 : loc.RangeMiles;
            features.Add(new MapFeature(item, $"{loc.Name}", loc.Center, radius, loc.Rectangles, color));
        }
        Features = features;
    }

    partial void OnSelectedItemChanged(MapItemViewModel? value)
    {
        SelectedKey = value;
        OnPropertyChanged(nameof(HasSelection));
        RangeText = value is null ? "" : value.Location.RangeMiles.ToString("0.0", CultureInfo.InvariantCulture);
        if (value is null) IsPicking = false;
    }

    partial void OnSelectedKeyChanged(object? value)
    {
        if (value is MapItemViewModel item && !ReferenceEquals(item, SelectedItem)) SelectedItem = item;
    }

    /// <summary>The map was clicked. In pick mode this places the selected item; otherwise it selects what was hit.</summary>
    public void OnMapClicked(GeoPoint location, MapHit? hit)
    {
        if (IsTripMode)
        {
            if (Trip!.IsDrawing) Trip.AddPoint(location);
            return;
        }
        if (IsPicking && SelectedItem is not null)
        {
            SetLocation(SelectedItem, location);
            IsPicking = false;
            return;
        }
        if (hit is { } h && h.Feature.Key is MapItemViewModel item) SelectedItem = item;
    }

    /// <summary>Writes the item's Latitude and Longitude columns (only those).</summary>
    public void SetLocation(MapItemViewModel item, GeoPoint location)
    {
        item.Location.SetCenter(location);
        AfterEdit(item, $"{item.Name}: location set to {location}.");
    }

    /// <summary>Writes the item's Range column (only that). Range is in miles, one decimal place.</summary>
    public void SetRange(MapItemViewModel item, double miles, bool final = true)
    {
        item.Location.SetRange(miles);
        if (ReferenceEquals(item, SelectedItem))
            RangeText = item.Location.RangeMiles.ToString("0.0", CultureInfo.InvariantCulture);
        AfterEdit(item, $"{item.Name}: range {item.Location.RangeMiles:0.0} mi.", raiseChanged: final);
    }

    /// <summary>Radius drag from the map. Updates live while dragging; raises <see cref="Changed"/> on release.</summary>
    public void OnRadiusDragged(object key, double miles, bool completed)
    {
        if (key is MapItemViewModel item) SetRange(item, miles, final: completed);
    }

    private void AfterEdit(MapItemViewModel item, string status, bool raiseChanged = true)
    {
        item.Refresh();
        RebuildFeatures();
        Status = status;
        if (raiseChanged) Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void TogglePick()
    {
        if (SelectedItem is null) { IsPicking = false; Status = "Select a site or department first."; return; }
        IsPicking = !IsPicking;
        Status = IsPicking ? $"Click the map where {SelectedItem.Name} is located." : "Cancelled.";
    }

    [RelayCommand]
    private void ApplyRange()
    {
        if (SelectedItem is null) return;
        if (!double.TryParse(RangeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var miles) &&
            !double.TryParse(RangeText, NumberStyles.Float, CultureInfo.CurrentCulture, out miles) || miles < 0)
        {
            Status = "Range must be a number of miles, for example 15.5.";
            return;
        }
        SetRange(SelectedItem, miles);
    }

    [RelayCommand]
    private void ZoomToSelected()
    {
        if (SelectedItem?.Location is not { } loc) return;
        if (loc.Center is { } c)
        {
            var r = Math.Max(loc.RangeMiles, 1);
            var n = Geodesy.Destination(c, 0, r); var s = Geodesy.Destination(c, 180, r);
            var e = Geodesy.Destination(c, 90, r); var w = Geodesy.Destination(c, 270, r);
            FitRequested?.Invoke(this, new GeoRect(n.Latitude, w.Longitude, s.Latitude, e.Longitude));
        }
        else if (loc.Rectangles.Count > 0) FitRequested?.Invoke(this, Union(loc.Rectangles));
        else Status = $"{loc.Name} has no location yet. Use Set location here.";
    }

    [RelayCommand]
    private void FitAll()
    {
        if (IsTripMode && Trip!.RoutePoints.Count > 0) { Trip.FitRouteCommand.Execute(null); return; }
        var boxes = new List<GeoRect>();
        foreach (var f in Features)
        {
            if (f.Center is { } c)
            {
                var r = Math.Max(f.RadiusMiles, 1);
                var n = Geodesy.Destination(c, 0, r); var s = Geodesy.Destination(c, 180, r);
                var e = Geodesy.Destination(c, 90, r); var w = Geodesy.Destination(c, 270, r);
                boxes.Add(new GeoRect(n.Latitude, w.Longitude, s.Latitude, e.Longitude));
            }
            boxes.AddRange(f.Rectangles);
        }
        if (boxes.Count > 0) FitRequested?.Invoke(this, Union(boxes));
    }

    private static GeoRect Union(IEnumerable<GeoRect> boxes) => boxes.Aggregate((a, b) => new GeoRect(
        Math.Max(a.North, b.North), Math.Min(a.West, b.West), Math.Min(a.South, b.South), Math.Max(a.East, b.East)));
}
