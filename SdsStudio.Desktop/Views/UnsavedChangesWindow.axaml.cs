using Avalonia.Controls;
using Avalonia.Interactivity;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

/// <summary>
/// The unsaved-changes prompt (Save / Don't save / Cancel) and the "not saved" notice that follows
/// a blocked save. Dialog plumbing only: <see cref="ProgramViewModel.ResolvePendingChangesAsync"/>
/// decides whether to ask and what each answer does.
/// </summary>
public partial class UnsavedChangesWindow : Window
{
    public UnsavedChangesWindow() => InitializeComponent();

    /// <summary>Asks the question in <paramref name="pending"/>. Closing the window counts as Cancel.</summary>
    public static async Task<PendingChangesChoice> AskAsync(Window owner, PendingChangesSummary pending)
    {
        var w = new UnsavedChangesWindow();
        w.MessageText.Text = pending.Message;
        w.DetailText.Text = "Save writes them to the card the same way Save to card does (a backup is made first). "
                            + "Don't save throws them away. Cancel takes you back with nothing lost.";
        w.DetailText.IsVisible = true;
        return await w.ShowDialog<PendingChangesChoice?>(owner) ?? PendingChangesChoice.Cancel;
    }

    /// <summary>
    /// Runs the whole prompt for <paramref name="vm"/>: asks only when something is unsaved, and
    /// when Save is blocked says so (with the reason) and returns false. True = go ahead.
    /// </summary>
    /// <param name="notDone">What will not happen if the save is blocked, e.g. "close" or "open the other card".</param>
    public static async Task<bool> ConfirmAsync(Window owner, ProgramViewModel vm, string notDone)
    {
        var outcome = await vm.ResolvePendingChangesAsync(p => AskAsync(owner, p));
        if (outcome == PendingChangesOutcome.SaveBlocked)
            await ShowNoticeAsync(owner, "Not saved",
                $"Your changes were not saved, so SDS Studio did not {notDone}. Nothing was lost — your changes are still there.",
                vm.Status + " The Program tab lists what needs fixing.");
        return outcome == PendingChangesOutcome.Continue;
    }

    /// <summary>A one-button notice, e.g. "Not saved" with the reason.</summary>
    public static Task ShowNoticeAsync(Window owner, string heading, string message, string? detail = null)
    {
        var w = new UnsavedChangesWindow { Title = heading };
        w.Heading.Text = heading;
        w.MessageText.Text = message;
        w.DetailText.Text = detail ?? "";
        w.DetailText.IsVisible = detail is not null;
        w.SaveButton.IsVisible = w.DontSaveButton.IsVisible = w.CancelButton.IsVisible = false;
        w.SaveButton.IsDefault = false;
        w.CancelButton.IsCancel = false;
        w.OkButton.IsVisible = true;
        w.OkButton.IsDefault = w.OkButton.IsCancel = true;
        return w.ShowDialog(owner);
    }

    private void Save_Click(object? sender, RoutedEventArgs e) => Close(PendingChangesChoice.Save);
    private void DontSave_Click(object? sender, RoutedEventArgs e) => Close(PendingChangesChoice.DontSave);
    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(PendingChangesChoice.Cancel);
}
