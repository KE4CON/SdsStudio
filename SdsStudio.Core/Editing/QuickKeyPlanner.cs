using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;

namespace SdsStudio.Core.Editing;

/// <summary>
/// The three quick-key spaces of the SDS File Specification v2.00:
///   FavoritesList — [F-List] "Quick key" (f_list.cfg), one per list; on/off status in
///                   profile.cfg [QuickKeys] F-Qkey_00..99.
///   System        — [Conventional]/[Trunk] "Quick Key" within one favorites list; on/off status
///                   in that list's [F-List] S-Qkey_00..99.
///   Department    — [C-Group]/[T-Group] "Quick Key" within one system; on/off status in the
///                   system's [DQKs_Status] D-Qkey_00..99 ("Favorites List Quick Status").
/// The scopes match the remote-command spec's FQK / SQK,[FAV_QK] / DQK,[FAV_QK],[SYS_QK].
/// All keys are "Off/0-99".
///
/// [Site] also has a "Quick Key" column (Off/0-99). The file spec does not say which space it
/// lives in; it is planned here alongside the system's departments (the DQK space, which is
/// the only per-system key space the spec defines) — unverified on hardware.
/// </summary>
public enum QuickKeyScope { FavoritesList, System, Department }

/// <summary>Something that holds a quick key: a list entry, system, department or site.</summary>
public sealed record QuickKeyUser(string Name, string Kind, object Item, string RawValue);

public sealed record QuickKeySlot(int Key, IReadOnlyList<QuickKeyUser> Users, bool? Enabled)
{
    public bool IsFree => Users.Count == 0;
    public bool IsConflict => Users.Count > 1;
}

public sealed record QuickKeyConflict(int Key, IReadOnlyList<QuickKeyUser> Users)
{
    public string Message => $"Quick key {Key} is used by {Users.Count} items: {string.Join(", ", Users.Select(u => $"'{u.Name}'"))}.";
}

/// <summary>A 0–99 grid of one quick-key scope.</summary>
public sealed class QuickKeyPlan
{
    internal QuickKeyPlan(QuickKeyScope scope, string scopeName, IReadOnlyList<QuickKeyUser> users, Func<int, bool?> enabled)
    {
        Scope = scope;
        ScopeName = scopeName;
        var byKey = new List<QuickKeyUser>[SpecValues.QuickKeyCount];
        var unassigned = new List<QuickKeyUser>();
        var invalid = new List<QuickKeyUser>();
        foreach (var u in users)
        {
            if (!SpecValues.TryParseKey(u.RawValue, SpecValues.QuickKeyMax, out var key)) invalid.Add(u);
            else if (key is null) unassigned.Add(u);
            else (byKey[key.Value] ??= new()).Add(u);
        }
        Slots = Enumerable.Range(0, SpecValues.QuickKeyCount)
            .Select(k => new QuickKeySlot(k, (IReadOnlyList<QuickKeyUser>?)byKey[k] ?? Array.Empty<QuickKeyUser>(), enabled(k)))
            .ToList();
        Conflicts = Slots.Where(s => s.IsConflict).Select(s => new QuickKeyConflict(s.Key, s.Users)).ToList();
        Unassigned = unassigned;
        Invalid = invalid;
    }

    public QuickKeyScope Scope { get; }
    /// <summary>e.g. "Favorites lists", "Systems in My Local", "Departments in Sample P25".</summary>
    public string ScopeName { get; }
    /// <summary>Exactly 100 slots, keys 0..99.</summary>
    public IReadOnlyList<QuickKeySlot> Slots { get; }
    public IReadOnlyList<QuickKeyConflict> Conflicts { get; }
    /// <summary>Items whose key is Off (or blank).</summary>
    public IReadOnlyList<QuickKeyUser> Unassigned { get; }
    /// <summary>Items whose key column holds something other than Off/0-99.</summary>
    public IReadOnlyList<QuickKeyUser> Invalid { get; }

    public bool HasConflicts => Conflicts.Count > 0;

