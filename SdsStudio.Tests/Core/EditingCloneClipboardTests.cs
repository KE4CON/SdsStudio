using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Validation;

namespace SdsStudio.Tests.Core;

public class EditingCloneClipboardTests
{
    internal static string SampleText() => File.ReadAllText(HpdFileTests.Fixture("sample_favorites.hpd"), HpdFile.FileEncoding);
    internal static FavoritesList Sample() => FavoritesList.Parse(SampleText());

    private static string Lines(HpdNode n) => string.Join("\n", n.Flatten().Select(r => r.ToLine()));

    // ------------------------------------------------------------------ clone

    [Fact]
    public void Clone_of_every_node_type_has_same_type_and_identical_lines()
    {
        var list = Sample();
        var all = list.Systems.SelectMany(s => new HpdNode[] { s }.Concat(NodeTree.Descendants(s))).ToList();
        Assert.Contains(all, n => n is SiteFrequency);
        foreach (var node in all)
        {
            var copy = NodeCloner.CloneNode(node);
            Assert.IsType(node.GetType(), copy);
            Assert.Equal(Lines(node), Lines(copy));
            Assert.NotSame(node.Record, copy.Record);
        }
    }

    [Fact]
    public void Clone_is_independent_including_raw_children()
    {
        var trunk = Sample().TrunkSystems.Single();
        var copy = NodeCloner.Clone(trunk);
        var before = Lines(trunk);

        copy.Name = "Changed";
        copy.Groups.Single().Talkgroups.First().Tgid = "9999";
        copy.RawChildren.Single(r => r.Keyword == "DQKs_Status").Set(1, "Off");
        copy.Sites.Single().RawChildren.Single().Set(1, "7");
        copy.Groups.Single().Children.Clear();

        Assert.Equal(before, Lines(trunk));
        Assert.Equal(2, trunk.Groups.Single().Talkgroups.Count());
    }

    [Fact]
    public void Clone_of_a_department_keeps_its_rectangle_in_position()
    {
        var ham = Sample().ConventionalSystems.Single().Groups.Last();
        var copy = NodeCloner.Clone(ham);
        Assert.Equal(new[] { "Rectangle", "C-Freq" }, copy.Children.Select(c => c is HpdNode n ? n.Record.Keyword : ((HpdRecord)c).Keyword));
    }

    // ------------------------------------------------------------------ in-app clipboard

    [Fact]
    public void Paste_channels_into_conventional_department_appends_full_copies()
    {
        var list = Sample();
        var fire = list.ConventionalSystems.Single().Groups.First();
        var ham = list.ConventionalSystems.Single().Groups.Last();
        var clip = NodeClipboard.Copy(fire.Channels.ToArray());
        Assert.Equal("2 channels", clip.Summary);

        var result = clip.Paste(list, ham);
        Assert.True(result.Success, result.Message);
        Assert.Equal(3, ham.Channels.Count());
        Assert.Equal(fire.Channels.First().Record.ToLine(), ham.Channels.ElementAt(1).Record.ToLine());
        Assert.NotSame(fire.Channels.First(), ham.Channels.ElementAt(1));
    }

    [Fact]
    public void Each_paste_inserts_new_copies_and_source_edits_after_copy_dont_leak()
    {
        var list = Sample();
        var fire = list.ConventionalSystems.Single().Groups.First();
        var clip = NodeClipboard.Copy(fire.Channels.First());
        fire.Channels.First().Name = "Edited after copy";

        var a = clip.Paste(list, fire).Pasted.Single();
        var b = clip.Paste(list, fire).Pasted.Single();
        Assert.NotSame(a, b);
        Assert.Equal("Fire Dispatch", a.Name);
        a.Name = "x";
        Assert.Equal("Fire Dispatch", b.Name);
        Assert.Equal("Fire Dispatch", clip.Items.Single().Name);
    }

