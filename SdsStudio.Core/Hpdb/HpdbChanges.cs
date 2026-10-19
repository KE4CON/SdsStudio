using System.Globalization;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Hpdb;

/// <summary>What one row of the "what changed in the database" report says.</summary>
public enum DbChangeKind
{
    /// <summary>No system with this name (or HPDB id) is in the card's database.</summary>
    SystemNotFound,
    DepartmentRenamed,
    DepartmentGone,
    ChannelRenamed,
    /// <summary>The frequency or TGID is no longer anywhere in the database system.</summary>
    ChannelGone,
    /// <summary>The frequency or TGID is still in the system, but under another department.</summary>
    ChannelMoved,
    /// <summary>A channel/talkgroup in a department you have that your list does not.</summary>
    ChannelNew,
    ServiceTypeChanged,
    SiteRenamed,
    SiteRemoved,
    /// <summary>A database site near your sites that your list does not have.</summary>
    SiteAdded,
    SiteFrequencyGone,
    SiteFrequencyNew,
}

/// <summary>The headline groups the report counts.</summary>
public enum DbChangeCategory { Renamed, Gone, New, Changed, Info }

/// <summary>
/// One difference between a favorites list and the card's database. Rows with <see cref="CanApply"/>
/// are the safe ones (renames and additions); <see cref="HpdbChanges.Apply"/> carries them out. A row
/// holds references into the favorites list it was made from, so apply it to that same list, before
/// anything else changes it (undo/redo rebuilds the list — run the check again afterwards).
/// </summary>
public sealed class DbChange
{
    internal DbChange(DbChangeKind kind, string system, string department, string item, string description,
        string oldValue = "", string newValue = "", HpdNode? target = null, HpdNode? parent = null, HpdNode? source = null)
    {
        Kind = kind;
        System = system;
        Department = department;
        Item = item;
        Description = description;
        OldValue = oldValue;
        NewValue = newValue;
        Target = target;
        Parent = parent;
        Source = source;
    }

    public DbChangeKind Kind { get; }
    public DbChangeCategory Category => HpdbChanges.CategoryOf(Kind);
    /// <summary>The favorites system's name.</summary>
    public string System { get; }
    /// <summary>The favorites department (or site) the row is about; empty for system/site rows.</summary>
    public string Department { get; }
    /// <summary>What the row is about: "Fire: Dispatch North (TGID 1143)", "Patient Reports (155.3400)", a site name.</summary>
    public string Item { get; }
    /// <summary>Plain-language explanation.</summary>
    public string Description { get; }
    public string OldValue { get; }
    public string NewValue { get; }

    /// <summary>True for the safe changes: renames and additions (new channels/talkgroups, sites, site frequencies).</summary>
    public bool CanApply => Kind is DbChangeKind.ChannelRenamed or DbChangeKind.DepartmentRenamed or DbChangeKind.SiteRenamed
        or DbChangeKind.ChannelNew or DbChangeKind.SiteAdded or DbChangeKind.SiteFrequencyNew;

    /// <summary>The favorites node to rename (or the one the row is about).</summary>
    internal HpdNode? Target { get; }
    /// <summary>The favorites node that receives an addition.</summary>
    internal HpdNode? Parent { get; }
    /// <summary>The database node an addition is copied from.</summary>
    internal HpdNode? Source { get; }

    public override string ToString() => $"{System} / {(Department.Length > 0 ? Department + " / " : "")}{Item}: {Description}";
}

/// <summary>The report rows for one favorites system.</summary>
public sealed class DbSystemResult
{
    internal DbSystemResult(SystemNode favorite, HpdbSystem? match, string matchNote, IReadOnlyList<DbChange> changes)
    {
        Favorite = favorite;
        Match = match;
        MatchNote = matchNote;
        Changes = changes;
    }

    public SystemNode Favorite { get; }
    public string Name => Favorite.Name;
    /// <summary>The database system it was compared with, or null when none was found.</summary>
    public HpdbSystem? Match { get; }
    /// <summary>Where the match came from: "s_000000.hpd (multiple states: IL, MO), statewide; matched by name".</summary>
    public string MatchNote { get; }
    public IReadOnlyList<DbChange> Changes { get; }
}

