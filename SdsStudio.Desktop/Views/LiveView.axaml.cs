using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class LiveView : UserControl
{
    private LiveViewModel? _vm;

    public LiveView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PlayRecordingRequested -= OnPlayRecording;
            _vm = DataContext as LiveViewModel;
            if (_vm is not null) _vm.PlayRecordingRequested += OnPlayRecording;
        };
    }

    /// <summary>Opens a saved recording in the computer's default audio player.</summary>
    private async void OnPlayRecording(string path)
    {
        try
        {
            var launcher = TopLevel.GetTopLevel(this)?.Launcher;
            var ok = launcher is not null && await launcher.LaunchFileInfoAsync(new FileInfo(path));
            if (!ok && _vm is not null) _vm.Status = $"No program on this computer would open {path}.";
        }
        catch (Exception ex)
        {
            if (_vm is not null) _vm.Status = $"Couldn't play the recording: {ex.Message}";
        }
    }

    /// <summary>Selects one of the panel tabs (Audio, Rig link, Waterfall, Site analysis) — used by the dev screenshot switch.</summary>
    public void SelectPanel(string header)
    {
        foreach (var item in PanelTabs.Items.OfType<TabItem>())
            if (string.Equals(item.Header as string, header, StringComparison.OrdinalIgnoreCase)) PanelTabs.SelectedItem = item;
    }
}
