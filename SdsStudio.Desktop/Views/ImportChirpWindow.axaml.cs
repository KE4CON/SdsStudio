using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class ImportChirpWindow : Window
{
    public ImportChirpWindow() => InitializeComponent();

    private ImportChirpViewModel Vm => (ImportChirpViewModel)DataContext!;

    private async void Browse_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the CHIRP .csv file", AllowMultiple = false, FileTypeFilter = ImportMenu.CsvTypes,
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) Vm.FilePath = path;
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
