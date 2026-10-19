using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Csv;
using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Validation;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>Which part of the Program tab the user last selected in — Cut/Copy/Delete act on it.</summary>
public enum EditPane { Tree, Channels }

/// <summary>
/// Offline programming: open a card (or a copy), edit favorites lists, validate, save.
///
/// Every change to a favorites list goes through that list's <see cref="EditHistory"/> (see
/// <see cref="Edit"/>), so it can be undone. Each list opened in this session keeps its own
/// in-memory copy and history until it is saved, so switching lists (for example to paste
/// between them) never throws edits away. The editing tools themselves live in
/// ProgramViewModel.Editing.cs; the bulk editor and quick-key planner are child view-models.
/// </summary>
public partial class ProgramViewModel : ViewModelBase
{
    private readonly AppServices _app;
    // The card and list live in AppServices so other tabs (Map, Database, Import) share them.
    private SdCard? _card { get => _app.Card; set => _app.Card = value; }
    private FavoritesList? _list { get => _app.CurrentList; set => _app.CurrentList = value; }

    /// <summary>f_list.cfg as loaded from the card; favorites-list quick keys are edited here.</summary>
    private FavoritesIndex? _index;
    private bool _indexDirty;
    /// <summary>profile.cfg as loaded with the card (read only here: the planner shows which favorites-list keys are switched off).</summary>
    private Core.Settings.ProfileConfig? _profile;
    /// <summary>Lists opened this session, by file name, each with its unsaved edits and undo history.</summary>
    private readonly Dictionary<string, ListSession> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private ListSession? _session;
    private bool _reloadingLists;

    public ProgramViewModel(AppServices app)
    {
        _app = app;
        BulkEdit = new BulkEditViewModel(ApplyBulkEdit);
        QuickKeys = new QuickKeysViewModel(this);
        // Another tab edited the list in place (Map moved a site, Database added systems, Import...).
        _app.ListEdited += sender => OnUiThread(() => OnListEditedElsewhere(sender));
        _app.ListCreatedOnCard += entry => OnUiThread(() => OnListCreatedElsewhere(entry));
        // Other windows (Discovery) add to the open list through this tab's undo history.
        _app.ListEditor = Edit;
    }

    /// <summary>
    /// Another tab wrote a new list to the card (Map → Trip → Create travel list…). Re-read f_list.cfg
    /// the same way <see cref="NewList"/> does, keeping unsaved favorites-list quick-key changes and the
    /// list being edited.
    /// </summary>
    private void OnListCreatedElsewhere(FavoritesListEntry created)
    {
        if (_card is null) return;
        var carried = _indexDirty && _index is not null ? _index.Entries.ToDictionary(e => e.FileName, e => e.QuickKey, StringComparer.OrdinalIgnoreCase) : null;
        ReloadIndex(carried);
        Status = $"New favorites list \"{created.UserName}\" ({created.FileName}) was added to the card.";
    }

    /// <summary>Design-time / test constructor.</summary>
    public ProgramViewModel() : this(new AppServices(new Services.Settings.SettingsStore(Path.Combine(Path.GetTempPath(), "SdsStudioDesign")))) { }

    public ObservableCollection<FavoritesListEntry> Lists { get; } = new();
    public ObservableCollection<TreeNodeViewModel> Tree { get; } = new();
    public ObservableCollection<ChannelViewModel> Channels { get; } = new();
    public ObservableCollection<ValidationIssue> Issues { get; } = new();
    public IReadOnlyList<string> TrunkTypes { get; } = new[]
        { "P25Standard", "P25OneFrequency", "P25X2_TDMA", "Motorola", "Edacs", "Ltr", "MotoTrbo", "DmrOneFrequency", "Nxdn", "NxdnOneFrequency" };

    /// <summary>The Bulk Edit panel (shown when two or more channels/talkgroups are selected).</summary>
    public BulkEditViewModel BulkEdit { get; }

    /// <summary>The Quick Keys planner (0–99 grid).</summary>
    public QuickKeysViewModel QuickKeys { get; }

