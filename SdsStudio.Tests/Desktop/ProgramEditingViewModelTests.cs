using Avalonia.Input;
using SdsStudio.Core;
using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Desktop;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Tests.Core;

namespace SdsStudio.Tests.Desktop;

/// <summary>
/// Program tab Phase 6 editing tools (bulk edit, cut/copy/paste, undo/redo, quick-key planner,
/// sort, number tags), driven through <see cref="ProgramViewModel"/> on a temp copy of the
/// fixture card (sample_favorites.hpd + f_list.cfg).
/// </summary>
public sealed class ProgramEditingViewModelTests : IAsyncDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SdsStudioProgramTests_" + Guid.NewGuid().ToString("N"));
    private readonly TempApp _t = TempApp.Create();
    private readonly List<object?> _editedBy = new();

    private string Favorites => Path.Combine(_root, "card", SdCard.DataFolderName, "favorites_lists");
    private string ListPath(string file) => Path.Combine(Favorites, file);
    private static string SampleText => EditingCloneClipboardTests.SampleText();

    /// <summary>
    /// Copies the fixture card; with <paramref name="twoLists"/> a second list "Second" (f_000002.hpd, also quick key 1) is added;
    /// with <paramref name="withProfile"/> the fixture profile.cfg goes in too ([QuickKeys]: key 0 On, keys 1-99 Off).
    /// </summary>
    private ProgramViewModel Open(bool twoLists = false, bool withProfile = false)
    {
        Directory.CreateDirectory(Favorites);
        if (withProfile) File.Copy(HpdFileTests.Fixture("profile.cfg"), Path.Combine(_root, "card", SdCard.DataFolderName, "profile.cfg"));
        var flist = File.ReadAllText(HpdFileTests.Fixture("f_list.cfg"), HpdFile.FileEncoding);
        if (twoLists)
        {
            var line = flist.Split('\n').Select(l => l.TrimEnd('\r')).Single(l => l.StartsWith("F-List\t", StringComparison.Ordinal));
            flist = flist.TrimEnd('\r', '\n') + "\r\n" + line.Replace("My Local\tf_000001.hpd", "Second\tf_000002.hpd") + "\r\n";
            File.Copy(HpdFileTests.Fixture("sample_favorites.hpd"), ListPath("f_000002.hpd"));
        }
        File.WriteAllText(ListPath("f_list.cfg"), flist, HpdFile.FileEncoding);
        File.Copy(HpdFileTests.Fixture("sample_favorites.hpd"), ListPath("f_000001.hpd"));

        var vm = new ProgramViewModel(_t.App);
        _t.App.ListEdited += s => _editedBy.Add(s);
        vm.LoadCard(Path.Combine(_root, "card"));
        Assert.True(vm.HasList);
        return vm;
    }

    public async ValueTask DisposeAsync()
    {
        await _t.DisposeAsync();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* best effort temp cleanup */ }
    }

    private static TreeNodeViewModel TreeNode(ProgramViewModel vm, string name) =>
        vm.Tree.SelectMany(t => t.Descendants()).Single(n => n.Node.Name == name);

    private static void SelectTree(ProgramViewModel vm, params string[] names) =>
        vm.SetTreeSelection(names.Select(n => TreeNode(vm, n)).ToList());

    private static void SelectAllChannels(ProgramViewModel vm) => vm.SetChannelSelection(vm.Channels.ToList());

    private static FavoritesList Current(ProgramViewModel vm, TempApp t) => t.App.CurrentList!;

    // ------------------------------------------------------------------ multi-select + bulk edit

    [Fact]
    public void Selecting_a_system_lists_all_its_departments_channels_and_two_selected_open_bulk_edit()
    {
        var vm = Open();
        SelectTree(vm, "Sample County");
        Assert.Equal(new[] { "Fire Dispatch", "Fire Tac 2", "KE4CON Simplex" }, vm.Channels.Select(c => c.Name));
        Assert.All(vm.Channels, c => Assert.True(c.ShowDepartment));
        Assert.True(vm.ShowChannelEditor); // first row auto-selected
        Assert.False(vm.ShowBulkEdit);

        vm.SetChannelSelection(vm.Channels.Take(2).ToList());
        Assert.True(vm.ShowBulkEdit);
        Assert.False(vm.ShowChannelEditor);
        Assert.Equal("Changes 2 channels.", vm.BulkEdit.TargetSummary);
        Assert.Equal(EditPane.Channels, vm.ActivePane);
        Assert.Equal("Selected: 2 channels", vm.SelectionSummary);
    }

    [Fact]
    public void Bulk_edit_sets_delay_on_every_selected_item_as_one_undoable_step()
    {
        var vm = Open();
        SelectTree(vm, "Sample County", "Sample P25");
        SelectAllChannels(vm);
        Assert.Equal(5, vm.SelectedChannels.Count);

        vm.BulkEdit.SelectedField = vm.BulkEdit.Fields.Single(f => f.Field == BulkField.Delay);
        vm.BulkEdit.Value = "5";
        vm.BulkEdit.ApplyCommand.Execute(null);

        var list = Current(vm, _t);
        Assert.All(list.AllChannels(), x => Assert.Equal("5", x.Channel.Delay));
        Assert.All(list.AllTalkgroups(), x => Assert.Equal("5", x.Talkgroup.Delay));
        Assert.All(vm.SelectedChannels, c => Assert.Equal("5", c.Delay)); // rows re-read
        Assert.False(vm.BulkEdit.HasError);
        Assert.StartsWith("Set Delay to 5 on 5 items: 5 changed", vm.BulkEdit.ResultSummary);
        Assert.Equal(5, vm.BulkEdit.Results.Count(r => r.IsChanged));
        Assert.True(vm.IsDirty);
        Assert.True(_t.App.IsDirty);
        Assert.Contains(vm, _editedBy);
        Assert.True(vm.CanUndo);
        Assert.Equal("Undo: Set Delay to 5 on 5 items (Ctrl+Z)", vm.UndoTip);

        vm.UndoCommand.Execute(null);
        Assert.Equal(SampleText, list.ToString());
        Assert.False(vm.IsDirty); // back to what is on the card
    }

    [Fact]
    public void Bulk_edit_reports_unchanged_and_not_applicable_items()
    {
        var vm = Open();
        SelectTree(vm, "Sample County", "Sample P25");
        SelectAllChannels(vm);
        vm.BulkEdit.SelectedField = vm.BulkEdit.Fields.Single(f => f.Field == BulkField.Modulation);
        vm.BulkEdit.Value = "nfm";
        vm.BulkEdit.ApplyCommand.Execute(null);

        // Fire Dispatch / Fire Tac 2 are already NFM, KE4CON Simplex is FM, talkgroups have no modulation.
        Assert.Equal("Set Modulation to NFM on 1 item: 1 changed, 2 already had Modulation NFM, 2 skipped (no Modulation setting).", vm.BulkEdit.ResultSummary);
        Assert.Equal(2, vm.BulkEdit.Results.Count(r => r.StatusText == "Skipped"));
        Assert.Equal("NFM", Current(vm, _t).AllChannels().Single(x => x.Channel.Name == "KE4CON Simplex").Channel.Modulation);
    }

    [Theory]
    [InlineData(BulkField.Delay, "7", "not allowed for Delay")]
    [InlineData(BulkField.AlertTone, "0", "not allowed for Alert Tone")]
    [InlineData(BulkField.ServiceType, "5", "not a service type on the spec's Service Type sheet")]
    public void Bulk_edit_rejection_is_shown_plainly_and_changes_nothing(BulkField field, string value, string expected)
    {
        var vm = Open();
        SelectTree(vm, "Sample County");
        SelectAllChannels(vm);
        vm.BulkEdit.SelectedField = vm.BulkEdit.Fields.Single(f => f.Field == field);
        vm.BulkEdit.Value = value;
        vm.BulkEdit.ApplyCommand.Execute(null);

        Assert.True(vm.BulkEdit.HasError);
        Assert.Contains(expected, vm.BulkEdit.Error);
        Assert.Equal("Nothing was changed (3 channels left as they were).", vm.BulkEdit.ResultSummary);
        Assert.Empty(vm.BulkEdit.Results);
        Assert.Equal(SampleText, Current(vm, _t).ToString());
        Assert.False(vm.CanUndo);
        Assert.False(vm.IsDirty);
        Assert.DoesNotContain(vm, _editedBy);
    }

    [Fact]
    public void Bulk_edit_value_suggestions_come_from_the_spec()
    {
        var vm = Open();
        vm.BulkEdit.SelectedField = vm.BulkEdit.Fields.Single(f => f.Field == BulkField.AlertPattern);
        Assert.Equal(new[] { "On", "Slow Blink", "Fast Blink" }, vm.BulkEdit.Suggestions);
        vm.BulkEdit.SelectedField = vm.BulkEdit.Fields.Single(f => f.Field == BulkField.ServiceType);
        Assert.Contains("Law Dispatch", vm.BulkEdit.Suggestions);
        Assert.Equal(13, vm.BulkEdit.Fields.Count); // every BulkField is offered
    }

    [Fact]
    public void Avoid_and_unavoid_apply_to_selected_tree_items()
    {
        var vm = Open();
        SelectTree(vm, "Fire", "Law");
        vm.AvoidSelectedCommand.Execute(null);
        Assert.True(TreeNode(vm, "Fire").Node.Avoid);
        Assert.True(TreeNode(vm, "Law").Node.Avoid);
        Assert.EndsWith("⊘", TreeNode(vm, "Fire").Label);
        vm.UnavoidSelectedCommand.Execute(null);
        Assert.Equal(SampleText, Current(vm, _t).ToString());
        Assert.Equal(new[] { "Fire", "Law" }, vm.SelectedNodes.Select(s => s.Node.Name)); // selection kept across the rebuild
    }

    // ------------------------------------------------------------------ undo / redo

    [Fact]
    public void Undo_redo_round_trip_rereads_the_tree_and_keeps_the_selection()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        SelectAllChannels(vm);
        var oldFire = vm.SelectedNode!.Node;
        vm.BulkEdit.SelectedField = vm.BulkEdit.Fields.Single(f => f.Field == BulkField.AlertColor);
        vm.BulkEdit.Value = "red";
        vm.BulkEdit.ApplyCommand.Execute(null);
        var edited = Current(vm, _t).ToString();
        _editedBy.Clear();

        vm.UndoCommand.Execute(null);
        Assert.Equal(SampleText, Current(vm, _t).ToString());
        // The list was rebuilt in place: the tree holds new node objects, found again by position.
        Assert.NotSame(oldFire, vm.SelectedNode!.Node);
        Assert.Same(Current(vm, _t).ConventionalSystems.Single().Groups.First(), vm.SelectedNode.Node);
        Assert.Equal(new[] { "Fire Dispatch", "Fire Tac 2" }, vm.SelectedChannels.Select(c => c.Name));
        Assert.All(vm.SelectedChannels, c => Assert.Equal("Off", ((ConventionalChannel)c.Node).AlertColor));
        Assert.Contains(vm, _editedBy); // Map and the dirty flag hear about undo too
        Assert.True(vm.CanRedo);
        Assert.Equal("Redo: Set Alert Light Color to Red on 2 items (Ctrl+Y)", vm.RedoTip);
        Assert.StartsWith("Undone: Set Alert Light Color", vm.Status);

        vm.RedoCommand.Execute(null);
        Assert.Equal(edited, Current(vm, _t).ToString());
        Assert.Equal("Fire", vm.SelectedNode!.Node.Name);
        Assert.Equal(2, vm.SelectedChannels.Count);
        Assert.False(vm.CanRedo);
    }

    [Fact]
    public void Existing_edits_go_through_history()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        var row = vm.SelectedChannel!;
        row.Name = "Renamed";
        Assert.Equal("Undo: Rename 'Fire Dispatch' to 'Renamed' (Ctrl+Z)", vm.UndoTip);

        vm.NewName = "Dept X";
        vm.AddDepartmentCommand.Execute(null);
        Assert.Equal("Dept X", vm.SelectedNode!.Node.Name);
        vm.NewFrequencyOrTgid = "155.1";
        vm.AddChannelCommand.Execute(null);
        Assert.Equal(155_100_000, ((ConventionalChannel)vm.SelectedChannel!.Node).FrequencyHz);
        vm.DeleteNodeCommand.Execute(null);
        Assert.DoesNotContain(vm.Tree.SelectMany(t => t.Descendants()), n => n.Node.Name == "Dept X");

        while (vm.CanUndo) vm.UndoCommand.Execute(null);
        Assert.Equal(SampleText, Current(vm, _t).ToString());
    }

    [Fact]
    public void Viewing_a_channel_does_not_mark_the_list_dirty()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        var row = vm.SelectedChannel!;
        row.Delay = row.Delay;   // what a ComboBox does when it first binds
        row.Name = row.Name;
        Assert.False(vm.IsDirty);
        Assert.False(vm.CanUndo);
        Assert.Empty(_editedBy);
    }

    [Fact]
    public void Undoing_a_delete_brings_back_and_reselects_the_channels()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        SelectAllChannels(vm);
        vm.DeleteSelectionCommand.Execute(null);
        Assert.Empty(vm.Channels);
        vm.UndoCommand.Execute(null);
        Assert.Equal(new[] { "Fire Dispatch", "Fire Tac 2" }, vm.Channels.Select(c => c.Name));
        Assert.Equal("Fire", vm.SelectedNode!.Node.Name);
    }

    [Fact]
    public void Edit_from_another_tab_refreshes_the_tree_and_clears_history()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Name = "X";
        Assert.True(vm.CanUndo);

        var map = new object();
        Current(vm, _t).AddConventionalSystem("Added by Map");
        _t.App.NotifyListEdited(map);

        Assert.Contains(vm.Tree, t => t.Node.Name == "Added by Map");
        Assert.False(vm.CanUndo);
        Assert.Equal("Fire", vm.SelectedNode!.Node.Name); // selection kept
        Assert.Contains("history was cleared", vm.Status);
        Assert.True(vm.IsDirty);
    }

    [Fact]
    public async Task Import_that_adds_nothing_keeps_the_undo_history()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Name = "X";
        Assert.True(vm.CanUndo);
        var notChirp = Path.Combine(_root, "not_chirp.csv");
        File.WriteAllText(notChirp, "Name,Phone\r\nJim,555-0100\r\n");

        await new ImportChirpViewModel(_t.App) { FilePath = notChirp }.ImportAsync(CancellationToken.None);

        Assert.True(vm.CanUndo);
        Assert.DoesNotContain(_editedBy, s => s is ImportChirpViewModel);
        Assert.DoesNotContain("history was cleared", vm.Status);
    }

    // ------------------------------------------------------------------ cut / copy / paste

    [Fact]
    public async Task Copy_channels_and_paste_into_another_department()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        SelectAllChannels(vm);
        await vm.CopyCommand.ExecuteAsync(null);
        Assert.Equal("Clipboard: 2 channels", vm.ClipboardSummary);

        SelectTree(vm, "Ham");
        await vm.PasteCommand.ExecuteAsync(null);

        var ham = Current(vm, _t).ConventionalSystems.Single().Groups.Last();
        Assert.Equal(new[] { "KE4CON Simplex", "Fire Dispatch", "Fire Tac 2" }, ham.Channels.Select(c => c.Name));
        Assert.Equal(new[] { "Fire Dispatch", "Fire Tac 2" }, vm.SelectedChannels.Select(c => c.Name)); // pasted rows selected
        Assert.Equal("Pasted 2 channels into 'Ham'.", vm.Status);
        Assert.Equal("Undo: Pasted 2 channels into 'Ham' (Ctrl+Z)", vm.UndoTip);

        vm.UndoCommand.Execute(null);
        Assert.Equal(SampleText, Current(vm, _t).ToString());
    }

    [Fact]
    public async Task Paste_after_a_selected_channel_inserts_right_after_it()
    {
        var vm = Open();
        SelectTree(vm, "Ham");
        await vm.CopyCommand.ExecuteAsync(null); // copies the department
        SelectTree(vm, "Fire");
        vm.SetChannelSelection(new[] { vm.Channels[0] });
        await vm.CutCommand.ExecuteAsync(null);   // Fire Dispatch, from the channel list
        Assert.Equal("Clipboard: 1 channel", vm.ClipboardSummary);
        Assert.Equal(new[] { "Fire Tac 2" }, vm.Channels.Select(c => c.Name));

        vm.SetChannelSelection(new[] { vm.Channels[0] });
        await vm.PasteCommand.ExecuteAsync(null);
        Assert.Equal(new[] { "Fire Tac 2", "Fire Dispatch" }, vm.Channels.Select(c => c.Name));
    }

    [Fact]
    public async Task Paste_into_the_wrong_kind_of_target_says_why_and_changes_nothing()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        vm.SetChannelSelection(new[] { vm.Channels[0] });
        await vm.CopyCommand.ExecuteAsync(null);
        SelectTree(vm, "Law");
        await vm.PasteCommand.ExecuteAsync(null);
        Assert.Equal("Can't paste here. Channels can only be pasted into a conventional department (C-Group).", vm.Status);
        Assert.Equal(SampleText, Current(vm, _t).ToString());
        Assert.False(vm.CanUndo);
    }

    [Fact]
    public async Task Cut_a_department_from_one_list_and_paste_into_another_then_save_both()
    {
        var vm = Open(twoLists: true);
        Assert.Equal(2, vm.Lists.Count);
        SelectTree(vm, "Fire");
        await vm.CutCommand.ExecuteAsync(null);
        Assert.DoesNotContain(vm.Tree.SelectMany(t => t.Descendants()), n => n.Node.Name == "Fire");
        Assert.Equal("Sample County", vm.SelectedNode!.Node.Name); // parent selected after a tree cut

        vm.SelectedList = vm.Lists[1];
        Assert.Equal("Second", _t.App.CurrentEntry!.UserName);
        SelectTree(vm, "Sample County");
        await vm.PasteCommand.ExecuteAsync(null);
        var second = Current(vm, _t);
        Assert.Equal(new[] { "Fire", "Ham", "Fire" }, second.ConventionalSystems.Single().Groups.Select(g => g.Name));
        Assert.Equal("Fire", vm.SelectedNode!.Node.Name);
        Assert.Same(second.ConventionalSystems.Single().Groups.Last(), vm.SelectedNode.Node);

        // Going back to the first list keeps its unsaved cut (and its own undo history).
        vm.SelectedList = vm.Lists[0];
        Assert.Equal(new[] { "Ham" }, Current(vm, _t).ConventionalSystems.Single().Groups.Select(g => g.Name));
        Assert.Equal("Undo: Cut 1 conventional department (Ctrl+Z)", vm.UndoTip);
        Assert.True(vm.IsDirty);

        vm.SaveCommand.Execute(null);
        Assert.False(vm.IsDirty);
        Assert.StartsWith("Saved f_000001.hpd, f_000002.hpd.", vm.Status);
        Assert.Equal(new[] { "Ham" }, FavoritesList.Load(ListPath("f_000001.hpd")).ConventionalSystems.Single().Groups.Select(g => g.Name));
        Assert.Equal(new[] { "Fire", "Ham", "Fire" }, FavoritesList.Load(ListPath("f_000002.hpd")).ConventionalSystems.Single().Groups.Select(g => g.Name));
    }

    [Fact]
    public async Task System_clipboard_text_from_another_window_can_be_pasted()
    {
        var vm = Open();
        string? systemClipboard = null;
        vm.WriteSystemClipboard = t => { systemClipboard = t; return Task.CompletedTask; };
        vm.ReadSystemClipboard = () => Task.FromResult(systemClipboard);

        SelectTree(vm, "Sample P25");
        await vm.CopyCommand.ExecuteAsync(null);
        Assert.StartsWith("TargetModel\tBCDx36HP\r\nFormatVersion\t1.00\r\nTrunk\t", systemClipboard);

        // Text copied in another SDS Studio window: two channel lines.
        var lines = Current(vm, _t).AllChannels().Take(2).Select(x => x.Channel.Record.ToLine());
        systemClipboard = string.Join("\n", lines) + "\n";
        SelectTree(vm, "Ham");
        await vm.PasteCommand.ExecuteAsync(null);
        Assert.Equal(3, Current(vm, _t).ConventionalSystems.Single().Groups.Last().Channels.Count());

        systemClipboard = "not favorites text";
        await vm.PasteCommand.ExecuteAsync(null); // falls back to the in-app clipboard (the two channels)
        Assert.Equal(5, Current(vm, _t).ConventionalSystems.Single().Groups.Last().Channels.Count());
    }

    // ------------------------------------------------------------------ validation still blocks saving

    [Fact]
    public void Validation_errors_block_saving()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Delay = "7"; // not a spec value
        vm.SaveCommand.Execute(null);
        Assert.StartsWith("Not saved — fix the errors listed below first.", vm.Status);
        Assert.Contains(vm.Issues, i => i.Severity == SdsStudio.Core.Validation.Severity.Error && i.Message.Contains("Delay"));
        Assert.Equal(SampleText, File.ReadAllText(ListPath("f_000001.hpd"), HpdFile.FileEncoding));

        vm.UndoCommand.Execute(null);
        vm.SelectedChannel!.Delay = "5";
        vm.SaveCommand.Execute(null);
        Assert.StartsWith("Saved f_000001.hpd.", vm.Status);
    }

    // ------------------------------------------------------------------ quick-key planner

    [Fact]
    public void Quick_key_planner_shows_systems_and_highlights_a_conflict()
    {
        var vm = Open();
        var qk = vm.QuickKeys;
        Assert.Equal(QuickKeyScope.System, qk.SelectedScope.Scope);
        Assert.Equal("Systems in My Local", qk.Title);
        Assert.Equal(100, qk.Cells.Count);
        Assert.Equal("Sample County", qk.Cells[1].Caption);
        Assert.Equal("Sample P25", qk.Cells[2].Caption);
        Assert.False(qk.HasConflicts);
        Assert.True(qk.Cells[1].IsUsed);
        Assert.False(qk.Cells[0].IsUsed);

        qk.SelectCellCommand.Execute(qk.Cells[2]);
        Assert.Equal("Sample P25", qk.SelectedItem!.Name);
        Assert.Equal("Quick key 2 is used by Sample P25 (trunked system).", qk.SelectedKeyText);
        qk.SelectCellCommand.Execute(qk.Cells[1]);   // the picked item stays; the click picks the destination
        Assert.Equal("Sample P25", qk.SelectedItem!.Name);
        Assert.Equal("Move 'Sample P25' to key 1", qk.AssignButtonText);
        qk.AssignToSelectedKeyCommand.Execute(null);

        Assert.True(qk.Cells[1].IsConflict);
        Assert.Equal("2 items!", qk.Cells[1].Caption);
        Assert.False(qk.Cells[2].IsUsed);
        Assert.True(qk.HasConflicts);
        Assert.Equal("Quick key 1 is used by 2 items: 'Sample County', 'Sample P25'.", Assert.Single(qk.Conflicts));
        Assert.All(qk.Items, i => Assert.True(i.IsConflict));
        Assert.Contains("1 conflict(s)", qk.Summary);
        Assert.Contains("that is a conflict", vm.Status);
        Assert.Equal(2, qk.SelectedKeyUsers.Count);

        vm.UndoCommand.Execute(null); // planner re-reads the list after undo
        Assert.False(qk.HasConflicts);
        Assert.Equal("Sample P25", qk.Cells[2].Caption);
    }

    [Fact]
    public void Picking_a_destination_key_keeps_the_picked_item_even_when_a_list_box_clears_it()
    {
        var vm = Open();
        var qk = vm.QuickKeys;
        // A ListBox bound to SelectedKeyUsers + SelectedItem sets SelectedItem to null when its items are cleared.
        qk.SelectedKeyUsers.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset) qk.SelectedItem = null;
        };
        qk.SelectCellCommand.Execute(qk.Cells[2]);
        qk.SelectCellCommand.Execute(qk.Cells[1]);
        Assert.Equal("Sample P25", qk.SelectedItem?.Name);
        Assert.True(qk.AssignToSelectedKeyCommand.CanExecute(null));
    }

    [Fact]
    public void Quick_key_next_free_and_turn_off()
    {
        var vm = Open();
        var qk = vm.QuickKeys;
        qk.SelectedItem = qk.Items.Single(i => i.Name == "Sample P25");
        qk.TurnOffCommand.Execute(null);
        Assert.Equal("Off", Current(vm, _t).TrunkSystems.Single().QuickKey);
        Assert.Equal("Off", qk.SelectedItem!.KeyText);
        qk.AssignNextFreeCommand.Execute(null);
        Assert.Equal("0", Current(vm, _t).TrunkSystems.Single().QuickKey);
        Assert.True(qk.Cells[0].IsSelected);
    }

    [Fact]
    public void Department_scope_follows_the_tree_selection_and_shows_scanner_status()
    {
        var vm = Open();
        var qk = vm.QuickKeys;
        SelectTree(vm, "Law");
        qk.SelectedScope = qk.Scopes.Single(s => s.Scope == QuickKeyScope.Department);
        Assert.Equal("Departments in Sample P25", qk.Title);
        Assert.Equal(2, qk.Items.Count); // the site and the T-Group, both Off
        Assert.All(qk.Cells, c => Assert.False(c.IsSwitchedOff)); // DQKs_Status is all On

        vm.SetTreeSelection(Array.Empty<TreeNodeViewModel>());
        Assert.False(qk.HasPlan);
        Assert.Contains("Select a system", qk.EmptyMessage);

        SelectTree(vm, "Fire", "Law");
        qk.SelectedTreeItemsNextFreeCommand.Execute(null);
        // Each department gets the lowest free key in its own system: Ham already has 1 in Sample County.
        Assert.Equal("0", Current(vm, _t).ConventionalSystems.Single().Groups.First().QuickKey);
        Assert.Equal("0", Current(vm, _t).TrunkSystems.Single().Groups.Single().QuickKey);
        qk.SelectedTreeItemsOffCommand.Execute(null);
        Assert.Equal(SampleText, Current(vm, _t).ToString());
    }

    [Fact]
    public void Favorites_list_scope_shows_list_conflicts_and_saves_f_list()
    {
        var vm = Open(twoLists: true);
        var qk = vm.QuickKeys;
        qk.SelectedScope = qk.Scopes.Single(s => s.Scope == QuickKeyScope.FavoritesList);
        Assert.Equal("Favorites lists", qk.Title);
        Assert.True(qk.Cells[1].IsConflict); // both lists use key 1

        qk.SelectedItem = qk.Items.Single(i => i.Name == "Second");
        qk.AssignNextFreeCommand.Execute(null);
        Assert.False(qk.HasConflicts);
        Assert.Contains("Undo does not cover favorites-list keys", vm.Status);
        Assert.True(vm.IsDirty);

        vm.SaveCommand.Execute(null);
        Assert.Contains("f_list.cfg", vm.Status);
        var saved = FavoritesIndex.Load(ListPath("f_list.cfg"));
        Assert.Equal(new[] { "1", "0" }, saved.Entries.Select(e => e.QuickKey));
        Assert.Equal(116, saved.Entries[1].Record.Fields.Count); // only the quick-key column changed
    }

    [Fact]
    public void Favorites_list_scope_fades_keys_switched_off_in_profile_cfg()
    {
        // Regression: the planner never passed profile.cfg, so no favorites-list key ever showed as off.
        var vm = Open(twoLists: true, withProfile: true);
        var qk = vm.QuickKeys;
        qk.SelectedScope = qk.Scopes.Single(s => s.Scope == QuickKeyScope.FavoritesList);
        Assert.True(qk.Cells[1].IsUsed);
        Assert.True(qk.Cells[1].IsSwitchedOff);          // F-Qkey_01 is Off in profile.cfg
        Assert.Contains("Scanner status: Off.", qk.Cells[1].Tip);
        Assert.False(qk.Cells[0].IsSwitchedOff);         // F-Qkey_00 is On
        Assert.Contains("Scanner status: On.", qk.Cells[0].Tip);

        // The system scope still reads its status from the list's own f_list.cfg S-Qkey columns (all On here).
        qk.SelectedScope = qk.Scopes.Single(s => s.Scope == QuickKeyScope.System);
        Assert.All(qk.Cells, c => Assert.False(c.IsSwitchedOff));
    }

    [Fact]
    public void Favorites_list_scope_without_profile_cfg_shows_no_status()
    {
        var vm = Open();
        var qk = vm.QuickKeys;
        qk.SelectedScope = qk.Scopes.Single(s => s.Scope == QuickKeyScope.FavoritesList);
        Assert.All(qk.Cells, c => Assert.False(c.IsSwitchedOff));
        Assert.DoesNotContain("Scanner status", qk.Cells[1].Tip);
    }

    // ------------------------------------------------------------------ unsaved-changes prompt

    private static Func<PendingChangesSummary, Task<PendingChangesChoice>> Answer(PendingChangesChoice choice, List<PendingChangesSummary> asked) =>
        p => { asked.Add(p); return Task.FromResult(choice); };

    [Fact]
    public async Task No_unsaved_changes_means_no_prompt()
    {
        var vm = Open();
        Assert.False(vm.PendingChanges().HasChanges);
        var asked = new List<PendingChangesSummary>();
        Assert.Equal(PendingChangesOutcome.Continue, await vm.ResolvePendingChangesAsync(Answer(PendingChangesChoice.Cancel, asked)));
        Assert.Empty(asked);
    }

    [Fact]
    public void Pending_changes_name_every_changed_list_and_f_list()
    {
        var vm = Open(twoLists: true);
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Name = "Edited in My Local";
        vm.SelectedList = vm.Lists.Single(e => e.UserName == "Second");
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Name = "Edited in Second";

        var pending = vm.PendingChanges();
        Assert.Equal(new[] { "My Local", "Second" }, pending.ListNames);
        Assert.False(pending.QuickKeysChanged);
        Assert.Equal("You have unsaved changes in 2 favorites lists: My Local, Second. Save them to the card before continuing?", pending.Message);

        var qk = vm.QuickKeys;
        qk.SelectedScope = qk.Scopes.Single(s => s.Scope == QuickKeyScope.FavoritesList);
        qk.SelectedItem = qk.Items.Single(i => i.Name == "Second");
        qk.AssignNextFreeCommand.Execute(null);
        Assert.Equal("You have unsaved changes in 2 favorites lists: My Local, Second, and in the favorites-list quick keys (f_list.cfg). Save them to the card before continuing?",
            vm.PendingChanges().Message);
    }

    [Fact]
    public void Pending_changes_include_edits_made_by_another_tab()
    {
        var vm = Open(twoLists: true);
        Current(vm, _t).AddConventionalSystem("Added by Map");   // the Map tab edits the open list in place
        _t.App.NotifyListEdited(new object());
        Assert.Equal("You have unsaved changes in 1 favorites list: My Local. Save them to the card before continuing?", vm.PendingChanges().Message);
    }

    [Fact]
    public void Pending_changes_for_f_list_quick_keys_alone()
    {
        var vm = Open(twoLists: true);
        var qk = vm.QuickKeys;
        qk.SelectedScope = qk.Scopes.Single(s => s.Scope == QuickKeyScope.FavoritesList);
        qk.SelectedItem = qk.Items.Single(i => i.Name == "Second");
        qk.AssignNextFreeCommand.Execute(null);
        var pending = vm.PendingChanges();
        Assert.Empty(pending.ListNames);
        Assert.True(pending.QuickKeysChanged);
        Assert.Equal("You have unsaved changes to the favorites-list quick keys (f_list.cfg). Save them to the card before continuing?", pending.Message);
    }

    [Fact]
    public async Task Dont_save_continues_without_writing_and_cancel_keeps_the_changes()
    {
        var vm = Open();
        var before = File.ReadAllText(ListPath("f_000001.hpd"));
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Name = "X";

        var asked = new List<PendingChangesSummary>();
        Assert.Equal(PendingChangesOutcome.Cancelled, await vm.ResolvePendingChangesAsync(Answer(PendingChangesChoice.Cancel, asked)));
        Assert.Equal(new[] { "My Local" }, Assert.Single(asked).ListNames);
        Assert.True(vm.IsDirty);
        Assert.True(vm.CanUndo);                         // nothing touched
        Assert.Equal("Cancelled — your unsaved changes are still here.", vm.Status);

        Assert.Equal(PendingChangesOutcome.Continue, await vm.ResolvePendingChangesAsync(Answer(PendingChangesChoice.DontSave, asked)));
        Assert.Equal(2, asked.Count);
        Assert.Equal(before, File.ReadAllText(ListPath("f_000001.hpd")));  // card untouched

        vm.LoadCard(Path.Combine(_root, "card"));        // what "Open SD card" does after Don't save
        Assert.False(vm.IsDirty);
        Assert.Equal("Fire Dispatch", Current(vm, _t).AllChannels().First().Channel.Name);
    }

    [Fact]
    public async Task Save_goes_through_the_normal_save_path()
    {
        var vm = Open(twoLists: true);
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Name = "Saved by prompt";
        var asked = new List<PendingChangesSummary>();

        Assert.Equal(PendingChangesOutcome.Continue, await vm.ResolvePendingChangesAsync(Answer(PendingChangesChoice.Save, asked)));
        Assert.Single(asked);
        Assert.False(vm.IsDirty);
        Assert.False(_t.App.IsDirty);
        Assert.StartsWith("Saved f_000001.hpd.", vm.Status);
        Assert.Contains("Saved by prompt", File.ReadAllText(ListPath("f_000001.hpd"), HpdFile.FileEncoding));
        Assert.NotEmpty(Directory.GetDirectories(Path.Combine(_root, "card", SdCard.BackupFolderName))); // backed up first, as Save to card does
        Assert.False(vm.PendingChanges().HasChanges);
    }

    [Fact]
    public async Task Save_blocked_by_validation_errors_stays_put()
    {
        var vm = Open();
        var before = File.ReadAllText(ListPath("f_000001.hpd"));
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Delay = "7"; // not a spec value: a validation error

        Assert.False(await vm.SaveAllAsync());
        Assert.Equal(PendingChangesOutcome.SaveBlocked,
            await vm.ResolvePendingChangesAsync(Answer(PendingChangesChoice.Save, new List<PendingChangesSummary>())));
        Assert.StartsWith("Not saved — fix the errors listed below first.", vm.Status);
        Assert.True(vm.IsDirty);
        Assert.Equal(before, File.ReadAllText(ListPath("f_000001.hpd")));
    }

    [Fact]
    public async Task Save_that_cannot_write_the_card_is_reported_not_thrown()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Name = "X";
        Directory.Delete(Favorites, recursive: true);   // the card was pulled out
        File.WriteAllText(Favorites, "");               // ...and something odd sits where the folder was

        Assert.False(await vm.SaveAllAsync());
        Assert.StartsWith("Not saved — couldn't write to the card:", vm.Status);
        Assert.True(vm.IsDirty);
    }

    // ------------------------------------------------------------------ sort + number tags

    [Fact]
    public void Sort_selected_department_by_frequency_and_undo()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        vm.SortCommand.Execute("Frequency");
        Assert.Equal(new[] { "Fire Tac 2", "Fire Dispatch" }, vm.Channels.Select(c => c.Name));
        Assert.Equal("Sorted 'Fire' by frequency.", vm.Status);
        Assert.Equal("Undo: Sort 'Fire' by frequency (Ctrl+Z)", vm.UndoTip);
        vm.UndoCommand.Execute(null);
        Assert.Equal(new[] { "Fire Dispatch", "Fire Tac 2" }, vm.Channels.Select(c => c.Name));
    }

    [Fact]
    public void Sort_skips_departments_that_cannot_use_the_key()
    {
        var vm = Open();
        SelectTree(vm, "Fire", "Law");
        vm.SortCommand.Execute("Tgid-desc");
        Assert.Equal(new[] { "Sheriff Tac", "Sheriff Dispatch" }, Current(vm, _t).TrunkSystems.Single().Groups.Single().Talkgroups.Select(t => t.Name));
        Assert.Contains("Skipped 1: Only trunked departments can be sorted by TGID.", vm.Status);
    }

    [Fact]
    public void Renumber_number_tags_of_the_selected_system()
    {
        var vm = Open();
        SelectTree(vm, "Fire");
        Assert.Equal("Renumbers every channel and talkgroup in: Sample County", vm.RenumberTargetText);
        vm.RenumberStart = "10";
        vm.RenumberStep = "5";
        vm.RenumberChannelsCommand.Execute(null);
        Assert.Equal(new[] { "10", "15", "20" }, Current(vm, _t).AllChannels().Select(x => x.Channel.NumberTag));
        Assert.Equal(new[] { "10", "15" }, vm.Channels.Select(c => c.NumberTag)); // Fire's rows re-read
        Assert.StartsWith("Numbered 3 items in 'Sample County' 10-20", vm.Status);

        vm.RenumberStart = "x";
        vm.RenumberChannelsCommand.Execute(null);
        Assert.StartsWith("Enter whole numbers", vm.Status);
    }

    [Fact]
    public void Duplicate_number_tags_are_listed()
    {
        var vm = Open();
        Assert.False(vm.HasNumberTagProblems);
        SelectTree(vm, "Ham");
        vm.SelectedChannel!.NumberTag = "1"; // same as Fire Dispatch
        Assert.True(vm.HasNumberTagProblems);
        Assert.Equal("Sample County: Number tag 1 is used by 2 items: 'Fire Dispatch', 'KE4CON Simplex'.", Assert.Single(vm.NumberTagProblems));
    }

    // ------------------------------------------------------------------ keyboard

    [Fact]
    public async Task Keyboard_shortcuts_map_to_the_editing_commands()
    {
        var vm = Open();
        var map = vm.Shortcuts(KeyModifiers.Control).ToDictionary(s => (s.Key, s.Modifiers), s => s.Command);
        Assert.Same(vm.UndoCommand, map[(Key.Z, KeyModifiers.Control)]);
        Assert.Same(vm.RedoCommand, map[(Key.Y, KeyModifiers.Control)]);
        Assert.Same(vm.RedoCommand, map[(Key.Z, KeyModifiers.Control | KeyModifiers.Shift)]);
        Assert.Same(vm.CutCommand, map[(Key.X, KeyModifiers.Control)]);
        Assert.Same(vm.CopyCommand, map[(Key.C, KeyModifiers.Control)]);
        Assert.Same(vm.PasteCommand, map[(Key.V, KeyModifiers.Control)]);
        Assert.Equal(Key.Delete, vm.DeleteShortcut.Key);
        Assert.Same(vm.DeleteSelectionCommand, vm.DeleteShortcut.Command);
        Assert.Contains(vm.Shortcuts(KeyModifiers.Meta), s => s.Key == Key.Z && s.Modifiers == KeyModifiers.Meta); // macOS Cmd
        // The view's key handler: Delete only acts on the tree / channel list; other keys anywhere outside text boxes.
        Assert.Same(vm.DeleteSelectionCommand, vm.FindShortcut(Key.Delete, KeyModifiers.None, KeyModifiers.Control, inList: true)!.Command);
        Assert.Null(vm.FindShortcut(Key.Delete, KeyModifiers.None, KeyModifiers.Control, inList: false));
        Assert.Same(vm.UndoCommand, vm.FindShortcut(Key.Z, KeyModifiers.Control, KeyModifiers.Control, inList: false)!.Command);
        Assert.Same(vm.RedoCommand, vm.FindShortcut(Key.Z, KeyModifiers.Meta | KeyModifiers.Shift, KeyModifiers.Meta, inList: true)!.Command);
        Assert.Null(vm.FindShortcut(Key.Z, KeyModifiers.Alt, KeyModifiers.Control, inList: true));

        // Undo/redo availability drives the buttons (and the key bindings) through CanExecute.
        Assert.False(map[(Key.Z, KeyModifiers.Control)].CanExecute(null));
        Assert.False(vm.PasteCommand.CanExecute(null)); // nothing copied, no system clipboard
        SelectTree(vm, "Fire");
        vm.SelectedChannel!.Name = "X";
        Assert.True(map[(Key.Z, KeyModifiers.Control)].CanExecute(null));
        map[(Key.Z, KeyModifiers.Control)].Execute(null);
        Assert.Equal(SampleText, Current(vm, _t).ToString());
        Assert.True(map[(Key.Y, KeyModifiers.Control)].CanExecute(null));
        map[(Key.Z, KeyModifiers.Control | KeyModifiers.Shift)].Execute(null);
        Assert.Equal("X", Current(vm, _t).AllChannels().First().Channel.Name);

        map[(Key.C, KeyModifiers.Control)].Execute(null);
        await Task.Yield();
        Assert.True(map[(Key.V, KeyModifiers.Control)].CanExecute(null));
    }
}
