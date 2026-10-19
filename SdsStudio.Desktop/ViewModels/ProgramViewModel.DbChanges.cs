using SdsStudio.Core.Favorites;

namespace SdsStudio.Desktop.ViewModels;

// The "Check against database…" window applies its changes through the Program tab's own edit
// runner, so each Apply is one undoable step in this list's EditHistory (not an outside edit that
// would clear the history).
public partial class ProgramViewModel
{
    /// <summary>
    /// Runs <paramref name="change"/> on the open list as one undoable step and redraws the tree and
    /// channel list (renames and additions change what they show). True when the list changed.
    /// </summary>
    public bool RunUndoableEdit(string description, Action<FavoritesList> change)
    {
        if (!Edit(description, change)) return false;
        RebuildKeepingSelection();
        Status = $"{description}. Undo (Ctrl+Z) takes it back; Save to card writes it.";
        return true;
    }
}
