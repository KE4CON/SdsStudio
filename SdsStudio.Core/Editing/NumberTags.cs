using SdsStudio.Core.Favorites;

namespace SdsStudio.Core.Editing;

/// <summary>Several items sharing one number tag in the same scope.</summary>
public sealed record NumberTagDuplicate(int Tag, IReadOnlyList<HpdNode> Nodes)
{
    public string Message => $"Number tag {Tag} is used by {Nodes.Count} items: {string.Join(", ", Nodes.Select(n => $"'{n.Name}'"))}.";
}

/// <summary>
/// Number-tag helpers. Ranges are from the SDS File Specification v2.00: systems "Off/0-99",
/// channels (C-Freq) and talkgroups (TGID) "Off/0-999". The spec gives only the ranges; the
/// uniqueness scopes used here (system tags unique within a list, channel/talkgroup tags unique
/// within their system) follow the scanner's list → system → channel number-tag addressing
/// and are not stated in the file spec — unverified on hardware.
/// </summary>
public static class NumberTags
{
    /// <summary>Systems in a list that share a number tag.</summary>
    public static IReadOnlyList<NumberTagDuplicate> FindDuplicateSystemTags(FavoritesList list) =>
        Duplicates(list.Systems.Select(s => ((HpdNode)s, s.NumberTag)), SpecValues.SystemNumberTagMax);

    /// <summary>Channels/talkgroups in one system that share a number tag.</summary>
    public static IReadOnlyList<NumberTagDuplicate> FindDuplicateChannelTags(SystemNode system) =>
        Duplicates(Channels(system).Select(c => ((HpdNode)c, c.NumberTag)), SpecValues.ChannelNumberTagMax);

    /// <summary>Every channel or talkgroup of a system, departments in file order.</summary>
    public static IEnumerable<ChannelNode> Channels(SystemNode system) =>
        system.Children.OfType<GroupNode>().SelectMany(g => g.Children.OfType<ChannelNode>());

    /// <summary>
    /// Renumbers every channel/talkgroup in the system start, start+step, … in file order
    /// (department by department). Only the Number tag column is written. Nothing changes if the
    /// last number would exceed 999. The default start of 1 is this app's choice; the spec
    /// allows 0-999.
    /// </summary>
    public static EditOutcome RenumberChannels(SystemNode system, int start = 1, int step = 1)
    {
        if (start < 0 || start > SpecValues.ChannelNumberTagMax)
            return EditOutcome.Fail($"The first number tag must be 0-{SpecValues.ChannelNumberTagMax}.");
        if (step < 1) return EditOutcome.Fail("The step must be 1 or more.");
        var channels = Channels(system).ToList();
        if (channels.Count == 0) return EditOutcome.Fail($"'{system.Name}' has no channels or talkgroups to number.");
        var last = start + (long)step * (channels.Count - 1);
        if (last > SpecValues.ChannelNumberTagMax)
            return EditOutcome.Fail($"Numbering {channels.Count} items from {start} in steps of {step} would reach {last}; the highest number tag is {SpecValues.ChannelNumberTagMax}.");

        var changed = 0;
        for (var i = 0; i < channels.Count; i++)
        {
            var tag = (start + step * i).ToString();
            if (channels[i].NumberTag == tag) continue;
            channels[i].NumberTag = tag;
            changed++;
        }
        return EditOutcome.Ok($"Numbered {NodeTree.Count(channels.Count, "item", "items")} in '{system.Name}' {start}-{last} ({changed} changed).");
    }

    private static IReadOnlyList<NumberTagDuplicate> Duplicates(IEnumerable<(HpdNode Node, string Raw)> items, int max) =>
        items
            .Select(x => (x.Node, Ok: SpecValues.TryParseKey(x.Raw, max, out var tag), Tag: tag))
            .Where(x => x.Ok && x.Tag is not null)
            .GroupBy(x => x.Tag!.Value)
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Key)
            .Select(g => new NumberTagDuplicate(g.Key, g.Select(x => x.Node).ToList()))
            .ToList();
}
