using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SdsStudio.Core.Geo;
using SdsStudio.Services.Maps;

namespace SdsStudio.Desktop.Controls;

/// <summary>Raised when the user clicks (without dragging) on the map.</summary>
public sealed class MapClickEventArgs(GeoPoint location, MapHit? hit) : EventArgs
{
    public GeoPoint Location { get; } = location;
    /// <summary>What was under the pointer, if anything.</summary>
    public MapHit? Hit { get; } = hit;
}

/// <summary>Raised while (and when finishing) dragging a selected feature's range-circle edge.</summary>
public sealed class MapRadiusDragEventArgs(object key, double radiusMiles, bool completed) : EventArgs
{
    public object Key { get; } = key;
    public double RadiusMiles { get; } = radiusMiles;
    /// <summary>False while dragging; true once on release.</summary>
    public bool Completed { get; } = completed;
}

/// <summary>
/// A custom-drawn slippy map: OpenStreetMap-style raster tiles under a lat/lon grid, with
/// markers, range circles, and rectangles on top. Drag to pan, mouse wheel (or <see cref="ZoomIn"/>
/// / <see cref="ZoomOut"/>) to zoom, click to pick a location, drag the selected circle's edge to
/// change its radius. The grid and overlays always draw, so the map stays usable offline.
/// All coordinate math lives in <see cref="MapViewport"/> (SdsStudio.Core, unit-tested).
/// </summary>
public sealed class MapControl : Control
{
    private const double ClickSlopPx = 4;
    private const double WheelZoomStep = 0.5;
    private const double ButtonZoomStep = 1;
    private const int CircleSegments = 96;
    private const double MarkerRadius = 5;
    private const double SelectedMarkerRadius = 7;
    private const int MaxDecodedTiles = 300;
    private const double GridTargetSpacingPx = 120;
    /// <summary>How long a tile that failed to load is left alone before the map asks again.</summary>
    private static readonly TimeSpan MissingTileRetry = TimeSpan.FromSeconds(30);

