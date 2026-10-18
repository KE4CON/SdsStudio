using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Tests.Core;

public class EditingNumberTagSortTests
{
    private static FavoritesList Sample() => EditingCloneClipboardTests.Sample();

    // ------------------------------------------------------------------ number tags

    [Fact]
    public void Sample_has_no_duplicate_tags()
    {
        var list = Sample();
        Assert.Empty(NumberTags.FindDuplicateSystemTags(list));
        Assert.All(list.Systems, s => Assert.Empty(NumberTags.FindDuplicateChannelTags(s)));
    }

    [Fact]
    public void Duplicate_channel_tags_are_found_within_a_system_only()
    {
        var list = Sample();
        var conv = list.ConventionalSystems.Single();
        conv.Groups.Last().Channels.Single().NumberTag = "1"; // same as Fire Dispatch
        list.AllTalkgroups().First().Talkgroup.NumberTag = "2"; // other system: no clash with Fire Tac 2
        var dup = Assert.Single(NumberTags.FindDuplicateChannelTags(conv));
        Assert.Equal(1, dup.Tag);
        Assert.Equal(new[] { "Fire Dispatch", "KE4CON Simplex" }, dup.Nodes.Select(n => n.Name));
        Assert.Empty(NumberTags.FindDuplicateChannelTags(list.TrunkSystems.Single()));
    }

    [Fact]
    public void Duplicate_system_tags_are_found()
    {
        var list = Sample();
        list.TrunkSystems.Single().NumberTag = "1";
        var dup = Assert.Single(NumberTags.FindDuplicateSystemTags(list));
        Assert.Equal(2, dup.Nodes.Count);
        Assert.Contains("Number tag 1", dup.Message);
    }

    [Fact]
    public void Off_and_invalid_tags_are_not_duplicates()
    {
        var list = Sample();
        foreach (var (_, _, c) in list.AllChannels()) c.NumberTag = "Off";
        Assert.Empty(NumberTags.FindDuplicateChannelTags(list.ConventionalSystems.Single()));
        foreach (var (_, _, c) in list.AllChannels()) c.NumberTag = "1000";
        Assert.Empty(NumberTags.FindDuplicateChannelTags(list.ConventionalSystems.Single()));
    }

    [Fact]
    public void Renumber_writes_sequential_tags_in_file_order_in_place()
    {
        var list = Sample();
        var before = list.ToString();
        var conv = list.ConventionalSystems.Single();
        var r = NumberTags.RenumberChannels(conv, start: 1);
        Assert.True(r.Success, r.Message);
        Assert.Equal(new[] { "1", "2", "3" }, list.AllChannels().Select(x => x.Channel.NumberTag));
        // Only KE4CON Simplex changed (Off -> 3), only in its Number tag column.
        Assert.Equal(before.Replace("\tOn\tOff\tOff\r\nTrunk", "\tOn\t3\tOff\r\nTrunk"), list.ToString());
    }

    [Fact]
    public void Renumber_with_start_and_step_and_talkgroups()
    {
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        Assert.True(NumberTags.RenumberChannels(trunk, start: 100, step: 10).Success);
        Assert.Equal(new[] { "100", "110" }, trunk.Groups.Single().Talkgroups.Select(t => t.NumberTag));
        Assert.Equal("100", trunk.Groups.Single().Talkgroups.First().Record.Get(13));
    }

