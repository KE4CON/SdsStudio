using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpdb;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One row of the database-changes window.</summary>
public sealed class DbChangeRow
{
    public DbChangeRow(DbChange change) => Change = change;

    public DbChange Change { get; }
    public string KindText => Change.Category switch
    {
        DbChangeCategory.Renamed => "Renamed",
        DbChangeCategory.Gone => "Gone",
        DbChangeCategory.New => "New",
        DbChangeCategory.Changed => "Service type",
        _ => "Note",
    };
    public bool IsRenamed => Change.Category == DbChangeCategory.Renamed;
    public bool IsGone => Change.Category == DbChangeCategory.Gone;
    public bool IsNew => Change.Category == DbChangeCategory.New;
    public bool IsChanged => Change.Category == DbChangeCategory.Changed;
    public bool IsInfo => Change.Category == DbChangeCategory.Info;
    /// <summary>"Department / item" (or just the item for system, department and site rows).</summary>
    public string Where => Change.Department.Length > 0 ? $"{Change.Department}  ›  {Change.Item}" : Change.Item;
    public string Description => Change.Description;
    public bool CanApply => Change.CanApply;
    /// <summary>Survives a re-check, so an ignored row stays ignored.</summary>
    public string Key => DbChangesViewModel.KeyOf(Change);
}

/// <summary>The rows for one favorites system.</summary>
public sealed class DbChangeGroup
{
    public DbChangeGroup(DbSystemResult result, IEnumerable<DbChangeRow> rows)
    {
        Name = result.Name.Trim();
        MatchNote = result.MatchNote;
        Rows = new ObservableCollection<DbChangeRow>(rows);
    }

    public string Name { get; }
    public string MatchNote { get; }
    public ObservableCollection<DbChangeRow> Rows { get; }
    public string CountText => Rows.Count == 0 ? "no changes" : Rows.Count == 1 ? "1 change" : $"{Rows.Count} changes";
}

/// <summary>
/// "Check against database…" window (Program tab): compares the open favorites list with the card's
/// HomePatrol database (<see cref="HpdbChanges"/>, Core) and lets the user apply the safe changes —
/// renames and additions — or ignore rows. Every Apply is one undoable step on the Program tab
/// (the <paramref name="edit"/> runner is ProgramViewModel's EditHistory path), after which the
/// check runs again so the rows always point at the list as it is now.
/// </summary>
public partial class DbChangesViewModel : ViewModelBase
{
    /// <summary>The "Show" box's choices, in order.</summary>
    public static readonly IReadOnlyList<string> ShowChoices = new[]
    {
        "Everything", "Renamed", "Gone", "New", "Service type changed", "Notes", "Only what can be applied",
    };

    private readonly AppServices _app;
    private readonly Func<string, Action<FavoritesList>, bool> _edit;
    private readonly Func<HpdbCatalog>? _openCatalog;
    private HpdbChanges? _checker;
    private DbChangeReport? _report;
    private readonly HashSet<string> _ignored = new(StringComparer.Ordinal);

    /// <param name="edit">Runs a change as one undoable step on the open list; returns true when the list changed.</param>
    /// <param name="openCatalog">Test hook; by default the card's own HPDB is opened.</param>
    public DbChangesViewModel(AppServices app, Func<string, Action<FavoritesList>, bool> edit, Func<HpdbCatalog>? openCatalog = null)
    {
        _app = app;
        _edit = edit;
        _openCatalog = openCatalog;
        ListName = app.CurrentEntry?.UserName ?? "(no list open)";
    }

    public string ListName { get; }
    public ObservableCollection<DbChangeGroup> Groups { get; } = new();

    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial string DatabaseText { get; set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial bool NearbySitesOnly { get; set; } = true;
    [ObservableProperty] public partial int ShowIndex { get; set; }
    [ObservableProperty] public partial int ApplicableCount { get; set; }
    [ObservableProperty] public partial int IgnoredCount { get; set; }

    public bool CanApplyAll => !IsBusy && ApplicableCount > 0;
    public bool HasIgnored => IgnoredCount > 0;
    partial void OnIgnoredCountChanged(int value) => OnPropertyChanged(nameof(HasIgnored));
    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(CanApplyAll));
    partial void OnApplicableCountChanged(int value) => OnPropertyChanged(nameof(CanApplyAll));
    partial void OnShowIndexChanged(int value) => Fill();
    partial void OnNearbySitesOnlyChanged(bool value) => _ = CheckAsync();

    public DbChangeReport? Report => _report;

    public static string KeyOf(DbChange c) => string.Join('\u001f', c.Kind, c.System.Trim(), c.Department, c.Item, c.NewValue);

