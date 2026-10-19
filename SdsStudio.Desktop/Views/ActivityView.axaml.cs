using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SdsStudio.Core;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class ActivityView : UserControl
{
    public ActivityView() => InitializeComponent();

    private async void ExportIcs214_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ActivityViewModel vm && TopLevel.GetTopLevel(this) is Window { DataContext: MainViewModel main })
            await Ics214ExportWindow.OpenAsync(this, vm, main.App);
    }

    /// <summary>"Import from card…": the open card, or a folder the user picks; then the report window.</summary>
    private async void ImportFromCard_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ActivityViewModel vm || TopLevel.GetTopLevel(this) is not Window owner) return;
        var card = vm.OpenCard;
        if (card is null)
        {
            var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = ActivityViewModel.NoCardForImportMessage, AllowMultiple = false,
            });
            if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } path) return;
            if (!SdCard.TryOpen(path, out card) || card is null)
            {
                vm.Status = $"No scanner data (a {SdCard.DataFolderName} folder) was found at {path}. Choose the card itself or its {SdCard.DataFolderName} folder.";
                return;
            }
        }
        var report = await vm.ImportFromCardAsync(card);
        if (report is not null) await new CardImportReportWindow { DataContext = report }.ShowDialog(owner);
    }
}
