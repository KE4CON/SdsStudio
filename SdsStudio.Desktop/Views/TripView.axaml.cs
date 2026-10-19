using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

/// <summary>
/// The Map tab's Trip panel. Dialog plumbing only: the GPX file picker and the travel-list name
/// prompt. Everything else is bound to <see cref="TripViewModel"/>.
/// </summary>
public partial class TripView : UserControl
{
    public TripView() => InitializeComponent();

    private TripViewModel? Vm => DataContext as TripViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Vm is { } vm)
            vm.AskListName = defaultName => TopLevel.GetTopLevel(this) is Window owner
                ? TravelListWindow.AskAsync(owner, defaultName, vm.LocationNote)
                : Task.FromResult<string?>(defaultName);
    }

    private async void ImportGpx_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a GPX track or route", AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("GPX files") { Patterns = new[] { "*.gpx" } },
                FilePickerFileTypes.All,
            },
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) vm.ImportGpx(path);
    }
}
