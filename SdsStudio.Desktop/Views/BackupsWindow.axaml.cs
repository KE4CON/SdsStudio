using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SdsStudio.Desktop.Views;

/// <summary>"Backups…" — dialog plumbing only; <see cref="ViewModels.BackupsViewModel"/> decides.</summary>
public partial class BackupsWindow : Window
{
    public BackupsWindow() => InitializeComponent();

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