    [Fact]
    public void Renumber_refuses_to_pass_999_and_changes_nothing()
    {
        var list = Sample();
        var before = list.ToString();
        var r = NumberTags.RenumberChannels(list.ConventionalSystems.Single(), start: 998);
        Assert.False(r.Success);
        Assert.Contains("999", r.Message);
        Assert.Equal(before, list.ToString());

        Assert.True(NumberTags.RenumberChannels(list.ConventionalSystems.Single(), start: 997).Success);
        Assert.Equal("999", list.AllChannels().Last().Channel.NumberTag);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1000, 1)]
    [InlineData(1, 0)]
    public void Renumber_rejects_bad_arguments(int start, int step)
    {
        Assert.False(NumberTags.RenumberChannels(Sample().ConventionalSystems.Single(), start, step).Success);
    }

    [Fact]
    public void Renumber_empty_system_fails()
    {
        var list = FavoritesList.CreateNew();
        Assert.False(NumberTags.RenumberChannels(list.AddConventionalSystem("Empty")).Success);
    }

    // ------------------------------------------------------------------ sorting

    [Fact]
    public void Sort_by_frequency_moves_nodes_without_rewriting_lines()
    {
        var list = Sample();
        var fire = list.ConventionalSystems.Single().Groups.First();
        var linesBefore = fire.Channels.Select(c => c.Record.ToLine()).OrderBy(x => x).ToList();
        var records = fire.Channels.Select(c => c.Record).ToList();

        var r = ChannelSorter.Sort(fire, ChannelSortKey.Frequency);
        Assert.True(r.Success);
        Assert.Equal(new long[] { 154_280_000, 154_415_000 }, fire.Channels.Select(c => c.FrequencyHz));
        Assert.Equal(linesBefore, fire.Channels.Select(c => c.Record.ToLine()).OrderBy(x => x));
        Assert.All(fire.Channels, c => Assert.Contains(c.Record, records)); // same objects, moved

        var text = list.ToString();
        Assert.Equal(text.Length, EditingCloneClipboardTests.SampleText().Length);
        Assert.Equal(text, FavoritesList.Parse(text).ToString());
    }

    [Fact]
    public void Sort_descending_and_already_sorted()
    {
        var list = Sample();
        var fire = list.ConventionalSystems.Single().Groups.First();
        var r = ChannelSorter.Sort(fire, ChannelSortKey.Frequency, descending: true);
        Assert.Contains("already", r.Message);
        Assert.Equal(EditingCloneClipboardTests.SampleText(), list.ToString());
    }

    [Fact]
    public void Sort_by_name_is_case_insensitive_and_stable()
    {
        var g = ChannelGroup.Create("G");
        g.AddChannel("bravo", 155_000_000);
        g.AddChannel("Alpha", 156_000_000);
        g.AddChannel("alpha", 154_000_000);
        g.AddChannel("Charlie", 153_000_000);
        Assert.True(ChannelSorter.Sort(g, ChannelSortKey.Name).Success);
        Assert.Equal(new[] { "Alpha", "alpha", "bravo", "Charlie" }, g.Channels.Select(c => c.Name));
    }

    [Fact]
    public void Sort_keeps_raw_lines_in_their_slots()
    {
        var list = Sample();
        var ham = list.ConventionalSystems.Single().Groups.Last();
        ham.AddChannel("AAA", 147_000_000);
        Assert.True(ChannelSorter.Sort(ham, ChannelSortKey.Name).Success);
        Assert.Equal("Rectangle", ((HpdRecord)ham.Children[0]).Keyword);
        Assert.Equal(new[] { "AAA", "KE4CON Simplex" }, ham.Channels.Select(c => c.Name));
    }

    [Fact]
    public void Sort_by_tgid_orders_numeric_then_icall_then_other()
    {
        var g = TalkgroupGroup.Create("G");
        foreach (var id in new[] { "i5", "1002", "01-021", "99", "i1", "1001" }) g.AddTalkgroup(id, id);
        Assert.True(ChannelSorter.Sort(g, ChannelSortKey.Tgid).Success);
        Assert.Equal(new[] { "99", "1001", "1002", "i1", "i5", "01-021" }, g.Talkgroups.Select(t => t.Tgid));
    }

    [Fact]
    public void Sort_rejects_keys_that_dont_fit_the_department()
    {
        var list = Sample();
        var before = list.ToString();
        Assert.False(ChannelSorter.Sort(list.ConventionalSystems.Single().Groups.First(), ChannelSortKey.Tgid).Success);
        Assert.False(ChannelSorter.Sort(list.TrunkSystems.Single().Groups.Single(), ChannelSortKey.Frequency).Success);
        Assert.Equal(before, list.ToString());
    }
}
