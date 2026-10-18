namespace SdsStudio.Desktop.ViewModels;

/// <summary>The user's answer to the unsaved-changes prompt.</summary>
public enum PendingChangesChoice { Save, DontSave, Cancel }

/// <summary>What happens after the unsaved-changes prompt.</summary>
public enum PendingChangesOutcome
{
    /// <summary>Go ahead (nothing was unsaved, the user chose Don't save, or the save worked).</summary>
    Continue,
    /// <summary>The user chose Cancel (or closed the prompt): stay where you are.</summary>
    Cancelled,
    /// <summary>The user chose Save but it did not happen (validation errors, or the card couldn't be written). Stay; Status says why.</summary>
    SaveBlocked,
}

/// <summary>What would be lost: the favorites lists with unsaved edits, and whether f_list.cfg's favorites-list quick keys changed.</summary>
public sealed record PendingChangesSummary(IReadOnlyList<string> ListNames, bool QuickKeysChanged)
{
    public static readonly PendingChangesSummary None = new(Array.Empty<string>(), false);

    public bool HasChanges => ListNames.Count > 0 || QuickKeysChanged;

    /// <summary>The prompt's question, e.g. "You have unsaved changes in 2 favorites lists: My Local, Second. Save them to the card before continuing?"</summary>
    public string Message
    {
        get
        {
            const string question = " Save them to the card before continuing?";
            if (ListNames.Count == 0)
                return QuickKeysChanged ? "You have unsaved changes to the favorites-list quick keys (f_list.cfg)." + question : "";
            var n = ListNames.Count;
            return $"You have unsaved changes in {n} favorites {(n == 1 ? "list" : "lists")}: {string.Join(", ", ListNames)}"
                   + (QuickKeysChanged ? ", and in the favorites-list quick keys (f_list.cfg)" : "")
                   + "." + question;
        }
    }
}

// Unsaved-changes prompt (before opening another card, and before the window closes). The
// view shows the dialog; the decisions — whether to ask at all, and what each answer does —
// live here so they can be tested without a window.
public partial class ProgramViewModel
{
    /// <summary>The favorites lists (and f_list.cfg) with unsaved changes, in the order they appear in f_list.cfg.</summary>
    public PendingChangesSummary PendingChanges()
    {
        // Other tabs (Map, Database, imports) edit the open list in place, so look again.
        foreach (var s in _sessions.Values) s.Recheck();
        RefreshDirty();
        var order = Lists.Select((e, i) => (e.FileName, i)).ToDictionary(x => x.FileName, x => x.i, StringComparer.OrdinalIgnoreCase);
        var names = _sessions.Values.Where(s => s.Dirty)
            .OrderBy(s => order.TryGetValue(s.Entry.FileName, out var i) ? i : int.MaxValue)
            .Select(s => s.Entry.UserName)
            .ToList();
        return names.Count == 0 && !_indexDirty ? PendingChangesSummary.None : new PendingChangesSummary(names, _indexDirty);
    }

    /// <summary>
    /// Saves every changed list and f_list.cfg through the normal Save to card path, so validation
    /// errors still block it. Returns true when nothing is left unsaved.
    /// </summary>
    public Task<bool> SaveAllAsync() => Task.FromResult(SaveCore());

    /// <summary>
    /// Asks <paramref name="ask"/> what to do when there are unsaved changes (and does not ask
    /// when there are none), then acts on the answer: Save runs <see cref="SaveAllAsync"/>,
    /// Don't save goes ahead, Cancel stays.
    /// </summary>
    public async Task<PendingChangesOutcome> ResolvePendingChangesAsync(Func<PendingChangesSummary, Task<PendingChangesChoice>> ask)
    {
        var pending = PendingChanges();
        if (!pending.HasChanges) return PendingChangesOutcome.Continue;
        switch (await ask(pending))
        {
            case PendingChangesChoice.DontSave:
                return PendingChangesOutcome.Continue;
            case PendingChangesChoice.Save:
                return await SaveAllAsync() ? PendingChangesOutcome.Continue : PendingChangesOutcome.SaveBlocked;
            default:
                Status = "Cancelled — your unsaved changes are still here.";
                return PendingChangesOutcome.Cancelled;
        }
    }
}
