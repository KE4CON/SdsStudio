using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

/// <summary>"Copy to another card…" — dialog plumbing only; <see cref="CardSyncViewModel"/> decides.</summary>
public partial class CardSyncWindow : Window
{
    public CardSyncWindow() => InitializeComponent();

    private CardSyncViewModel Vm => (CardSyncViewModel)DataContext!;

    private async Task<string?> PickFolderAsync(string title)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private async void BrowseSource_Click(object? sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync("Select the card to copy FROM (or its BCDx36HP folder)") is { } path) Vm.SourcePath = path;
    }

    private async void BrowseTarget_Click(object? sender, RoutedEventArgs e)
    {
        if (await PickFolderAsync("Select the other radio's card to copy TO (or its BCDx36HP folder)") is { } path) Vm.TargetPath = path;
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
