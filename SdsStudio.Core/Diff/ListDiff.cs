using SdsStudio.Core.Favorites;

namespace SdsStudio.Core.Diff;

public enum ChangeKind { Added, Removed, Changed }

public sealed record ListChange(ChangeKind Kind, string Path, string Detail)
{
    public override string ToString() => Kind switch
    {
        ChangeKind.Added => $"+ {Path}  {Detail}",
        ChangeKind.Removed => $"- {Path}  {Detail}",
        _ => $"~ {Path}  {Detail}",
    };
}

/// <summary>
/// Human-readable comparison of two favorites lists (e.g. your card before and after a
/// Sentinel update, or two versions in git).
/// Items are matched by System / Department / Name.
/// </summary>
public static class ListDiff
{
    public static IReadOnlyList<ListChange> Compare(FavoritesList before, FavoritesList after)
    {
        var a = Index(before);
        var b = Index(after);
        var changes = new List<ListChange>();

        foreach (var (key, node) in a.Where(kv => !b.ContainsKey(kv.Key)))
            changes.Add(new(ChangeKind.Removed, key, Describe(node)));
        foreach (var (key, node) in b.Where(kv => !a.ContainsKey(kv.Key)))
            changes.Add(new(ChangeKind.Added, key, Describe(node)));
        foreach (var (key, oldNode) in a.Where(kv => b.ContainsKey(kv.Key)))
        {
            var newNode = b[key];
            var cols = Math.Max(oldNode.Record.Fields.Count, newNode.Record.Fields.Count);
            var diffs = new List<string>();
            for (int i = 0; i < cols; i++)
            {
                var o = oldNode.Record.Get(i);
                var n = newNode.Record.Get(i);
                if (o != n) diffs.Add($"{ColumnName(oldNode, i)}: '{o}' → '{n}'");
            }
            if (diffs.Count > 0) changes.Add(new(ChangeKind.Changed, key, string.Join("; ", diffs)));
        }
        return changes.OrderBy(c => c.Path, StringComparer.Ordinal).ToList();
    }

    private static Dictionary<string, HpdNode> Index(FavoritesList list)
    {
        var map = new Dictionary<string, HpdNode>();
        void Put(string key, HpdNode n)
        {
            var k = key; int dup = 2;
            while (map.ContainsKey(k)) k = $"{key} #{dup++}";
            map[k] = n;
        }
        foreach (var s in list.Systems)
        {
            Put(s.Name, s);
            foreach (var child in s.Children.OfType<HpdNode>())
            {
                var prefix = child is Site ? "site " : "";
                Put($"{s.Name} / {prefix}{child.Name}", child);
                foreach (var leaf in child.Children.OfType<HpdNode>().Where(l => l is not SiteFrequency))
                    Put($"{s.Name} / {child.Name} / {leaf.Name}", leaf);
            }
        }
        return map;
    }

    private static string Describe(HpdNode n) => n switch
    {
        ConventionalChannel c => $"{c.FrequencyMHz} {c.Modulation} {c.AudioOption}".Trim(),
        Talkgroup t => $"TGID {t.Tgid}",
        Site s => $"{s.Frequencies.Count()} freqs",
        SystemNode s => s.SystemType,
        _ => n.Record.Keyword,
    };

    private static string ColumnName(HpdNode n, int i) => (n, i) switch
    {
        (_, 2) => "Name",
        (_, 3) => "Avoid",
        (ConventionalChannel, 4) => "Frequency",
        (ConventionalChannel, 5) => "Modulation",
        (ConventionalChannel, 6) => "Tone",
        (ConventionalChannel, 7) => "ServiceType",
        (ConventionalChannel, 9) => "Delay",
        (ConventionalChannel, 15) => "NumberTag",
        (ConventionalChannel, 16) => "Priority",
        (Talkgroup, 4) => "TGID",
        (Talkgroup, 5) => "AudioType",
        (Talkgroup, 6) => "ServiceType",
        (Talkgroup, 7) => "Delay",
        (Talkgroup, 13) => "NumberTag",
        (Talkgroup, 14) => "Priority",
        _ => $"col{i + 1}",
    };
}
