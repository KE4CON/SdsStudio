using Avalonia.Controls;
using Avalonia.Interactivity;
using SdsStudio.Core.Trip;

namespace SdsStudio.Desktop.Views;

/// <summary>Asks for the travel list's name. Returns null when cancelled. The name rules are <see cref="TravelList.CheckName"/>.</summary>
public partial class TravelListWindow : Window
{
    public TravelListWindow() => InitializeComponent();

    public static Task<string?> AskAsync(Window owner, string defaultName, string note)
    {
        var w = new TravelListWindow();
        w.NameBox.Text = defaultName;
        w.NoteText.Text = note;
        w.Opened += (_, _) => { w.NameBox.Focus(); w.NameBox.SelectAll(); };
        return w.ShowDialog<string?>(owner);
    }

    private void Create_Click(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text ?? "";
        if (TravelList.CheckName(name) is { } problem)
        {
            ErrorText.Text = problem;
            ErrorText.IsVisible = true;
            return;
        }
        Close(TravelList.CleanName(name));
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(null);
}