public sealed class DbChangeReport
{
    internal DbChangeReport(IReadOnlyList<DbSystemResult> systems, string? databaseDate)
    {
        Systems = systems;
        DatabaseDate = databaseDate;
    }

    public IReadOnlyList<DbSystemResult> Systems { get; }
    /// <summary>hpdb.cfg's DateModified text.</summary>
    public string? DatabaseDate { get; }
    public IEnumerable<DbChange> AllChanges => Systems.SelectMany(s => s.Changes);
    public int Count(DbChangeCategory category) => AllChanges.Count(c => c.Category == category);
    public int Renamed => Count(DbChangeCategory.Renamed);
    public int Gone => Count(DbChangeCategory.Gone);
    public int New => Count(DbChangeCategory.New);
    public int Changed => Count(DbChangeCategory.Changed);
    public int Info => Count(DbChangeCategory.Info);
    public int Applicable => AllChanges.Count(c => c.CanApply);

    /// <summary>"3 renamed, 5 gone, 12 new, 1 service type changed, 2 notes".</summary>
    public string Summary =>
        $"{Renamed} renamed, {Gone} gone, {New} new, {Changed} service type{(Changed == 1 ? "" : "s")} changed, {Info} note{(Info == 1 ? "" : "s")}";
}

public sealed record DbChangeOptions
{
    /// <summary>Only compare against database systems that cover one of these StateIds (null = any state).</summary>
    public IReadOnlyCollection<int>? StateIds { get; init; }

    /// <summary>
    /// Report database sites your list lacks only when their tower is inside the coverage circle
    /// (latitude/longitude and range) of a site you already have. A statewide trunked system has hundreds of sites, and listing them all would bury the
    /// real changes. Off = every site the list lacks.
    /// </summary>
    public bool NewSitesNearbyOnly { get; init; } = true;
}

/// <summary>
/// "What changed in the database": compares each system, department, channel/talkgroup and site of a
/// favorites list with the card's HomePatrol database and lists renames, removals, additions and
/// service-type changes.
///
/// Matching (the favorites file carries no HPDB ids when it was copied from the database —
/// <see cref="HpdbFavorites"/> blanks MyId/ParentId as the File Specification asks, and Jim's real
/// Sentinel-written lists have them blank too — so names and frequencies do most of the work):
///  - System: by the HPDB id in MyId when one is there (TrunkId=/CountyId=/AgencyId=); otherwise by
///    name (case-insensitive) and kind (conventional, or trunked with the same System Type). Every
///    state file is searched, INCLUDING s_000000.hpd, the multi-state file that holds STARCOM21 and
///    the other multi-state systems (real-card fact). Several systems can share a name ("McHenry"
///    is a county in Illinois and in North Dakota), so candidates are scored by how many department
///    names, site names, frequencies and TGIDs they share with the list; a tie goes to the candidate
///    in a state the list's other systems were found in ("[AreaCounty] CountyId=0" statewide systems
///    and multi-state systems count for every state in their [AreaState]).
///  - Department: HPDB id, then name, then — for a renamed department — the database department
///    holding at least half of its frequencies/TGIDs.
///  - Channel/talkgroup: TGID (trunked) or frequency (conventional) inside the matched department;
///    with several on one frequency, same-name and same-tone pairs are matched first.
///  - Site: HPDB id, then name, then at least half of its frequencies.
/// The database and the list are only read; <see cref="Apply"/> changes the list.
/// </summary>
public sealed class HpdbChanges
{
    private readonly HpdbCatalog _catalog;
    private readonly object _indexLock = new();
    private List<IndexEntry>? _index;

    private sealed record IndexEntry(int StateFileId, string Keyword, string MyId, string Name);

    public HpdbChanges(HpdbCatalog catalog) => _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

