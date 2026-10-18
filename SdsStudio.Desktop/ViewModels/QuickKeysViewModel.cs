using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Settings;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>What the quick-key planner needs from the Program tab.</summary>
internal interface IQuickKeyHost
{
    FavoritesList? List { get; }
    /// <summary>The open list's f_list.cfg entry (S-Qkey on/off status lives there).</summary>
    FavoritesListEntry? Entry { get; }
    /// <summary>f_list.cfg (favorites-list quick keys).</summary>
    FavoritesIndex? Index { get; }
    /// <summary>
    /// The card's profile.cfg, read only for the favorites-list keys' on/off status
    /// ([QuickKeys] F-Qkey_00..99). f_list.cfg's own S-Qkey columns are the SYSTEM keys' status
    /// (see <see cref="QuickKeyPlanner"/>). Null when the card has no profile.cfg.
    /// </summary>
    ProfileConfig? Profile { get; }
    SystemNode? SelectedSystem { get; }
    IReadOnlyList<HpdNode> SelectedTreeNodes { get; }
    /// <summary>Runs a change to the open list as one undoable step.</summary>
    T? EditList<T>(Func<FavoritesList, T> change, Func<T, string> describe) where T : class;
    /// <summary>Called after f_list.cfg was changed in memory (it is saved with Save to card).</summary>
    void IndexEdited();
    void Report(string message);
}

