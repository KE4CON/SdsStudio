using Avalonia.Controls;
using Avalonia.Interactivity;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class ImportRepeaterBookWindow : Window
{
    public ImportRepeaterBookWindow()
    {
        InitializeComponent();
        // Closing mid-search cancels it (nothing has been added to the list until Import).
        Closing += (_, _) => (DataContext as ImportRepeaterBookViewModel)?.Cancel();
    }

    private async void GetToken_Click(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri(ImportRepeaterBookViewModel.TokenPageUrl));

    private async void OpenSite_Click(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri(ImportRepeaterBookViewModel.SiteUrl));

    private async void Details_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is RbRepeaterRow { DetailUrl: { } url })
            await Launcher.LaunchUriAsync(new Uri(url));
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
