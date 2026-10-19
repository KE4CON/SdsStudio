using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class CardImportReportWindow : Window
{
    public CardImportReportWindow() => InitializeComponent();

    private async void Copy_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is CardImportReportViewModel vm && Clipboard is { } clipboard)
            await clipboard.SetTextAsync(vm.ToText());
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
