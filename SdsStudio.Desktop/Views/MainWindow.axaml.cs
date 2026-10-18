using Avalonia.Controls;

namespace SdsStudio.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    public void SelectLiveTab() => Tabs.SelectedItem = LiveTab;
}
