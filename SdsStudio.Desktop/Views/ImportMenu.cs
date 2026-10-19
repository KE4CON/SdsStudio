using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

/// <summary>
/// Opens the import/export windows from the Program tab's "Import ▾" / "Export ▾" menus. Each window
/// works on <see cref="AppServices.CurrentList"/>, found through the main window's view-model, so the
/// Program tab's own view-model needs no knowledge of them.
/// </summary>
public static class ImportMenu
{
    public static readonly IReadOnlyList<FilePickerFileType> CsvTypes =
        new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } };

    private static (Window Owner, AppServices App)? Context(Control from) =>
        TopLevel.GetTopLevel(from) is Window { DataContext: MainViewModel main } w ? (w, main.App) : null;

    private static async Task ShowAsync(Control from, Func<AppServices, Window> make)
    {
        if (Context(from) is not { } c) return;
        await make(c.App).ShowDialog(c.Owner);
    }

    public static Task OpenChirpAsync(Control from) =>
        ShowAsync(from, app => new ImportChirpWindow { DataContext = new ImportChirpViewModel(app) });

    public static Task OpenIcs205Async(Control from) =>
        ShowAsync(from, app => new ImportIcs205Window { DataContext = new ImportIcs205ViewModel(app) });

    public static Task OpenRadioReferenceAsync(Control from) =>
        ShowAsync(from, app => new ImportRadioReferenceWindow { DataContext = new ImportRadioReferenceViewModel(app) });

    /// <summary>Program tab → "Discovery…": the scanner's own discovery results on the card.</summary>
    public static Task OpenDiscoveryAsync(Control from) =>
        ShowAsync(from, app => new DiscoveryWindow { DataContext = new DiscoveryViewModel(app) });
    public static Task OpenRepeaterBookAsync(Control from) =>
        ShowAsync(from, app => new ImportRepeaterBookWindow { DataContext = new ImportRepeaterBookViewModel(app) });

    public static Task OpenIcs205ExportAsync(Control from) =>
        ShowAsync(from, app => new ImportIcs205ExportWindow { DataContext = new Ics205ExportViewModel(app) });
}
