using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class PreferencesView : UserControl
{
    public PreferencesView() => InitializeComponent();

    private PreferencesViewModel? Vm => DataContext as PreferencesViewModel;
    private IStorageProvider Storage => TopLevel.GetTopLevel(this)!.StorageProvider;

    /// <summary>The tab's content is attached each time the tab is opened: pick up what other tabs saved meanwhile.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Vm is { HasUnsavedChanges: false } vm) vm.Reload();
    }

    private async void BrowseActivity_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Where should the activity database be kept?",
            SuggestedFileName = Path.GetFileName(vm.EffectiveActivityDatabasePath),
            DefaultExtension = "db",
            ShowOverwritePrompt = false, // an existing database is opened, not replaced
            FileTypeChoices = new[] { new FilePickerFileType("SQLite database") { Patterns = new[] { "*.db" } } },
        });
        if (file?.TryGetLocalPath() is { } path) vm.ActivityDatabasePath = path;
    }

    private async void BrowseRecordings_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var folders = await Storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose the recordings folder", AllowMultiple = false,
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path) vm.RecordingsFolder = path;
    }

    private async void BrowseWhisper_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        var files = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a Whisper model file (ggml-*.bin)", AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Whisper model") { Patterns = new[] { "*.bin" } },
                FilePickerFileTypes.All,
            },
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) vm.WhisperModelPath = path;
    }
}
