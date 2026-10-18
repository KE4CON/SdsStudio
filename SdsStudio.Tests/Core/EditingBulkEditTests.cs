using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;

namespace SdsStudio.Tests.Core;

public class EditingBulkEditTests
{
    private static FavoritesList Sample() => EditingCloneClipboardTests.Sample();

    private static List<ChannelNode> AllItems(FavoritesList list) =>
        list.AllChannels().Select(x => (ChannelNode)x.Channel).Concat(list.AllTalkgroups().Select(x => x.Talkgroup)).ToList();

    /// <summary>Asserts that only the given column changed on each line.</summary>
    private static void OnlyColumnChanged(string before, string after, Func<string, int?> columnFor)
    {
        var b = before.Split("\r\n");
        var a = after.Split("\r\n");
        Assert.Equal(b.Length, a.Length);
        for (var i = 0; i < b.Length; i++)
        {
            if (b[i] == a[i]) continue;
            var bf = b[i].Split('\t');
            var af = a[i].Split('\t');
            Assert.Equal(bf.Length, af.Length);
            var col = columnFor(bf[0]);
            Assert.NotNull(col);
            for (var c = 0; c < bf.Length; c++)
                if (c != col + 1) Assert.Equal(bf[c], af[c]);
        }
    }

    [Theory]
    [InlineData(BulkField.Delay, "5", "5", 9, 7)]
    [InlineData(BulkField.VolumeOffset, "+2", "2", 10, 8)]
    [InlineData(BulkField.VolumeOffset, "-3", "-3", 10, 8)]
    [InlineData(BulkField.AlertTone, "7", "7", 11, 9)]
    [InlineData(BulkField.AlertVolume, "auto", "Auto", 12, 10)]
    [InlineData(BulkField.AlertVolume, "15", "15", 12, 10)]
    [InlineData(BulkField.AlertColor, "magenta", "Magenta", 13, 11)]
    [InlineData(BulkField.AlertPattern, "slow blink", "Slow Blink", 14, 12)]
    [InlineData(BulkField.ServiceType, "Law Dispatch", "2", 7, 6)]
    [InlineData(BulkField.ServiceType, "217", "217", 7, 6)]
    [InlineData(BulkField.Priority, "on", "On", 16, 14)]
    [InlineData(BulkField.Avoid, "On", "On", 3, 3)]
    public void Common_fields_apply_to_channels_and_talkgroups_in_place(BulkField field, string input, string fileValue, int cfreqCol, int tgidCol)
    {
        var list = Sample();
        var before = list.ToString();
        var items = AllItems(list);
        var result = BulkEditor.Apply(items, field, input);

        Assert.True(result.ValueAccepted);
        Assert.Equal(items.Count, result.Items.Count);
        Assert.All(result.Items, r => Assert.Contains(r.Status, new[] { BulkItemStatus.Changed, BulkItemStatus.Unchanged }));
        Assert.All(list.AllChannels(), x => Assert.Equal(fileValue, x.Channel.Record.Get(cfreqCol)));
        Assert.All(list.AllTalkgroups(), x => Assert.Equal(fileValue, x.Talkgroup.Record.Get(tgidCol)));
        OnlyColumnChanged(before, list.ToString(), kw => kw switch { "C-Freq" => cfreqCol, "TGID" => tgidCol, _ => null });
    }

    [Theory]
    [InlineData(BulkField.Attenuator, "On", "On", 8)]
    [InlineData(BulkField.Modulation, "nfm", "NFM", 5)]
    [InlineData(BulkField.Modulation, "AM", "AM", 5)]
    public void Conventional_only_fields_skip_talkgroups(BulkField field, string input, string fileValue, int col)
    {
        var list = Sample();
        var before = list.ToString();
        var r = BulkEditor.Apply(AllItems(list), field, input);
        Assert.All(list.AllChannels(), x => Assert.Equal(fileValue, x.Channel.Record.Get(col)));
        Assert.Equal(2, r.NotApplicableCount);
        Assert.All(r.Items.Where(i => i.Node is Talkgroup), i => Assert.Equal(BulkItemStatus.NotApplicable, i.Status));
        OnlyColumnChanged(before, list.ToString(), kw => kw == "C-Freq" ? col : null);
    }

    [Theory]
    [InlineData(BulkField.AudioType, "digital", "DIGITAL", 5)]
    [InlineData(BulkField.TdmaSlot, "2", "2", 15)]
    [InlineData(BulkField.TdmaSlot, "any", "Any", 15)]
    public void Talkgroup_only_fields_skip_channels(BulkField field, string input, string fileValue, int col)
    {
        var list = Sample();
        var before = list.ToString();
        var r = BulkEditor.Apply(AllItems(list), field, input);
        Assert.All(list.AllTalkgroups(), x => Assert.Equal(fileValue, x.Talkgroup.Record.Get(col)));
        Assert.Equal(3, r.NotApplicableCount);
        OnlyColumnChanged(before, list.ToString(), kw => kw == "TGID" ? col : null);
    }

