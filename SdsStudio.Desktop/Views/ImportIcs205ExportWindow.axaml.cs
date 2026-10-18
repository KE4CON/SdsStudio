using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

/// <summary>Export ICS 205 (CSV or printable HTML). Named Import* to sit with the other import/export windows.</summary>
public partial class ImportIcs205ExportWindow : Window
{
    public ImportIcs205ExportWindow() => InitializeComponent();

    private Ics205ExportViewModel Vm => (Ics205ExportViewModel)DataContext!;

    private static readonly FilePickerFileType Html = new("Web page") { Patterns = new[] { "*.html", "*.htm" } };

    private string BaseName => string.IsNullOrWhiteSpace(Vm.IncidentName) ? "ICS-205" : "ICS-205 " + Vm.IncidentName.Trim();

    private async void SaveCsv_Click(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the ICS 205 as CSV", DefaultExtension = "csv", SuggestedFileName = BaseName + ".csv",
            FileTypeChoices = ImportMenu.CsvTypes,
        });
        if (file?.TryGetLocalPath() is { } path) await Vm.ExportCsvAsync(path);
    }

    private async void SaveHtml_Click(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the printable ICS 205", DefaultExtension = "html", SuggestedFileName = BaseName + ".html",
            FileTypeChoices = new[] { Html },
        });
        if (file?.TryGetLocalPath() is { } path) await Vm.ExportHtmlAsync(path);
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