    /// <summary>Runs the comparison on a background thread.</summary>
    [RelayCommand]
    public async Task CheckAsync()
    {
        if (_app.CurrentList is not { } list) { Status = "Open a favorites list on the Program tab first."; return; }
        if (IsBusy) return;
        IsBusy = true;
        Status = "Comparing the list with the database…";
        try
        {
            var options = new DbChangeOptions { NewSitesNearbyOnly = NearbySitesOnly };
            _report = await Task.Run(() =>
            {
                _checker ??= new HpdbChanges(OpenCatalog());
                return _checker.Check(list, options);
            });
            DatabaseText = $"HomePatrol database dated {_report.DatabaseDate ?? "(unknown)"}";
            Fill();
            Status = _report.AllChanges.Any()
                ? "Nothing changes until you click Apply. Each Apply can be undone on the Program tab (Undo / Ctrl+Z)."
                : "Your list matches the database — nothing to do.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FileNotFoundException)
        {
            Status = $"Couldn't read the card's database: {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    private HpdbCatalog OpenCatalog()
    {
        if (_openCatalog is not null) return _openCatalog();
        var card = _app.Card ?? throw new InvalidOperationException("No SD card is open.");
        if (!card.HasHpdb) throw new InvalidOperationException($"This card has no HomePatrol database (no {card.HpdbFolder}).");
        return card.OpenHpdb();
    }

    private bool Shows(DbChangeRow r) => ShowIndex switch
    {
        1 => r.IsRenamed,
        2 => r.IsGone,
        3 => r.IsNew,
        4 => r.IsChanged,
        5 => r.IsInfo,
        6 => r.CanApply,
        _ => true,
    };

    private void Fill()
    {
        Groups.Clear();
        if (_report is null) return;
        var visible = _report.AllChanges.Where(c => !_ignored.Contains(KeyOf(c))).ToList();
        foreach (var s in _report.Systems)
        {
            var rows = s.Changes.Where(c => !_ignored.Contains(KeyOf(c))).Select(c => new DbChangeRow(c)).Where(Shows).ToList();
            if (rows.Count > 0 || ShowIndex == 0) Groups.Add(new DbChangeGroup(s, rows));
        }
        int Count(DbChangeCategory c) => visible.Count(x => x.Category == c);
        Summary = $"{Count(DbChangeCategory.Renamed)} renamed  ·  {Count(DbChangeCategory.Gone)} gone  ·  {Count(DbChangeCategory.New)} new  ·  " +
                  $"{Count(DbChangeCategory.Changed)} service type changed  ·  {Count(DbChangeCategory.Info)} notes" +
                  (_ignored.Count > 0 ? $"  ·  {_ignored.Count} ignored" : "");
        ApplicableCount = visible.Count(c => c.CanApply);
        IgnoredCount = _ignored.Count;
    }

    [RelayCommand]
    private async Task Apply(DbChangeRow? row)
    {
        if (row is null || !row.CanApply) return;
        await ApplyAsync(new[] { row.Change }, Describe(row.Change));
    }

    [RelayCommand]
    private async Task ApplyAll()
    {
        if (_report is null) return;
        var rows = _report.AllChanges.Where(c => c.CanApply && !_ignored.Contains(KeyOf(c)))
            .Where(c => Shows(new DbChangeRow(c))).ToList();
        if (rows.Count == 0) return;
        await ApplyAsync(rows, $"Apply {rows.Count} database change{(rows.Count == 1 ? "" : "s")}");
    }

    private async Task ApplyAsync(IReadOnlyList<DbChange> changes, string description)
    {
        var applied = 0;
        var changed = _edit(description, list => applied = HpdbChanges.Apply(list, changes));
        Status = changed
            ? $"{description}: done ({applied} change{(applied == 1 ? "" : "s")}). Undo on the Program tab takes it back; Save to card writes it."
            : "Nothing was changed (the list may have changed since the check — it has been checked again).";
        await CheckAsync();
        if (changed) Status = $"{description}: done ({applied} change{(applied == 1 ? "" : "s")}). Undo on the Program tab takes it back; Save to card writes it.";
    }

    [RelayCommand]
    private void Ignore(DbChangeRow? row)
    {
        if (row is null) return;
        _ignored.Add(row.Key);
        Fill();
        Status = $"Ignored: {row.Where}. Ignored rows stay hidden until this window is closed.";
    }

    [RelayCommand]
    private void ShowIgnored()
    {
        _ignored.Clear();
        Fill();
        Status = "Ignored rows are shown again.";
    }

    private static string Describe(DbChange c) => c.Kind switch
    {
        DbChangeKind.ChannelRenamed or DbChangeKind.DepartmentRenamed or DbChangeKind.SiteRenamed => $"Rename \"{c.OldValue.Trim()}\" to \"{c.NewValue.Trim()}\"",
        DbChangeKind.ChannelNew => $"Add \"{c.Item}\" from the database",
        DbChangeKind.SiteAdded => $"Add site \"{c.Item}\" from the database",
        DbChangeKind.SiteFrequencyNew => $"Add site frequency {c.Item} from the database",
        _ => c.Description,
    };
}
