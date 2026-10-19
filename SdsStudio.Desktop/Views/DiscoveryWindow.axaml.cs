using Avalonia.Controls;
using Avalonia.Interactivity;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class DiscoveryWindow : Window
{
    public DiscoveryWindow()
    {
        InitializeComponent();
        Closed += (_, _) => (DataContext as DiscoveryViewModel)?.Detach();
    }

    private DiscoveryViewModel? Vm => DataContext as DiscoveryViewModel;

    private void ItemList_SelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        Vm?.SetSelection(ItemList.SelectedItems?.OfType<DiscoveryItemRow>().ToList() ?? new List<DiscoveryItemRow>());

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
