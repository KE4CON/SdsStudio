using SdsStudio.Core.Favorites;

namespace SdsStudio.Core.Editing;

public enum EditHistoryAction { Done, Undone, Redone, Cleared }

public sealed class EditHistoryChangedEventArgs(EditHistoryAction action, string? description) : EventArgs
{
    public EditHistoryAction Action { get; } = action;
    /// <summary>The description of the step that was done/undone/redone (null for Cleared).</summary>
    public string? Description { get; } = description;
}

/// <summary>
/// Undo/redo for one <see cref="FavoritesList"/>. Each step stores the list's text before and
/// after the change; because the text form is lossless, undo restores the list byte-for-byte.
///
/// Every change must go through <see cref="Do(string, Action{FavoritesList})"/>. Undo and redo
/// rebuild the list's contents in place (the same <see cref="FavoritesList"/> object), so any
/// node references held from before an undo/redo are stale afterwards — re-read the tree from
/// <see cref="List"/> after the <see cref="Changed"/> event.
///
/// The history is bounded (<see cref="Capacity"/> steps, 100 by default); the oldest steps are
/// dropped first. A change that leaves the text identical is not recorded.
/// </summary>
public sealed class EditHistory
{
    public const int DefaultCapacity = 100;

    private sealed record Step(string Description, string Before, string After);

    private readonly LinkedList<Step> _undo = new();
    private readonly Stack<Step> _redo = new();

    public EditHistory(FavoritesList list, int capacity = DefaultCapacity)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        List = list;
        Capacity = capacity;
    }

    public FavoritesList List { get; }
    public int Capacity { get; }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public int UndoCount => _undo.Count;
    public int RedoCount => _redo.Count;

    /// <summary>"Undo …" text for the next undo, or null.</summary>
    public string? UndoDescription => _undo.Last?.Value.Description;
    /// <summary>"Redo …" text for the next redo, or null.</summary>
    public string? RedoDescription => _redo.TryPeek(out var s) ? s.Description : null;

    /// <summary>Undo descriptions, most recent first.</summary>
    public IReadOnlyList<string> UndoDescriptions => _undo.Reverse().Select(s => s.Description).ToList();
    /// <summary>Redo descriptions, next first.</summary>
    public IReadOnlyList<string> RedoDescriptions => _redo.Select(s => s.Description).ToList();

    public event EventHandler<EditHistoryChangedEventArgs>? Changed;

    /// <summary>Runs <paramref name="change"/> as one undoable step.</summary>
    public bool Do(string description, Action<FavoritesList> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return Do(description, l => { change(l); return true; }, out _);
    }

    /// <summary>Runs <paramref name="change"/> as one undoable step and returns its result.</summary>
    public T Do<T>(string description, Func<FavoritesList, T> change)
    {
        Do(description, change, out var result);
        return result;
    }

    /// <summary>Runs <paramref name="change"/>; the step's description is built from its result.</summary>
    public T Do<T>(Func<FavoritesList, T> change, Func<T, string> describe)
    {
        ArgumentNullException.ThrowIfNull(describe);
        var before = List.ToString();
        var result = Run(change, before);
        Record(describe(result), before);
        return result;
    }

    private bool Do<T>(string description, Func<FavoritesList, T> change, out T result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        var before = List.ToString();
        result = Run(change, before);
        return Record(description, before);
    }

    /// <summary>A change that throws is rolled back, so a failed edit never leaves half a change behind.</summary>
    private T Run<T>(Func<FavoritesList, T> change, string before)
    {
        ArgumentNullException.ThrowIfNull(change);
        try { return change(List); }
        catch
        {
            Restore(before);
            throw;
        }
    }

    private bool Record(string description, string before)
    {
        var after = List.ToString();
        if (string.Equals(before, after, StringComparison.Ordinal)) return false;
        _undo.AddLast(new Step(description, before, after));
        while (_undo.Count > Capacity) _undo.RemoveFirst();
        _redo.Clear();
        Changed?.Invoke(this, new(EditHistoryAction.Done, description));
        return true;
    }

    public bool Undo()
    {
        if (_undo.Last is not { } node) return false;
        var step = node.Value;
        _undo.RemoveLast();
        Restore(step.Before);
        _redo.Push(step);
        Changed?.Invoke(this, new(EditHistoryAction.Undone, step.Description));
        return true;
    }

    public bool Redo()
    {
        if (!_redo.TryPop(out var step)) return false;
        Restore(step.After);
        _undo.AddLast(step);
        Changed?.Invoke(this, new(EditHistoryAction.Redone, step.Description));
        return true;
    }

    /// <summary>Forgets all steps (e.g. after loading a different file). The list is not changed.</summary>
    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke(this, new(EditHistoryAction.Cleared, null));
    }

    private void Restore(string text)
    {
        var parsed = FavoritesList.Parse(text);
        List.Items.Clear();
        List.Items.AddRange(parsed.Items);
        // Text with no line break can't tell us the list's line-ending style; keep the current one.
        if (text.Contains('\n')) List.NewLine = parsed.NewLine;
        if (text.Length > 0) List.EndsWithNewLine = parsed.EndsWithNewLine;
    }
}
