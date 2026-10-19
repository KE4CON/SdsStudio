using SdsStudio.Core;
using SdsStudio.Core.Backups;
using SdsStudio.Core.Settings;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Tests.Core;

namespace SdsStudio.Tests.Desktop;

/// <summary>The Program tab's "Copy to another card…" and "Backups…" windows, driven through their view-models.</summary>
public sealed class CardToolsViewModelTests : IAsyncDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SdsStudioCardTools_" + Guid.NewGuid().ToString("N"));
    private readonly TempApp _t = TempApp.Create();

    public async ValueTask DisposeAsync()
    {
        await _t.DisposeAsync();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* best effort temp cleanup */ }
    }

    private SdCard Sds100() => CardSyncTests.MakeCard(_root, "sds100", ScannerModel.SDS100,
        ("My Local", CardSyncTests.Sample()),
        ("Hams", CardSyncTests.Simple("Ham", ("2m call", 146_520_000))));

    private SdCard Sds200() => CardSyncTests.MakeCard(_root, "sds200", ScannerModel.SDS200,
        ("My Local", CardSyncTests.Simple("Old", ("Old", 155_000_000))),
        ("Base only", CardSyncTests.Simple("Weather", ("NOAA", 162_550_000))));

    private ProgramViewModel Program(SdCard open)
    {
        var vm = new ProgramViewModel(_t.App);
        vm.LoadCard(open.DataRoot);
        Assert.True(vm.HasCard);
        return vm;
    }

    private static void MakeDirty(ProgramViewModel vm)
    {
        vm.NewName = "Unsaved system";
        vm.AddConventionalSystemCommand.Execute(null);
        Assert.True(vm.IsDirty);
    }

    // ------------------------------------------------------------------ Copy to another card

    [Fact]
    public void Sync_defaults_to_the_open_card_as_source_and_previews_the_target()
    {
        var source = Sds100();
        var target = Sds200();
        var vm = new CardSyncViewModel(Program(source));
        Assert.Equal(source.DataRoot, vm.SourcePath);
        Assert.False(vm.CanApply);

        vm.TargetPath = target.DataRoot;

        Assert.True(vm.HasPreview);
        Assert.True(vm.CanApply);
        Assert.Equal(new[] { "Update", "Add", "Keep" }, vm.Rows.Select(r => r.Action));
        Assert.Equal(new[] { "My Local", "Hams", "Base only" }, vm.Rows.Select(r => r.Name));
        Assert.Contains("SDS100", vm.SourceText);
        Assert.Contains("SDS200", vm.TargetText);
        Assert.False(vm.DeleteExtraLists); // default OFF

        vm.DeleteExtraLists = true;
        Assert.Equal("Remove", vm.Rows.Single(r => r.Name == "Base only").Action);

        vm.CopyToneOuts = true;
        Assert.Contains(vm.Rows, r => r.Name == "Fire tone-outs (scanner setting)");
    }

    [Fact]
    public void Sync_apply_writes_reports_and_leaves_everything_unchanged()
    {
        var source = Sds100();
        var target = Sds200();
        var vm = new CardSyncViewModel(Program(source)) { TargetPath = target.DataRoot };

        vm.ApplyCommand.Execute(null);

        Assert.True(vm.HasReport);
        Assert.Contains("backed up in", vm.Report);
        Assert.Contains("Written: ", vm.Report);
        Assert.False(File.Exists(target.AppDataPath));
        Assert.All(vm.Rows, r => Assert.Contains(r.Action, new[] { "Unchanged", "Keep" }));
        Assert.False(vm.CanApply);
        Assert.StartsWith("Done.", vm.Status);
    }

    [Fact]
    public void Sync_refuses_a_target_open_in_the_Program_tab_with_unsaved_edits()
    {
        var source = Sds100();
        var target = Sds200();
        var program = Program(target); // the SDS200 card is the one open...
        MakeDirty(program);            // ...with unsaved edits
        var before = File.ReadAllBytes(Path.Combine(target.FavoritesFolder, "f_000001.hpd"));
        var vm = new CardSyncViewModel(program) { SourcePath = source.DataRoot, TargetPath = target.DataRoot };

        Assert.True(vm.HasPreview);
        Assert.False(vm.CanApply);
        Assert.Equal(CardSyncViewModel.UnsavedTargetMessage, vm.Status);
        vm.ApplyCommand.Execute(null);
        Assert.Equal(CardSyncViewModel.UnsavedTargetMessage, vm.Status);
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(target.FavoritesFolder, "f_000001.hpd")));
        Assert.False(Directory.Exists(target.BackupRoot));
        Assert.True(program.IsDirty); // edits still there
    }

    [Fact]
    public void Sync_onto_the_open_card_without_edits_reloads_the_Program_tab()
    {
        var source = Sds100();
        var target = Sds200();
        var program = Program(target);
        Assert.Equal(2, program.Lists.Count);
        var vm = new CardSyncViewModel(program) { SourcePath = source.DataRoot, TargetPath = target.DataRoot };
        Assert.True(vm.CanApply);

        vm.ApplyCommand.Execute(null);

        Assert.Equal(new[] { "My Local", "Base only", "Hams" }, program.Lists.Select(e => e.UserName));
        Assert.False(program.IsDirty);
    }

    [Fact]
    public void Sync_warns_when_the_source_has_unsaved_edits_and_refuses_settings_over_dirty_scanner_settings()
    {
        var source = Sds100();
        var target = Sds200();
        var program = Program(source);
        MakeDirty(program);
        var vm = new CardSyncViewModel(program) { TargetPath = target.DataRoot };
        Assert.Contains(vm.Issues, i => i.Path == "(source)" && i.Message.Contains("unsaved changes"));
        Assert.True(vm.CanApply); // the saved lists can still be copied

        var program2 = new ProgramViewModel(_t.App);
        program2.LoadCard(target.DataRoot);
        var dirtySettings = new CardSyncViewModel(program2, () => true) { SourcePath = source.DataRoot, TargetPath = target.DataRoot };
        Assert.True(dirtySettings.CanApply);   // lists only: fine
        dirtySettings.CopyCloseCall = true;
        Assert.False(dirtySettings.CanApply);
        Assert.Equal(CardSyncViewModel.UnsavedSettingsMessage, dirtySettings.Status);
    }

    [Fact]
    public void Sync_with_a_folder_that_is_not_a_card_says_so()
    {
        var vm = new CardSyncViewModel(Program(Sds100()));
        var empty = Directory.CreateDirectory(Path.Combine(_root, "blank")).FullName;
        vm.TargetPath = empty;
        Assert.False(vm.HasPreview);
        Assert.Contains("No BCDx36HP data", vm.Status);
    }

    // ------------------------------------------------------------------ Backups

    private sealed class Prompts
    {
        public PendingChangesChoice Unsaved { get; set; } = PendingChangesChoice.DontSave;
        public bool Confirm { get; set; } = true;
        public List<string> Asked { get; } = new();

        public Task<PendingChangesChoice> AskUnsaved(PendingChangesSummary p) { Asked.Add("unsaved: " + p.Message); return Task.FromResult(Unsaved); }
        public Task<bool> AskConfirm(string heading, string message) { Asked.Add(heading); return Task.FromResult(Confirm); }
    }

    private BackupsViewModel Backups(ProgramViewModel program, Prompts p) => new(program, p.AskUnsaved, p.AskConfirm);

    /// <summary>Program tab edit + save: leaves one backup (the card before the edit).</summary>
    private static void EditAndSave(ProgramViewModel program, string systemName)
    {
        program.NewName = systemName;
        program.AddConventionalSystemCommand.Execute(null);
        program.SaveCommand.Execute(null);
        Assert.False(program.IsDirty);
    }

    [Fact]
    public void Backups_list_newest_first_and_show_the_difference()
    {
        var card = Sds200();
        var program = Program(card);
        EditAndSave(program, "Added after backup");
        var vm = Backups(program, new Prompts());

        var row = Assert.Single(vm.Backups);
        Assert.Equal("Favorites lists", row.KindText);
        Assert.StartsWith("2 favorites lists, 3 files, ", row.ContentsText);
        Assert.Equal("My Local, Base only", row.ListsText);
        Assert.Same(row, vm.SelectedBackup);
        Assert.Equal("1 list changed since.", vm.DiffSummary);
        var changed = Assert.Single(vm.Lists, l => l.IsChanged);
        Assert.Same(changed, vm.SelectedList);
        Assert.Contains("1 removed", changed.ChangeText);
        Assert.True(vm.CanRestoreBackup);
        Assert.True(vm.CanRestoreList);
    }

    [Fact]
    public async Task Restore_asks_then_restores_reloads_the_card_and_reports()
    {
        var card = Sds200();
        var program = Program(card);
        EditAndSave(program, "Added after backup");
        Assert.Contains(program.Tree, n => n.Node.Name == "Added after backup");
        var prompts = new Prompts();
        var vm = Backups(program, prompts);
        File.WriteAllText(card.AppDataPath, "resume");

        await vm.RestoreBackupCommand.ExecuteAsync(null);

        Assert.Equal(new[] { "Restore this backup?" }, prompts.Asked); // nothing unsaved: no unsaved-changes prompt
        Assert.DoesNotContain(program.Tree, n => n.Node.Name == "Added after backup"); // reloaded
        Assert.Contains("can be undone", vm.Report);
        Assert.False(File.Exists(card.AppDataPath));
        Assert.Equal(2, vm.Backups.Count);              // the safety backup is listed too
        Assert.Contains("Restored.", vm.Status);
    }

    [Fact]
    public async Task Restore_with_unsaved_edits_uses_the_unsaved_changes_prompt_and_cancel_stops_it()
    {
        var card = Sds200();
        var program = Program(card);
        EditAndSave(program, "Saved later");
        MakeDirty(program);
        var listBefore = File.ReadAllBytes(Path.Combine(card.FavoritesFolder, "f_000001.hpd"));
        var prompts = new Prompts { Unsaved = PendingChangesChoice.Cancel };
        var vm = Backups(program, prompts);

        await vm.RestoreBackupCommand.ExecuteAsync(null);

        Assert.Single(prompts.Asked);
        Assert.StartsWith("unsaved: You have unsaved changes in 1 favorites list", prompts.Asked[0]);
        Assert.Equal("Restore cancelled — nothing was changed.", vm.Status);
        Assert.True(program.IsDirty);
        Assert.Equal(listBefore, File.ReadAllBytes(Path.Combine(card.FavoritesFolder, "f_000001.hpd")));
        Assert.Single(vm.Backups);

        // Don't save, then No at the confirmation: still nothing changes and the edits survive.
        prompts.Unsaved = PendingChangesChoice.DontSave;
        prompts.Confirm = false;
        await vm.RestoreBackupCommand.ExecuteAsync(null);
        Assert.True(program.IsDirty);
        Assert.Equal(listBefore, File.ReadAllBytes(Path.Combine(card.FavoritesFolder, "f_000001.hpd")));

        // Don't save + Restore: the edits are dropped and the backup goes back on.
        prompts.Confirm = true;
        await vm.RestoreListCommand.ExecuteAsync(null);
        Assert.False(program.IsDirty);
        Assert.Equal(File.ReadAllBytes(Path.Combine(vm.Backups.Last().Backup.Path, "f_000001.hpd")),
                     File.ReadAllBytes(Path.Combine(card.FavoritesFolder, "f_000001.hpd")));
        Assert.Contains("Restored f_000001.hpd", vm.Report);
    }

    [Fact]
    public async Task Restore_with_Save_saves_first_through_the_normal_path()
    {
        var card = Sds200();
        var program = Program(card);
        EditAndSave(program, "First save");
        MakeDirty(program);
        var vm = Backups(program, new Prompts { Unsaved = PendingChangesChoice.Save });
        var oldest = vm.Backups.Single().Backup.Name;

        await vm.RestoreBackupCommand.ExecuteAsync(null);

        // The Save wrote the edits (the Program tab backs up once per opened card, which the first
        // save already did); then the restore made a safety backup holding them: 2 in all.
        var all = CardBackups.List(card);
        Assert.Equal(2, all.Count);
        Assert.Contains("Unsaved system", File.ReadAllText(Path.Combine(all[0].Path, "f_000001.hpd")));
        Assert.Equal(oldest, vm.SelectedBackup!.Backup.Name);
        Assert.True(vm.SelectedBackup is not null && CardBackups.Compare(card, vm.SelectedBackup.Backup).IsSameAsCard);
    }

    [Fact]
    public void Backups_with_no_card_open_says_so()
    {
        var vm = Backups(new ProgramViewModel(_t.App), new Prompts());
        Assert.Empty(vm.Backups);
        Assert.Equal(BackupsViewModel.NoCardMessage, vm.Status);
        Assert.False(vm.CanRestoreBackup);
    }
}
