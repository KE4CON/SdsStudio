using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class ProgramView : UserControl
{
    public ProgramView() => InitializeComponent();

    private ProgramViewModel Vm => (ProgramViewModel)DataContext!;
    private IStorageProvider Storage => TopLevel.GetTopLevel(this)!.StorageProvider;

    private async void OpenCard_Click(object? sender, RoutedEventArgs e)
    {
        var folders = await Storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select the scanner's SD card (or its BCDx36HP folder)",
            AllowMultiple = false,
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) Vm.LoadCard(path);
    }

    private static readonly FilePickerFileType Csv = new("CSV") { Patterns = new[] { "*.csv" } };

    private async void ImportCsv_Click(object? sender, RoutedEventArgs e)
    {
        var files = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import channels from CSV", FileTypeFilter = new[] { Csv },
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) Vm.ImportCsv(path);
    }

    private async void ExportCsv_Click(object? sender, RoutedEventArgs e)
    {
        var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export channels to CSV", DefaultExtension = "csv", SuggestedFileName = "channels.csv",
            FileTypeChoices = new[] { Csv },
        });
        if (file?.TryGetLocalPath() is { } path) Vm.ExportCsv(path);
    }

    // Import ▾ / Export ▾ menus — the windows themselves live in Views/Import*.
    private async void ImportChirp_Click(object? sender, RoutedEventArgs e) => await ImportMenu.OpenChirpAsync(this);
    private async void ImportIcs205_Click(object? sender, RoutedEventArgs e) => await ImportMenu.OpenIcs205Async(this);
    private async void ImportRadioReference_Click(object? sender, RoutedEventArgs e) => await ImportMenu.OpenRadioReferenceAsync(this);
    private async void ExportIcs205_Click(object? sender, RoutedEventArgs e) => await ImportMenu.OpenIcs205ExportAsync(this);
}
