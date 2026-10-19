using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SdsStudio.Desktop.Views;

/// <summary>A yes/no question (e.g. "Restore this backup?"). Cancel is the default; closing the window counts as Cancel.</summary>
public partial class ConfirmWindow : Window
{
    public ConfirmWindow() => InitializeComponent();

    public static async Task<bool> AskAsync(Window owner, string heading, string message, string yesText)
    {
        var w = new ConfirmWindow { Title = heading };
        w.Heading.Text = heading;
        w.MessageText.Text = message;
        w.YesButton.Content = yesText;
        return await w.ShowDialog<bool?>(owner) ?? false;
    }

    private void Yes_Click(object? sender, RoutedEventArgs e) => Close(true);
    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
