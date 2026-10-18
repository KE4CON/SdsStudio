using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Csv;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Validation;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>Offline programming: open a card (or a copy), edit favorites lists, validate, save.</summary>
public partial class ProgramViewModel : ViewModelBase
{
    private readonly AppServices _app;
    // The card and list live in AppServices so other tabs (Map, Database, Import) share them.
    private SdCard? _card { get => _app.Card; set => _app.Card = value; }
    private FavoritesList? _list { get => _app.CurrentList; set => _app.CurrentList = value; }

    public ProgramViewModel(AppServices app)
    {
        _app = app;
        // Another tab edited the list in place (Map moved a site, Database added systems, Import...).
        _app.ListEdited += sender => { if (sender != this) { IsDirty = true; RebuildTree(SelectedNode?.Node); } };
    }

    /// <summary>Design-time / test constructor.</summary>
    public ProgramViewModel() : this(new AppServices(new Services.Settings.SettingsStore(Path.Combine(Path.GetTempPath(), "SdsStudioDesign")))) { }

    public ObservableCollection<FavoritesListEntry> Lists { get; } = new();
    public ObservableCollection<TreeNodeViewModel> Tree { get; } = new();
    public ObservableCollection<ChannelViewModel> Channels { get; } = new();
    public ObservableCollection<ValidationIssue> Issues { get; } = new();
    public IReadOnlyList<string> TrunkTypes { get; } = new[]
        { "P25Standard", "P25OneFrequency", "P25X2_TDMA", "Motorola", "Edacs", "Ltr", "MotoTrbo", "DmrOneFrequency", "Nxdn", "NxdnOneFrequency" };

    [ObservableProperty] public partial string CardPath { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "Open your scanner's SD card (or a copy of it) to begin.";
    [ObservableProperty] public partial bool IsDirty { get; set; }
    partial void OnIsDirtyChanged(bool value) => _app.IsDirty = value;
    [ObservableProperty] public partial bool HasCard { get; set; }
    [ObservableProperty] public partial FavoritesListEntry? SelectedList { get; set; }
    [ObservableProperty] public partial TreeNodeViewModel? SelectedNode { get; set; }
    [ObservableProperty] public partial ChannelViewModel? SelectedChannel { get; set; }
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
        Lists.Clear();
        foreach (var e in card.LoadIndex().Entries) Lists.Add(e);
        var info = card.ReadScannerInfo();
        Status = $"{(info is { } i ? $"{i.Model} (firmware {i.Firmware}) — " : "")}{Lists.Count} favorites lists.";
        SelectedList = Lists.FirstOrDefault();
    }

    partial void OnSelectedListChanged(FavoritesListEntry? value)
    {
        Tree.Clear(); Channels.Clear(); Issues.Clear();
        _list = null;
        _app.CurrentEntry = value;
        if (value is null || _card is null) return;
        try { _list = _card.LoadList(value); }
        catch (FileNotFoundException) { Status = $"{value.FileName} is listed in f_list.cfg but missing."; return; }
        RebuildTree();
        SelectedNode = Tree.SelectMany(t => t.Children).FirstOrDefault(n => n.Node is GroupNode) ?? Tree.FirstOrDefault();
        IsDirty = false;
        Status = $"{value.UserName}: {_list.Systems.Count()} systems, {_list.AllChannels().Count()} channels, {_list.AllTalkgroups().Count()} talkgroups.";
    }

    private void RebuildTree(HpdNode? select = null)
    {
        Tree.Clear();
        if (_list is null) return;
        foreach (var s in _list.Systems) Tree.Add(TreeNodeViewModel.Build(s));
        if (select is not null) SelectedNode = Tree.SelectMany(t => t.Descendants()).FirstOrDefault(n => n.Node == select);
    }

    partial void OnSelectedNodeChanged(TreeNodeViewModel? value)
    {
        Channels.Clear();
        if (value?.Node is GroupNode g)
            foreach (var c in g.Children.OfType<ChannelNode>()) Channels.Add(new ChannelViewModel(c, MarkDirty));
        SelectedChannel = Channels.FirstOrDefault();
    }

    private void MarkDirty() { IsDirty = true; _app.NotifyListEdited(this); }

    [RelayCommand]
    private void NewList()
    {
        if (_card is null) return;
        var name = string.IsNullOrWhiteSpace(NewName) ? $"New List {Lists.Count + 1}" : NewName.Trim();
        var e = _card.CreateList(name);
        Lists.Add(e);
        SelectedList = e;
        NewName = "";
    }

    [RelayCommand]
    private void AddConventionalSystem()
    {
        if (_list is null) return;
        var s = _list.AddConventionalSystem(NameOr("New Conventional System"));
        Changed(s);
    }

    [RelayCommand]
    private void AddTrunkSystem()
    {
        if (_list is null) return;
        var s = _list.AddTrunkSystem(NameOr("New Trunked System"), NewTrunkType);
        Changed(s);
    }

    [RelayCommand]
    private void AddDepartment()
    {
        var sys = SelectedNode?.System;
        HpdNode? g = sys switch
        {
            ConventionalSystem cs => cs.AddGroup(NameOr("New Department")),
            TrunkSystem ts => ts.AddGroup(NameOr("New Department")),
            _ => null,
        };
        if (g is null) { Status = "Select a system first."; return; }
        Changed(g);
    }

    [RelayCommand]
    private void AddSite()
    {
        if (SelectedNode?.System is not TrunkSystem ts) { Status = "Select a trunked system first."; return; }
        var site = ts.AddSite(NameOr("New Site"));
        if (Frequency.TryParseUserInput(NewFrequencyOrTgid, out var hz)) site.AddFrequency(hz);
        Changed(site);
    }