    public static DbChangeCategory CategoryOf(DbChangeKind kind) => kind switch
    {
        DbChangeKind.ChannelRenamed or DbChangeKind.DepartmentRenamed or DbChangeKind.SiteRenamed => DbChangeCategory.Renamed,
        DbChangeKind.ChannelGone or DbChangeKind.DepartmentGone or DbChangeKind.SiteRemoved or DbChangeKind.SiteFrequencyGone => DbChangeCategory.Gone,
        DbChangeKind.ChannelNew or DbChangeKind.SiteAdded or DbChangeKind.SiteFrequencyNew => DbChangeCategory.New,
        DbChangeKind.ServiceTypeChanged => DbChangeCategory.Changed,
        _ => DbChangeCategory.Info,
    };

    // ------------------------------------------------------------------ the check

    public DbChangeReport Check(FavoritesList list, DbChangeOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);
        options ??= new DbChangeOptions();
        var favorites = list.Systems.ToList();

        // Pass 1: candidates and scores for every system; pass 2 settles ties by "home" states.
        var candidates = favorites.Select(f => Candidates(f, options, cancellationToken)).ToList();
        var homeStates = new HashSet<int>();
        var chosen = new HpdbSystem?[favorites.Count];
        var notes = new string[favorites.Count];
        for (int i = 0; i < favorites.Count; i++)
        {
            var (best, clear) = Best(candidates[i], homeStates: null);
            if (best is not null && clear)
            {
                chosen[i] = best.Value.System;
                notes[i] = best.Value.How;
                foreach (var s in StatesOf(best.Value.System)) homeStates.Add(s);
            }
        }
        for (int i = 0; i < favorites.Count; i++)
        {
            if (chosen[i] is not null) continue;
            var (best, _) = Best(candidates[i], homeStates);
            if (best is null) continue;
            chosen[i] = best.Value.System;
            notes[i] = best.Value.How + $"; {candidates[i].Count} database systems have this name, the closest match was used";
        }

