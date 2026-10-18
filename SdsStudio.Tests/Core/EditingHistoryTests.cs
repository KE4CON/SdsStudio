using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;

namespace SdsStudio.Tests.Core;

public class EditingHistoryTests
{
    private static FavoritesList Sample() => EditingCloneClipboardTests.Sample();
    private static string Original => EditingCloneClipboardTests.SampleText();

    private static List<ChannelNode> Items(FavoritesList l) =>
        l.AllChannels().Select(x => (ChannelNode)x.Channel).Concat(l.AllTalkgroups().Select(x => x.Talkgroup)).ToList();

    [Fact]
    public void New_history_has_nothing_to_undo_or_redo()
    {
        var h = new EditHistory(Sample());
        Assert.False(h.CanUndo);
        Assert.False(h.CanRedo);
        Assert.False(h.Undo());
        Assert.False(h.Redo());
        Assert.Null(h.UndoDescription);
    }

    [Fact]
    public void Undo_and_redo_across_bulk_edits_and_pastes_are_lossless()
    {
        var list = Sample();
        var h = new EditHistory(list);

        var bulk = h.Do(l => BulkEditor.Apply(Items(l), BulkField.Delay, "5"), r => r.Description);
        Assert.Equal(5, bulk.ChangedCount);
        var afterBulk = list.ToString();

        var paste = h.Do("Paste channels", l =>
        {
            var fire = l.ConventionalSystems.Single().Groups.First();
            return NodeClipboard.Copy(fire.Channels.ToArray()).Paste(l, l.ConventionalSystems.Single().Groups.Last());
        });
        Assert.True(paste.Success);
        var afterPaste = list.ToString();

        h.Do("Avoid systems", l => BulkEditor.SetAvoid(l.Systems, true));
        var afterAvoid = list.ToString();

        Assert.Equal(new[] { "Avoid systems", "Paste channels", "Set Delay to 5 on 5 items" }, h.UndoDescriptions);

        Assert.True(h.Undo()); Assert.Equal(afterPaste, list.ToString());
        Assert.True(h.Undo()); Assert.Equal(afterBulk, list.ToString());
        Assert.True(h.Undo()); Assert.Equal(Original, list.ToString());
        Assert.False(h.CanUndo);
        Assert.Equal(new[] { "Set Delay to 5 on 5 items", "Paste channels", "Avoid systems" }, h.RedoDescriptions);

        Assert.True(h.Redo()); Assert.Equal(afterBulk, list.ToString());
        Assert.True(h.Redo()); Assert.Equal(afterPaste, list.ToString());
        Assert.True(h.Redo()); Assert.Equal(afterAvoid, list.ToString());
        Assert.False(h.CanRedo);

        // The tree after undo/redo is a real tree, not just text.
        Assert.Equal(3, list.ConventionalSystems.Single().Groups.Last().Channels.Count());
        Assert.All(Items(list), c => Assert.Equal("5", c.Delay));
    }

    [Fact]
    public void Undo_keeps_the_same_list_object_and_line_endings()
    {
        var list = FavoritesList.Parse(Original.Replace("\r\n", "\n"));
        var h = new EditHistory(list);
        h.Do("Rename", l => l.Systems.First().Name = "X");
        h.Undo();
        Assert.Equal("\n", list.NewLine);
        Assert.Equal(Original.Replace("\r\n", "\n"), list.ToString());
    }

    [Fact]
    public void A_new_edit_clears_redo()
    {
        var list = Sample();
        var h = new EditHistory(list);
        h.Do("A", l => l.Systems.First().Name = "A");
        h.Undo();
        Assert.True(h.CanRedo);
        h.Do("B", l => l.Systems.First().Name = "B");
        Assert.False(h.CanRedo);
        Assert.Equal("B", h.UndoDescription);
    }

    [Fact]
    public void No_op_changes_are_not_recorded()
    {
        var list = Sample();
        var h = new EditHistory(list);
        var events = 0;
        h.Changed += (_, _) => events++;
        var r = h.Do(l => BulkEditor.Apply(Items(l), BulkField.Delay, "99"), x => x.Description); // rejected value
        Assert.False(r.ValueAccepted);
        Assert.False(h.Do("Nothing", _ => { }));
        Assert.False(h.CanUndo);
        Assert.Equal(0, events);
    }

    [Fact]
    public void A_change_that_throws_is_rolled_back_and_not_recorded()
    {
        var list = Sample();
        var h = new EditHistory(list);
        Assert.Throws<InvalidOperationException>(() => h.Do("Broken", l =>
        {
            l.Systems.First().Name = "half done";
            throw new InvalidOperationException("boom");
        }));
        Assert.Equal(Original, list.ToString());
        Assert.False(h.CanUndo);
    }

    [Fact]
    public void History_is_bounded_and_drops_the_oldest_steps()
    {
        var list = Sample();
        var h = new EditHistory(list, capacity: 3);
        for (var i = 1; i <= 5; i++)
        {
            var n = i;
            h.Do($"Step {n}", l => l.Systems.First().Name = $"Name {n}");
        }
        Assert.Equal(3, h.UndoCount);
        Assert.Equal(new[] { "Step 5", "Step 4", "Step 3" }, h.UndoDescriptions);
        while (h.Undo()) { }
        Assert.Equal("Name 2", list.Systems.First().Name);
    }

    [Fact]
    public void Default_capacity_is_100()
    {
        var list = Sample();
        var h = new EditHistory(list);
        Assert.Equal(100, h.Capacity);
        for (var i = 0; i < 105; i++)
        {
            var n = i;
            h.Do($"S{n}", l => l.Systems.First().Name = $"N{n}");
        }
        Assert.Equal(100, h.UndoCount);
    }

    [Fact]
    public void Changed_event_reports_action_and_description()
    {
        var list = Sample();
        var h = new EditHistory(list);
        var seen = new List<(EditHistoryAction, string?)>();
        h.Changed += (_, e) => seen.Add((e.Action, e.Description));

        h.Do("Rename", l => l.Systems.First().Name = "X");
        h.Undo();
        h.Redo();
        h.Clear();

        Assert.Equal(new (EditHistoryAction, string?)[]
        {
            (EditHistoryAction.Done, "Rename"), (EditHistoryAction.Undone, "Rename"),
            (EditHistoryAction.Redone, "Rename"), (EditHistoryAction.Cleared, null),
        }, seen);
        Assert.False(h.CanUndo);
        Assert.Equal("X", list.Systems.First().Name);
    }

    [Fact]
    public void Undo_across_quick_key_number_tag_and_sort_edits()
    {
        var list = Sample();
        var h = new EditHistory(list);
        h.Do("Sort", l => ChannelSorter.Sort(l.ConventionalSystems.Single().Groups.First(), ChannelSortKey.Frequency));
        h.Do("Renumber", l => NumberTags.RenumberChannels(l.TrunkSystems.Single(), 10));
        h.Do("Quick key", l => QuickKeyPlanner.Assign(l.TrunkSystems.Single().Groups.Single(), 5));
        Assert.Equal(3, h.UndoCount);
        while (h.Undo()) { }
        Assert.Equal(Original, list.ToString());
    }
}