    [Theory]
    [InlineData("channel->tgroup", "Channels can only be pasted into a conventional department")]
    [InlineData("talkgroup->cgroup", "Talkgroups can only be pasted into a trunked department")]
    [InlineData("cgroup->trunk", "conventional department (C-Group) can only be pasted into a conventional system")]
    [InlineData("tgroup->conv", "trunked department (T-Group) can only be pasted into a trunked system")]
    [InlineData("site->conv", "Sites can only be pasted into a trunked system")]
    [InlineData("system->group", "Systems can only be pasted at the top level")]
    [InlineData("tfreq->group", "Site frequencies can only be pasted into a site")]
    [InlineData("channel->list", "Channels can only be pasted into a conventional department")]
    public void Incompatible_pastes_are_rejected_with_a_reason_and_change_nothing(string scenario, string reason)
    {
        var list = Sample();
        var conv = list.ConventionalSystems.Single();
        var trunk = list.TrunkSystems.Single();
        var cgroup = conv.Groups.First();
        var tgroup = trunk.Groups.Single();
        var (item, target) = scenario switch
        {
            "channel->tgroup" => ((HpdNode)cgroup.Channels.First(), (object)tgroup),
            "talkgroup->cgroup" => (tgroup.Talkgroups.First(), cgroup),
            "cgroup->trunk" => (cgroup, trunk),
            "tgroup->conv" => (tgroup, conv),
            "site->conv" => (trunk.Sites.Single(), conv),
            "system->group" => (conv, cgroup),
            "tfreq->group" => (trunk.Sites.Single().Frequencies.First(), tgroup),
            "channel->list" => (cgroup.Channels.First(), list),
            _ => throw new ArgumentException(scenario),
        };
        var before = list.ToString();
        var clip = NodeClipboard.Copy(item);
        Assert.False(clip.CanPaste(list, target));
        var result = clip.Paste(list, target);
        Assert.False(result.Success);
        Assert.Contains(reason, result.Message);
        Assert.Empty(result.Pasted);
        Assert.Equal(before, list.ToString());
    }

    [Fact]
    public void Mixed_paste_is_all_or_nothing()
    {
        var list = Sample();
        var cgroup = list.ConventionalSystems.Single().Groups.First();
        var clip = NodeClipboard.Copy(cgroup.Channels.First(), list.AllTalkgroups().First().Talkgroup);
        var before = list.ToString();
        Assert.False(clip.Paste(list, cgroup).Success);
        Assert.Equal(before, list.ToString());
    }

    [Fact]
    public void Target_outside_the_list_is_rejected()
    {
        var list = Sample();
        var other = Sample();
        var clip = NodeClipboard.Copy(list.AllChannels().First().Channel);
        var r = clip.Paste(list, other.ConventionalSystems.Single().Groups.First());
        Assert.False(r.Success);
        Assert.Contains("not in this favorites list", r.Message);
        Assert.False(clip.Paste(list, other).Success);
    }

    [Fact]
    public void Departments_sites_and_systems_paste_into_matching_containers()
    {
        var list = Sample();
        var conv = list.ConventionalSystems.Single();
        var trunk = list.TrunkSystems.Single();

        Assert.True(NodeClipboard.Copy(conv.Groups.First()).Paste(list, conv).Success);
        Assert.Equal(3, conv.Groups.Count());

        Assert.True(NodeClipboard.Copy(trunk.Groups.Single()).Paste(list, trunk).Success);
        Assert.Equal(2, trunk.Groups.Count());

        Assert.True(NodeClipboard.Copy(trunk.Sites.Single().Frequencies.First()).Paste(list, trunk.Sites.Single()).Success);
        Assert.Equal(3, trunk.Sites.Single().Frequencies.Count());

        Assert.True(NodeClipboard.Copy(trunk).Paste(list, list).Success);
        Assert.Equal(3, list.Systems.Count());
        Assert.True(NodeClipboard.Copy(trunk).Paste(list, list, index: 0).Success);
        Assert.IsType<TrunkSystem>(list.Items[0]);
    }

    [Fact]
    public void Pasted_site_goes_after_the_last_site_not_after_the_groups()
    {
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        var result = NodeClipboard.Copy(trunk.Sites.Single()).Paste(list, trunk);
        Assert.True(result.Success);
        var kinds = trunk.Children.OfType<HpdNode>().Select(n => n.Record.Keyword).ToList();
        Assert.Equal(new[] { "Site", "Site", "T-Group" }, kinds);
        // The DQKs_Status raw line stays first.
        Assert.Equal("DQKs_Status", ((HpdRecord)trunk.Children[0]).Keyword);
    }

    [Fact]
    public void Paste_at_index_inserts_in_order()
    {
        var list = Sample();
        var fire = list.ConventionalSystems.Single().Groups.First();
        var ham = list.ConventionalSystems.Single().Groups.Last();
        var r = NodeClipboard.Copy(fire.Channels.ToArray()).Paste(list, ham, index: 0);
        Assert.True(r.Success);
        Assert.Equal(new[] { "Fire Dispatch", "Fire Tac 2", "KE4CON Simplex" }, ham.Channels.Select(c => c.Name));
        Assert.IsType<HpdRecord>(ham.Children[2]); // Rectangle moved down with its neighbours, untouched
    }

