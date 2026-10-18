using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Editing;

/// <summary>
/// Deep copies of favorites subtrees. Every record of the subtree (its flattened lines, including
/// raw children such as Rectangle, DQKs_Status and BandPlan_P25) is cloned field-for-field, and
/// the copy keeps the same tree shape and node types — so the clone writes out exactly the same
/// lines as the original, yet editing one never affects the other.
/// </summary>
public static class NodeCloner
{
    public static T Clone<T>(T node) where T : HpdNode => (T)CloneNode(node);

    public static HpdNode CloneNode(HpdNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var record = node.Record.Clone();
        HpdNode copy = node switch
        {
            ConventionalSystem => new ConventionalSystem(record),
            TrunkSystem => new TrunkSystem(record),
            ChannelGroup => new ChannelGroup(record),
            TalkgroupGroup => new TalkgroupGroup(record),
            Site => new Site(record),
            ConventionalChannel => new ConventionalChannel(record),
            Talkgroup => new Talkgroup(record),
            SiteFrequency => new SiteFrequency(record),
            _ => throw new NotSupportedException($"Cannot clone node type {node.GetType().Name}."),
        };
        foreach (var child in node.Children)
        {
            copy.Children.Add(child switch
            {
                HpdNode n => CloneNode(n),
                HpdRecord r => r.Clone(),
                _ => throw new NotSupportedException($"Unexpected child {child.GetType().Name}."),
            });
        }
        return copy;
    }
}