    [ObservableProperty] public partial string CardPath { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "Open your scanner's SD card (or a copy of it) to begin.";
    [ObservableProperty] public partial bool IsDirty { get; set; }
    partial void OnIsDirtyChanged(bool value) => _app.IsDirty = value;
    [ObservableProperty] public partial bool HasCard { get; set; }
    [ObservableProperty] public partial bool HasList { get; set; }
    [ObservableProperty] public partial FavoritesListEntry? SelectedList { get; set; }
    [ObservableProperty] public partial string NewName { get; set; } = "";
    [ObservableProperty] public partial string NewFrequencyOrTgid { get; set; } = "";
    [ObservableProperty] public partial string NewTrunkType { get; set; } = "P25Standard";

    public void LoadCard(string path)
    {
        if (!SdCard.TryOpen(path, out var card))
        {
            Status = $"No BCDx36HP data in {path}. Pick the SD card root or its BCDx36HP folder.";
            return;
        }
        _card = card;
        CardPath = card!.DataRoot;
        _app.Settings.Update(st => st with { LastCardPath = path });
        HasCard = true;
        _sessions.Clear();
        _session = null;
        _index = card.LoadIndex();
        _indexDirty = false;
        var profileNote = "";
        try { _profile = card.LoadProfile(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _profile = null; // only the planner's faded (switched-off) list keys depend on it
            profileNote = $" (Couldn't read profile.cfg, so the Quick Keys planner can't show which favorites-list keys are switched off: {ex.Message})";
            System.Diagnostics.Trace.WriteLine("Program tab:" + profileNote);
        }
        _reloadingLists = true;
        try
        {
            Lists.Clear();
            foreach (var e in _index.Entries) Lists.Add(e);
            SelectedList = Lists.FirstOrDefault();
        }
        finally { _reloadingLists = false; }
        OpenSession(SelectedList);
        var info = card.ReadScannerInfo();
        Status = $"{(info is { } i ? $"{i.Model} (firmware {i.Firmware}) — " : "")}{DatabaseNodeViewModel.Plural(Lists.Count, "favorites list", "favorites lists")}.{profileNote}";
    }

    partial void OnSelectedListChanged(FavoritesListEntry? value)
    {
        if (_reloadingLists) return;
        OpenSession(value);
    }

    /// <summary>Makes <paramref name="entry"/>'s list the one being edited, loading it on first use.</summary>
    private void OpenSession(FavoritesListEntry? entry)
    {
        if (_session is not null) _session.Selection = CaptureSelection();
        Issues.Clear();
        _app.CurrentEntry = entry;
        _session = null;
        if (entry is null || _card is null) { CloseList(); return; }

        if (!_sessions.TryGetValue(entry.FileName, out var s))
        {
            FavoritesList list;
            try { list = _card.LoadList(entry); }
            catch (FileNotFoundException) { CloseList(); Status = $"{entry.FileName} is listed in f_list.cfg but missing."; return; }
            s = new ListSession(entry, list);
            var session = s;
            s.History.Changed += (_, e) => OnHistoryChanged(session, e);
            _sessions[entry.FileName] = s;
        }
        s.Entry = entry;
        _session = s;
        _list = s.List;
        HasList = true;

        if (s.Selection is { } remembered) RestoreSelection(remembered);
        else
        {
            HpdNode? first = s.List.Systems.SelectMany(x => x.Children.OfType<GroupNode>()).FirstOrDefault()
                             ?? (HpdNode?)s.List.Systems.FirstOrDefault();
            RebuildTree(first is null ? null : new[] { first }, null);
        }
        AfterListSwitched();
        Status = $"{entry.UserName}: {s.List.Systems.Count()} systems, {s.List.AllChannels().Count()} channels, {s.List.AllTalkgroups().Count()} talkgroups."
                 + (s.Dirty ? " (Unsaved changes from earlier in this session are kept.)" : "");
    }

    private void CloseList()
    {
        _list = null;
        HasList = false;
        RebuildTree(null, null);
        AfterListSwitched();
    }

    private void AfterListSwitched()
    {
        RefreshDirty();
        UpdateHistoryState();
        RefreshNumberTagProblems();
        QuickKeys.Refresh();
        NotifyEditCommands();
    }

    // ------------------------------------------------------------------ existing editing commands
    // Each goes through Edit(...) so it is one undoable step.

    [RelayCommand]
    private void NewList()
    {
        if (_card is null) return;
        var name = string.IsNullOrWhiteSpace(NewName) ? $"New List {Lists.Count + 1}" : NewName.Trim();
        // CreateList writes f_list.cfg straight away (from the card's copy), so keep any unsaved
        // favorites-list quick-key changes and re-apply them to the reloaded index.
        var carried = _indexDirty && _index is not null ? _index.Entries.ToDictionary(e => e.FileName, e => e.QuickKey, StringComparer.OrdinalIgnoreCase) : null;
        var created = _card.CreateList(name);
        ReloadIndex(carried);
        NewName = "";
        SelectedList = Lists.FirstOrDefault(e => string.Equals(e.FileName, created.FileName, StringComparison.OrdinalIgnoreCase));
    }

    private void ReloadIndex(IReadOnlyDictionary<string, string>? carriedQuickKeys)
    {
        if (_card is null) return;
        var current = SelectedList?.FileName;
        _index = _card.LoadIndex();
        if (carriedQuickKeys is not null)
            foreach (var e in _index.Entries)
                if (carriedQuickKeys.TryGetValue(e.FileName, out var qk)) e.QuickKey = qk;
        _reloadingLists = true;
        try
        {
            Lists.Clear();
            foreach (var e in _index.Entries) Lists.Add(e);
            foreach (var s in _sessions.Values)
                if (Lists.FirstOrDefault(e => string.Equals(e.FileName, s.Entry.FileName, StringComparison.OrdinalIgnoreCase)) is { } match) s.Entry = match;
            SelectedList = Lists.FirstOrDefault(e => string.Equals(e.FileName, current, StringComparison.OrdinalIgnoreCase));
        }
        finally { _reloadingLists = false; }
        _app.CurrentEntry = SelectedList;
        QuickKeys.Refresh();
    }

    [RelayCommand]
    private void AddConventionalSystem()
    {
        if (_list is null) return;
        var name = NameOr("New Conventional System");
        ConventionalSystem? added = null;
        if (Edit($"Add conventional system '{name}'", l => added = l.AddConventionalSystem(name)))
            RebuildTree(new HpdNode[] { added! }, null);
    }

    [RelayCommand]
    private void AddTrunkSystem()
    {
        if (_list is null) return;
        var name = NameOr("New Trunked System");
        var type = NewTrunkType;
        TrunkSystem? added = null;
        if (Edit($"Add trunked system '{name}'", l => added = l.AddTrunkSystem(name, type)))
            RebuildTree(new HpdNode[] { added! }, null);
    }

    [RelayCommand]
    private void AddDepartment()
    {
        var sys = SelectedNode?.System;
        if (sys is not (ConventionalSystem or TrunkSystem)) { Status = "Select a system first."; return; }
        var name = NameOr("New Department");
        HpdNode? added = null;
        if (Edit($"Add department '{name}' to '{sys.Name}'", _ => added = sys switch
            {
                ConventionalSystem cs => cs.AddGroup(name),
                TrunkSystem ts => ts.AddGroup(name),
                _ => null,
            }))
            RebuildTree(new[] { added! }, null);
    }

    [RelayCommand]
    private void AddSite()
    {
        if (SelectedNode?.System is not TrunkSystem ts) { Status = "Select a trunked system first."; return; }
        var name = NameOr("New Site");
        var freq = NewFrequencyOrTgid;
        Site? added = null;
        if (Edit($"Add site '{name}' to '{ts.Name}'", _ =>
            {
                added = ts.AddSite(name);
                if (Frequency.TryParseUserInput(freq, out var hz)) added.AddFrequency(hz);
            }))
            RebuildTree(new HpdNode[] { added! }, null);
    }

    [RelayCommand]
    private void AddChannel()
    {
        var node = SelectedNode?.Node;
        var input = NewFrequencyOrTgid;
        string description;
        Action<FavoritesList> change;
        ChannelNode? added = null;
        switch (node)
        {
            case ChannelGroup cg:
                if (!Frequency.TryParseUserInput(input, out var hz)) { Status = "Enter a frequency in MHz, e.g. 154.4150"; return; }
                var cname = NameOr(Frequency.FormatMHz(hz));
                description = $"Add channel '{cname}' to '{cg.Name}'";
                change = _ => added = cg.AddChannel(cname, hz);
                break;
            case TalkgroupGroup tg:
                if (string.IsNullOrWhiteSpace(input)) { Status = "Enter a TGID."; return; }
                var tgid = input.Trim();
                var tname = NameOr("TG " + tgid);
                description = $"Add talkgroup '{tname}' to '{tg.Name}'";
                change = _ => added = tg.AddTalkgroup(tname, tgid);
                break;
            case Site site:
                if (!Frequency.TryParseUserInput(input, out var shz)) { Status = "Enter a site frequency in MHz."; return; }
                description = $"Add frequency {Frequency.FormatMHz(shz)} to site '{site.Name}'";
                change = _ => site.AddFrequency(shz);
                break;
            default:
                Status = "Select a department (or site) first."; return;
        }
        if (!Edit(description, change)) return;
        NewFrequencyOrTgid = "";
        RebuildTree(SelectedNodes.Select(n => n.Node), added is null ? null : new[] { added });
    }

    /// <summary>Deletes every selected channel/talkgroup.</summary>
    [RelayCommand]
    private void DeleteChannel()
    {
        var nodes = _selectedChannels.Select(c => (HpdNode)c.Node).ToList();
        if (_list is null || nodes.Count == 0) return;
        if (Edit($"Delete {NodeTree.Summarize(nodes)}", l => { foreach (var n in nodes) l.Remove(n); }))
        {
            RebuildTree(SelectedNodes.Select(n => n.Node), null);
            Status = $"Deleted {NodeTree.Summarize(nodes)}. Press Undo (Ctrl+Z) to bring {(nodes.Count == 1 ? "it" : "them")} back.";
        }
    }

    /// <summary>Deletes every selected system/department/site.</summary>
    [RelayCommand]
    private void DeleteNode()
    {
        var nodes = SelectedNodes.Select(n => n.Node).ToList();
        if (_list is null || nodes.Count == 0) return;
        if (Edit($"Delete {NodeTree.Summarize(nodes)}", l => { foreach (var n in nodes) l.Remove(n); }))
        {
            RebuildTree(null, null);
            Status = $"Deleted {NodeTree.Summarize(nodes)}. Press Undo (Ctrl+Z) to bring {(nodes.Count == 1 ? "it" : "them")} back.";
        }
    }

    [RelayCommand]
    private void Validate()
    {
        Issues.Clear();
        if (_list is null) return;
        foreach (var i in Validator.Validate(_list).OrderByDescending(i => i.Severity)) Issues.Add(i);
        var e = Issues.Count(i => i.Severity == Severity.Error);
        var w = Issues.Count(i => i.Severity == Severity.Warning);
        Status = Issues.Count == 0 ? "No problems found." : $"{e} error(s), {w} warning(s).";
    }

    /// <summary>
    /// Saves every list changed this session (and f_list.cfg if favorites-list quick keys
    /// changed). Validation errors in any list being saved block the whole save.
    /// </summary>
    [RelayCommand]
    private void Save() => SaveCore();

    /// <summary>
    /// The one save path (Save to card and the unsaved-changes prompt both use it). Returns true
    /// when nothing is left unsaved afterwards; false when validation errors blocked the save or
    /// the card could not be written (<see cref="Status"/> says which).
    /// </summary>
    private bool SaveCore()
    {
        if (_card is null) return true;
        Validate();
        foreach (var s in _sessions.Values) s.Recheck();
        var currentBlocks = _session is { Dirty: true } && Issues.Any(i => i.Severity == Severity.Error);
        var others = _sessions.Values.Where(s => s.Dirty && s != _session)
            .SelectMany(s => Validator.Validate(s.List).Where(i => i.Severity == Severity.Error)
                .Select(i => i with { Path = $"[{s.Entry.UserName}] {i.Path}" }))
            .ToList();
        if (currentBlocks || others.Count > 0)
        {
            foreach (var i in others) Issues.Add(i);
            Status = "Not saved — fix the errors listed below first."
                     + (others.Count > 0 ? " Lines starting with [list name] are in other favorites lists you changed; open that list to fix them." : "");
            return false;
        }
        var saved = new List<string>();
        try
        {
            foreach (var s in _sessions.Values.Where(s => s.Dirty))
            {
                _card.SaveList(s.Entry, s.List);
                s.MarkSaved();
                saved.Add(s.Entry.FileName);
            }
            if (_indexDirty && _index is not null)
            {
                _card.SaveIndex(_index);
                _indexDirty = false;
                saved.Add("f_list.cfg");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RefreshDirty();
            Status = $"Not saved — couldn't write to the card: {ex.Message}"
                     + (saved.Count > 0 ? $" ({string.Join(", ", saved)} did save.)" : "");
            return false;
        }
        RefreshDirty();
        Status = saved.Count == 0
            ? "Nothing to save — no changes."
            : $"Saved {string.Join(", ", saved)}. Backup of the previous lists: {_card.LastBackupPath}";
        return !IsDirty;
    }

    public void ExportCsv(string path)
    {
        if (_list is null) return;
        File.WriteAllText(path, ChannelCsv.Export(_list));
        Status = $"Exported to {path}";
    }

    public void ImportCsv(string path)
    {
        if (_list is null) return;
        var csv = File.ReadAllText(path);
        var r = Edit(l => ChannelCsv.Import(l, csv), x => $"Import {x.Added} row(s) from {Path.GetFileName(path)}");
        if (r is null) return;
        RebuildTree(SelectedNodes.Select(n => n.Node), null);
        Status = $"Imported {r.Added} row(s).{(r.Errors.Count > 0 ? " " + string.Join(" ", r.Errors.Take(3)) : "")}";
    }

    private string NameOr(string fallback) { var n = NewName.Trim(); NewName = ""; return n.Length > 0 ? n : fallback; }

    // ------------------------------------------------------------------ dirty tracking

    private void RefreshDirty()
    {
        _session?.Recheck();
        IsDirty = _indexDirty || _sessions.Values.Any(s => s.Dirty);
        _app.IsDirty = IsDirty;
    }

    /// <summary>One favorites list opened this session: its in-memory copy, undo history and last-saved text.</summary>
    private sealed class ListSession
    {
        public ListSession(FavoritesListEntry entry, FavoritesList list)
        {
            Entry = entry;
            List = list;
            History = new EditHistory(list);
            SavedText = list.ToString();
        }

        public FavoritesListEntry Entry { get; set; }
        public FavoritesList List { get; }
        public EditHistory History { get; }
        public string SavedText { get; private set; }
        public bool Dirty { get; private set; }
        /// <summary>Selection to restore when the user comes back to this list.</summary>
        public SelectionPaths? Selection { get; set; }

        public void Recheck() => Dirty = !string.Equals(List.ToString(), SavedText, StringComparison.Ordinal);
        public void MarkSaved() { SavedText = List.ToString(); Dirty = false; }
    }
}

/// <summary>A node in the systems tree.</summary>
public sealed class TreeNodeViewModel
{
    private TreeNodeViewModel(HpdNode node, SystemNode system) { Node = node; System = system; }

    public HpdNode Node { get; }
    public SystemNode System { get; }
    public ObservableCollection<TreeNodeViewModel> Children { get; } = new();

    public string Label => Node switch
    {
        SystemNode s => $"{s.Name}  [{s.SystemType}]",
        Site s => $"Site: {s.Name}  ({DatabaseNodeViewModel.Plural(s.Frequencies.Count(), "freq", "freqs")})",
        ChannelGroup g => $"{g.Name}  ({g.Channels.Count()})",
        TalkgroupGroup g => $"{g.Name}  ({g.Talkgroups.Count()})",
        _ => Node.Name,
    } + (Node.Avoid ? "  ⊘" : "");

    public static TreeNodeViewModel Build(SystemNode s)
    {
        var vm = new TreeNodeViewModel(s, s);
        foreach (var child in s.Children.OfType<HpdNode>().Where(c => c is Site or GroupNode))
            vm.Children.Add(new TreeNodeViewModel(child, s));
        return vm;
    }

    public IEnumerable<TreeNodeViewModel> Descendants() => new[] { this }.Concat(Children.SelectMany(c => c.Descendants()));
}

/// <summary>
/// Editable row for a conventional channel or talkgroup. Each change is handed to the Program
/// tab's edit runner, which records it as one undoable step.
/// </summary>
public partial class ChannelViewModel : ObservableObject
{
    private readonly Func<string, Action, bool> _edit;

    /// <param name="edit">Runs the change as one undoable step; returns true when something changed.</param>
    public ChannelViewModel(ChannelNode node, GroupNode? department, Func<string, Action, bool> edit)
    {
        Node = node;
        Department = department;
        _edit = edit;
    }

    public ChannelNode Node { get; }
    /// <summary>The department (C-Group/T-Group) holding this item.</summary>
    public GroupNode? Department { get; }
    public string DepartmentName => Department?.Name ?? "";
    /// <summary>True when the list shows items from several departments, so each row names its own.</summary>
    public bool ShowDepartment { get; init; }

    // Choice lists for the editor's drop-downs (the spec's value sets).
    public IReadOnlyList<string> ModeOptions => Node is Talkgroup ? SpecValues.AudioTypes : SpecValues.ConventionalModulations;
    public IReadOnlyList<string> ServiceTypeOptions => ServiceTypeList;
    public IReadOnlyList<string> DelayOptions => SpecValues.Delays;
    private static readonly string[] ServiceTypeList = ServiceTypes.All.Values.ToArray();

    public bool IsConventional => Node is ConventionalChannel;
    public bool IsTalkgroup => Node is Talkgroup;
    private ConventionalChannel? C => Node as ConventionalChannel;
    private Talkgroup? T => Node as Talkgroup;

    public string Name { get => Node.Name; set => Change($"Rename '{Node.Name}' to '{value}'", () => Node.Name = value); }

    /// <summary>Frequency (MHz) for channels, TGID for talkgroups.</summary>
    public string Identifier
    {
        get => C?.FrequencyMHz ?? T?.Tgid ?? "";
        set => Change(C is not null ? $"Set frequency of '{Node.Name}' to {value}" : $"Set TGID of '{Node.Name}' to {value}", () =>
        {
            if (C is not null && Frequency.TryParseUserInput(value, out var hz)) C.FrequencyHz = hz;
            else if (T is not null) T.Tgid = value.Trim();
        });
    }

    public string Modulation
    {
        get => C?.Modulation ?? T?.AudioType ?? "";
        set => Change($"Set {(C is not null ? "modulation" : "audio type")} of '{Node.Name}' to {value}", () =>
        {
            if (C is not null) C.Modulation = value; else if (T is not null) T.AudioType = value;
        });
    }

    public string Tone
    {
        get => C?.AudioOption ?? "";
        set => Change($"Set tone of '{Node.Name}' to {value}", () => { if (C is not null) C.AudioOption = AudioOption.FromUserInput(value); });
    }

    public string ServiceType
    {
        get => Node.ServiceType;
        set => Change($"Set service type of '{Node.Name}' to {value}", () => { if (ServiceTypes.IdOf(value) is { } id) Node.FuncTagId = id; });
    }

    public string Delay { get => Node.Delay; set => Change($"Set delay of '{Node.Name}' to {value}", () => Node.Delay = value); }
    public bool Avoid { get => Node.Avoid; set => Change($"{(value ? "Avoid" : "Unavoid")} '{Node.Name}'", () => Node.Avoid = value); }
    public bool Priority { get => Node.Priority; set => Change($"Set priority of '{Node.Name}' {(value ? "on" : "off")}", () => Node.Priority = value); }
    public string NumberTag { get => Node.NumberTag; set => Change($"Set number tag of '{Node.Name}' to {value}", () => Node.NumberTag = value); }

    public string Summary => $"{Identifier,-10} {Name}";

    /// <summary>Re-reads every displayed value from the file model (after bulk edits, renumbering, ...).</summary>
    public void Refresh() => OnPropertyChanged(string.Empty);

    private void Change(string description, Action change)
    {
        _edit(description, change);
        Refresh(); // refresh all bindings on this row (also reverts the editor when the value was refused)
    }
}
