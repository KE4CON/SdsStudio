using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SdsStudio.Core.Geo;
using SdsStudio.Desktop.Controls;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

/// <summary>
/// Map tab content. Set DataContext to a <see cref="MapViewModel"/>; call
/// <see cref="MapViewModel.Load"/> with the favorites list to show. The view forwards map clicks
/// and radius drags to the view-model and performs its zoom-to-fit requests once it has a size.
/// </summary>
public partial class MapView : UserControl
{
    private MapViewModel? _vm;
    private GeoRect? _pendingFit;

    public MapView()
    {
        InitializeComponent();
        Map.MapClicked += (_, e) => _vm?.OnMapClicked(e.Location, e.Hit);
        Map.RadiusDragged += (_, e) => _vm?.OnRadiusDragged(e.Key, e.RadiusMiles, e.Completed);
        Map.SizeChanged += (_, _) => ApplyPendingFit();
    }

    /// <summary>The map control, for hosts that need direct access (e.g. tests or screenshots).</summary>
    public MapControl MapControl => Map;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.FitRequested -= OnFitRequested;
        _vm = DataContext as MapViewModel;
        if (_vm is not null)
        {
            _vm.FitRequested += OnFitRequested;
            // Fit whatever is already loaded once the control has been measured.
            Dispatcher.UIThread.Post(() => _vm?.FitAllCommand.Execute(null), DispatcherPriority.Loaded);
        }
    }

    private void OnFitRequested(object? sender, GeoRect box)
    {
        _pendingFit = box;
        ApplyPendingFit();
    }

    private void ApplyPendingFit()
    {
        if (_pendingFit is not { } box || Map.Bounds.Width < 1 || Map.Bounds.Height < 1) return;
        _pendingFit = null;
        Map.FitBounds(box);
    }

    private void ZoomIn_Click(object? sender, RoutedEventArgs e) => Map.ZoomIn();
    private void ZoomOut_Click(object? sender, RoutedEventArgs e) => Map.ZoomOut();
}