    /// <summary>The lowest unused key, or null when all 100 are taken.</summary>
    public int? NextFreeKey => NextFree(SpecValues.QuickKeyMin);

    /// <summary>The lowest unused key at or above <paramref name="from"/>, or null.</summary>
    public int? NextFree(int from)
    {
        for (var k = Math.Max(from, SpecValues.QuickKeyMin); k <= SpecValues.QuickKeyMax; k++)
            if (Slots[k].IsFree) return k;
        return null;
    }

    public IReadOnlyList<QuickKeyUser> UsersOf(int key) =>
        key is >= SpecValues.QuickKeyMin and <= SpecValues.QuickKeyMax ? Slots[key].Users : Array.Empty<QuickKeyUser>();
}

public static class QuickKeyPlanner
{
    /// <summary>profile.cfg [QuickKeys] keyword (F-Qkey_00..99, no MyId column).</summary>
    public const string ProfileQuickKeysKeyword = "QuickKeys";
    /// <summary>[DQKs_Status] keyword (MyId, then D-Qkey_00..99).</summary>
    public const string DepartmentStatusKeyword = "DQKs_Status";

    // [F-List] field index of S-Qkey_00: UserName, Filename, LocationControl, Monitor, Quick key,
    // NumberTag, Startup key 0..9 → 6 + 10 = 16.
    private const int FListSystemKeyStatusStart = 16;
    // [DQKs_Status] field index of D-Qkey_00 (after MyId).
    private const int DqkStatusStart = 1;
    // profile.cfg [QuickKeys] field index of F-Qkey_00.
    private const int FQkeyStatusStart = 0;

    /// <summary>Favorites-list quick keys across f_list.cfg. Pass profile.cfg for the on/off status.</summary>
    public static QuickKeyPlan ForFavoritesLists(FavoritesIndex index, ProfileConfig? profile = null)
    {
        var users = index.Entries.Select(e => new QuickKeyUser(e.UserName, "favorites list", e, e.QuickKey)).ToList();
        var status = profile?.File.Find(ProfileQuickKeysKeyword);
        return new QuickKeyPlan(QuickKeyScope.FavoritesList, "Favorites lists", users, k => StatusAt(status, FQkeyStatusStart + k));
    }

    /// <summary>System quick keys within one list. Pass the list's f_list.cfg entry for the on/off status.</summary>
    public static QuickKeyPlan ForSystems(FavoritesList list, FavoritesListEntry? entry = null)
    {
        var users = list.Systems.Select(s => new QuickKeyUser(s.Name, NodeTree.KindName(s), s, s.QuickKey)).ToList();
        var name = entry is null ? "Systems" : $"Systems in {entry.UserName}";
        return new QuickKeyPlan(QuickKeyScope.System, name, users, k => StatusAt(entry?.Record, FListSystemKeyStatusStart + k));
    }

    /// <summary>Department (and site) quick keys within one system.</summary>
    public static QuickKeyPlan ForDepartments(SystemNode system)
    {
        var users = system.Children.OfType<HpdNode>()
            .Where(n => n is GroupNode or Site)
            .Select(n => new QuickKeyUser(n.Name, NodeTree.KindName(n), n, n is Site s ? s.QuickKey : ((GroupNode)n).QuickKey))
            .ToList();
        var status = DepartmentStatus(system);
        return new QuickKeyPlan(QuickKeyScope.Department, $"Departments in {system.Name}", users, k => StatusAt(status, DqkStatusStart + k));
    }

    /// <summary>Reads an item's quick-key column (raw text), or null for unsupported items.</summary>
    public static string? GetKey(object item) => item switch
    {
        FavoritesListEntry e => e.QuickKey,
        SystemNode s => s.QuickKey,
        GroupNode g => g.QuickKey,
        Site s => s.QuickKey,
        _ => null,
    };

