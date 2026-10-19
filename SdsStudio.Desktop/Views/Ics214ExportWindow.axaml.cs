using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

/// <summary>Export ICS 214 (CSV, printable HTML, or PDF through LibreOffice), opened from the Activity tab.</summary>
public partial class Ics214ExportWindow : Window
{
    private readonly CancellationTokenSource _closing = new();

    public Ics214ExportWindow()
    {
        InitializeComponent();
        Opened += async (_, _) =>
        {
            try { await Vm.LoadAsync(_closing.Token); }
            catch (OperationCanceledException) { } // the window was closed while reading
        };
        Closed += (_, _) => _closing.Cancel();
    }

    private Ics214ExportViewModel Vm => (Ics214ExportViewModel)DataContext!;

    private static readonly FilePickerFileType Html = new("Web page") { Patterns = new[] { "*.html", "*.htm" } };
    private static readonly FilePickerFileType Pdf = new("PDF") { Patterns = new[] { "*.pdf" } };

    /// <summary>Opens the window for the Activity tab's current filter.</summary>
    public static async Task OpenAsync(Control from, ActivityViewModel activity, AppServices app)
    {
        if (TopLevel.GetTopLevel(from) is not Window owner) return;
        var vm = new Ics214ExportViewModel(app.Live.Activity, activity.CurrentFilterQuery(), activity.CurrentFilterDescription());
        await new Ics214ExportWindow { DataContext = vm }.ShowDialog(owner);
    }

    private async Task<string?> PickAsync(string title, string extension, IReadOnlyList<FilePickerFileType> types)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title, DefaultExtension = extension, SuggestedFileName = Vm.SuggestedName + "." + extension, FileTypeChoices = types,
        });
        return file?.TryGetLocalPath();
    }

    private async void SaveCsv_Click(object? sender, RoutedEventArgs e)
    {
        if (await PickAsync("Save the ICS 214 as CSV", "csv", ImportMenu.CsvTypes) is { } path) await Vm.SaveCsvAsync(path);
    }

    private async void SaveHtml_Click(object? sender, RoutedEventArgs e)
    {
        if (await PickAsync("Save the printable ICS 214", "html", new[] { Html }) is { } path) await Vm.SaveHtmlAsync(path);
    }

    private async void SavePdf_Click(object? sender, RoutedEventArgs e)
    {
        if (await PickAsync("Save the ICS 214 as PDF", "pdf", new[] { Pdf }) is not { } path) return;
        try { await Vm.SavePdfAsync(path, _closing.Token); }
        catch (OperationCanceledException) { } // the window was closed while LibreOffice was working
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
