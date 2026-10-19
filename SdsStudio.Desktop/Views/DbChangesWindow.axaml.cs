using Avalonia.Controls;
using Avalonia.Interactivity;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

/// <summary>"Check against database…" (Program tab toolbar): what changed in the HPDB since the open list was made.</summary>
public partial class DbChangesWindow : Window
{
    public DbChangesWindow()
    {
        InitializeComponent();
        Opened += async (_, _) => await ((DbChangesViewModel)DataContext!).CheckAsync();
    }

    /// <summary>Opens the window for the Program tab's open list; Apply runs through that tab's undo history.</summary>
    public static async Task OpenAsync(Control from, ProgramViewModel program)
    {
        if (TopLevel.GetTopLevel(from) is not Window { DataContext: MainViewModel main } owner) return;
        var vm = new DbChangesViewModel(main.App, program.RunUndoableEdit);
        await new DbChangesWindow { DataContext = vm }.ShowDialog(owner);
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
