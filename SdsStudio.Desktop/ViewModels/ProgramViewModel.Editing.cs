using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Validation;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// A keyboard shortcut of the Program tab. The view's KeyDown handler looks each key press up with
/// <see cref="ProgramViewModel.FindShortcut"/> (not KeyBindings — see ProgramView.OnKeyDown for why).
/// </summary>
public sealed record ProgramShortcut(string Name, Key Key, KeyModifiers Modifiers, ICommand Command);

/// <summary>Where the selection sat, as index paths, so it can be found again after undo/redo rebuilds the list.</summary>
internal sealed record SelectionPaths(IReadOnlyList<int[]> Nodes, IReadOnlyList<int[]> Channels, EditPane Pane);

// Phase 6 editing tools: multi-select, undo/redo, cut/copy/paste, sort, number tags, avoid.
// All list changes run through Edit(...) → EditHistory.Do, so each is one undoable step.
public partial class ProgramViewModel : IQuickKeyHost
{
    private readonly List<TreeNodeViewModel> _selectedNodes = new();
    private readonly List<ChannelViewModel> _selectedChannels = new();
    private bool _rebuilding;
    private bool _lastDoRecorded;
    private SelectionPaths? _pendingRestore;
    private NodeClipboard? _clipboard;
    private string? _clipboardText;

    // ------------------------------------------------------------------ selection

    /// <summary>Selected systems/departments/sites, in tree order.</summary>
    public IReadOnlyList<TreeNodeViewModel> SelectedNodes => _selectedNodes;

    /// <summary>Selected channels/talkgroups, in list order.</summary>
    public IReadOnlyList<ChannelViewModel> SelectedChannels => _selectedChannels;

    /// <summary>Raised after the view-model changes the selection itself (rebuild, undo, paste) so the view can show it.</summary>
    public event EventHandler? SelectionRestored;

    /// <summary>The pane Cut/Copy/Delete act on: wherever the user last selected.</summary>
    public EditPane ActivePane { get; private set; } = EditPane.Tree;

    /// <summary>The first selected tree item. Setting it selects just that item.</summary>
    public TreeNodeViewModel? SelectedNode
    {
        get => _selectedNodes.FirstOrDefault();
        set => ApplyTreeSelection(value is null ? Array.Empty<TreeNodeViewModel>() : new[] { value }, fromUser: false);
    }

    /// <summary>The channel shown in the single-item editor (only when exactly one is selected). Setting it selects just that row.</summary>
    public ChannelViewModel? SelectedChannel
    {
        get => _selectedChannels.Count == 1 ? _selectedChannels[0] : null;
        set => ApplyChannelSelection(value is null ? Array.Empty<ChannelViewModel>() : new[] { value }, fromUser: false);
    }