    /// <summary>
    /// Sets an item's quick key (null = Off). Only that one column is written. Assigning a key
    /// already in use is allowed (the planner then reports the conflict) — check
    /// <see cref="QuickKeyPlan.UsersOf"/> first to prevent it.
    /// </summary>
    public static EditOutcome Assign(object item, int? key)
    {
        if (key is { } k && (k < SpecValues.QuickKeyMin || k > SpecValues.QuickKeyMax))
            return EditOutcome.Fail($"Quick key {k} is out of range; use Off or {SpecValues.QuickKeyMin}-{SpecValues.QuickKeyMax}.");
        var value = key?.ToString() ?? SpecValues.Off;
        string name;
        switch (item)
        {
            case FavoritesListEntry e: e.QuickKey = value; name = e.UserName; break;
            case SystemNode s: s.QuickKey = value; name = s.Name; break;
            case GroupNode g: g.QuickKey = value; name = g.Name; break;
            case Site s: s.QuickKey = value; name = s.Name; break;
            default: return EditOutcome.Fail("Only favorites lists, systems, departments and sites have quick keys.");
        }
        return EditOutcome.Ok(key is null ? $"Quick key of '{name}' turned off." : $"'{name}' assigned quick key {value}.");
    }

    /// <summary>Assigns the plan's lowest free key to <paramref name="item"/>.</summary>
    public static EditOutcome AssignNextFree(QuickKeyPlan plan, object item)
    {
        var free = plan.NextFreeKey;
        return free is null ? EditOutcome.Fail($"All 100 quick keys are in use in {plan.ScopeName}.") : Assign(item, free);
    }

    /// <summary>Sets S-Qkey_xx of a list's [F-List] entry (whether that system quick key is on).</summary>
    public static EditOutcome SetSystemKeyEnabled(FavoritesListEntry entry, int key, bool enabled) =>
        SetStatus(entry.Record, FListSystemKeyStatusStart, key, enabled, "system");

    /// <summary>Sets D-Qkey_xx of a system's [DQKs_Status]. Fails (and adds nothing) when the system has no such line.</summary>
    public static EditOutcome SetDepartmentKeyEnabled(SystemNode system, int key, bool enabled) =>
        DepartmentStatus(system) is { } r
            ? SetStatus(r, DqkStatusStart, key, enabled, "department")
            : EditOutcome.Fail($"'{system.Name}' has no {DepartmentStatusKeyword} line, so department quick-key status can't be set.");

    /// <summary>Sets F-Qkey_xx of profile.cfg [QuickKeys]. Fails when the profile has no such line.</summary>
    public static EditOutcome SetListKeyEnabled(ProfileConfig profile, int key, bool enabled) =>
        profile.File.Find(ProfileQuickKeysKeyword) is { } r
            ? SetStatus(r, FQkeyStatusStart, key, enabled, "favorites list")
            : EditOutcome.Fail($"profile.cfg has no {ProfileQuickKeysKeyword} line, so list quick-key status can't be set.");

    private static HpdRecord? DepartmentStatus(SystemNode system) =>
        system.RawChildren.FirstOrDefault(r => r.Keyword == DepartmentStatusKeyword);

    private static bool? StatusAt(HpdRecord? record, int index)
    {
        if (record is null || index >= record.Fields.Count) return null;
        var v = record.Fields[index];
        if (v.Equals(SpecValues.On, StringComparison.OrdinalIgnoreCase)) return true;
        if (v.Equals(SpecValues.Off, StringComparison.OrdinalIgnoreCase)) return false;
        return null;
    }

    private static EditOutcome SetStatus(HpdRecord record, int start, int key, bool enabled, string kind)
    {
        if (key < SpecValues.QuickKeyMin || key > SpecValues.QuickKeyMax)
            return EditOutcome.Fail($"Quick key {key} is out of range ({SpecValues.QuickKeyMin}-{SpecValues.QuickKeyMax}).");
        record.Set(start + key, enabled ? SpecValues.On : SpecValues.Off);
        return EditOutcome.Ok($"{char.ToUpperInvariant(kind[0])}{kind[1..]} quick key {key} turned {(enabled ? "on" : "off")}.");
    }
}
