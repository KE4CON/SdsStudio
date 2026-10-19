using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Hpdb;

/// <summary>
/// What to copy from one database system: the whole system (<see cref="Items"/> null or empty), or
/// only the listed departments ([C-Group]/[T-Group]) and sites. Items must belong to the system.
/// </summary>
public sealed record HpdbSelection(HpdbSystem System, IReadOnlyList<HpdNode>? Items = null)
{
    public bool IsWholeSystem => Items is null || Items.Count == 0;
}

public sealed class HpdbCopyOptions
{
    /// <summary>
    /// When the target list already has a system with the same name (case-insensitive) and the same
    /// kind (conventional, or trunked with the same System Type), add the copied departments/sites to
    /// it instead of adding a second system. A department or site whose name already exists in that
    /// system is skipped (reported in <see cref="HpdbCopyResult.Skipped"/>), so copying the same thing
    /// twice does not duplicate it. System-level records (FleetMap, etc.) of the existing system are
    /// left as they are. Default off: every selection becomes a new system.
    /// </summary>
    public bool MergeIntoExistingSystem { get; init; }

    /// <summary>
    /// A trunked system cannot be scanned without a site, so when a trunked selection names
    /// departments but no sites, all of the system's sites are copied too. Default on.
    /// </summary>
    public bool IncludeAllSitesWhenNoneChosen { get; init; } = true;
}

public sealed record HpdbCopyResult(IReadOnlyList<SystemNode> AddedSystems, IReadOnlyList<SystemNode> MergedSystems, IReadOnlyList<string> Skipped);

/// <summary>
/// Copies database systems into a favorites list. Per the SDS File Specification v2.00:
///  - "The hpd file which is Favorites List doesn't need MyId/ParentId. just space" → the MyId and
///    ParentId columns of every node record are blanked, and an HPDB id in the first (MyId) column of
///    an attached record ([Rectangle], [BandPlan_Mot], [BandPlan_P25], [FleetMap], [AvoidTgids], …)
///    is blanked.
///  - [T-Freq]'s first column is "Reserve(MyId) … always TFreqId=0", so it is kept as written; only
///    its ParentId is blanked.
///  - "Favorites List doesn't need AreaState / AreaCounty sentence" → both are dropped.
///  - Everything else (Rectangle, BandPlan_*, FleetMap, T-Freq, unknown records) is copied verbatim
///    and in its original order. Lines are cloned and edited by column — never rebuilt.
/// The database itself is never modified.
/// </summary>
public static class HpdbFavorites
{
    private static readonly HashSet<string> NodeKeywords = new(StringComparer.Ordinal)
    {
        ConventionalSystem.Keyword, TrunkSystem.Keyword, Site.Keyword, ChannelGroup.Keyword,
        TalkgroupGroup.Keyword, ConventionalChannel.Keyword, Talkgroup.Keyword,
    };

    private static readonly HashSet<string> DroppedKeywords = new(StringComparer.Ordinal)
    {
        HpdbSystem.AreaStateKeyword, HpdbSystem.AreaCountyKeyword,
    };

    private const int MyIdColumn = 0, ParentIdColumn = 1;

    public static HpdbCopyResult CopyToFavorites(FavoritesList target, IEnumerable<HpdbSelection> selection, HpdbCopyOptions? options = null)
    {
        options ??= new HpdbCopyOptions();
        var added = new List<SystemNode>();
        var merged = new List<SystemNode>();
        var skipped = new List<string>();

        foreach (var sel in selection)
        {
            var copy = BuildCopy(sel, options);
            var existing = options.MergeIntoExistingSystem ? FindSameSystem(target, copy) : null;
            if (existing is null)
            {
                target.Items.Add(copy);
                added.Add(copy);
                continue;
            }
            MergeInto(existing, copy, skipped);
            if (!merged.Contains(existing)) merged.Add(existing);
        }
        return new HpdbCopyResult(added, merged, skipped);
    }

    public static HpdbCopyResult CopyToFavorites(FavoritesList target, HpdbSelection selection, HpdbCopyOptions? options = null) =>
        CopyToFavorites(target, new[] { selection }, options);

