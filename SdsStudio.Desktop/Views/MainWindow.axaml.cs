using Avalonia.Controls;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class MainWindow : Window
{
    /// <summary>The user already answered the unsaved-changes prompt for this exit.</summary>
    private bool _exitConfirmed;
    /// <summary>The prompt is on screen (a second close click must not open another).</summary>
    private bool _asking;

    public MainWindow() => InitializeComponent();

    public void SelectLiveTab() => Tabs.SelectedItem = LiveTab;

    /// <summary>Help → About SDS Studio: the About section is at the bottom of the Preferences tab.</summary>
    private void OnAboutClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        Tabs.SelectedItem = PreferencesTab;

    /// <summary>
    /// Window close (the X button, Alt+F4, Cmd+W): when favorites lists have unsaved changes, cancel
    /// the close, ask Save / Don't save / Cancel, and close again only when the answer allows it.
    /// </summary>
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _exitConfirmed) return;
        if (_asking) { e.Cancel = true; return; }
        if (DataContext is not MainViewModel vm || !vm.Program.PendingChanges().HasChanges) return;
        e.Cancel = true;
        if (await ConfirmExitAsync()) Close();
    }

    /// <summary>
    /// The unsaved-changes check for leaving the app. Used by <see cref="OnClosing"/> and, through
    /// <see cref="ShutdownCoordinator"/>, by app-level shutdown requests (macOS Quit, logging out),
    /// so the user is asked once whichever comes first. True = go ahead and exit.
    /// </summary>
    public async Task<bool> ConfirmExitAsync()
    {
        if (_exitConfirmed) return true;
        if (_asking) return false;
        if (DataContext is not MainViewModel vm) return true;
        _asking = true;
        try
        {
            var ok = await UnsavedChangesWindow.ConfirmAsync(this, vm.Program, "close");
            if (!ok) Tabs.SelectedItem = ProgramTab; // show the list (and any errors that blocked the save)
            _exitConfirmed = ok;
            return ok;
        }
        finally { _asking = false; }
    }
}
