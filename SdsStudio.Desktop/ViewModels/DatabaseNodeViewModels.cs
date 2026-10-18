using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpdb;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>A row in the Database tab's results tree: a system, or one of its departments/sites.</summary>
public abstract partial class DatabaseNodeViewModel : ObservableObject
{
    [ObservableProperty] public partial bool IsExpanded { get; set; }

    /// <summary>True when this row is picked for "Add to favorites list".</summary>
    [ObservableProperty] public partial bool IsPicked { get; set; }
    partial void OnIsPickedChanged(bool value) => OnPickedChanged(value);
    protected virtual void OnPickedChanged(bool value) { }

    public abstract string Name { get; }

    /// <summary>The channels/talkgroups (or site frequencies) shown in the details pane.</summary>
    public abstract IReadOnlyList<DatabaseChannelRow> DetailRows();

    internal static string Plural(int n, string one, string many) =>
        string.Create(CultureInfo.InvariantCulture, $"{n} {(n == 1 ? one : many)}");
}

/// <summary>One database system in the results, with its departments and sites as children.</summary>
public sealed partial class DatabaseSystemViewModel : DatabaseNodeViewModel
{
    public DatabaseSystemViewModel(HpdbMatch match)
    {
        Match = match;
        var matched = new HashSet<HpdNode>(match.Items, ReferenceEqualityComparer.Instance);
        Items = new ObservableCollection<DatabaseItemViewModel>(
            match.System.Items.Select(n => new DatabaseItemViewModel(this, n, matched.Contains(n))));

        var departments = match.System.Departments.ToList();
        var channels = departments.Sum(d => d.Children.OfType<ChannelNode>().Count());
        var sites = match.System.Sites.Count();
        var parts = new List<string> { Plural(departments.Count, "department", "departments") };
        parts.Add(match.System.IsTrunked ? Plural(channels, "talkgroup", "talkgroups") : Plural(channels, "channel", "channels"));
        if (match.System.IsTrunked) parts.Add(Plural(sites, "site", "sites"));
        CountsText = string.Join(" · ", parts);
        DepartmentCount = departments.Count;
        ChannelCount = channels;
        SiteCount = sites;
    }

    public HpdbMatch Match { get; }
    public HpdbSystem System => Match.System;
    public override string Name => System.Name;
    public ObservableCollection<DatabaseItemViewModel> Items { get; }

    public int DepartmentCount { get; }
    public int ChannelCount { get; }
    public int SiteCount { get; }

    /// <summary>"Conventional" or "Trunked (P25Standard)".</summary>
    public string TypeText => System.IsTrunked ? $"Trunked ({System.SystemType})" : "Conventional";

    /// <summary>"3 departments · 12 talkgroups · 2 sites".</summary>
    public string CountsText { get; }

    /// <summary>Distance from a location search's center to the nearest matching part ("4.2 mi"), else empty.</summary>
    public string DistanceText => Match.DistanceMiles is { } d ? d.ToString("0.0 'mi'", CultureInfo.InvariantCulture) : "";
    public bool HasDistance => Match.DistanceMiles is not null;

    /// <summary>The line under the name: distance (location searches, first so it is never cut off), type and counts.</summary>
    public string Summary => HasDistance ? $"{DistanceText} away · {TypeText} · {CountsText}" : $"{TypeText} · {CountsText}";

    public bool HasPickedItems => Items.Any(i => i.IsPicked);

    // Picking the whole system clears individual picks (and the reverse — see DatabaseItemViewModel).
    protected override void OnPickedChanged(bool value)
    {
        if (value) foreach (var i in Items) i.IsPicked = false;
        PickChanged?.Invoke();
    }

    internal void ItemPickChanged(DatabaseItemViewModel item)
    {
        if (item.IsPicked && IsPicked) IsPicked = false;
        PickChanged?.Invoke();
    }

    /// <summary>Raised when this system's or any of its parts' pick state changes.</summary>
    public event Action? PickChanged;

    /// <summary>The copy selection for this system, or null when nothing in it is picked.</summary>
    public HpdbSelection? ToSelection()
    {
        if (IsPicked) return new HpdbSelection(System);
        var items = Items.Where(i => i.IsPicked).Select(i => i.Node).ToList();
        return items.Count > 0 ? new HpdbSelection(System, items) : null;
    }

    public override IReadOnlyList<DatabaseChannelRow> DetailRows() =>
        System.Departments.SelectMany(d => DatabaseItemViewModel.ChannelRows(d)).ToList();
}

/// <summary>A department ([C-Group]/[T-Group]) or trunked site under a system in the results.</summary>
public sealed partial class DatabaseItemViewModel : DatabaseNodeViewModel
{
    public DatabaseItemViewModel(DatabaseSystemViewModel parent, HpdNode node, bool isMatch)
    {
        Parent = parent;
        Node = node;
        IsMatch = isMatch;
    }

    public DatabaseSystemViewModel Parent { get; }
    public HpdNode Node { get; }
    public override string Name => Node.Name;
    public bool IsSite => Node is Site;

    /// <summary>True when this part is what the search found (near the location, or its name matched).</summary>
    public bool IsMatch { get; }

    public string KindText => IsSite ? "Site" : "Department";

    public string CountsText => Node switch
    {
        Site s => Plural(s.Frequencies.Count(), "frequency", "frequencies"),
        TalkgroupGroup g => Plural(g.Talkgroups.Count(), "talkgroup", "talkgroups"),
        ChannelGroup g => Plural(g.Channels.Count(), "channel", "channels"),
        _ => "",
    };

    public string Summary => IsMatch ? $"{KindText} · {CountsText} · search match" : $"{KindText} · {CountsText}";

    protected override void OnPickedChanged(bool value) => Parent.ItemPickChanged(this);

    public override IReadOnlyList<DatabaseChannelRow> DetailRows() => Node switch
    {
        Site s => s.Frequencies.Select(f => new DatabaseChannelRow(
            "", f.Name, string.IsNullOrEmpty(f.Lcn) || f.Lcn == "0" ? "Site frequency" : $"Site frequency (LCN {f.Lcn})", "", "")).ToList(),
        GroupNode g => ChannelRows(g).ToList(),
        _ => Array.Empty<DatabaseChannelRow>(),
    };

    internal static IEnumerable<DatabaseChannelRow> ChannelRows(GroupNode group) =>
        group.Children.OfType<ChannelNode>().Select(c => c switch
        {
            ConventionalChannel cc => new DatabaseChannelRow(group.Name, cc.FrequencyMHz, cc.Name, cc.ServiceType, cc.Modulation),
            Talkgroup t => new DatabaseChannelRow(group.Name, t.Tgid, t.Name, t.ServiceType, t.AudioType),
            _ => new DatabaseChannelRow(group.Name, "", c.Name, c.ServiceType, ""),
        });
}

/// <summary>A read-only channel/talkgroup line in the details pane.</summary>
/// <param name="Department">The department it belongs to (blank for site frequencies).</param>
/// <param name="Identifier">Frequency in MHz (channels, site frequencies) or TGID (talkgroups).</param>
public sealed record DatabaseChannelRow(string Department, string Identifier, string Name, string ServiceType, string Mode);

/// <summary>A choice in a state or county drop-down; a null Id means "all".</summary>
public sealed record DatabaseChoice(int? Id, string Label)
{
    public override string ToString() => Label;
}
