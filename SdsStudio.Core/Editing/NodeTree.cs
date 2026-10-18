using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Editing;

/// <summary>Plain outcome of an edit operation: whether it happened and a sentence saying why/what.</summary>
public sealed record EditOutcome(bool Success, string Message)
{
    public static EditOutcome Ok(string message) => new(true, message);
    public static EditOutcome Fail(string message) => new(false, message);
}

/// <summary>Tree navigation and naming helpers shared by the editing tools.</summary>
public static class NodeTree
{
    /// <summary>Every node below <paramref name="node"/> (not including it), depth first in file order.</summary>
    public static IEnumerable<HpdNode> Descendants(HpdNode node)
    {
        foreach (var child in node.Children.OfType<HpdNode>())
        {
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }

    /// <summary>
    /// Finds the container that directly holds <paramref name="node"/> in <paramref name="list"/>:
    /// the list itself (for a system) or the parent node. Also returns the owning system.
    /// </summary>
    public static bool TryFindParent(FavoritesList list, HpdNode node, out object? parent, out SystemNode? system)
    {
        parent = null; system = null;
        if (list.Items.Contains(node)) { parent = list; system = node as SystemNode; return true; }
        foreach (var sys in list.Systems)
        {
            var p = FindParentIn(sys, node);
            if (p is not null) { parent = p; system = sys; return true; }
        }
        return false;
    }

    private static HpdNode? FindParentIn(HpdNode container, HpdNode node)
    {
        if (container.Children.Contains(node)) return container;
        foreach (var child in container.Children.OfType<HpdNode>())
            if (FindParentIn(child, node) is { } p) return p;
        return null;
    }

    /// <summary>True when <paramref name="node"/> is anywhere in <paramref name="list"/>.</summary>
    public static bool Contains(FavoritesList list, HpdNode node) => TryFindParent(list, node, out _, out _);

    /// <summary>Plain-language kind name, e.g. "channel", "trunked department".</summary>
    public static string KindName(HpdNode node, bool plural = false) => node switch
    {
        ConventionalSystem => plural ? "conventional systems" : "conventional system",
        TrunkSystem => plural ? "trunked systems" : "trunked system",
        ChannelGroup => plural ? "conventional departments" : "conventional department",
        TalkgroupGroup => plural ? "trunked departments" : "trunked department",
        Site => plural ? "sites" : "site",
        ConventionalChannel => plural ? "channels" : "channel",
        Talkgroup => plural ? "talkgroups" : "talkgroup",
        SiteFrequency => plural ? "site frequencies" : "site frequency",
        _ => plural ? "items" : "item",
    };

    /// <summary>"3 channels, 1 talkgroup" — counts per kind, in first-seen order.</summary>
    public static string Summarize(IEnumerable<HpdNode> nodes)
    {
        var groups = nodes.GroupBy(n => n.GetType()).Select(g => (Count: g.Count(), First: g.First())).ToList();
        if (groups.Count == 0) return "nothing";
        return string.Join(", ", groups.Select(g => $"{g.Count} {KindName(g.First, g.Count != 1)}"));
    }

    /// <summary>"count noun" with the plural chosen by count.</summary>
    internal static string Count(int count, string singular, string plural) => $"{count} {(count == 1 ? singular : plural)}";

    /// <summary>The record keywords that start a typed node (everything else is a raw child line).</summary>
    internal static bool IsHeader(HpdRecord r) => r.Keyword is "TargetModel" or "FormatVersion";
}
