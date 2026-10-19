using Avalonia.Controls;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

/// <summary>
/// Opens the Program tab's card tools — "Copy to another card…" and "Backups…" — with the main
/// window as owner. Like <see cref="ImportMenu"/>, it finds what the windows need through the main
/// window's view-model, so ProgramView only gains two buttons.
/// </summary>
public static class CardToolsMenu
{
    private static (Window Owner, MainViewModel Main)? Context(Control from) =>
        TopLevel.GetTopLevel(from) is Window { DataContext: MainViewModel main } w ? (w, main) : null;

    public static async Task OpenSyncAsync(Control from)
    {
        if (Context(from) is not { } c) return;
        var vm = new CardSyncViewModel(c.Main.Program, () => c.Main.ScannerSettings.IsDirty);
        await new CardSyncWindow { DataContext = vm }.ShowDialog(c.Owner);
    }

    public static async Task OpenBackupsAsync(Control from)
    {
        if (Context(from) is not { } c) return;
        var window = new BackupsWindow();
        window.DataContext = new BackupsViewModel(c.Main.Program,
            pending => UnsavedChangesWindow.AskAsync(window, pending),
            (heading, message) => ConfirmWindow.AskAsync(window, heading, message, "Restore"),
            () => c.Main.ScannerSettings.IsDirty);
        await window.ShowDialog(c.Owner);
    }
}
