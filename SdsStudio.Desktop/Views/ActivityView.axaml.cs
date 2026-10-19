using Avalonia.Controls;
using Avalonia.Interactivity;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class ActivityView : UserControl
{
    public ActivityView() => InitializeComponent();

    private async void ExportIcs214_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ActivityViewModel vm && TopLevel.GetTopLevel(this) is Window { DataContext: MainViewModel main })
            await Ics214ExportWindow.OpenAsync(this, vm, main.App);
    }
}
