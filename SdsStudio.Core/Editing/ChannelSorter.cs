using System.Globalization;
using SdsStudio.Core.Favorites;

namespace SdsStudio.Core.Editing;

public enum ChannelSortKey { Name, Frequency, Tgid }

/// <summary>
/// Reorders the channels (C-Freq) or talkgroups (TGID) inside one department. The sort is
/// stable (equal keys keep their order) and only moves whole nodes: no line is rewritten, and
/// non-channel lines in the department (e.g. Rectangle) keep their positions.
/// </summary>
public static class ChannelSorter
{
    public static EditOutcome Sort(GroupNode department, ChannelSortKey key, bool descending = false)
    {
        if (key == ChannelSortKey.Frequency && department is not ChannelGroup)
            return EditOutcome.Fail("Only conventional departments can be sorted by frequency.");
        if (key == ChannelSortKey.Tgid && department is not TalkgroupGroup)
            return EditOutcome.Fail("Only trunked departments can be sorted by TGID.");

        var slots = new List<int>();
        for (var i = 0; i < department.Children.Count; i++)
            if (department.Children[i] is ChannelNode) slots.Add(i);
        var channels = slots.Select(i => (ChannelNode)department.Children[i]).ToList();

        IOrderedEnumerable<ChannelNode> ordered = key switch
        {
            ChannelSortKey.Name => Order(channels, c => c.Name, StringComparer.OrdinalIgnoreCase, descending),
            ChannelSortKey.Frequency => Order(channels, c => ((ConventionalChannel)c).FrequencyHz, Comparer<long>.Default, descending),
            _ => Order(channels, c => TgidKey.Of(((Talkgroup)c).Tgid), TgidKey.Comparer, descending),
        };
        var sorted = ordered.ToList();

        var label = key switch { ChannelSortKey.Name => "name", ChannelSortKey.Frequency => "frequency", _ => "TGID" };
        if (sorted.SequenceEqual(channels))
            return EditOutcome.Ok($"'{department.Name}' is already in {label} order.");
        for (var i = 0; i < slots.Count; i++) department.Children[slots[i]] = sorted[i];
        return EditOutcome.Ok($"Sorted '{department.Name}' by {label}{(descending ? " (descending)" : "")}.");
    }

    private static IOrderedEnumerable<ChannelNode> Order<TKey>(IEnumerable<ChannelNode> items, Func<ChannelNode, TKey> key, IComparer<TKey> cmp, bool descending) =>
        descending ? items.OrderByDescending(key, cmp) : items.OrderBy(key, cmp);

    /// <summary>
    /// TGID ordering: plain numeric IDs by value, then I-Call IDs ("i…") by value, then any other
    /// format (EDACS AFS, LTR, Motorola Type I) by text.
    /// </summary>
    private readonly record struct TgidKey(int Group, long Number, string Text)
    {
        public static TgidKey Of(string tgid)
        {
            var t = tgid.Trim();
            if (t.Length > 0 && t.All(char.IsAsciiDigit) && long.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                return new(0, n, t);
            if (t.Length > 1 && t[0] == 'i' && t[1..].All(char.IsAsciiDigit) && long.TryParse(t[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var ic))
                return new(1, ic, t);
            return new(2, 0, t);
        }

        public static readonly IComparer<TgidKey> Comparer = Comparer<TgidKey>.Create((a, b) =>
        {
            var c = a.Group.CompareTo(b.Group);
            if (c != 0) return c;
            c = a.Number.CompareTo(b.Number);
            return c != 0 ? c : string.CompareOrdinal(a.Text, b.Text);
        });
    }
}
