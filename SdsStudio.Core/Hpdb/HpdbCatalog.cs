using System.Collections.Concurrent;
using System.Globalization;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Hpdb;

/// <summary>[StateInfo] in hpdb.cfg: StateId, CountryId, NameTag, ShortName ("AL", "TX", ...).</summary>
public sealed record HpdbState(int Id, int? CountryId, string Name, string ShortName)
{
    public override string ToString() => ShortName.Length > 0 ? $"{Name} ({ShortName})" : Name;
}

/// <summary>[CountyInfo] in hpdb.cfg: CountyId, StateId, NameTag.</summary>
public sealed record HpdbCounty(int Id, int StateId, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// The card's HomePatrol database (BCDx36HP/HPDB): hpdb.cfg (state and county lists, database
/// date, Locate-Me data) plus one s_xxxxxx.hpd per state. hpdb.cfg is read when the catalog is
/// opened; a state's system file is read only when it is first asked for, then cached.
///
/// Read-only. SDS Studio never writes into the HPDB folder.
/// </summary>
public sealed class HpdbCatalog
{
    public const string ConfigFileName = "hpdb.cfg";

    /// <summary>
    /// StateId 0 is "_MultipleStates": s_000000.hpd holds every system that covers more than one
    /// state (STARCOM21, for example, lists Illinois and Missouri in [AreaState]). Seen on a real
    /// card 2026-10-18; the spec does not describe it. Each search for a state also searches this file,
    /// keeping only systems whose [AreaState] names that state.
    /// </summary>
    public const int MultipleStatesId = 0;

    // hpdb.cfg keywords (File Specification v2.00, sheet "HPDB.config").
    public const string DateModifiedKeyword = "DateModified";
    public const string StateInfoKeyword = "StateInfo";
    public const string CountyInfoKeyword = "CountyInfo";
    /// <summary>
    /// The spec's CountyInfo section heading says "CountyInfo" but its Format line shows the command
    /// word as "County". A real SDS200 card (2026-10-18) uses "CountyInfo"; "County" is still accepted.
    /// </summary>
    public const string CountyInfoAltKeyword = "County";
    public const string LocateMeKeyword = "LM";
    public const string LocateMeFrequencyKeyword = "LM_Frequency";

    /// <summary>Basic rules: time stamps are "MM/DD/YYYY hh:mm:ss".</summary>
    public const string TimeStampFormat = "MM/dd/yyyy HH:mm:ss";

    // One shared load per state. The load itself is NOT tied to any caller's CancellationToken: two
    // searches can ask for the same state at once, and cancelling the first must not fail the second
    // (bug found 2026-10-18 — a cancelled county auto-search poisoned the Search button's query).
    // Each caller waits with its own token instead.
    private readonly ConcurrentDictionary<int, Lazy<Task<HpdbStateFile?>>> _stateFiles = new();
    private readonly Dictionary<int, HpdbState> _statesById;
    private readonly Dictionary<int, HpdbCounty> _countiesById;

    private HpdbCatalog(string folder, HpdFile config, List<HpdbState> states, List<HpdbCounty> counties, List<HpdRecord> locateMe)
    {
        Folder = folder;
        Config = config;
        States = states;
        Counties = counties;
        LocateMeRecords = locateMe;
        _statesById = states.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
        _countiesById = counties.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());
        DateModifiedText = config.Find(DateModifiedKeyword)?.Get(0);
    }

    /// <summary>The HPDB folder.</summary>
    public string Folder { get; }

    /// <summary>hpdb.cfg as read (lossless).</summary>
    public HpdFile Config { get; }

    public IReadOnlyList<HpdbState> States { get; }
    public IReadOnlyList<HpdbCounty> Counties { get; }

    /// <summary>
    /// The [LM] and [LM_Frequency] records (Auto Locate / Locate-Me data), kept raw. The spec's
    /// LM_Frequency layout is garbled (it names both "Reserve" and "LmSystemType" for one column), so
    /// these are not given typed properties.
    /// </summary>
    public IReadOnlyList<HpdRecord> LocateMeRecords { get; }

    /// <summary>The [DateModified] time stamp exactly as written ("HPDB Version (the generation time stamp)").</summary>
    public string? DateModifiedText { get; }

    /// <summary>The database date, or null when absent or not in the spec's "MM/DD/YYYY hh:mm:ss" form.</summary>
    public DateTime? DateModified =>
        DateTime.TryParseExact(DateModifiedText, TimeStampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    public IEnumerable<int> StateIds => States.Select(s => s.Id);

    public HpdbState? GetState(int stateId) => _statesById.GetValueOrDefault(stateId);
    public HpdbCounty? GetCounty(int countyId) => _countiesById.GetValueOrDefault(countyId);

    /// <summary>The first state whose name or two-letter short name matches (case-insensitive), or null.</summary>
    public HpdbState? FindState(string nameOrShortName) => States.FirstOrDefault(s =>
        string.Equals(s.ShortName, nameOrShortName.Trim(), StringComparison.OrdinalIgnoreCase) ||
        string.Equals(s.Name, nameOrShortName.Trim(), StringComparison.OrdinalIgnoreCase));

    public IEnumerable<HpdbCounty> CountiesIn(int stateId) => Counties.Where(c => c.StateId == stateId);

    public static bool Exists(string folder) => File.Exists(Path.Combine(folder, ConfigFileName));

    public static HpdbCatalog Load(string folder, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(folder, ConfigFileName);
        if (!File.Exists(path)) throw new FileNotFoundException($"No {ConfigFileName} in '{folder}' — this card has no HomePatrol database.", path);
        var config = HpdStreamReader.Load(path, cancellationToken);

        var states = new List<HpdbState>();
        var counties = new List<HpdbCounty>();
        var locateMe = new List<HpdRecord>();
        foreach (var r in config.Records)
        {
            switch (r.Keyword)
            {
                case StateInfoKeyword:
                    if (HpdbId.ValueOf(r.Get(0), HpdbId.State) is int sid)
                        states.Add(new HpdbState(sid, HpdbId.ValueOf(r.Get(1), HpdbId.Country), r.Get(2), r.Get(3)));
                    break;
                case CountyInfoKeyword or CountyInfoAltKeyword:
                    if (HpdbId.ValueOf(r.Get(0), HpdbId.County) is int cid && HpdbId.ValueOf(r.Get(1), HpdbId.State) is int csid)
                        counties.Add(new HpdbCounty(cid, csid, r.Get(2)));
                    break;
                case LocateMeKeyword or LocateMeFrequencyKeyword:
                    locateMe.Add(r);
                    break;
            }
        }
        return new HpdbCatalog(folder, config, states, counties, locateMe);
    }

    public static Task<HpdbCatalog> LoadAsync(string folder, CancellationToken cancellationToken = default) =>
        Task.Run(() => Load(folder, cancellationToken), cancellationToken);

    /// <summary>
    /// The system file for a state: the six digits in s_xxxxxx.hpd are the state's StateId,
    /// zero-padded. The spec is silent on the mapping; confirmed on a real SDS200 card 2026-10-18
    /// (s_000017.hpd holds the StateId=17 Illinois systems).
    /// </summary>
    public static string StateFileName(int stateId) => string.Create(CultureInfo.InvariantCulture, $"s_{stateId:000000}.hpd");

    /// <summary>The avoid file for a state (s_xxxxxx.avd — the spec's directory listing; its format sheet is titled "*.avoid").</summary>
    public static string AvoidFileName(int stateId) => string.Create(CultureInfo.InvariantCulture, $"s_{stateId:000000}.avd");

    public string StateFilePath(int stateId) => Path.Combine(Folder, StateFileName(stateId));

    public bool HasStateFile(int stateId) => File.Exists(StateFilePath(stateId));

    /// <summary>True once a state's file has been read into memory.</summary>
    public bool IsLoaded(int stateId) => _stateFiles.TryGetValue(stateId, out var l) && l.IsValueCreated && l.Value.IsCompletedSuccessfully;

    /// <summary>
    /// The state's systems, reading s_xxxxxx.hpd on first use (thread-safe; read once). Returns null
    /// when the card has no file for that state.
    /// </summary>
    public HpdbStateFile? LoadState(int stateId, CancellationToken cancellationToken = default)
    {
        // A caller that is already cancelled always gets its cancellation, even when the shared load has
        // already finished (WaitAsync on a completed task would return the result instead — a test flake).
        cancellationToken.ThrowIfCancellationRequested();
        var lazy = SharedLoad(stateId);
        try
        {
            return lazy.Value.WaitAsync(cancellationToken).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // this caller gave up; the shared load carries on for anyone else waiting
        }
        catch
        {
            // Do not cache a failed read; the next call retries.
            _stateFiles.TryRemove(new KeyValuePair<int, Lazy<Task<HpdbStateFile?>>>(stateId, lazy));
            throw;
        }
    }

    private Lazy<Task<HpdbStateFile?>> SharedLoad(int stateId) =>
        _stateFiles.GetOrAdd(stateId, id => new Lazy<Task<HpdbStateFile?>>(
            () => Task.Run(() => HasStateFile(id) ? HpdbStateFile.Load(StateFilePath(id), id, CancellationToken.None) : null),
            LazyThreadSafetyMode.ExecutionAndPublication));

    public async Task<HpdbStateFile?> LoadStateAsync(int stateId, CancellationToken cancellationToken = default)
    {
        // A caller that is already cancelled always gets its cancellation, even when the shared load has
        // already finished (WaitAsync on a completed task would return the result instead — a test flake).
        cancellationToken.ThrowIfCancellationRequested();
        var lazy = SharedLoad(stateId);
        try { return await lazy.Value.WaitAsync(cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch
        {
            _stateFiles.TryRemove(new KeyValuePair<int, Lazy<Task<HpdbStateFile?>>>(stateId, lazy));
            throw;
        }
    }

    /// <summary>Drops a cached state file to free memory; it is re-read on next use.</summary>
    public void Unload(int stateId) => _stateFiles.TryRemove(stateId, out _);

    /// <summary>The state's avoid list, or an empty list when the card has no .avd file for it.</summary>
    public HpdbAvoidList LoadAvoids(int stateId, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(Folder, AvoidFileName(stateId));
        return File.Exists(path) ? HpdbAvoidList.Load(path, cancellationToken) : HpdbAvoidList.Empty;
    }

    // ---- Queries -------------------------------------------------------------------------------

    /// <summary>
    /// Every system in the state's file (no filtering by ParentId/[AreaState]), plus every system in
    /// the multiple-states file s_000000.hpd whose [AreaState] names this state (see
    /// <see cref="MultipleStatesId"/>; STARCOM21 lives there).
    /// </summary>
    public IReadOnlyList<HpdbSystem> SystemsInState(int stateId, CancellationToken cancellationToken = default)
    {
        var own = LoadState(stateId, cancellationToken)?.Systems ?? (IReadOnlyList<HpdbSystem>)Array.Empty<HpdbSystem>();
        if (stateId == MultipleStatesId || LoadState(MultipleStatesId, cancellationToken) is not { } multi) return own;
        return own.Concat(multi.Systems.Where(s => s.StateIds.Contains(stateId))).ToList();
    }

    /// <summary>States a user can pick: every StateInfo except the internal "_MultipleStates" entry.</summary>
    public IEnumerable<HpdbState> SelectableStates => States.Where(s => s.Id != MultipleStatesId && !s.Name.StartsWith('_'));

    /// <summary>
    /// Systems that cover a county: an [AreaCounty] record naming it, or a county-level conventional
    /// system whose MyId is that CountyId. The county's own state file is searched, plus the
    /// multiple-states file (see <see cref="MultipleStatesId"/>).
    /// With <paramref name="includeStatewide"/>, systems that list the county's state in [AreaState]
    /// (or have it as ParentId) but carry no [AreaCounty] at all are added as well — an inference the
    /// spec does not state.
    /// </summary>
    public IReadOnlyList<HpdbSystem> SystemsInCounty(int countyId, bool includeStatewide = false, CancellationToken cancellationToken = default)
    {
        var county = GetCounty(countyId);
        if (county is null) return Array.Empty<HpdbSystem>();
        return SystemsInState(county.StateId, cancellationToken)
            .Where(s => s.CoversCounty(countyId) || (includeStatewide && s.IsStatewide(county.StateId)))
            .ToList();
    }

    /// <summary>
    /// Systems with at least one department or site whose coverage overlaps a circle of
    /// <paramref name="radiusMiles"/> around <paramref name="center"/>, searching the given states'
    /// files (each loaded on demand). See <see cref="HpdbLocationMatcher"/> for the rules. Results are
    /// nearest first.
    /// </summary>
    public IReadOnlyList<HpdbMatch> FindNear(GeoPoint center, double radiusMiles, IEnumerable<int> stateIds, CancellationToken cancellationToken = default)
    {
        var results = new List<HpdbMatch>();
        var ids = stateIds.Distinct().ToList();
        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (LoadState(id, cancellationToken) is { } file)
                results.AddRange(file.FindNear(center, radiusMiles));
        }
        if (!ids.Contains(MultipleStatesId) && ids.Count > 0 && LoadState(MultipleStatesId, cancellationToken) is { } multi)
        {
            var file = multi;
            results.AddRange(file.FindNear(center, radiusMiles).Where(m => m.System.StateIds.Any(ids.Contains)));
        }
        return results.OrderBy(m => m.DistanceMiles ?? double.MaxValue).ThenBy(m => m.System.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Case-insensitive substring search of system, department and site names in the given states.</summary>
    public IReadOnlyList<HpdbMatch> SearchByName(string text, IEnumerable<int> stateIds, CancellationToken cancellationToken = default)
    {
        var results = new List<HpdbMatch>();
        var ids = stateIds.Distinct().ToList();
        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (LoadState(id, cancellationToken) is { } file)
                results.AddRange(file.SearchByName(text));
        }
        if (!ids.Contains(MultipleStatesId) && ids.Count > 0 && LoadState(MultipleStatesId, cancellationToken) is { } multi)
        {
            var file = multi;
            results.AddRange(file.SearchByName(text).Where(m => m.System.StateIds.Any(ids.Contains)));
        }
        return results;
    }
}
