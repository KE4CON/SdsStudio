using SdsStudio.Core;

namespace SdsStudio.Desktop.ViewModels;

// What the "Copy to another card…" and "Backups…" windows need from the Program tab: whether a
// card they are about to write is the one open here with unsaved edits, and a way to re-read the
// card after they have written to it. The file work itself lives in Core (CardSync, CardBackups).
public partial class ProgramViewModel
{
    /// <summary>The card open in the Program tab, if any.</summary>
    public SdCard? OpenCard => _card;

    /// <summary>True when <paramref name="card"/> is the card open here AND it has unsaved edits.</summary>
    public bool HasUnsavedChangesOn(SdCard card) =>
        _card is not null && _card.IsSameCardAs(card) && PendingChanges().HasChanges;

    /// <summary>True when <paramref name="card"/> is the card open here.</summary>
    public bool IsOpenCard(SdCard card) => _card is not null && _card.IsSameCardAs(card);

    /// <summary>
    /// Re-reads the open card from disk (after a restore or a sync wrote to it). Anything unsaved
    /// is dropped, so callers ask first (<see cref="ResolvePendingChangesAsync"/>).
    /// </summary>
    public void ReloadCard()
    {
        if (_card is null) return;
        var selected = SelectedList?.FileName;
        LoadCard(_card.DataRoot);
        if (selected is not null && Lists.FirstOrDefault(e => string.Equals(e.FileName, selected, StringComparison.OrdinalIgnoreCase)) is { } again)
            SelectedList = again;
    }
}
