using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class ProgramView : UserControl
{
    private ProgramViewModel? _vm;
    /// <summary>True while the view copies the view-model's selection into the controls (so it isn't echoed back).</summary>
    private bool _applyingSelection;

    public ProgramView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as ProgramViewModel);
        // A selection pushed before the controls are loaded (card opened at startup) is applied once they are.
        SystemTree.Loaded += (_, _) => OnSelectionRestored(this, EventArgs.Empty);
        ChannelList.Loaded += (_, _) => OnSelectionRestored(this, EventArgs.Empty);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    private ProgramViewModel Vm => (ProgramViewModel)DataContext!;
    private IStorageProvider Storage => TopLevel.GetTopLevel(this)!.StorageProvider;

    private void Attach(ProgramViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm)) return;
        if (_vm is not null)
        {
            _vm.SelectionRestored -= OnSelectionRestored;
            _vm.WriteSystemClipboard = null;
            _vm.ReadSystemClipboard = null;
        }
        _vm = vm;
        if (vm is null) return;

        vm.SelectionRestored += OnSelectionRestored;
        vm.WriteSystemClipboard = async text => { if (Clipboard is { } c) await c.SetTextAsync(text); };
        vm.ReadSystemClipboard = async () => Clipboard is { } c ? await c.TryGetTextAsync() : null;
        OnSelectionRestored(vm, EventArgs.Empty);
    }

    /// <summary>
    /// Ctrl+Z / Ctrl+Y / Ctrl+Shift+Z / Ctrl+X / Ctrl+C / Ctrl+V (Cmd on macOS), and Delete on
    /// the tree or channel list. Not KeyBindings: a text box passes Ctrl+Z on when it has nothing
    /// of its own to undo (and Ctrl+X/C when no text is selected), which would undo or cut list
    /// items while the user is typing. Keys pressed in any text-entry control are left alone.
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _vm is null || e.Source is not Visual source) return;
        if (source.FindAncestorOfType<TextBox>(includeSelf: true) is not null) return;
        var inList = source.FindAncestorOfType<TreeView>(includeSelf: true) == SystemTree
                     || source.FindAncestorOfType<ListBox>(includeSelf: true) == ChannelList;
        var command = Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;
        if (_vm.FindShortcut(e.Key, e.KeyModifiers, command, inList) is not { } shortcut) return;
        if (shortcut.Command.CanExecute(null)) shortcut.Command.Execute(null);
        e.Handled = true;
    }

    private IClipboard? Clipboard => TopLevel.GetTopLevel(this)?.Clipboard;

    private void SystemTree_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_applyingSelection || _vm is null) return;
        _vm.SetTreeSelection(SystemTree.SelectedItems.OfType<TreeNodeViewModel>().ToList());
    }

    private void ChannelList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_applyingSelection || _vm is null) return;
        _vm.SetChannelSelection(ChannelList.SelectedItems?.OfType<ChannelViewModel>().ToList() ?? new List<ChannelViewModel>());
    }

    /// <summary>Shows the view-model's selection (after a rebuild, undo/redo or paste) in the tree and channel list.</summary>
    private void OnSelectionRestored(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        _applyingSelection = true;
        try
        {
            Sync(SystemTree.SelectedItems, _vm.SelectedNodes);
            if (ChannelList.SelectedItems is { } channels) Sync(channels, _vm.SelectedChannels);
        }
        finally { _applyingSelection = false; }
        if (_vm.SelectedChannels.Count > 0) ChannelList.ScrollIntoView(_vm.SelectedChannels[0]);
    }

    private static void Sync<T>(System.Collections.IList target, IReadOnlyList<T> wanted)
    {
        var current = target.OfType<T>().ToList();
        if (current.Count == wanted.Count && current.All(wanted.Contains)) return;
        target.Clear();
        foreach (var w in wanted) target.Add(w);
    }

    private async void OpenCard_Click(object? sender, RoutedEventArgs e)
    {
        var folders = await Storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select the scanner's SD card (or its BCDx36HP folder)",
            AllowMultiple = false,
        });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } path) return;
        // Opening a card replaces every list opened this session: ask before unsaved edits are dropped.
        if (TopLevel.GetTopLevel(this) is Window owner && !await UnsavedChangesWindow.ConfirmAsync(owner, Vm, "open the other card")) return;
        Vm.LoadCard(path);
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
    private async void ImportRepeaterBook_Click(object? sender, RoutedEventArgs e) => await ImportMenu.OpenRepeaterBookAsync(this);
    private async void ExportIcs205_Click(object? sender, RoutedEventArgs e) => await ImportMenu.OpenIcs205ExportAsync(this);

    // Card tools — the windows live in Views/CardSyncWindow and Views/BackupsWindow.
    private async void CopyToCard_Click(object? sender, RoutedEventArgs e) => await CardToolsMenu.OpenSyncAsync(this);
    private async void Backups_Click(object? sender, RoutedEventArgs e) => await CardToolsMenu.OpenBackupsAsync(this);
    private async void CheckDatabase_Click(object? sender, RoutedEventArgs e) => await DbChangesWindow.OpenAsync(this, Vm);
    private async void Discovery_Click(object? sender, RoutedEventArgs e) => await ImportMenu.OpenDiscoveryAsync(this);
}