    public bool ShowChannelEditor => _selectedChannels.Count == 1;
    public bool ShowBulkEdit => _selectedChannels.Count >= 2;
    /// <summary>Department names are shown on each row when the list mixes several departments.</summary>
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] public partial bool ShowDepartmentColumn { get; set; }

    /// <summary>e.g. "Selected: 3 channels" — what Cut/Copy/Delete will act on.</summary>
    public string SelectionSummary
    {
        get
        {
            var nodes = CopySource();
            return nodes.Count == 0 ? "Nothing selected" : $"Selected: {NodeTree.Summarize(nodes)}";
        }
    }

    /// <summary>Called by the view when the user changes the tree selection (Ctrl/Shift-click supported).</summary>
    public void SetTreeSelection(IEnumerable<TreeNodeViewModel> nodes) => ApplyTreeSelection(nodes, fromUser: true);

    /// <summary>Called by the view when the user changes the channel-list selection.</summary>
    public void SetChannelSelection(IEnumerable<ChannelViewModel> rows) => ApplyChannelSelection(rows, fromUser: true);

    private void ApplyTreeSelection(IEnumerable<TreeNodeViewModel> nodes, bool fromUser)
    {
        if (_rebuilding) return;
        var wanted = nodes.ToHashSet();
        var ordered = Tree.SelectMany(t => t.Descendants()).Where(wanted.Contains).ToList();
        if (fromUser) ActivePane = EditPane.Tree;
        if (ordered.SequenceEqual(_selectedNodes)) { OnSelectionChanged(); return; }
        _selectedNodes.Clear();
        _selectedNodes.AddRange(ordered);
        _rebuilding = true;
        try { BuildChannelRows(null); }
        finally { _rebuilding = false; }
        OnSelectionChanged();
        QuickKeys.Refresh();
        SelectionRestored?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyChannelSelection(IEnumerable<ChannelViewModel> rows, bool fromUser)
    {
        if (_rebuilding) return;
        var wanted = rows.ToHashSet();
        var ordered = Channels.Where(wanted.Contains).ToList();
        if (fromUser && ordered.Count > 0) ActivePane = EditPane.Channels;
        if (ordered.SequenceEqual(_selectedChannels)) { OnSelectionChanged(); return; }
        _selectedChannels.Clear();
        _selectedChannels.AddRange(ordered);
        OnSelectionChanged();
        if (!fromUser) SelectionRestored?.Invoke(this, EventArgs.Empty);
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedNode));
        OnPropertyChanged(nameof(SelectedNodes));
        OnPropertyChanged(nameof(SelectedChannel));
        OnPropertyChanged(nameof(SelectedChannels));
        OnPropertyChanged(nameof(ShowChannelEditor));
        OnPropertyChanged(nameof(ShowBulkEdit));
        OnPropertyChanged(nameof(SelectionSummary));
        OnPropertyChanged(nameof(RenumberTargetText));
        BulkEdit.SetTargets(_selectedChannels.Select(c => c.Node).ToList());
        NotifyEditCommands();
    }

    /// <summary>Departments covered by the tree selection (a selected system covers all its departments), in tree order.</summary>
    private List<GroupNode> CoveredDepartments() =>
        _selectedNodes.SelectMany(n => n.Node switch
            {
                SystemNode s => s.Children.OfType<GroupNode>(),
                GroupNode g => new[] { g },
                _ => Enumerable.Empty<GroupNode>(),
            })
            .Distinct()
            .ToList();

    /// <summary>Systems covered by the tree selection, in tree order.</summary>
    private List<SystemNode> CoveredSystems() => _selectedNodes.Select(n => n.System).Distinct().ToList();

    private void BuildChannelRows(IEnumerable<ChannelNode>? select)
    {
        Channels.Clear();
        _selectedChannels.Clear();
        var departments = CoveredDepartments();
        ShowDepartmentColumn = departments.Count > 1;
        foreach (var g in departments)
            foreach (var c in g.Children.OfType<ChannelNode>())
                Channels.Add(new ChannelViewModel(c, g, EditChannelField) { ShowDepartment = ShowDepartmentColumn });
        var wanted = select?.ToHashSet();
        if (wanted is not null) _selectedChannels.AddRange(Channels.Where(c => wanted.Contains(c.Node)));
        if (_selectedChannels.Count == 0 && Channels.Count > 0) _selectedChannels.Add(Channels[0]);
    }

    /// <summary>
    /// Re-reads the tree (and the channel list) from the list, then selects the given nodes where
    /// they still exist. Nodes are matched by reference, so call it with live nodes from the list.
    /// </summary>
    private void RebuildTree(IEnumerable<HpdNode>? selectNodes, IEnumerable<ChannelNode>? selectChannels)
    {
        var wanted = selectNodes?.ToHashSet() ?? new HashSet<HpdNode>();
        _rebuilding = true;
        try
        {
            Tree.Clear();
            _selectedNodes.Clear();
            if (_list is not null)
                foreach (var s in _list.Systems) Tree.Add(TreeNodeViewModel.Build(s));
            _selectedNodes.AddRange(Tree.SelectMany(t => t.Descendants()).Where(n => wanted.Contains(n.Node)));
            BuildChannelRows(selectChannels);
        }
        finally { _rebuilding = false; }
        OnSelectionChanged();
        SelectionRestored?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Keeps the current selection (by node reference) across a rebuild.</summary>
    private void RebuildKeepingSelection() =>
        RebuildTree(_selectedNodes.Select(n => n.Node).ToList(), _selectedChannels.Select(c => c.Node).ToList());

    private SelectionPaths? CaptureSelection()
    {
        if (_list is null) return null;
        var list = _list;
        return new SelectionPaths(
            _selectedNodes.Select(n => NodePath.Of(list, n.Node)).OfType<int[]>().ToList(),
            _selectedChannels.Select(c => NodePath.Of(list, c.Node)).OfType<int[]>().ToList(),
            ActivePane);
    }

    private void RestoreSelection(SelectionPaths? paths)
    {
        if (_list is null || paths is null) { RebuildTree(null, null); return; }
        var list = _list;
        var nodes = paths.Nodes.Select(p => NodePath.Resolve(list, p)).OfType<HpdNode>().Where(n => n is SystemNode or GroupNode or Site).ToList();
        var channels = paths.Channels.Select(p => NodePath.Resolve(list, p)).OfType<ChannelNode>().ToList();
        if (nodes.Count == 0)
        {
            // The selected item no longer exists (e.g. undoing its paste): fall back to the
            // department of a surviving channel, else nothing.
            nodes.AddRange(channels.Select(c => NodeTree.TryFindParent(list, c, out var p, out _) ? p as HpdNode : null).OfType<HpdNode>().Distinct());
        }
        ActivePane = paths.Pane;
        RebuildTree(nodes, channels);
    }

    // ------------------------------------------------------------------ the edit runner

    /// <summary>
    /// Runs <paramref name="change"/> as one undoable step on the current list. Returns true
    /// when the list actually changed. A change that throws is rolled back by
    /// <see cref="EditHistory"/> and reported in <see cref="Status"/>.
    /// </summary>
    private bool Edit(string description, Action<FavoritesList> change)
    {
        if (_session is null) return false;
        bool done;
        try { done = _session.History.Do(description, change); }
        catch (Exception ex)
        {
            Status = $"{description} failed and was rolled back: {ex.Message}";
            return false;
        }
        if (done) ListChangedHere();
        return done;
    }

    /// <summary>Runs a change that returns a result; the undo description is built from the result.</summary>
    private T? Edit<T>(Func<FavoritesList, T> change, Func<T, string> describe) where T : class
    {
        if (_session is null) return null;
        _lastDoRecorded = false;
        T result;
        try { result = _session.History.Do(change, describe); }
        catch (Exception ex)
        {
            Status = $"The change failed and was rolled back: {ex.Message}";
            return null;
        }
        if (_lastDoRecorded) ListChangedHere();
        return result;
    }

    /// <summary>Edit runner handed to each channel row.</summary>
    private bool EditChannelField(string description, Action change) => Edit(description, _ => change());

    /// <summary>After a change made here: tell the other tabs, update dirty flag and derived views.</summary>
    private void ListChangedHere()
    {
        _app.NotifyListEdited(this);
        RefreshDirty();
        RefreshNumberTagProblems();
        QuickKeys.Refresh();
    }

    private void OnHistoryChanged(ListSession session, EditHistoryChangedEventArgs e)
    {
        if (session != _session) return;
        if (e.Action == EditHistoryAction.Done) _lastDoRecorded = true;
        UpdateHistoryState();
        if (e.Action is EditHistoryAction.Undone or EditHistoryAction.Redone)
        {
            // Undo/redo rebuilt the list's contents in place: every node object changed, so
            // re-read the tree and find the selection again by position.
            var restore = _pendingRestore;
            _pendingRestore = null;
            RestoreSelection(restore);
            ListChangedHere();
        }
    }

    private void OnListEditedElsewhere(object? sender)
    {
        if (sender == this || _session is null) return;
        var hadHistory = _session.History.CanUndo || _session.History.CanRedo;
        // Undo steps hold whole-list snapshots taken before the other tab's change; undoing one
        // now would silently throw that change away too, so the history has to go.
        _session.History.Clear();
        RebuildKeepingSelection();
        RefreshDirty();
        RefreshNumberTagProblems();
        QuickKeys.Refresh();
        if (hadHistory)
            Status = $"{SourceName(sender)} changed this list, so Undo/Redo history was cleared (undoing older steps would also have undone that change).";
    }

    private static string SourceName(object? sender) => sender switch
    {
        MapViewModel => "The Map tab",
        DatabaseViewModel => "The Database tab",
        ActivityViewModel => "The Activity tab",
        ImportChirpViewModel or ImportIcs205ViewModel or ImportRadioReferenceViewModel => "An import",
        _ => "Another tab",
    };

    private static void OnUiThread(Action action)
    {
        // Tests have no Avalonia application (and no UI thread); run directly there.
        if (Avalonia.Application.Current is null || Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    // ------------------------------------------------------------------ undo / redo

    public bool CanUndo => _session?.History.CanUndo == true;
    public bool CanRedo => _session?.History.CanRedo == true;
    public string UndoTip => _session?.History.UndoDescription is { } d ? $"Undo: {d} (Ctrl+Z)" : "Nothing to undo";
    public string RedoTip => _session?.History.RedoDescription is { } d ? $"Redo: {d} (Ctrl+Y)" : "Nothing to redo";

    private void UpdateHistoryState()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(UndoTip));
        OnPropertyChanged(nameof(RedoTip));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (_session is null) return;
        var description = _session.History.UndoDescription;
        _pendingRestore = CaptureSelection();
        if (_session.History.Undo()) Status = $"Undone: {description}.";
        _pendingRestore = null;
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (_session is null) return;
        var description = _session.History.RedoDescription;
        _pendingRestore = CaptureSelection();
        if (_session.History.Redo()) Status = $"Redone: {description}.";
        _pendingRestore = null;
    }

    // ------------------------------------------------------------------ cut / copy / paste

    /// <summary>The view sets these to reach the operating system clipboard (tests leave them null).</summary>
    public Func<string, Task>? WriteSystemClipboard { get; set; }
    public Func<Task<string?>>? ReadSystemClipboard { get; set; }

    /// <summary>"Clipboard: 2 channels" or "Clipboard: empty".</summary>
    public string ClipboardSummary => _clipboard is null || _clipboard.IsEmpty ? "Clipboard: empty" : $"Clipboard: {_clipboard.Summary}";

    private List<HpdNode> CopySource() =>
        ActivePane == EditPane.Channels && _selectedChannels.Count > 0
            ? _selectedChannels.Select(c => (HpdNode)c.Node).ToList()
            : _selectedNodes.Select(n => n.Node).ToList();

    private bool HasSelection => _list is not null && CopySource().Count > 0;
    private bool CanPasteNow => _list is not null && (_clipboard is not null || ReadSystemClipboard is not null);

    private void NotifyEditCommands()
    {
        CutCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
        PasteCommand.NotifyCanExecuteChanged();
        DeleteSelectionCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ClipboardSummary));
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task Copy()
    {
        var nodes = CopySource();
        if (nodes.Count == 0) { Status = "Select something to copy first."; return; }
        _clipboard = NodeClipboard.Copy(nodes);
        Status = $"Copied {_clipboard.Summary}. Select where it should go (in this or another favorites list) and press Paste (Ctrl+V).";
        await PublishClipboardAsync();
        NotifyEditCommands();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task Cut()
    {
        if (_list is null) return;
        var nodes = CopySource();
        if (nodes.Count == 0) { Status = "Select something to cut first."; return; }
        var clip = NodeClipboard.Copy(nodes);
        var list = _list;
        // After a tree cut, select the parent of the first item cut (if it is in the tree).
        HpdNode? parent = NodeTree.TryFindParent(list, nodes[0], out var p, out _) ? p as HpdNode : null;
        var pane = ActivePane;
        if (!Edit($"Cut {clip.Summary}", l => { foreach (var n in nodes) l.Remove(n); })) return;
        _clipboard = clip;
        if (pane == EditPane.Channels) RebuildTree(_selectedNodes.Select(n => n.Node).ToList(), null);
        else RebuildTree(parent is null ? null : new[] { parent }, null);
        Status = $"Cut {clip.Summary}. Select where it should go and press Paste (Ctrl+V).";
        await PublishClipboardAsync();
        NotifyEditCommands();
    }

    [RelayCommand(CanExecute = nameof(CanPasteNow))]
    private async Task Paste()
    {
        if (_list is null) return;
        var clip = await ResolveClipboardAsync();
        if (clip is null) return;
        var list = _list;
        var (target, index) = PasteTarget(clip, list);
        if (target is null)
        {
            Status = "Select where to paste first: a department for channels or talkgroups, a system for departments or sites, a site for site frequencies.";
            return;
        }
        if (clip.WhyCannotPaste(list, target) is { } why) { Status = $"Can't paste here. {why}"; return; }

        var result = Edit(l => clip.Paste(l, target, index), r => r.Message.TrimEnd('.'));
        if (result is null) return;
        if (!result.Success) { Status = $"Can't paste here. {result.Message}"; return; }

        Issues.Clear();
        foreach (var w in result.Warnings) Issues.Add(w);
        if (result.Pasted.All(n => n is ChannelNode))
            RebuildTree(_selectedNodes.Select(n => n.Node).ToList(), result.Pasted.OfType<ChannelNode>().ToList());
        else if (result.Pasted.All(n => n is SiteFrequency))
            RebuildKeepingSelection();
        else
        {
            ActivePane = EditPane.Tree;
            RebuildTree(result.Pasted, null);
        }
        Status = result.Message + (result.Warnings.Count > 0 ? $" {result.Warnings.Count} warning(s) are listed below." : "");
    }

    /// <summary>
    /// Where the clipboard goes: systems → the list (after the selected system); departments
    /// and sites → the selected item's system; channels/talkgroups → the department of the
    /// selected channel (after it) or the selected department; site frequencies → the selected site.
    /// </summary>
    private (object? Target, int? Index) PasteTarget(NodeClipboard clip, FavoritesList list)
    {
        var items = clip.Items;
        if (items.All(i => i is SystemNode))
        {
            var sys = SelectedNode?.System;
            var at = sys is null ? -1 : list.Items.IndexOf(sys);
            return (list, at < 0 ? null : at + 1);
        }
        if (items.All(i => i is GroupNode or Site)) return (SelectedNode?.System, null);
        if (ActivePane == EditPane.Channels && _selectedChannels.LastOrDefault() is { Department: { } dept } row && items.All(i => i is ChannelNode))
            return (dept, dept.Children.IndexOf(row.Node) + 1);
        return (SelectedNode?.Node, null);
    }

    private async Task PublishClipboardAsync()
    {
        if (_clipboard is null) return;
        _clipboardText = _clipboard.ToText();
        if (WriteSystemClipboard is not { } write) return;
        try { await write(_clipboardText); }
        catch (Exception ex)
        {
            Status += $" (Couldn't also put a copy on the system clipboard: {ex.Message}. Pasting inside SDS Studio still works.)";
        }
    }

    /// <summary>
    /// The clipboard to paste: what the system clipboard holds when it is favorites text copied
    /// elsewhere (e.g. another SDS Studio window), otherwise the in-app clipboard.
    /// </summary>
    private async Task<NodeClipboard?> ResolveClipboardAsync()
    {
        string? text = null;
        if (ReadSystemClipboard is { } read)
        {
            try { text = await read(); }
            catch (Exception ex) { Status = $"Couldn't read the system clipboard: {ex.Message}"; }
        }
        if (!string.IsNullOrWhiteSpace(text) && Normalize(text) != Normalize(_clipboardText))
        {
            var parsed = NodeClipboard.FromText(text);
            if (parsed.Success)
            {
                _clipboard = parsed.Clipboard;
                _clipboardText = text;
                NotifyEditCommands();
                return _clipboard;
            }
            if (_clipboard is null)
            {
                Issues.Clear();
                foreach (var i in parsed.Issues) Issues.Add(i);
                var why = parsed.Errors.Concat(parsed.Issues.Where(i => i.Severity == Severity.Error).Select(i => i.Message)).Take(3);
                Status = $"The clipboard doesn't hold favorites items that can be pasted. {string.Join(" ", why)}";
                return null;
            }
        }
        if (_clipboard is null) Status = "Nothing to paste — copy or cut something first.";
        return _clipboard;
    }

    private static string? Normalize(string? s) => s?.Replace("\r\n", "\n").Trim();

    /// <summary>Delete key: deletes the selected channels, or the selected tree items.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void DeleteSelection()
    {
        if (ActivePane == EditPane.Channels && _selectedChannels.Count > 0) DeleteChannel();
        else DeleteNode();
    }

    // ------------------------------------------------------------------ avoid

    [RelayCommand] private void AvoidSelected() => SetAvoid(true);
    [RelayCommand] private void UnavoidSelected() => SetAvoid(false);

    private void SetAvoid(bool avoid)
    {
        var nodes = CopySource();
        if (_list is null || nodes.Count == 0) { Status = "Select the systems, departments, sites, channels or talkgroups to avoid first."; return; }
        var r = Edit(_ => BulkEditor.SetAvoid(nodes, avoid), x => x.Description);
        if (r is null) return;
        RebuildKeepingSelection();
        Status = $"{(avoid ? "Avoid" : "Unavoid")}: {r.ChangedCount} changed, {r.UnchangedCount} already {(avoid ? "avoided" : "not avoided")}"
                 + (r.NotApplicableCount > 0 ? $", {r.NotApplicableCount} skipped (site frequencies have no Avoid setting)." : ".");
    }

    // ------------------------------------------------------------------ bulk edit

    /// <summary>Applies one Bulk Edit field to the selected channels/talkgroups as one undoable step.</summary>
    private BulkEditResult? ApplyBulkEdit(BulkField field, string value)
    {
        var targets = _selectedChannels.Select(c => c.Node).ToList();
        if (_session is null || targets.Count == 0) return null;
        var result = Edit(_ => BulkEditor.Apply(targets, field, value), r => r.Description);
        foreach (var row in _selectedChannels) row.Refresh();
        if (result is { ValueAccepted: true })
            Status = result.ChangedCount > 0 ? $"{result.Description}. Press Undo (Ctrl+Z) to put the old values back." : "Nothing changed.";
        return result;
    }

    // ------------------------------------------------------------------ sort

    /// <summary>Sorts the channels/talkgroups of every selected department (a selected system sorts all of its departments).</summary>
    /// <param name="spec">"Name", "Frequency" or "Tgid", optionally followed by "-desc".</param>
    [RelayCommand]
    private void Sort(string? spec)
    {
        var parts = (spec ?? "").Split('-', 2);
        if (!Enum.TryParse<ChannelSortKey>(parts[0], ignoreCase: true, out var key)) return;
        var descending = parts.Length > 1 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);
        var departments = CoveredDepartments();
        if (_list is null || departments.Count == 0) { Status = "Select one or more departments (or a system) to sort."; return; }

        var label = key switch { ChannelSortKey.Name => "name", ChannelSortKey.Frequency => "frequency", _ => "TGID" };
        var what = departments.Count == 1 ? $"'{departments[0].Name}'" : $"{departments.Count} departments";
        var outcomes = new List<EditOutcome>();
        Edit($"Sort {what} by {label}{(descending ? " (descending)" : "")}", _ =>
        {
            outcomes.Clear();
            foreach (var g in departments) outcomes.Add(ChannelSorter.Sort(g, key, descending));
        });
        RebuildKeepingSelection();
        var failed = outcomes.Where(o => !o.Success).ToList();
        Status = string.Join(" ", outcomes.Where(o => o.Success).Select(o => o.Message))
                 + (failed.Count > 0 ? $" Skipped {failed.Count}: {failed[0].Message}" : "");
    }

    // ------------------------------------------------------------------ number tags

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] public partial string RenumberStart { get; set; } = "1";
    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty] public partial string RenumberStep { get; set; } = "1";

    /// <summary>Duplicate number tags in the open list (the scanner can't tell those items apart by number).</summary>
    public ObservableCollection<string> NumberTagProblems { get; } = new();
    public bool HasNumberTagProblems => NumberTagProblems.Count > 0;

    public string RenumberTargetText
    {
        get
        {
            var systems = CoveredSystems();
            return systems.Count == 0
                ? "Select a system (or one of its departments) in the tree first."
                : $"Renumbers every channel and talkgroup in: {string.Join(", ", systems.Select(s => s.Name))}";
        }
    }

    [RelayCommand]
    private void RenumberChannels()
    {
        var systems = CoveredSystems();
        if (_list is null || systems.Count == 0) { Status = "Select a system (or one of its departments) to renumber."; return; }
        if (!int.TryParse(RenumberStart.Trim(), out var start) || !int.TryParse(RenumberStep.Trim(), out var step))
        {
            Status = "Enter whole numbers for First number and Step (for example 1 and 1).";
            return;
        }
        var what = systems.Count == 1 ? $"'{systems[0].Name}'" : $"{systems.Count} systems";
        var outcomes = new List<EditOutcome>();
        Edit($"Renumber channels in {what} from {start} by {step}", _ =>
        {
            outcomes.Clear();
            foreach (var s in systems) outcomes.Add(NumberTags.RenumberChannels(s, start, step));
        });
        foreach (var row in Channels) row.Refresh();
        Status = string.Join(" ", outcomes.Select(o => o.Message));
    }

    private void RefreshNumberTagProblems()
    {
        NumberTagProblems.Clear();
        if (_list is not null)
        {
            foreach (var d in NumberTags.FindDuplicateSystemTags(_list)) NumberTagProblems.Add($"Systems: {d.Message}");
            foreach (var s in _list.Systems)
                foreach (var d in NumberTags.FindDuplicateChannelTags(s)) NumberTagProblems.Add($"{s.Name}: {d.Message}");
        }
        OnPropertyChanged(nameof(HasNumberTagProblems));
    }

    // ------------------------------------------------------------------ keyboard

    /// <summary>
    /// The tab's keyboard shortcuts. <paramref name="command"/> is the platform's command key
    /// (Ctrl on Windows/Linux, Cmd on macOS). Text boxes handle their own Ctrl+Z/X/C/V first,
    /// so these only act when focus is on the tree, the channel list or a button.
    /// </summary>
    public IReadOnlyList<ProgramShortcut> Shortcuts(KeyModifiers command) => new[]
    {
        new ProgramShortcut("Undo", Key.Z, command, UndoCommand),
        new ProgramShortcut("Redo", Key.Y, command, RedoCommand),
        new ProgramShortcut("Redo", Key.Z, command | KeyModifiers.Shift, RedoCommand),
        new ProgramShortcut("Cut", Key.X, command, CutCommand),
        new ProgramShortcut("Copy", Key.C, command, CopyCommand),
        new ProgramShortcut("Paste", Key.V, command, PasteCommand),
    };

    /// <summary>Only acts when the key is pressed on the tree or the channel list (never in text boxes).</summary>
    public ProgramShortcut DeleteShortcut => new("Delete", Key.Delete, KeyModifiers.None, DeleteSelectionCommand);

    /// <summary>The shortcut for a key press, or null. <paramref name="inList"/>: focus is on the tree or the channel list.</summary>
    public ProgramShortcut? FindShortcut(Key key, KeyModifiers modifiers, KeyModifiers command, bool inList)
    {
        if (inList && key == DeleteShortcut.Key && modifiers == DeleteShortcut.Modifiers) return DeleteShortcut;
        return Shortcuts(command).FirstOrDefault(s => s.Key == key && s.Modifiers == modifiers);
    }

    // ------------------------------------------------------------------ IQuickKeyHost

    FavoritesList? IQuickKeyHost.List => _list;
    FavoritesListEntry? IQuickKeyHost.Entry => _session?.Entry;
    FavoritesIndex? IQuickKeyHost.Index => _index;
    Core.Settings.ProfileConfig? IQuickKeyHost.Profile => _profile;
    SystemNode? IQuickKeyHost.SelectedSystem => SelectedNode?.System;
    IReadOnlyList<HpdNode> IQuickKeyHost.SelectedTreeNodes => _selectedNodes.Select(n => n.Node).ToList();

    T? IQuickKeyHost.EditList<T>(Func<FavoritesList, T> change, Func<T, string> describe) where T : class
    {
        var result = Edit(change, describe);
        if (_lastDoRecorded) RebuildKeepingSelection();
        return result;
    }

    void IQuickKeyHost.IndexEdited()
    {
        _indexDirty = true;
        RefreshDirty();
    }

    void IQuickKeyHost.Report(string message) => Status = message;
}

/// <summary>Index paths into a favorites list (item index, then child indexes), used to find nodes again after undo/redo.</summary>
internal static class NodePath
{
    public static int[]? Of(FavoritesList list, HpdNode node)
    {
        var path = new List<int>();
        for (var i = 0; i < list.Items.Count; i++)
        {
            if (list.Items[i] is HpdNode n && Find(n, node, path))
            {
                path.Insert(0, i);
                return path.ToArray();
            }
        }
        return null;
    }

    private static bool Find(HpdNode at, HpdNode target, List<int> path)
    {
        if (ReferenceEquals(at, target)) return true;
        for (var i = 0; i < at.Children.Count; i++)
        {
            if (at.Children[i] is HpdNode child && Find(child, target, path))
            {
                path.Insert(0, i);
                return true;
            }
        }
        return false;
    }

    public static HpdNode? Resolve(FavoritesList list, int[] path)
    {
        if (path.Length == 0 || path[0] >= list.Items.Count || list.Items[path[0]] is not HpdNode node) return null;
        for (var k = 1; k < path.Length; k++)
        {
            if (path[k] >= node.Children.Count || node.Children[path[k]] is not HpdNode child) return null;
            node = child;
        }
        return node;
    }
}