    [Theory]
    [InlineData(BulkField.Delay, "7")]
    [InlineData(BulkField.Delay, "")]
    [InlineData(BulkField.VolumeOffset, "4")]
    [InlineData(BulkField.AlertTone, "0")]
    [InlineData(BulkField.AlertTone, "10")]
    [InlineData(BulkField.AlertVolume, "0")]
    [InlineData(BulkField.AlertVolume, "16")]
    [InlineData(BulkField.AlertColor, "Orange")]
    [InlineData(BulkField.AlertPattern, "Off")]
    [InlineData(BulkField.ServiceType, "5")]      // "non" on the Service Type sheet
    [InlineData(BulkField.ServiceType, "218")]    // in the parameter range, not on the sheet
    [InlineData(BulkField.ServiceType, "Pizza")]
    [InlineData(BulkField.Attenuator, "Yes")]
    [InlineData(BulkField.AudioType, "Mixed")]
    [InlineData(BulkField.TdmaSlot, "3")]
    [InlineData(BulkField.Modulation, "WFM")]
    public void Values_outside_the_spec_set_are_rejected_and_nothing_changes(BulkField field, string input)
    {
        var list = Sample();
        var before = list.ToString();
        var r = BulkEditor.Apply(AllItems(list), field, input);
        Assert.False(r.ValueAccepted);
        Assert.NotNull(r.Error);
        Assert.All(r.Items, i => Assert.Equal(BulkItemStatus.Rejected, i.Status));
        Assert.Equal(0, r.ChangedCount);
        Assert.Equal(before, list.ToString());
    }

    [Fact]
    public void Unchanged_items_are_reported_and_their_lines_untouched()
    {
        var list = Sample();
        var r = BulkEditor.Apply(AllItems(list), BulkField.Delay, "2"); // every sample item already has delay 2
        Assert.Equal(0, r.ChangedCount);
        Assert.Equal(5, r.UnchangedCount);
        Assert.Equal(EditingCloneClipboardTests.SampleText(), list.ToString());
    }

    [Fact]
    public void Per_item_results_carry_old_and_new_values()
    {
        var list = Sample();
        var ch = list.AllChannels().First().Channel;
        var r = BulkEditor.Apply(new ChannelNode[] { ch }, BulkField.ServiceType, "Ham");
        var item = Assert.Single(r.Items);
        Assert.Equal(BulkItemStatus.Changed, item.Status);
        Assert.Equal("3", item.OldValue);
        Assert.Equal("13", item.NewValue);
        Assert.Equal("Ham", ch.ServiceType);
        Assert.Equal("Set Service Type to 13 on 1 item", r.Description);
    }

    [Fact]
    public void Allowed_values_come_from_the_spec()
    {
        Assert.Equal(new[] { "30", "10", "5", "4", "3", "2", "1", "0", "-5", "-10" }, BulkEditor.AllowedValues(BulkField.Delay));
        Assert.Equal(10, BulkEditor.AllowedValues(BulkField.AlertTone).Count);
        Assert.Equal(16, BulkEditor.AllowedValues(BulkField.AlertVolume).Count);
        Assert.Equal(8, BulkEditor.AllowedValues(BulkField.AlertColor).Count);
        Assert.Equal(39, BulkEditor.AllowedValues(BulkField.ServiceType).Count);
        Assert.DoesNotContain("5", BulkEditor.AllowedValues(BulkField.ServiceType));
    }

    [Fact]
    public void Bulk_avoid_and_unavoid_groups_and_systems()
    {
        var list = Sample();
        var conv = list.ConventionalSystems.Single();
        var trunk = list.TrunkSystems.Single();
        var nodes = new HpdNode[] { conv, trunk, conv.Groups.First(), trunk.Groups.Single(), trunk.Sites.Single() };

        var r = BulkEditor.SetAvoid(nodes, true);
        Assert.Equal(5, r.ChangedCount);
        Assert.All(nodes, n => Assert.True(n.Avoid));
        Assert.All(nodes, n => Assert.Equal("On", n.Record.Get(3)));

        var again = BulkEditor.SetAvoid(nodes, true);
        Assert.Equal(5, again.UnchangedCount);

        var un = BulkEditor.SetAvoid(nodes, false);
        Assert.Equal(5, un.ChangedCount);
        Assert.Equal(EditingCloneClipboardTests.SampleText(), list.ToString());
    }

    [Fact]
    public void Bulk_avoid_skips_site_frequencies()
    {
        var list = Sample();
        var f = list.TrunkSystems.Single().Sites.Single().Frequencies.First();
        var r = BulkEditor.SetAvoid(new HpdNode[] { f }, true);
        Assert.Equal(BulkItemStatus.NotApplicable, Assert.Single(r.Items).Status);
        Assert.Equal(EditingCloneClipboardTests.SampleText(), list.ToString());
    }

    [Fact]
    public void New_alert_properties_read_the_spec_columns()
    {
        var list = Sample();
        var ch = list.AllChannels().First().Channel;
        Assert.Equal("Auto", ch.AlertVolume);
        Assert.Equal("Off", ch.AlertColor);
        Assert.Equal("On", ch.AlertPattern);
        var tg = list.AllTalkgroups().First().Talkgroup;
        Assert.Equal("Auto", tg.AlertVolume);
        Assert.Equal("Off", tg.AlertColor);
        Assert.Equal("On", tg.AlertPattern);
    }
}