    /// <summary>A detached, cleaned favorites-format copy of the selection.</summary>
    public static SystemNode BuildCopy(HpdbSelection selection, HpdbCopyOptions? options = null)
    {
        options ??= new HpdbCopyOptions();
        var system = selection.System.Node;
        HashSet<HpdNode>? chosen = null;
        if (!selection.IsWholeSystem)
        {
            chosen = new HashSet<HpdNode>(ReferenceEqualityComparer.Instance);
            foreach (var item in selection.Items!)
            {
                if (item is not (GroupNode or Site) || !system.Children.Contains(item))
                    throw new ArgumentException($"'{item.Name}' is not a department or site of system '{system.Name}'.", nameof(selection));
                chosen.Add(item);
            }
            if (system is TrunkSystem && options.IncludeAllSitesWhenNoneChosen && !chosen.Any(n => n is Site))
                foreach (var s in system.Children.OfType<Site>()) chosen.Add(s);
        }

        var records = new List<HpdRecord> { Clean(system.Record) };
        foreach (var child in system.Children)
        {
            switch (child)
            {
                case HpdRecord raw:
                    if (!DroppedKeywords.Contains(raw.Keyword)) records.Add(Clean(raw));
                    break;
                case HpdNode node when chosen is null || chosen.Contains(node):
                    records.AddRange(node.Flatten().Where(r => !DroppedKeywords.Contains(r.Keyword)).Select(Clean));
                    break;
            }
        }

        // Re-parse the cleaned lines with the favorites parser so the copy gets the same typed tree.
        var file = new HpdFile();
        file.Records.AddRange(records);
        return FavoritesList.FromHpdFile(file).Systems.Single();
    }

    /// <summary>
    /// A detached, cleaned favorites-format copy of one database item — a site (with its T-Freqs and
    /// band plan), a department, a channel or a talkgroup — with the same cleaning rules as
    /// <see cref="BuildCopy"/> (ids blanked, AreaState/AreaCounty dropped). Used by the "what changed
    /// in the database" report to add a new talkgroup or site to an existing favorites system.
    /// </summary>
    public static T CopyItem<T>(T item) where T : HpdNode
    {
        var copy = Editing.NodeCloner.Clone(item);
        DropAreaRecords(copy);
        foreach (var r in copy.Flatten()) CleanInPlace(r);
        return copy;
    }

    private static void DropAreaRecords(HpdNode node)
    {
        node.Children.RemoveAll(c => c is HpdRecord r && DroppedKeywords.Contains(r.Keyword));
        foreach (var child in node.Children.OfType<HpdNode>()) DropAreaRecords(child);
    }

    private static HpdRecord Clean(HpdRecord source)
    {
        var r = source.Clone();
        CleanInPlace(r);
        return r;
    }

    private static void CleanInPlace(HpdRecord r)
    {
        if (r.Keyword == SiteFrequency.Keyword)
        {
            // "Reserve(MyId) is always TFreqId=0" — kept; ParentId (the HPDB SiteId) is not needed.
            if (r.Fields.Count > ParentIdColumn) r.Set(ParentIdColumn, string.Empty);
        }
        else if (NodeKeywords.Contains(r.Keyword))
        {
            if (r.Fields.Count > MyIdColumn) r.Set(MyIdColumn, string.Empty);
            if (r.Fields.Count > ParentIdColumn) r.Set(ParentIdColumn, string.Empty);
        }
        else if (HpdbId.LooksLikeId(r.Get(MyIdColumn)))
        {
            r.Set(MyIdColumn, string.Empty);
        }
    }

    private static SystemNode? FindSameSystem(FavoritesList target, SystemNode copy) =>
        target.Systems.FirstOrDefault(s =>
            s.GetType() == copy.GetType() &&
            string.Equals(s.Name, copy.Name, StringComparison.OrdinalIgnoreCase) &&
            (copy is not TrunkSystem || string.Equals(s.SystemType, copy.SystemType, StringComparison.OrdinalIgnoreCase)));

    private static void MergeInto(SystemNode existing, SystemNode copy, List<string> skipped)
    {
        foreach (var item in copy.Children.OfType<HpdNode>().Where(n => n is GroupNode or Site))
        {
            var kind = item is Site ? "Site" : "Department";
            if (existing.Children.OfType<HpdNode>().Any(n => n.GetType() == item.GetType() &&
                    string.Equals(n.Name, item.Name, StringComparison.OrdinalIgnoreCase)))
            {
                skipped.Add($"{existing.Name} / {kind} '{item.Name}' already in the list");
                continue;
            }
            if (item is Site)
            {
                // Sites conventionally precede T-Groups in Uniden files (same rule as TrunkSystem.AddSite).
                var firstGroup = existing.Children.FindIndex(c => c is TalkgroupGroup);
                if (firstGroup < 0) existing.Children.Add(item); else existing.Children.Insert(firstGroup, item);
            }
            else existing.Children.Add(item);
        }
    }
}
