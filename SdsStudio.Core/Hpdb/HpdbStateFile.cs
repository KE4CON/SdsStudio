using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Hpdb;

/// <summary>
/// One state's system file (HPDB/s_xxxxxx.hpd). It uses the same record grammar as a favorites list
/// ([Conventional]/[Trunk] → [C-Group]/[T-Group]/[Site] → [C-Freq]/[TGID]/[T-Freq], plus raw records
/// such as [AreaState], [AreaCounty], [Rectangle], [BandPlan_*], [FleetMap]), so it is parsed into the
/// same lossless <see cref="HpdNode"/> tree: no line is ever rebuilt, and <see cref="ToString"/>
/// reproduces the file exactly.
/// </summary>
public sealed class HpdbStateFile
{
    private readonly FavoritesList _tree;

    private HpdbStateFile(int stateId, string? path, HpdFile file)
    {
        StateId = stateId;
        Path = path;
        File = file;
        _tree = FavoritesList.FromHpdFile(file);
        Systems = _tree.Systems.Select(s => new HpdbSystem(s, stateId)).ToList();
    }

    /// <summary>The StateId this file was opened for.</summary>
    public int StateId { get; }
    public string? Path { get; }

    /// <summary>The file's records exactly as read.</summary>
    public HpdFile File { get; }

    public IReadOnlyList<HpdbSystem> Systems { get; }

    public string? TargetModel => File.TargetModel;
    public string? FormatVersion => File.FormatVersion;

    public static HpdbStateFile Load(string path, int stateId, CancellationToken cancellationToken = default) =>
        new(stateId, path, HpdStreamReader.Load(path, cancellationToken));

    public static HpdbStateFile Parse(string text, int stateId) =>
        new(stateId, null, HpdStreamReader.Read(new StringReader(text)));

    /// <summary>The file text rebuilt from the node tree (identical to the original for an unmodified file).</summary>
    public override string ToString() => _tree.ToString();

    public IEnumerable<HpdbMatch> FindNear(GeoPoint center, double radiusMiles)
    {
        foreach (var system in Systems)
            if (HpdbLocationMatcher.Match(system, center, radiusMiles) is { } match)
                yield return match;
    }

    /// <summary>
    /// Case-insensitive substring search. A system whose own name matches is returned whole (no
    /// items); otherwise the matching departments and sites are returned as the match's items.
    /// An empty/whitespace search returns nothing.
    /// </summary>
    public IEnumerable<HpdbMatch> SearchByName(string text)
    {
        var needle = text.Trim();
        if (needle.Length == 0) yield break;
        foreach (var system in Systems)
        {
            if (system.Name.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                yield return new HpdbMatch(system, Array.Empty<HpdNode>(), null);
                continue;
            }
            var items = system.Items.Where(n => n.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)).ToList();
            if (items.Count > 0) yield return new HpdbMatch(system, items, null);
        }
    }
}

/// <summary>A database system (a [Conventional] or [Trunk] node) with its coverage area.</summary>
public sealed class HpdbSystem
{
    public const string AreaStateKeyword = "AreaState";
    public const string AreaCountyKeyword = "AreaCounty";

    // [AreaState] MyId StateId / [AreaCounty] MyId CountyId — field indexes after the keyword.
    private const int AreaValueColumn = 1;

    internal HpdbSystem(SystemNode node, int stateFileId)
    {
        Node = node;
        StateFileId = stateFileId;
        // Area records are documented as system-level ("State/County of System"); collect them from the
        // whole subtree so a record placed after a department is still counted.
        var all = node.Flatten().ToList();
        StateIds = all.Where(r => r.Keyword == AreaStateKeyword)
            .Select(r => HpdbId.ValueOf(r.Get(AreaValueColumn), HpdbId.State)).OfType<int>().Distinct().ToList();
        CountyIds = all.Where(r => r.Keyword == AreaCountyKeyword)
            .Select(r => HpdbId.ValueOf(r.Get(AreaValueColumn), HpdbId.County)).OfType<int>().Distinct().ToList();
    }

    /// <summary>The system's node in the state file's lossless tree. Treat as read-only.</summary>
    public SystemNode Node { get; }

    /// <summary>The state file the system was read from.</summary>
    public int StateFileId { get; }

    public string Name => Node.Name;
    public bool IsTrunked => Node is TrunkSystem;
    public string SystemType => Node.SystemType;

    /// <summary>MyId: CountyId=/AgencyId= (conventional) or TrunkId= (trunked).</summary>
    public HpdbId? Id => HpdbId.ParseOrNull(Node.MyId);

    /// <summary>ParentId: StateId=.</summary>
    public HpdbId? ParentId => HpdbId.ParseOrNull(Node.ParentId);

    /// <summary>States named by the system's [AreaState] records.</summary>
    public IReadOnlyList<int> StateIds { get; }

    /// <summary>Counties named by the system's [AreaCounty] records.</summary>
    public IReadOnlyList<int> CountyIds { get; }

    /// <summary>Departments ([C-Group] / [T-Group]) in file order.</summary>
    public IEnumerable<GroupNode> Departments => Node.Children.OfType<GroupNode>();

    /// <summary>Trunked sites in file order (empty for conventional systems).</summary>
    public IEnumerable<Site> Sites => Node.Children.OfType<Site>();

    /// <summary>Every department and site, in file order.</summary>
    public IEnumerable<HpdNode> Items => Node.Children.OfType<HpdNode>().Where(n => n is GroupNode or Site);

    /// <summary>
    /// "[AreaCounty] CountyId=0" marks a statewide system (no real county has id 0). Seen on a real
    /// card 2026-10-18 on STARCOM21 and 98 other systems; the spec does not describe it.
    /// </summary>
    public const int StatewideCountyId = 0;

    public bool CoversCounty(int countyId) =>
        countyId != StatewideCountyId && CountyIds.Contains(countyId) || Id is { Kind: HpdbId.County } id && id.Value == countyId;

    /// <summary>
    /// Lists the state (ParentId or [AreaState]) and either has an "[AreaCounty] CountyId=0" record or
    /// no [AreaCounty] record at all.
    /// </summary>
    public bool IsStatewide(int stateId) =>
        (CountyIds.Count == 0 || CountyIds.Contains(StatewideCountyId)) && Id is not { Kind: HpdbId.County } &&
        (StateIds.Contains(stateId) || ParentId is { Kind: HpdbId.State } p && p.Value == stateId);

    public override string ToString() => $"{Node.Record.Keyword}: {Name}";
}

/// <summary>
/// A query hit. <see cref="Items"/> lists the departments/sites that matched; empty means the whole
/// system matched (state, county or system-name search). <see cref="DistanceMiles"/> is set by a
/// location search: the distance to the nearest matching item's center (0 when inside a rectangle).
/// </summary>
public sealed record HpdbMatch(HpdbSystem System, IReadOnlyList<HpdNode> Items, double? DistanceMiles)
{
    public bool IsWholeSystem => Items.Count == 0;

    /// <summary>A copy selection of exactly what matched.</summary>
    public HpdbSelection ToSelection() => new(System, IsWholeSystem ? null : Items);
}