    [Fact]
    public void Cross_list_paste_keeps_all_columns_and_round_trips()
    {
        var source = Sample();
        var dest = FavoritesList.CreateNew();
        var conv = dest.AddConventionalSystem("New");
        var g = conv.AddGroup("Dept");

        var clip = NodeClipboard.Copy(source.AllChannels().Select(x => x.Channel));
        Assert.True(clip.Paste(dest, g).Success);
        Assert.True(NodeClipboard.Copy(source.TrunkSystems.Single()).Paste(dest, dest).Success);

        var srcLines = source.AllChannels().Select(x => x.Channel.Record.ToLine());
        Assert.Equal(srcLines, g.Channels.Select(c => c.Record.ToLine()));
        Assert.Equal(Lines(source.TrunkSystems.Single()), Lines(dest.TrunkSystems.Single()));

        var text = dest.ToString();
        Assert.Equal(text, FavoritesList.Parse(text).ToString());
    }

    [Fact]
    public void Copy_skips_nodes_already_inside_a_selected_parent()
    {
        var list = Sample();
        var fire = list.ConventionalSystems.Single().Groups.First();
        var clip = NodeClipboard.Copy(fire, fire.Channels.First());
        Assert.Single(clip.Items);
        Assert.IsType<ChannelGroup>(clip.Items[0]);
    }

    [Fact]
    public void Paste_warns_about_tgids_invalid_for_target_system_type()
    {
        var list = Sample();
        var tgroup = list.TrunkSystems.Single().Groups.Single();
        var t = Talkgroup.Create("Too big", "70000"); // P25 normal IDs are 1-65535
        var r = NodeClipboard.Copy(t).Paste(list, tgroup);
        Assert.True(r.Success);
        var w = Assert.Single(r.Warnings);
        Assert.Equal(Severity.Warning, w.Severity);
        Assert.Contains("70000", w.Message);
    }

    [Fact]
    public void Empty_clipboard_cannot_paste()
    {
        var list = Sample();
        var clip = NodeClipboard.Copy(Array.Empty<HpdNode>());
        Assert.True(clip.IsEmpty);
        Assert.Equal("The clipboard is empty.", clip.Paste(list, list).Message);
    }

    // ------------------------------------------------------------------ text clipboard

    [Fact]
    public void Text_form_is_hpd_lines_with_header()
    {
        var list = Sample();
        var ham = list.ConventionalSystems.Single().Groups.Last();
        var text = NodeClipboard.Copy(ham).ToText();
        var expected = "TargetModel\tBCDx36HP\r\nFormatVersion\t1.00\r\n" +
                       string.Concat(ham.Flatten().Select(r => r.ToLine() + "\r\n"));
        Assert.Equal(expected, text);
    }

    [Fact]
    public void Text_round_trip_yields_identical_subtrees()
    {
        var list = Sample();
        var items = new HpdNode[] { list.TrunkSystems.Single(), list.ConventionalSystems.Single().Groups.Last(), list.AllTalkgroups().First().Talkgroup };
        var clip = NodeClipboard.Copy(items);
        var parsed = NodeClipboard.FromText(clip.ToText());
        Assert.True(parsed.Success, string.Join("; ", parsed.Errors.Concat(parsed.Issues.Select(i => i.ToString()))));
        Assert.Equal(clip.Items.Select(i => i.GetType()), parsed.Clipboard!.Items.Select(i => i.GetType()));
        Assert.Equal(clip.Items.Select(Lines), parsed.Clipboard.Items.Select(Lines));
    }

    [Fact]
    public void Text_paste_between_lists_works_with_lf_and_no_header()
    {
        var source = Sample();
        var lines = string.Join("\n", source.AllChannels().First().Channel.Record.ToLine(), source.AllChannels().Last().Channel.Record.ToLine()) + "\n\n";
        var parsed = NodeClipboard.FromText(lines);
        Assert.True(parsed.Success);
        Assert.Equal(2, parsed.Clipboard!.Items.Count);

        var dest = FavoritesList.CreateNew();
        var g = dest.AddConventionalSystem("S").AddGroup("G");
        Assert.True(parsed.Clipboard.Paste(dest, g).Success);
        Assert.Equal("KE4CON Simplex", g.Channels.Last().Name);
    }

