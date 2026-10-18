using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    public void SelectLiveTab() => Tabs.SelectedIndex = 1;

    private ProgramViewModel Program => ((MainViewModel)DataContext!).Program;

    private async void OpenCard_Click(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select the scanner's SD card (or its BCDx36HP folder)",
            AllowMultiple = false,
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) Program.LoadCard(path);
    }

    private static readonly FilePickerFileType Csv = new("CSV") { Patterns = new[] { "*.csv" } };

    private async void ImportCsv_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import channels from CSV", FileTypeFilter = new[] { Csv },
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) Program.ImportCsv(path);
    }

    private async void ExportCsv_Click(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export channels to CSV", DefaultExtension = "csv", SuggestedFileName = "channels.csv",
            FileTypeChoices = new[] { Csv },
        });
        if (file?.TryGetLocalPath() is { } path) Program.ExportCsv(path);
    }
}