    public static readonly StyledProperty<GeoPoint> CenterProperty =
        AvaloniaProperty.Register<MapControl, GeoPoint>(nameof(Center), new GeoPoint(39.5, -98.35),
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<MapControl, double>(nameof(Zoom), 4,
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<IReadOnlyList<MapFeature>?> FeaturesProperty =
        AvaloniaProperty.Register<MapControl, IReadOnlyList<MapFeature>?>(nameof(Features));

    public static readonly StyledProperty<object?> SelectedKeyProperty =
        AvaloniaProperty.Register<MapControl, object?>(nameof(SelectedKey));

    public static readonly StyledProperty<ITileSource?> TileSourceProperty =
        AvaloniaProperty.Register<MapControl, ITileSource?>(nameof(TileSource));

    /// <summary>Routes drawn under the features (the Trip planner's route and corridor).</summary>
    public static readonly StyledProperty<IReadOnlyList<MapRoute>?> RoutesProperty =
        AvaloniaProperty.Register<MapControl, IReadOnlyList<MapRoute>?>(nameof(Routes));

    /// <summary>When true the cursor is a crosshair (the host is waiting for a "set location here" click).</summary>
    public static readonly StyledProperty<bool> IsPickingProperty =
        AvaloniaProperty.Register<MapControl, bool>(nameof(IsPicking));

    public GeoPoint Center { get => GetValue(CenterProperty); set => SetValue(CenterProperty, value); }
    public double Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public IReadOnlyList<MapFeature>? Features { get => GetValue(FeaturesProperty); set => SetValue(FeaturesProperty, value); }
    public object? SelectedKey { get => GetValue(SelectedKeyProperty); set => SetValue(SelectedKeyProperty, value); }
    public ITileSource? TileSource { get => GetValue(TileSourceProperty); set => SetValue(TileSourceProperty, value); }
    public bool IsPicking { get => GetValue(IsPickingProperty); set => SetValue(IsPickingProperty, value); }
    public IReadOnlyList<MapRoute>? Routes { get => GetValue(RoutesProperty); set => SetValue(RoutesProperty, value); }

    public event EventHandler<MapClickEventArgs>? MapClicked;
    public event EventHandler<MapRadiusDragEventArgs>? RadiusDragged;

    private readonly MapViewport _view = new();
    private readonly Dictionary<TileId, Bitmap> _tiles = new();
    private readonly LinkedList<TileId> _tileLru = new();
    private readonly HashSet<TileId> _pending = new();
    private readonly HashSet<TileId> _missing = new();
    private DateTime _missingSince = DateTime.UtcNow;
    private CancellationTokenSource _tileCts = new();
    private bool _syncing;

    // Pointer state
    private Point? _pressPoint;
    private Point _lastPoint;
    private bool _dragging;
    private MapFeature? _radiusDragFeature;

    private static readonly Typeface LabelFace = new(FontFamily.Default);
    private static readonly IBrush Background = new SolidColorBrush(Color.FromRgb(0xE8, 0xEC, 0xEF));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.FromArgb(0x60, 0x40, 0x50, 0x60)), 1);
    private static readonly IBrush GridLabelBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x5A, 0x66));
    private static readonly IBrush LabelHalo = new SolidColorBrush(Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF));
    private static readonly IBrush TextBrush = Brushes.Black;
    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x00));

    static MapControl()
    {
        AffectsRender<MapControl>(FeaturesProperty, SelectedKeyProperty, TileSourceProperty, RoutesProperty);
        FocusableProperty.OverrideDefaultValue<MapControl>(true);
        ClipToBoundsProperty.OverrideDefaultValue<MapControl>(true);
    }

    public MapControl()
    {
        _view.Center = Center;
        _view.Zoom = Zoom;
    }

    /// <summary>The viewport math, for hosts that need to fit or convert (read-only use recommended).</summary>
    public MapViewport Viewport => _view;

    public void ZoomIn() => ZoomAround(new ScreenPoint(Bounds.Width / 2, Bounds.Height / 2), _view.Zoom + ButtonZoomStep);
    public void ZoomOut() => ZoomAround(new ScreenPoint(Bounds.Width / 2, Bounds.Height / 2), _view.Zoom - ButtonZoomStep);

    /// <summary>Centers and zooms to show a box (e.g. all features).</summary>
    public void FitBounds(GeoRect box)
    {
        SyncSize();
        _view.FitBounds(box);
        PushViewToProperties();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (_syncing) return;
        if (change.Property == CenterProperty) { _view.Center = Center; InvalidateVisual(); }
        else if (change.Property == ZoomProperty) { _view.Zoom = Zoom; InvalidateVisual(); }
        else if (change.Property == TileSourceProperty) { ClearTiles(); }
        else if (change.Property == IsPickingProperty) { Cursor = IsPicking ? new Cursor(StandardCursorType.Cross) : Cursor.Default; }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ClearTiles();
    }

    private void ClearTiles()
    {
        _tileCts.Cancel();
        _tileCts.Dispose();
        _tileCts = new CancellationTokenSource();
        foreach (var b in _tiles.Values) b.Dispose();
        _tiles.Clear(); _tileLru.Clear(); _pending.Clear(); _missing.Clear();
        InvalidateVisual();
    }

    private void SyncSize()
    {
        _view.Width = Bounds.Width;
        _view.Height = Bounds.Height;
        if (TileSource is { } ts) _view.MaxZoom = ts.MaxZoom;
    }

    private void PushViewToProperties()
    {
        _syncing = true;
        try { Center = _view.Center; Zoom = _view.Zoom; }
        finally { _syncing = false; }
        InvalidateVisual();
    }

    private void ZoomAround(ScreenPoint anchor, double z)
    {
        SyncSize();
        _view.ZoomAt(anchor, Math.Round(z * 2) / 2); // keep to half-steps so tiles stay crisp-ish
        PushViewToProperties();
    }

    // ---------------------------------------------------------------- rendering

    public override void Render(DrawingContext context)
    {
        SyncSize();
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Background, bounds);
        if (bounds.Width < 1 || bounds.Height < 1) return;

        DrawGrid(context);
        DrawTiles(context);
        DrawGridLabels(context);
        DrawRoutes(context);
        DrawFeatures(context);
        DrawScaleBar(context);
        DrawAttribution(context);
    }

    private void DrawTiles(DrawingContext context)
    {
        if (TileSource is not { } source) return;
        if (_missing.Count > 0 && DateTime.UtcNow - _missingSince > MissingTileRetry) _missing.Clear();
        foreach (var t in _view.VisibleTiles())
        {
            var dest = new Rect(t.ScreenX, t.ScreenY, t.Size, t.Size);
            if (_tiles.TryGetValue(t.Tile, out var bmp))
            {
                Touch(t.Tile);
                // Overlap by a hair to hide seams from fractional scaling.
                context.DrawImage(bmp, new Rect(bmp.Size), dest.Inflate(0.25));
            }
            else if (!_pending.Contains(t.Tile) && !_missing.Contains(t.Tile))
            {
                RequestTile(source, t.Tile);
            }
        }
    }

    private void RequestTile(ITileSource source, TileId id)
    {
        _pending.Add(id);
        var ct = _tileCts.Token;
        _ = Task.Run(async () =>
        {
            byte[]? bytes = null;
            try { bytes = await source.GetTileAsync(id, ct).ConfigureAwait(false); }
            catch (Exception ex) { System.Diagnostics.Trace.WriteLine($"[MapControl] tile {id}: {ex.Message}"); }

            Bitmap? bmp = null;
            if (bytes is { Length: > 0 })
            {
                try { using var ms = new MemoryStream(bytes); bmp = new Bitmap(ms); }
                catch (Exception ex) { System.Diagnostics.Trace.WriteLine($"[MapControl] tile {id} decode: {ex.Message}"); }
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (ct.IsCancellationRequested) { bmp?.Dispose(); return; }
                _pending.Remove(id);
                if (bmp is null)
                {
                    // Don't hammer a failing server: leave the square on the grid and retry later.
                    if (_missing.Count == 0) _missingSince = DateTime.UtcNow;
                    _missing.Add(id);
                    InvalidateVisual(); // repaint so the attribution shows the offline notice
                    return;
                }
                _tiles[id] = bmp;
                Touch(id);
                Evict();
                InvalidateVisual();
            });
        }, ct);
    }

    private void Touch(TileId id)
    {
        _tileLru.Remove(id);
        _tileLru.AddFirst(id);
    }

    private void Evict()
    {
        while (_tileLru.Count > MaxDecodedTiles && _tileLru.Last is { } last)
        {
            _tileLru.RemoveLast();
            if (_tiles.Remove(last.Value, out var b)) b.Dispose();
        }
    }

    private double GridStepDegrees()
    {
        var degPerPx = 360.0 / WebMercator.WorldSize(_view.Zoom);
        var target = degPerPx * GridTargetSpacingPx;
        double[] steps = [0.001, 0.002, 0.005, 0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10, 15, 30, 45, 90];
        return steps.FirstOrDefault(s => s >= target, 90);
    }

    private void DrawGrid(DrawingContext context)
    {
        var step = GridStepDegrees();
        var nw = _view.ToGeo(new ScreenPoint(0, 0));
        var se = _view.ToGeo(new ScreenPoint(Bounds.Width, Bounds.Height));
        var west = nw.Longitude; var east = se.Longitude;
        if (east < west) east += 360; // view spans the antimeridian
        for (var lon = Math.Ceiling(west / step) * step; lon <= east; lon += step)
        {
            var x = _view.ToScreen(new GeoPoint(0, lon)).X;
            context.DrawLine(GridPen, new Point(x, 0), new Point(x, Bounds.Height));
        }
        for (var lat = Math.Ceiling(se.Latitude / step) * step; lat <= nw.Latitude; lat += step)
        {
            var y = _view.ToScreen(new GeoPoint(lat, _view.Center.Longitude)).Y;
            context.DrawLine(GridPen, new Point(0, y), new Point(Bounds.Width, y));
        }
    }

    private void DrawGridLabels(DrawingContext context)
    {
        var step = GridStepDegrees();
        var fmt = step >= 1 ? "0" : step >= 0.1 ? "0.0" : step >= 0.01 ? "0.00" : "0.000";
        var nw = _view.ToGeo(new ScreenPoint(0, 0));
        var se = _view.ToGeo(new ScreenPoint(Bounds.Width, Bounds.Height));
        var west = nw.Longitude; var east = se.Longitude;
        if (east < west) east += 360;
        for (var lon = Math.Ceiling(west / step) * step; lon <= east; lon += step)
        {
            var x = _view.ToScreen(new GeoPoint(0, lon)).X;
            DrawText(context, WebMercator.WrapLongitude(lon).ToString(fmt, CultureInfo.InvariantCulture) + "°", new Point(x + 2, 2), 10, GridLabelBrush, halo: true);
        }
        for (var lat = Math.Ceiling(se.Latitude / step) * step; lat <= nw.Latitude; lat += step)
        {
            var y = _view.ToScreen(new GeoPoint(lat, _view.Center.Longitude)).Y;
            DrawText(context, lat.ToString(fmt, CultureInfo.InvariantCulture) + "°", new Point(2, y + 1), 10, GridLabelBrush, halo: true);
        }
    }

    private void DrawFeatures(DrawingContext context)
    {
        if (Features is not { Count: > 0 } features) return;
        MapFeature? selected = null;

        foreach (var f in features)
        {
            if (Equals(f.Key, SelectedKey)) { selected = f; continue; }
            DrawShapes(context, f, isSelected: false);
        }
        if (selected is not null) DrawShapes(context, selected, isSelected: true); // selected draws on top

        foreach (var f in features)
            if (!Equals(f.Key, SelectedKey)) DrawMarker(context, f, false);
        if (selected is not null) DrawMarker(context, selected, true);
    }

    private const double RouteLineWidth = 3;
    private const double StopMarkerRadius = 9;
    private const byte CorridorAlpha = 0x38;

    /// <summary>
    /// The corridor is drawn as the route line stroked with a pen as wide as the corridor (both sides)
    /// at the route's middle latitude, with round caps and joins — on screen that is the band of points
    /// within the corridor distance of the line. Mercator's scale changes with latitude, so a route
    /// spanning many degrees north-south is drawn slightly too wide at one end and too narrow at the
    /// other; the search itself uses true great-circle distances (TripPlanner), not this drawing.
    /// </summary>
    private void DrawRoutes(DrawingContext context)
    {
        if (Routes is not { Count: > 0 } routes) return;
        foreach (var route in routes)
        {
            var color = ToColor(route.ColorArgb);
            if (route.Points.Count > 0)
            {
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    var first = _view.ToScreen(route.Points[0]);
                    g.BeginFigure(new Point(first.X, first.Y), isFilled: false);
                    for (var i = 1; i < route.Points.Count; i++)
                    {
                        var sp = _view.ToScreen(route.Points[i]);
                        g.LineTo(new Point(sp.X, sp.Y));
                    }
                    g.EndFigure(isClosed: false);
                }
                if (route.HasCorridor)
                {
                    var midLat = (route.Points.Max(p => p.Latitude) + route.Points.Min(p => p.Latitude)) / 2;
                    var px = 2 * route.CorridorMiles / WebMercator.MilesPerPixel(midLat, _view.Zoom);
                    if (px >= 1)
                    {
                        var band = new Pen(new SolidColorBrush(Color.FromArgb(CorridorAlpha, color.R, color.G, color.B)), px,
                            lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
                        context.DrawGeometry(null, band, geo);
                    }
                }
                context.DrawGeometry(null, new Pen(Brushes.White, RouteLineWidth + 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geo);
                context.DrawGeometry(null, new Pen(new SolidColorBrush(color), RouteLineWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geo);
            }
            for (var i = 0; i < route.Stops.Count; i++)
            {
                var s = _view.ToScreen(route.Stops[i]);
                var p = new Point(s.X, s.Y);
                context.DrawEllipse(new SolidColorBrush(color), new Pen(Brushes.White, 2), p, StopMarkerRadius, StopMarkerRadius);
                var label = MakeText((i + 1).ToString(CultureInfo.InvariantCulture), 11, Brushes.White, FontWeight.Bold);
                context.DrawText(label, new Point(p.X - label.Width / 2, p.Y - label.Height / 2));
            }
        }
    }

    private static Color ToColor(uint argb) =>
        Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private void DrawShapes(DrawingContext context, MapFeature f, bool isSelected)
    {
        var color = ToColor(f.ColorArgb);
        var fill = new SolidColorBrush(Color.FromArgb(isSelected ? (byte)0x40 : (byte)0x22, color.R, color.G, color.B));
        var pen = isSelected
            ? new Pen(SelectedBrush, 3)
            : new Pen(new SolidColorBrush(Color.FromArgb(0xC0, color.R, color.G, color.B)), 1.5);

        foreach (var r in f.Rectangles)
        {
            var a = _view.ToScreen(new GeoPoint(r.North, r.West));
            var b = _view.ToScreen(new GeoPoint(r.South, r.East));
            var rect = new Rect(new Point(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new Point(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
            context.DrawRectangle(fill, isSelected ? pen : new Pen(pen.Brush, pen.Thickness, new DashStyle([4, 3], 0)), rect);
        }

        if (f.HasCircle)
        {
            var ring = Geodesy.CirclePolygon(f.Center!.Value, f.RadiusMiles, CircleSegments);
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                var first = _view.ToScreen(ring[0]);
                g.BeginFigure(new Point(first.X, first.Y), isFilled: true);
                for (var i = 1; i < ring.Count; i++)
                {
                    var s = _view.ToScreen(ring[i]);
                    g.LineTo(new Point(s.X, s.Y));
                }
                g.EndFigure(isClosed: true);
            }
            context.DrawGeometry(fill, pen, geo);

            if (isSelected)
            {
                // Radius handle due east of center: drag it (or anywhere on the edge) to resize.
                var east = _view.ToScreen(Geodesy.Destination(f.Center.Value, 90, f.RadiusMiles));
                context.DrawEllipse(Brushes.White, new Pen(SelectedBrush, 2), new Point(east.X, east.Y), 5, 5);
                var label = f.RadiusMiles.ToString("0.0", CultureInfo.InvariantCulture) + " mi";
                DrawText(context, label, new Point(east.X + 8, east.Y - 7), 11, TextBrush, halo: true);
            }
        }
    }

    private void DrawMarker(DrawingContext context, MapFeature f, bool isSelected)
    {
        GeoPoint? anchor = f.Center ?? (f.Rectangles.Count > 0 ? f.Rectangles[0].Center : null);
        if (anchor is not { } c) return;
        var s = _view.ToScreen(c);
        if (s.X < -50 || s.Y < -50 || s.X > Bounds.Width + 50 || s.Y > Bounds.Height + 50) return;
        var p = new Point(s.X, s.Y);
        var color = ToColor(f.ColorArgb);
        var r = isSelected ? SelectedMarkerRadius : MarkerRadius;
        if (f.Center is not null)
            context.DrawEllipse(new SolidColorBrush(color), new Pen(isSelected ? SelectedBrush : Brushes.White, isSelected ? 3 : 1.5), p, r, r);
        DrawText(context, f.Label, new Point(p.X + r + 3, p.Y - 8), isSelected ? 13 : 12, TextBrush, halo: true,
            weight: isSelected ? FontWeight.Bold : FontWeight.Normal);
    }

    private void DrawScaleBar(DrawingContext context)
    {
        var mpp = _view.MilesPerPixel;
        if (mpp <= 0 || double.IsNaN(mpp)) return;
        double[] nice = [0.1, 0.2, 0.5, 1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000];
        var miles = nice.LastOrDefault(m => m / mpp <= 120, nice[0]);
        var px = miles / mpp;
        var label = MakeText(miles.ToString("0.#", CultureInfo.InvariantCulture) + " mi", 11, TextBrush);
        const double x = 10;
        var y = Bounds.Height - 12; // the bar's baseline
        context.FillRectangle(LabelHalo, new Rect(x - 4, y - label.Height - 8, Math.Max(px, label.Width) + 8, label.Height + 12), 2);
        context.DrawText(label, new Point(x, y - label.Height - 6));
        var pen = new Pen(TextBrush, 2);
        context.DrawLine(pen, new Point(x, y), new Point(x + px, y));
        context.DrawLine(pen, new Point(x, y - 5), new Point(x, y));
        context.DrawLine(pen, new Point(x + px, y - 5), new Point(x + px, y));
    }

    private void DrawAttribution(DrawingContext context)
    {
        var parts = new List<string>();
        if (TileSource is { } ts)
        {
            parts.Add(ts.Attribution);
            if (ts.IsOffline) parts.Insert(0, "Offline — cached tiles and grid only");
        }
        else parts.Add("No map tiles — grid only");
        var text = string.Join("  |  ", parts);
        var ft = MakeText(text, 11, TextBrush);
        var rect = new Rect(Bounds.Width - ft.Width - 10, Bounds.Height - ft.Height - 4, ft.Width + 8, ft.Height + 2);
        context.FillRectangle(LabelHalo, rect);
        context.DrawText(ft, new Point(rect.X + 4, rect.Y + 1));
    }

    private static FormattedText MakeText(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(LabelFace.FontFamily, FontStyle.Normal, weight), size, brush);

    private static void DrawText(DrawingContext context, string text, Point at, double size, IBrush brush, bool halo,
        FontWeight weight = FontWeight.Normal)
    {
        var ft = MakeText(text, size, brush, weight);
        if (halo) context.FillRectangle(LabelHalo, new Rect(at.X - 2, at.Y, ft.Width + 4, ft.Height), 2);
        context.DrawText(ft, at);
    }

    // ---------------------------------------------------------------- input

    private MapHit? HitAt(Point p) =>
        Features is { Count: > 0 } f ? MapHitTester.HitTest(_view, f, new ScreenPoint(p.X, p.Y)) : null;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        SyncSize();
        var p = e.GetPosition(this);
        _pressPoint = p;
        _lastPoint = p;
        _dragging = false;
        _radiusDragFeature = null;

        // Only the selected feature's edge can be resized, so a stray drag never edits the wrong item.
        if (!IsPicking && HitAt(p) is { Part: MapHitPart.CircleEdge } hit && Equals(hit.Feature.Key, SelectedKey))
            _radiusDragFeature = hit.Feature;

        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_pressPoint is not { } press)
        {
            // Hover feedback: resize cursor over the selected circle's edge.
            if (!IsPicking)
            {
                var over = HitAt(p) is { Part: MapHitPart.CircleEdge } h && Equals(h.Feature.Key, SelectedKey);
                Cursor = over ? new Cursor(StandardCursorType.SizeAll) : Cursor.Default;
            }
            return;
        }

        if (!_dragging && Distance(press, p) < ClickSlopPx) return;
        _dragging = true;

        if (_radiusDragFeature is { Center: { } c } f)
        {
            var miles = Geodesy.DistanceMiles(c, _view.ToGeo(new ScreenPoint(p.X, p.Y)));
            miles = Math.Round(Math.Clamp(miles, 0.1, Core.Favorites.NodeLocation.MaxRangeMiles), 1);
            RadiusDragged?.Invoke(this, new MapRadiusDragEventArgs(f.Key, miles, completed: false));
        }
        else
        {
            _view.PanBy(p.X - _lastPoint.X, p.Y - _lastPoint.Y);
            PushViewToProperties();
        }
        _lastPoint = p;
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressPoint is null) return;
        var p = e.GetPosition(this);
        e.Pointer.Capture(null);

        if (_radiusDragFeature is { Center: { } c } f && _dragging)
        {
            var miles = Math.Round(Math.Clamp(Geodesy.DistanceMiles(c, _view.ToGeo(new ScreenPoint(p.X, p.Y))), 0.1,
                Core.Favorites.NodeLocation.MaxRangeMiles), 1);
            RadiusDragged?.Invoke(this, new MapRadiusDragEventArgs(f.Key, miles, completed: true));
        }
        else if (!_dragging)
        {
            var sp = new ScreenPoint(p.X, p.Y);
            MapClicked?.Invoke(this, new MapClickEventArgs(_view.ToGeo(sp), IsPicking ? null : HitAt(p)));
        }

        _pressPoint = null;
        _dragging = false;
        _radiusDragFeature = null;
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressPoint = null;
        _dragging = false;
        _radiusDragFeature = null;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var p = e.GetPosition(this);
        var step = e.Delta.Y > 0 ? WheelZoomStep : e.Delta.Y < 0 ? -WheelZoomStep : 0;
        if (step != 0) ZoomAround(new ScreenPoint(p.X, p.Y), _view.Zoom + step);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        const double panStep = 80;
        switch (e.Key)
        {
            case Key.Add or Key.OemPlus: ZoomIn(); break;
            case Key.Subtract or Key.OemMinus: ZoomOut(); break;
            case Key.Left: _view.PanBy(panStep, 0); PushViewToProperties(); break;
            case Key.Right: _view.PanBy(-panStep, 0); PushViewToProperties(); break;
            case Key.Up: _view.PanBy(0, panStep); PushViewToProperties(); break;
            case Key.Down: _view.PanBy(0, -panStep); PushViewToProperties(); break;
            default: return;
        }
        e.Handled = true;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