    [Fact]
    public void Full_favorites_file_text_parses_as_systems()
    {
        var parsed = NodeClipboard.FromText(SampleText());
        Assert.True(parsed.Success);
        Assert.Equal(new[] { typeof(ConventionalSystem), typeof(TrunkSystem) }, parsed.Clipboard!.Items.Select(i => i.GetType()));
    }

    [Fact]
    public void Text_with_a_stray_line_is_rejected()
    {
        var r = NodeClipboard.FromText("Rectangle\t\t1\t2\t3\t4\r\nC-Freq\t\t\tX\tOff\t154000000\tFM\r\n");
        Assert.False(r.Success);
        Assert.Contains("comes before any", Assert.Single(r.Errors));

        var r2 = NodeClipboard.FromText("C-Freq\t\t\tX\tOff\t154000000\tFM\r\nRectangle\t\t1\t2\t3\t4\r\n");
        Assert.False(r2.Success);
        Assert.Contains("does not belong", Assert.Single(r2.Errors));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello world")]
    [InlineData("TargetModel\tBCDx36HP\r\nFormatVersion\t1.00\r\n")]
    public void Text_with_no_items_is_rejected(string text)
    {
        var r = NodeClipboard.FromText(text);
        Assert.False(r.Success);
        Assert.NotEmpty(r.Errors);
    }

    [Fact]
    public void Text_with_invalid_values_is_rejected_by_validation()
    {
        // Delay 7 and modulation XX are not allowed by the spec.
        var r = NodeClipboard.FromText("C-Freq\t\t\tBad\tOff\t154000000\tXX\t\t21\tOff\t7\t0\tOff\tAuto\tOff\tOn\tOff\tOff\r\n");
        Assert.False(r.Success);
        Assert.Empty(r.Errors);
        Assert.Contains(r.Issues, i => i.Severity == Severity.Error && i.Message.Contains("Delay"));
        Assert.Contains(r.Issues, i => i.Severity == Severity.Error && i.Message.Contains("Modulation"));
        Assert.All(r.Issues, i => Assert.Equal("Bad", i.Node!.Name));
    }

    [Fact]
    public void Text_warnings_do_not_block()
    {
        // 30 MHz-below-coverage frequency is a warning only.
        var r = NodeClipboard.FromText("C-Freq\t\t\tLow\tOff\t10000000\tAM\t\t21\tOff\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff\r\n");
        Assert.True(r.Success);
        Assert.Contains(r.Issues, i => i.Severity == Severity.Warning);
    }

    [Fact]
    public void Text_mixing_a_group_and_a_foreign_talkgroup_makes_two_items()
    {
        var list = Sample();
        var clip = NodeClipboard.Copy(list.ConventionalSystems.Single().Groups.First(), list.AllTalkgroups().First().Talkgroup);
        var parsed = NodeClipboard.FromText(clip.ToText());
        Assert.True(parsed.Success);
        Assert.Equal(new[] { typeof(Talkgroup), typeof(ChannelGroup) }, parsed.Clipboard!.Items.Select(i => i.GetType()));
    }

    [Fact]
    public void Copy_orders_loose_items_before_containers_so_text_is_unambiguous()
    {
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        var tgroup = trunk.Groups.Single();
        var clip = NodeClipboard.Copy(trunk, tgroup.Talkgroups.First(), list.ConventionalSystems.Single().Groups.Last(),
            list.AllChannels().First().Channel);
        // The talkgroup is inside the copied trunk system, so it is skipped.
        Assert.Equal(new[] { typeof(ConventionalChannel), typeof(ChannelGroup), typeof(TrunkSystem) }, clip.Items.Select(i => i.GetType()));
        var parsed = NodeClipboard.FromText(clip.ToText());
        Assert.Equal(clip.Items.Select(Lines), parsed.Clipboard!.Items.Select(Lines));
    }

    [Fact]
    public void Trunk_paste_of_sites_and_groups_places_each_kind()
    {
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        var r = NodeClipboard.Copy(trunk.Groups.Single(), trunk.Sites.Single()).Paste(list, trunk);
        Assert.True(r.Success);
        Assert.Equal(new[] { "Site", "Site", "T-Group", "T-Group" }, trunk.Children.OfType<HpdNode>().Select(n => n.Record.Keyword));
    }
}