    [RelayCommand]
    private void AddChannel()
    {
        switch (SelectedNode?.Node)
        {
            case ChannelGroup cg:
                if (!Frequency.TryParseUserInput(NewFrequencyOrTgid, out var hz)) { Status = "Enter a frequency in MHz, e.g. 154.4150"; return; }
                cg.AddChannel(NameOr(Frequency.FormatMHz(hz)), hz);
                break;
            case TalkgroupGroup tg:
                if (string.IsNullOrWhiteSpace(NewFrequencyOrTgid)) { Status = "Enter a TGID."; return; }
                tg.AddTalkgroup(NameOr("TG " + NewFrequencyOrTgid.Trim()), NewFrequencyOrTgid.Trim());
                break;
            case Site site:
                if (!Frequency.TryParseUserInput(NewFrequencyOrTgid, out var shz)) { Status = "Enter a site frequency in MHz."; return; }
                site.AddFrequency(shz);
                break;
            default:
                Status = "Select a department (or site) first."; return;
        }
        var node = SelectedNode!.Node;
        NewFrequencyOrTgid = "";
        Changed(node);
        SelectedChannel = Channels.LastOrDefault();
    }

    [RelayCommand]
    private void DeleteChannel()
    {
        if (_list is null || SelectedChannel is null) return;
        _list.Remove(SelectedChannel.Node);
        Changed(SelectedNode?.Node);
    }

    [RelayCommand]
    private void DeleteNode()
    {
        if (_list is null || SelectedNode is null) return;
        _list.Remove(SelectedNode.Node);
        Changed(null);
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

    [RelayCommand]
    private void Save()
    {
        if (_card is null || _list is null || SelectedList is null) return;
        Validate();
        if (Issues.Any(i => i.Severity == Severity.Error))
        {
            Status = "Not saved — fix the errors listed below first.";
            return;
        }
        _card.SaveList(SelectedList, _list);
        IsDirty = false;
        Status = $"Saved {SelectedList.FileName}. Backup of the previous lists: {_card.LastBackupPath}";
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
        var r = ChannelCsv.Import(_list, File.ReadAllText(path));
        Changed(SelectedNode?.Node);
        Status = $"Imported {r.Added} row(s).{(r.Errors.Count > 0 ? " " + string.Join(" ", r.Errors.Take(3)) : "")}";
    }

    private string NameOr(string fallback) { var n = NewName.Trim(); NewName = ""; return n.Length > 0 ? n : fallback; }

    private void Changed(HpdNode? select)
    {
        IsDirty = true;
        _app.NotifyListEdited(this);
        RebuildTree(select);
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
        Site s => $"Site: {s.Name}  ({s.Frequencies.Count()} freqs)",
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

/// <summary>Editable row for a conventional channel or talkgroup; edits write straight to the file model.</summary>
public partial class ChannelViewModel : ObservableObject
{
    private readonly Action _changed;
    public ChannelViewModel(ChannelNode node, Action changed) { Node = node; _changed = changed; }

    public ChannelNode Node { get; }

    // Choice lists for the editor's drop-downs.
    public IReadOnlyList<string> ModeOptions => Node is Talkgroup ? AudioTypeList : ModulationList;
    public IReadOnlyList<string> ServiceTypeOptions => ServiceTypeList;
    public IReadOnlyList<string> DelayOptions => DelayList;
    private static readonly string[] ModulationList = { "AUTO", "AM", "NFM", "FM" };
    private static readonly string[] AudioTypeList = { "ALL", "ANALOG", "DIGITAL" };
    private static readonly string[] DelayList = { "30", "10", "5", "4", "3", "2", "1", "0", "-5", "-10" };
    private static readonly string[] ServiceTypeList = ServiceTypes.All.Values.ToArray();

    public bool IsConventional => Node is ConventionalChannel;
    public bool IsTalkgroup => Node is Talkgroup;
    private ConventionalChannel? C => Node as ConventionalChannel;
    private Talkgroup? T => Node as Talkgroup;

    public string Name { get => Node.Name; set { Node.Name = value; Notify(); } }

    /// <summary>Frequency (MHz) for channels, TGID for talkgroups.</summary>
    public string Identifier
    {
        get => C?.FrequencyMHz ?? T?.Tgid ?? "";
        set
        {
            if (C is not null && Frequency.TryParseUserInput(value, out var hz)) C.FrequencyHz = hz;
            else if (T is not null) T.Tgid = value.Trim();
            Notify();
        }
    }

    public string Modulation
    {
        get => C?.Modulation ?? T?.AudioType ?? "";
        set { if (C is not null) C.Modulation = value; else if (T is not null) T.AudioType = value; Notify(); }
    }

    public string Tone
    {
        get => C?.AudioOption ?? "";
        set { if (C is not null) C.AudioOption = AudioOption.FromUserInput(value); Notify(); }
    }

    public string ServiceType
    {
        get => Node.ServiceType;
        set { if (ServiceTypes.IdOf(value) is { } id) Node.FuncTagId = id; Notify(); }
    }

    public string Delay { get => Node.Delay; set { Node.Delay = value; Notify(); } }
    public bool Avoid { get => Node.Avoid; set { Node.Avoid = value; Notify(); } }
    public bool Priority { get => Node.Priority; set { Node.Priority = value; Notify(); } }
    public string NumberTag { get => Node.NumberTag; set { Node.NumberTag = value; Notify(); } }

    public string Summary => $"{Identifier,-10} {Name}";

    private void Notify()
    {
        OnPropertyChanged(string.Empty); // refresh all bindings on this row
        _changed();
    }
}