        var results = new List<DbSystemResult>();
        for (int i = 0; i < favorites.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fav = favorites[i];
            if (chosen[i] is not { } db)
            {
                var kind = fav is TrunkSystem ? $"trunked ({fav.SystemType})" : "conventional";
                results.Add(new DbSystemResult(fav, null, "not found in the database", new[]
                {
                    new DbChange(DbChangeKind.SystemNotFound, fav.Name, "", fav.Name,
                        $"No {kind} system named \"{fav.Name.Trim()}\" is in the card's database{(options.StateIds is null ? "" : " for the chosen states")}. " +
                        "It may have been renamed, or it was never a database system (your own channels).", target: fav),
                }));
                continue;
            }
            var changes = new List<DbChange>();
            CompareDepartments(fav, db, changes);
            if (fav is TrunkSystem ft && db.Node is TrunkSystem dt) CompareSites(ft, dt, options, changes);
            results.Add(new DbSystemResult(fav, db, Describe(db) + "; " + notes[i], changes));
        }
        return new DbChangeReport(results, _catalog.DateModifiedText);
    }

    // ------------------------------------------------------------------ system matching

    private readonly record struct Candidate(HpdbSystem System, int Score, string How);

    private List<Candidate> Candidates(SystemNode fav, DbChangeOptions options, CancellationToken ct)
    {
        var keyword = fav.Record.Keyword;
        var favId = HpdbId.ParseOrNull(fav.MyId);
        var name = fav.Name.Trim();
        var index = Index(ct);
        var byId = favId is { } id && (id.Kind is HpdbId.Trunk or HpdbId.County or HpdbId.Agency);
        var entries = index.Where(e => e.Keyword == keyword && (byId
            ? string.Equals(e.MyId, favId!.Value.ToString(), StringComparison.OrdinalIgnoreCase)
            : string.Equals(e.Name.Trim(), name, StringComparison.OrdinalIgnoreCase))).ToList();
        var how = byId ? "matched by database id " + favId : "matched by name";

        var favKeys = ContentKeys(fav);
        var result = new List<Candidate>();
        foreach (var e in entries)
        {
            if (_catalog.LoadState(e.StateFileId, ct) is not { } file) continue;
            foreach (var sys in file.Systems)
            {
                if (sys.Node.Record.Keyword != keyword) continue;
                if (byId ? !string.Equals(sys.Node.MyId, e.MyId, StringComparison.OrdinalIgnoreCase)
                         : !string.Equals(sys.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)) continue;
                if (fav is TrunkSystem && !string.Equals(sys.SystemType, fav.SystemType, StringComparison.OrdinalIgnoreCase)) continue;
                if (options.StateIds is { } wanted && !StatesOf(sys).Any(wanted.Contains)) continue;
                if (result.Any(c => ReferenceEquals(c.System, sys))) continue;
                result.Add(new Candidate(sys, ContentKeys(sys.Node).Count(favKeys.Contains), how));
            }
        }
        return result;
    }

    /// <summary>The best candidate, and whether it is a clear winner (only one, or a strictly higher score).</summary>
    private static (Candidate? Best, bool Clear) Best(List<Candidate> candidates, HashSet<int>? homeStates)
    {
        if (candidates.Count == 0) return (null, false);
        if (candidates.Count == 1) return (candidates[0], true);
        var ordered = candidates.OrderByDescending(c => c.Score)
            .ThenByDescending(c => homeStates is not null && StatesOf(c.System).Any(homeStates.Contains))
            .ToList();
        return (ordered[0], ordered[0].Score > ordered[1].Score);
    }

    /// <summary>States a database system belongs to: [AreaState], its ParentId StateId, and (outside the multi-state file) the file's own state.</summary>
    private static IEnumerable<int> StatesOf(HpdbSystem s)
    {
        foreach (var id in s.StateIds) yield return id;
        if (s.ParentId is { Kind: HpdbId.State } p && p.Value != HpdbCatalog.MultipleStatesId) yield return p.Value;
        if (s.StateFileId != HpdbCatalog.MultipleStatesId) yield return s.StateFileId;
    }

    private static HashSet<string> ContentKeys(HpdNode system)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var child in system.Children.OfType<HpdNode>())
        {
            switch (child)
            {
                case GroupNode g:
                    keys.Add("D:" + g.Name.Trim());
                    foreach (var (_, key) in ChannelKeys(g)) keys.Add(key);
                    break;
                case Site s:
                    keys.Add("S:" + s.Name.Trim());
                    break;
            }
        }
        return keys;
    }

    /// <summary>"s_000000.hpd (multiple states: IL, MO), statewide" — where the database system lives and what it covers.</summary>
    private string Describe(HpdbSystem s)
    {
        var parts = new List<string>();
        var states = s.StateIds.Select(id => _catalog.GetState(id)).OfType<HpdbState>().Select(st => st.ShortName.Length > 0 ? st.ShortName : st.Name).ToList();
        var file = HpdbCatalog.StateFileName(s.StateFileId);
        if (s.StateFileId == HpdbCatalog.MultipleStatesId)
            parts.Add($"database file {file} (multiple states{(states.Count > 0 ? ": " + string.Join(", ", states) : "")})");
        else
            parts.Add($"database file {file}{(states.Count > 0 ? $" ({string.Join(", ", states)})" : _catalog.GetState(s.StateFileId) is { } st ? $" ({st.Name})" : "")}");
        if (s.CountyIds.Contains(HpdbSystem.StatewideCountyId)) parts.Add("statewide");
        else
        {
            var counties = s.CountyIds.Select(id => _catalog.GetCounty(id)?.Name).OfType<string>().ToList();
            if (counties.Count is > 0 and <= 3) parts.Add(string.Join(", ", counties));
            else if (counties.Count > 3) parts.Add($"{counties.Count} counties");
        }
        return string.Join(", ", parts);
    }

    // ------------------------------------------------------------------ the name index

    /// <summary>Every [Conventional]/[Trunk] line in every state file (id and name only), read once.</summary>
    private List<IndexEntry> Index(CancellationToken ct)
    {
        lock (_indexLock)
        {
            if (_index is not null) return _index;
            var index = new List<IndexEntry>();
            foreach (var state in _catalog.States.Select(s => s.Id).Distinct())
            {
                ct.ThrowIfCancellationRequested();
                if (!_catalog.HasStateFile(state)) continue;
                using var reader = new StreamReader(_catalog.StateFilePath(state), HpdFile.FileEncoding, detectEncodingFromByteOrderMarks: false);
                while (reader.ReadLine() is { } line)
                {
                    if (!line.StartsWith(ConventionalSystem.Keyword + "\t", StringComparison.Ordinal) &&
                        !line.StartsWith(TrunkSystem.Keyword + "\t", StringComparison.Ordinal)) continue;
                    var f = line.Split('\t', 6);
                    if (f.Length < 5) continue;
                    index.Add(new IndexEntry(state, f[0], f[1], f[3].TrimEnd('\r')));
                }
            }
            return _index = index;
        }
    }

    // ------------------------------------------------------------------ departments and channels

    private static IEnumerable<(ChannelNode Channel, string Key)> ChannelKeys(GroupNode g) =>
        g.Children.OfType<ChannelNode>().Select(c => (c, KeyOf(c))).Where(x => x.Item2.Length > 0);

    private static string KeyOf(ChannelNode c) => c switch
    {
        Talkgroup t when t.Tgid.Trim().Length > 0 => "T:" + t.Tgid.Trim(),
        ConventionalChannel f when f.FrequencyHz > 0 => "F:" + f.FrequencyHz.ToString(CultureInfo.InvariantCulture),
        _ => "",
    };

    /// <summary>"Fire: Dispatch North (TGID 1143)" / "Patient Reports (155.3400 MHz)".</summary>
    public static string Describe(ChannelNode c) => c switch
    {
        Talkgroup t => $"{t.Name.Trim()} (TGID {t.Tgid.Trim()})",
        ConventionalChannel f => $"{f.Name.Trim()} ({Mhz(f.FrequencyHz)} MHz)",
        _ => c.Name.Trim(),
    };

    private static void CompareDepartments(SystemNode fav, HpdbSystem db, List<DbChange> changes)
    {
        var favDepts = fav.Children.OfType<GroupNode>().ToList();
        var dbDepts = db.Departments.ToList();
        var pairs = new Dictionary<GroupNode, GroupNode>(ReferenceEqualityComparer.Instance);
        var claimed = new HashSet<GroupNode>(ReferenceEqualityComparer.Instance);

        void Pair(GroupNode f, GroupNode d) { pairs[f] = d; claimed.Add(d); }

        // 1. HPDB id (CGroupId=/TGroupId=) when the list kept one.
        foreach (var f in favDepts)
            if (HpdbId.ParseOrNull(f.MyId) is { } id && dbDepts.FirstOrDefault(d => !claimed.Contains(d) && HpdbId.ParseOrNull(d.MyId) == id) is { } d)
                Pair(f, d);
        // 2. Name.
        foreach (var f in favDepts.Where(f => !pairs.ContainsKey(f)))
            if (dbDepts.FirstOrDefault(d => !claimed.Contains(d) && SameName(d.Name, f.Name)) is { } d)
                Pair(f, d);
        // 3. Content: a renamed department keeps most of its frequencies/TGIDs. When several of your
        //    departments were merged into one database department, the one sharing the most wins.
        var overlaps = new List<(GroupNode Fav, GroupNode Db, int Shared, int Of)>();
        foreach (var f in favDepts.Where(f => !pairs.ContainsKey(f)))
        {
            var keys = ChannelKeys(f).Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (keys.Count == 0) continue;
            foreach (var d in dbDepts.Where(d => !claimed.Contains(d)))
            {
                var shared = ChannelKeys(d).Select(x => x.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count(keys.Contains);
                if (shared > 0 && shared * 2 >= keys.Count) overlaps.Add((f, d, shared, keys.Count));
            }
        }
        foreach (var o in overlaps.OrderByDescending(o => o.Shared).ThenBy(o => o.Of))
        {
            if (pairs.ContainsKey(o.Fav) || claimed.Contains(o.Db)) continue;
            Pair(o.Fav, o.Db);
            changes.Add(new DbChange(DbChangeKind.DepartmentRenamed, fav.Name, "", o.Fav.Name.Trim(),
                $"Department renamed in the database: \"{o.Fav.Name.Trim()}\" → \"{o.Db.Name.Trim()}\" ({o.Shared} of its {o.Of} channels match).",
                o.Fav.Name, o.Db.Name, target: o.Fav));
        }

        // Where each frequency/TGID lives in the database system, for "moved" vs "gone".
        var homeOf = new Dictionary<string, GroupNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in dbDepts)
            foreach (var (_, key) in ChannelKeys(d))
                homeOf.TryAdd(key, d);

        // Every frequency/TGID already somewhere in your system: not reported as "new" in another department.
        var yours = favDepts.SelectMany(f => ChannelKeys(f).Select(x => x.Key)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var f in favDepts)
        {
            if (pairs.TryGetValue(f, out var d)) CompareChannels(fav, f, d, homeOf, yours, changes);
            else
            {
                var channels = ChannelKeys(f).ToList();
                var elsewhere = channels.Where(x => homeOf.ContainsKey(x.Key)).Select(x => homeOf[x.Key].Name.Trim()).Distinct().ToList();
                var still = channels.Count(x => homeOf.ContainsKey(x.Key));
                changes.Add(new DbChange(DbChangeKind.DepartmentGone, fav.Name, "", f.Name.Trim(),
                    "Department not in the database any more." + (still == 0
                        ? channels.Count == 0 ? "" : " None of its channels are in this system now."
                        : $" {still} of its {channels.Count} channels are still in this system, under: {string.Join("; ", elsewhere)}."),
                    target: f));
            }
        }
    }

    private static void CompareChannels(SystemNode system, GroupNode fav, GroupNode db, Dictionary<string, GroupNode> homeOf,
        HashSet<string> yours, List<DbChange> changes)
    {
        var favChannels = ChannelKeys(fav).ToList();
        var dbChannels = ChannelKeys(db).ToList();
        var matched = new Dictionary<ChannelNode, ChannelNode>(ReferenceEqualityComparer.Instance);
        var used = new HashSet<ChannelNode>(ReferenceEqualityComparer.Instance);

        // Same key AND same name, then same key and same tone, then same key.
        var passes = new Func<ChannelNode, ChannelNode, bool>[]
        {
            (f, d) => SameName(f.Name, d.Name),
            (f, d) => f is not ConventionalChannel fc || d is not ConventionalChannel dc ||
                      string.Equals(fc.AudioOption.Trim(), dc.AudioOption.Trim(), StringComparison.OrdinalIgnoreCase),
            (_, _) => true,
        };
        foreach (var pass in passes)
            foreach (var (f, key) in favChannels)
            {
                if (matched.ContainsKey(f)) continue;
                var d = dbChannels.FirstOrDefault(x => !used.Contains(x.Channel) && string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase) && pass(f, x.Channel)).Channel;
                if (d is null) continue;
                matched[f] = d;
                used.Add(d);
            }

        var dept = fav.Name.Trim();
        foreach (var (f, key) in favChannels)
        {
            if (matched.TryGetValue(f, out var d))
            {
                if (!string.Equals(f.Name.Trim(), d.Name.Trim(), StringComparison.Ordinal))
                    changes.Add(new DbChange(DbChangeKind.ChannelRenamed, system.Name, dept, Describe(f),
                        $"Renamed in the database: \"{f.Name.Trim()}\" → \"{d.Name.Trim()}\".", f.Name, d.Name, target: f));
                if (!string.Equals(f.FuncTagId.Trim(), d.FuncTagId.Trim(), StringComparison.Ordinal) && d.FuncTagId.Trim().Length > 0)
                    changes.Add(new DbChange(DbChangeKind.ServiceTypeChanged, system.Name, dept, Describe(f),
                        $"Service type is \"{ServiceTypes.NameOf(d.FuncTagId.Trim())}\" in the database; yours is \"{ServiceTypes.NameOf(f.FuncTagId.Trim())}\".",
                        f.FuncTagId, d.FuncTagId, target: f));
            }
            else if (homeOf.TryGetValue(key, out var other) && !ReferenceEquals(other, db))
                changes.Add(new DbChange(DbChangeKind.ChannelMoved, system.Name, dept, Describe(f),
                    $"Still in the database, but now under the department \"{other.Name.Trim()}\".", target: f));
            else
                changes.Add(new DbChange(DbChangeKind.ChannelGone, system.Name, dept, Describe(f),
                    f is Talkgroup ? "This TGID is not in the database any more." : "This frequency is not in the database any more.", target: f));
        }
        foreach (var (d, _) in dbChannels.Where(x => !used.Contains(x.Channel) && !yours.Contains(x.Key)))
            changes.Add(new DbChange(DbChangeKind.ChannelNew, system.Name, dept, Describe(d),
                $"New in the database department \"{db.Name.Trim()}\"{(d.ServiceType.Length > 0 ? $" ({d.ServiceType})" : "")}.",
                newValue: d.Name, parent: fav, source: d));
    }

    // ------------------------------------------------------------------ sites

    private static HashSet<long> FrequenciesOf(Site s) => s.Frequencies.Select(f => f.FrequencyHz).Where(hz => hz > 0).ToHashSet();

    private static void CompareSites(TrunkSystem fav, TrunkSystem db, DbChangeOptions options, List<DbChange> changes)
    {
        var favSites = fav.Sites.ToList();
        var dbSites = db.Sites.ToList();
        var pairs = new Dictionary<Site, Site>(ReferenceEqualityComparer.Instance);
        var claimed = new HashSet<Site>(ReferenceEqualityComparer.Instance);
        void Pair(Site f, Site d) { pairs[f] = d; claimed.Add(d); }

        foreach (var f in favSites)
            if (HpdbId.ParseOrNull(f.MyId) is { } id && dbSites.FirstOrDefault(d => !claimed.Contains(d) && HpdbId.ParseOrNull(d.MyId) == id) is { } d)
                Pair(f, d);
        foreach (var f in favSites.Where(f => !pairs.ContainsKey(f)))
            if (dbSites.FirstOrDefault(d => !claimed.Contains(d) && SameName(d.Name, f.Name)) is { } d)
                Pair(f, d);
        foreach (var f in favSites.Where(f => !pairs.ContainsKey(f)))
        {
            var freqs = FrequenciesOf(f);
            if (freqs.Count == 0) continue;
            var best = dbSites.Where(d => !claimed.Contains(d)).Select(d => (Site: d, Shared: FrequenciesOf(d).Count(freqs.Contains)))
                .OrderByDescending(x => x.Shared).FirstOrDefault();
            if (best.Site is not null && best.Shared * 2 >= freqs.Count)
            {
                Pair(f, best.Site);
                changes.Add(new DbChange(DbChangeKind.SiteRenamed, fav.Name, "", f.Name.Trim(),
                    $"Site renamed in the database: \"{f.Name.Trim()}\" → \"{best.Site.Name.Trim()}\" ({best.Shared} of its {freqs.Count} frequencies match).",
                    f.Name, best.Site.Name, target: f));
            }
        }

        foreach (var f in favSites)
        {
            if (!pairs.TryGetValue(f, out var d))
            {
                changes.Add(new DbChange(DbChangeKind.SiteRemoved, fav.Name, "", f.Name.Trim(), "Site not in the database any more.", target: f));
                continue;
            }
            var mine = FrequenciesOf(f);
            var theirs = FrequenciesOf(d);
            foreach (var hz in mine.Where(hz => !theirs.Contains(hz)).Order())
                changes.Add(new DbChange(DbChangeKind.SiteFrequencyGone, fav.Name, f.Name.Trim(), $"{Mhz(hz)} MHz",
                    "This site frequency is not in the database any more.", target: f.Frequencies.First(x => x.FrequencyHz == hz)));
            foreach (var t in d.Frequencies.Where(x => x.FrequencyHz > 0 && !mine.Contains(x.FrequencyHz)).DistinctBy(x => x.FrequencyHz))
                changes.Add(new DbChange(DbChangeKind.SiteFrequencyNew, fav.Name, f.Name.Trim(), $"{Mhz(t.FrequencyHz)} MHz",
                    "New site frequency in the database.", parent: f, source: t));
        }

        // "Near" = the database site's tower is inside the coverage circle of a site you have.
        var anchors = favSites.Select(f => (Site: f, Circle: Circle(f))).Where(a => a.Circle is not null)
            .Select(a => (a.Site, a.Circle!.Value.Center, a.Circle!.Value.Range)).ToList();
        foreach (var d in dbSites.Where(d => !claimed.Contains(d)))
        {
            string where = "";
            if (options.NewSitesNearbyOnly && anchors.Count > 0)
            {
                if (Circle(d) is not { } c) continue;
                var near = anchors.Select(a => (a.Site, Miles: Geodesy.DistanceMiles(a.Center, c.Center), a.Range))
                    .Where(x => x.Miles <= x.Range).OrderBy(x => x.Miles).ToList();
                if (near.Count == 0) continue;
                where = $", {near[0].Miles:0} miles from your site \"{near[0].Site.Name.Trim()}\"";
            }
            var n = d.Frequencies.Count();
            changes.Add(new DbChange(DbChangeKind.SiteAdded, fav.Name, "", d.Name.Trim(),
                $"Database site your list doesn't have{where} ({n} frequenc{(n == 1 ? "y" : "ies")}).",
                newValue: d.Name, parent: fav, source: d));
        }
    }

    /// <summary>A site's coverage circle, or null when it has no location.</summary>
    private static (GeoPoint Center, double Range)? Circle(Site s)
    {
        if (!GeoPoint.TryParse(s.Latitude, s.Longitude, out var p) || p.IsUnset) return null;
        var range = double.TryParse(s.Range, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0 ? r : 0;
        return (p, range);
    }

    /// <summary>"154.4150", or "769.24375" when the channel needs the extra digits.</summary>
    private static string Mhz(long hz) => (hz / 1_000_000m).ToString("0.0000##", CultureInfo.InvariantCulture);

    private static bool SameName(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ applying

    /// <summary>
    /// Carries out the safe changes among <paramref name="changes"/> on <paramref name="list"/> (the
    /// list the report was made from): renames, new channels/talkgroups (copied from the database with
    /// <see cref="HpdbFavorites.CopyItem{T}"/>), new sites (placed before the first department, as
    /// Uniden files do) and new site frequencies. Rows that cannot be applied, or whose node is no
    /// longer in the list, are skipped. Returns how many were applied. Run it inside an
    /// <see cref="Editing.EditHistory"/> step so it can be undone.
    /// </summary>
    public static int Apply(FavoritesList list, IEnumerable<DbChange> changes)
    {
        var inList = new HashSet<HpdNode>(list.Systems.SelectMany(AllNodes), ReferenceEqualityComparer.Instance);
        var applied = 0;
        foreach (var c in changes)
        {
            if (!c.CanApply) continue;
            switch (c.Kind)
            {
                case DbChangeKind.ChannelRenamed or DbChangeKind.DepartmentRenamed or DbChangeKind.SiteRenamed
                    when c.Target is { } t && inList.Contains(t):
                    t.Name = c.NewValue;
                    applied++;
                    break;
                case DbChangeKind.ChannelNew when c.Parent is GroupNode g && inList.Contains(g) && c.Source is ChannelNode src:
                    g.Children.Add(HpdbFavorites.CopyItem(src));
                    applied++;
                    break;
                case DbChangeKind.SiteAdded when c.Parent is TrunkSystem ts && inList.Contains(ts) && c.Source is Site site:
                    var firstGroup = ts.Children.FindIndex(x => x is TalkgroupGroup);
                    var copy = HpdbFavorites.CopyItem(site);
                    if (firstGroup < 0) ts.Children.Add(copy); else ts.Children.Insert(firstGroup, copy);
                    applied++;
                    break;
                case DbChangeKind.SiteFrequencyNew when c.Parent is Site s && inList.Contains(s) && c.Source is SiteFrequency f:
                    var lastFreq = s.Children.FindLastIndex(x => x is SiteFrequency);
                    s.Children.Insert(lastFreq + 1, HpdbFavorites.CopyItem(f));
                    applied++;
                    break;
            }
        }
        return applied;
    }

    private static IEnumerable<HpdNode> AllNodes(HpdNode n) =>
        new[] { n }.Concat(n.Children.OfType<HpdNode>().SelectMany(AllNodes));
}