public sealed record QuickKeyScopeOption(QuickKeyScope Scope, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One of the 100 cells of the planner grid.</summary>
public partial class QuickKeyCellViewModel : ObservableObject
{
    public QuickKeyCellViewModel(int key) => Key = key;

    public int Key { get; }
    public string KeyText => Key.ToString();
    [ObservableProperty] public partial string Caption { get; set; } = "";
    [ObservableProperty] public partial string Tip { get; set; } = "";
    [ObservableProperty] public partial bool IsUsed { get; set; }
    [ObservableProperty] public partial bool IsConflict { get; set; }
    /// <summary>The scanner's on/off status for this key is Off.</summary>
    [ObservableProperty] public partial bool IsSwitchedOff { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>A list, system, department or site in the planner's scope.</summary>
public sealed class QuickKeyItemViewModel
{
    public QuickKeyItemViewModel(QuickKeyUser user, bool isConflict, bool isInvalid)
    {
        User = user;
        IsConflict = isConflict;
        IsInvalid = isInvalid;
    }

    public QuickKeyUser User { get; }
    public object Item => User.Item;
    public string Name => User.Name;
    public string Kind => User.Kind;
    public bool IsConflict { get; }
    public bool IsInvalid { get; }
    public string KeyText => IsInvalid ? $"invalid ({User.RawValue})" : User.RawValue.Length == 0 ? "Off" : User.RawValue;
    public string Display => $"{Name}  ({Kind})";
}

/// <summary>
/// The Quick Keys planner: a 0–99 grid for one quick-key space (favorites lists, systems in
/// the open list, or departments and sites in the selected system), built by
/// <see cref="QuickKeyPlanner"/>. Changes to list items go through the Program tab's undo
/// history; favorites-list keys live in f_list.cfg, which has no undo history.
/// </summary>
public partial class QuickKeysViewModel : ObservableObject
{
    private readonly IQuickKeyHost _host;
    private QuickKeyPlan? _plan;

    internal QuickKeysViewModel(IQuickKeyHost host)
    {
        _host = host;
        Scopes = new[]
        {
            new QuickKeyScopeOption(QuickKeyScope.FavoritesList, "Favorites lists (f_list.cfg)"),
            new QuickKeyScopeOption(QuickKeyScope.System, "Systems in this favorites list"),
            new QuickKeyScopeOption(QuickKeyScope.Department, "Departments and sites in the selected system"),
        };
        for (var k = SpecValues.QuickKeyMin; k <= SpecValues.QuickKeyMax; k++) Cells.Add(new QuickKeyCellViewModel(k));
        SelectedScope = Scopes[1];
    }

    public IReadOnlyList<QuickKeyScopeOption> Scopes { get; }
    /// <summary>Exactly 100 cells, keys 0–99.</summary>
    public ObservableCollection<QuickKeyCellViewModel> Cells { get; } = new();
    /// <summary>Everything in the scope, with its current key.</summary>
    public ObservableCollection<QuickKeyItemViewModel> Items { get; } = new();
    /// <summary>Who uses the selected key.</summary>
    public ObservableCollection<QuickKeyItemViewModel> SelectedKeyUsers { get; } = new();
    public ObservableCollection<string> Conflicts { get; } = new();

    [ObservableProperty] public partial QuickKeyScopeOption SelectedScope { get; set; }
    partial void OnSelectedScopeChanged(QuickKeyScopeOption value) => Refresh();

    [ObservableProperty] public partial bool HasPlan { get; set; }
    /// <summary>Shown instead of the grid when there is nothing to plan.</summary>
    [ObservableProperty] public partial string EmptyMessage { get; set; } = "Open an SD card to plan quick keys.";
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial string SelectedKeyText { get; set; } = "Click a key in the grid to see what uses it.";
    [ObservableProperty] public partial bool HasConflicts { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AssignButtonText))]
    [NotifyCanExecuteChangedFor(nameof(AssignToSelectedKeyCommand))]
    public partial QuickKeyCellViewModel? SelectedCell { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AssignButtonText))]
    [NotifyCanExecuteChangedFor(nameof(AssignToSelectedKeyCommand), nameof(AssignNextFreeCommand), nameof(TurnOffCommand))]
    public partial QuickKeyItemViewModel? SelectedItem { get; set; }

    public string AssignButtonText => (SelectedItem, SelectedCell) switch
    {
        ({ } item, { } cell) => $"Move '{item.Name}' to key {cell.Key}",
        (null, { } cell) => $"Move to key {cell.Key}",
        _ => "Move to selected key",
    };

    public QuickKeyPlan? Plan => _plan;

    /// <summary>Rebuilds the plan from the current list/selection, keeping the selected key and item where possible.</summary>
    public void Refresh()
    {
        var keepKey = SelectedCell?.Key;
        var keepItem = SelectedItem;
        _plan = BuildPlan(out var empty);
        HasPlan = _plan is not null;
        EmptyMessage = empty;
        Items.Clear();
        Conflicts.Clear();
        if (_plan is null)
        {
            foreach (var c in Cells) { c.Caption = ""; c.Tip = ""; c.IsUsed = c.IsConflict = c.IsSwitchedOff = c.IsSelected = false; }
            SelectedKeyUsers.Clear();
            Title = Summary = "";
            HasConflicts = false;
            SelectedCell = null;
            SelectedItem = null;
            return;
        }

        var conflictUsers = _plan.Conflicts.SelectMany(c => c.Users).ToHashSet();
        foreach (var slot in _plan.Slots)
        {
            var cell = Cells[slot.Key];
            cell.IsUsed = !slot.IsFree;
            cell.IsConflict = slot.IsConflict;
            cell.IsSwitchedOff = slot.Enabled == false;
            cell.Caption = slot.Users.Count switch { 0 => "", 1 => slot.Users[0].Name, _ => $"{slot.Users.Count} items!" };
            var status = slot.Enabled switch { true => " Scanner status: On.", false => " Scanner status: Off.", _ => "" };
            cell.Tip = slot.IsFree
                ? $"Quick key {slot.Key}: free.{status}"
                : $"Quick key {slot.Key}: {string.Join(", ", slot.Users.Select(u => u.Name))}.{(slot.IsConflict ? " CONFLICT — more than one item uses this key." : "")}{status}";
        }
        var all = _plan.Slots.SelectMany(s => s.Users).Concat(_plan.Unassigned).Concat(_plan.Invalid).ToList();
        foreach (var u in OrderLikeSource(all))
            Items.Add(new QuickKeyItemViewModel(u, conflictUsers.Contains(u), _plan.Invalid.Contains(u)));
        foreach (var c in _plan.Conflicts) Conflicts.Add(c.Message);
        HasConflicts = _plan.HasConflicts;

        Title = _plan.ScopeName;
        var used = _plan.Slots.Count(s => !s.IsFree);
        Summary = $"{used} of 100 keys used · {_plan.Unassigned.Count} item(s) with no key"
                  + (_plan.HasConflicts ? $" · {_plan.Conflicts.Count} conflict(s)" : " · no conflicts")
                  + (_plan.Invalid.Count > 0 ? $" · {_plan.Invalid.Count} invalid value(s)" : "")
                  + (_plan.NextFreeKey is { } free ? $" · next free key: {free}" : " · all keys taken");

        // Re-select: the same item object if it survived, else the same name and kind (after undo).
        SelectedItem = Items.FirstOrDefault(i => keepItem is not null && ReferenceEquals(i.Item, keepItem.Item))
                       ?? Items.FirstOrDefault(i => keepItem is not null && i.Name == keepItem.Name && i.Kind == keepItem.Kind);
        SelectCellCore(keepKey is { } k ? Cells[k] : null, selectFirstUser: false);
    }

    /// <summary>Items in the order they appear in the file (the plan groups them by key).</summary>
    private IEnumerable<QuickKeyUser> OrderLikeSource(List<QuickKeyUser> users)
    {
        var order = SourceOrder().Select((item, i) => (item, i)).ToDictionary(x => x.item, x => x.i, ReferenceEqualityComparer.Instance);
        return users.OrderBy(u => order.TryGetValue(u.Item, out var i) ? i : int.MaxValue);
    }

    private IEnumerable<object> SourceOrder() => SelectedScope.Scope switch
    {
        QuickKeyScope.FavoritesList => _host.Index?.Entries ?? (IEnumerable<object>)Array.Empty<object>(),
        QuickKeyScope.System => _host.List?.Systems ?? Enumerable.Empty<object>(),
        _ => _host.SelectedSystem?.Children.OfType<HpdNode>() ?? Enumerable.Empty<object>(),
    };

    private QuickKeyPlan? BuildPlan(out string empty)
    {
        empty = "";
        switch (SelectedScope.Scope)
        {
            case QuickKeyScope.FavoritesList:
                if (_host.Index is { } index) return QuickKeyPlanner.ForFavoritesLists(index, _host.Profile);
                empty = "Open an SD card to plan favorites-list quick keys.";
                return null;
            case QuickKeyScope.System:
                if (_host.List is { } list) return QuickKeyPlanner.ForSystems(list, _host.Entry);
                empty = "Open a favorites list to plan its system quick keys.";
                return null;
            default:
                if (_host.List is not null && _host.SelectedSystem is { } sys) return QuickKeyPlanner.ForDepartments(sys);
                empty = "Select a system (or one of its departments) in the tree to plan its department quick keys.";
                return null;
        }
    }

    /// <summary>
    /// Grid click. When no item is picked yet, the key's first user becomes the picked item;
    /// otherwise the picked item stays, so the click chooses where "Move" sends it.
    /// </summary>
    [RelayCommand]
    private void SelectCell(QuickKeyCellViewModel? cell) => SelectCellCore(cell, selectFirstUser: SelectedItem is null);

    private void SelectCellCore(QuickKeyCellViewModel? cell, bool selectFirstUser)
    {
        // Clearing SelectedKeyUsers makes a ListBox showing the picked item push null back into
        // SelectedItem, so remember the pick and put it back afterwards.
        var picked = SelectedItem;
        foreach (var c in Cells) c.IsSelected = ReferenceEquals(c, cell);
        SelectedCell = cell;
        SelectedKeyUsers.Clear();
        SelectedItem = picked;
        if (cell is null || _plan is null)
        {
            SelectedKeyText = "Click a key in the grid to see what uses it.";
            return;
        }
        var users = _plan.UsersOf(cell.Key);
        foreach (var u in users) SelectedKeyUsers.Add(Items.First(i => ReferenceEquals(i.User, u)));
        SelectedKeyText = users.Count switch
        {
            0 => $"Quick key {cell.Key} is free.",
            1 => $"Quick key {cell.Key} is used by {users[0].Name} ({users[0].Kind}).",
            _ => $"Quick key {cell.Key} is used by {users.Count} items — a conflict. Move all but one to another key.",
        };
        SelectedItem = selectFirstUser && SelectedKeyUsers.Count > 0 ? SelectedKeyUsers[0] : picked;
        // The lists were refilled; re-announce the pick even when it is the same object so both lists highlight it.
        OnPropertyChanged(nameof(SelectedItem));
    }

    private bool HasItemAndKey => SelectedItem is not null && SelectedCell is not null;
    private bool HasItem => SelectedItem is not null;

    /// <summary>Moves the selected item to the selected grid key.</summary>
    [RelayCommand(CanExecute = nameof(HasItemAndKey))]
    private void AssignToSelectedKey()
    {
        if (SelectedItem is not { } item || SelectedCell is not { } cell || _plan is null) return;
        var others = _plan.UsersOf(cell.Key).Where(u => !ReferenceEquals(u.Item, item.Item)).ToList();
        var outcome = Run(item, _ => QuickKeyPlanner.Assign(item.Item, cell.Key));
        if (outcome is { Success: true } && others.Count > 0)
            _host.Report($"{outcome.Message} Key {cell.Key} is also used by {string.Join(", ", others.Select(o => $"'{o.Name}'"))} — that is a conflict (shown in red).");
    }

    /// <summary>Gives the selected item the lowest free key.</summary>
    [RelayCommand(CanExecute = nameof(HasItem))]
    private void AssignNextFree()
    {
        if (SelectedItem is not { } item || _plan is null) return;
        var plan = _plan;
        Run(item, _ => QuickKeyPlanner.AssignNextFree(plan, item.Item));
    }

    /// <summary>Sets the selected item's quick key to Off.</summary>
    [RelayCommand(CanExecute = nameof(HasItem))]
    private void TurnOff()
    {
        if (SelectedItem is not { } item) return;
        Run(item, _ => QuickKeyPlanner.Assign(item.Item, null));
    }

    private EditOutcome? Run(QuickKeyItemViewModel item, Func<FavoritesList?, EditOutcome> change)
    {
        EditOutcome? outcome;
        if (item.Item is FavoritesListEntry)
        {
            // f_list.cfg is not part of a favorites list's undo history.
            outcome = change(null);
            if (outcome.Success) _host.IndexEdited();
        }
        else outcome = _host.EditList(l => change(l), o => o.Message.TrimEnd('.'));

        if (outcome is null) return null;
        _host.Report(outcome.Message + (item.Item is FavoritesListEntry && outcome.Success ? " (Saved to f_list.cfg with Save to card; Undo does not cover favorites-list keys.)" : ""));
        Refresh();
        var key = QuickKeyPlanner.GetKey(SelectedItem?.Item ?? item.Item);
        if (int.TryParse(key, out var k) && k is >= SpecValues.QuickKeyMin and <= SpecValues.QuickKeyMax) SelectCellCore(Cells[k], selectFirstUser: false);
        return outcome;
    }

    // ------------------------------------------------------------------ selected tree items

    /// <summary>Turns off the quick keys of every selected system/department/site in the tree.</summary>
    [RelayCommand]
    private void SelectedTreeItemsOff()
    {
        var nodes = KeyHolders();
        if (nodes.Count == 0) { _host.Report("Select systems, departments or sites in the tree first."); return; }
        var outcomes = new List<EditOutcome>();
        _host.EditList(_ =>
        {
            outcomes.Clear();
            foreach (var n in nodes) outcomes.Add(QuickKeyPlanner.Assign(n, null));
            return outcomes;
        }, _ => $"Turn off quick keys of {NodeTree.Summarize(nodes)}");
        _host.Report($"Quick keys turned off for {NodeTree.Summarize(nodes)}.");
        Refresh();
    }

    /// <summary>Gives every selected system/department/site the lowest free key in its own quick-key space.</summary>
    [RelayCommand]
    private void SelectedTreeItemsNextFree()
    {
        var nodes = KeyHolders();
        if (nodes.Count == 0 || _host.List is null) { _host.Report("Select systems, departments or sites in the tree first."); return; }
        var outcomes = new List<EditOutcome>();
        var entry = _host.Entry;
        _host.EditList(l =>
        {
            outcomes.Clear();
            foreach (var n in nodes)
            {
                QuickKeyPlan? plan = n is SystemNode
                    ? QuickKeyPlanner.ForSystems(l, entry)
                    : NodeTree.TryFindParent(l, n, out _, out var sys) && sys is not null ? QuickKeyPlanner.ForDepartments(sys) : null;
                if (plan is null) continue;
                // Leave items that already have a key of their own alone.
                var current = QuickKeyPlanner.GetKey(n);
                if (int.TryParse(current, out var k) && plan.UsersOf(k).Count == 1) continue;
                outcomes.Add(QuickKeyPlanner.AssignNextFree(plan, n));
            }
            return outcomes;
        }, _ => $"Give free quick keys to {NodeTree.Summarize(nodes)}");
        _host.Report(outcomes.Count == 0
            ? "Every selected item already has a quick key of its own."
            : string.Join(" ", outcomes.Select(o => o.Message)));
        Refresh();
    }

    private List<HpdNode> KeyHolders() => _host.SelectedTreeNodes.Where(n => QuickKeyPlanner.GetKey(n) is not null).ToList();
}
