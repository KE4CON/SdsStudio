using Avalonia.Controls;
using Avalonia.Interactivity;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class ImportRadioReferenceWindow : Window
{
    public ImportRadioReferenceWindow()
    {
        InitializeComponent();
        // Closing mid-download cancels it (the importer leaves the list untouched when cancelled).
        Closing += (_, _) => (DataContext as ImportRadioReferenceViewModel)?.Cancel();
    }

    private async void GetAppKey_Click(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri(ImportRadioReferenceViewModel.AppKeyUrl));

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
