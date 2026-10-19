using SdsStudio.Core.CardFolders;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Settings;

namespace SdsStudio.Tests.Desktop;

/// <summary>The Discovery window, the Activity tab's "Import from card…" and the Database tab's freshness line.</summary>
public sealed class CardFoldersViewModelTests : IAsyncLifetime
{
    private TempApp _t = null!;
    private CardFolderFixture _card = null!;

    public Task InitializeAsync()
    {
        _t = TempApp.Create(s => s with { Audio = s.Audio with { RecordingsFolder = Path.Combine(Path.GetTempPath(), "SdsStudioTests", Guid.NewGuid().ToString("N"), "Recordings") } });
        _card = new CardFolderFixture();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _card.Dispose();
        var rec = _t.Store.Load().Audio.RecordingsFolder;
        await _t.DisposeAsync();
        try { Directory.Delete(Path.GetDirectoryName(rec)!, recursive: true); } catch (IOException) { }
    }

    /// <summary>Opens the fixture card in a Program tab, as the app does, so the list edit goes through its undo history.</summary>
    private ProgramViewModel OpenInProgramTab()
    {
        var program = new ProgramViewModel(_t.App);
        program.LoadCard(_card.Root);
        Assert.NotNull(_t.App.CurrentList);
        return program;
    }

    private static async Task<DiscoveryViewModel> Ready(DiscoveryViewModel vm)
    {
        await vm.LoadTask.WaitAsync(TimeSpan.FromSeconds(10));
        return vm;
    }

    // ------------------------------------------------------------ Discovery window

    [Fact]
    public async Task Discovery_lists_runs_and_shows_the_first()
    {
        OpenInProgramTab();
        var vm = await Ready(new DiscoveryViewModel(_t.App));
        Assert.Equal(new[] { "Conventional · Session0001 — run 1", "Conventional · Session0001 — run 2", "Trunk · Session0002 — run 1" },
            vm.Runs.Select(r => r.Label));
        Assert.Equal(5, vm.Items.Count);
        Assert.Equal("Frequency (MHz)", vm.ItemColumnTitle);
        Assert.Contains("5 channels found", vm.RunSummary);
        Assert.Contains("3 lines or folders skipped", vm.ReadSummary);
        Assert.True(vm.HasReadIssues);

        var row = vm.Items.Single(i => i.WhatText == "225.0000");
        Assert.Equal("FM · CTCSS 100.0", row.ModeText);
        Assert.Equal("12", row.HitsText);
        Assert.Equal("10/01 09:02:11", row.LastHeardText);
        Assert.Equal("♪2", row.RecordedMark);
        Assert.Equal("New", row.KnownText);
    }

    [Fact]
    public async Task Discovery_without_a_card_or_runs_says_so()
    {
        var vm = await Ready(new DiscoveryViewModel(_t.App));
        Assert.Equal(DiscoveryViewModel.NoCardMessage, vm.Status);
        Assert.False(vm.HasRuns);

        Directory.Delete(_card.PathOf("discovery"), recursive: true);
        OpenInProgramTab();
        vm.LoadRunsCommand.Execute(null);
        Assert.Equal(DiscoveryViewModel.NoRunsMessage, vm.Status);
    }

    [Fact]
    public async Task Adding_found_channels_goes_through_the_program_tabs_undo()
    {
        var program = OpenInProgramTab();
        var vm = await Ready(new DiscoveryViewModel(_t.App));
        Assert.Contains(vm.Targets, t => t.Label == "Sample County → Fire");
        vm.SelectedTarget = vm.Targets.Single(t => t.Label == "Sample County → Fire");
        vm.SetSelection(vm.Items.Where(i => i.Item.FrequencyHz is 225_000_000 or 851_012_500).ToList());
        Assert.True(vm.AddToFavoritesCommand.CanExecute(null));

        vm.AddToFavoritesCommand.Execute(null);
        Assert.Equal(2, vm.AddReport!.Report.Added);
        var fire = _t.App.CurrentList!.ConventionalSystems.First().Groups.First();
        Assert.Contains(fire.Channels, c => c.FrequencyHz == 225_000_000 && c.AudioOption == "Tone=C100.0");
        Assert.True(program.IsDirty);
        Assert.True(program.CanUndo);

        program.UndoCommand.Execute(null);
        fire = _t.App.CurrentList!.ConventionalSystems.First().Groups.First();
        Assert.DoesNotContain(fire.Channels, c => c.FrequencyHz == 225_000_000);
    }

    [Fact]
    public async Task Adding_to_a_new_department_and_again_skips_duplicates()
    {
        OpenInProgramTab();
        var vm = await Ready(new DiscoveryViewModel(_t.App));
        vm.SelectedTarget = vm.Targets.Single(t => t.SystemIndex == -1);
        Assert.True(vm.ShowNewDepartmentName);
        Assert.Equal("Discovery Session0001", vm.NewDepartmentName);
        vm.SetSelection(vm.Items.ToList());
        vm.AddToFavoritesCommand.Execute(null);
        Assert.Equal(5, vm.AddReport!.Report.Added);
        var dept = _t.App.CurrentList!.ConventionalSystems.Single(s => s.Name == DiscoveryViewModel.NewSystemName).Groups.Single();
        Assert.Equal("Discovery Session0001", dept.Name);

        // Now that department exists, picking it and adding again adds nothing.
        vm.SelectedTarget = vm.Targets.Single(t => t.Label == "Discovery → Discovery Session0001");
        vm.SetSelection(vm.Items.ToList());
        vm.AddToFavoritesCommand.Execute(null);
        Assert.Equal(0, vm.AddReport!.Report.Added);
        Assert.Contains("Nothing was added", vm.Status);
    }

    [Fact]
    public async Task Trunk_run_preselects_the_scanned_system_and_adds_talkgroups()
    {
        OpenInProgramTab();
        var vm = await Ready(new DiscoveryViewModel(_t.App));
        vm.SelectedRun = vm.Runs.Single(r => r.Info.Kind == DiscoveryKind.Trunk);
        await Ready(vm);
        Assert.Equal("TGID", vm.ItemColumnTitle);
        Assert.Equal("Sample P25 → Law", vm.SelectedTarget!.Label);
        vm.SetSelection(vm.Items.Take(1).ToList());
        Assert.Contains("Unit IDs: 1234567", vm.FocusedItem!.DetailText);
        vm.AddToFavoritesCommand.Execute(null);
        Assert.Contains(_t.App.CurrentList!.AllTalkgroups(), t => t.Talkgroup.Tgid == "125" && t.Talkgroup.Name == "Fire Dispatch");
    }

    [Fact]
    public async Task Discovery_plays_a_recording_through_the_audio_factory()
    {
        OpenInProgramTab();
        var output = new FakeOutput();
        var vm = await Ready(new DiscoveryViewModel(_t.App, new ActivityRecordingPlayer(() => output)));
        vm.SetSelection(vm.Items.Where(i => i.Item.FrequencyHz == 225_000_000).ToList());
        Assert.Equal(2, vm.Recordings.Count);
        await vm.PlayCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(8000, output.SampleRate);
        Assert.Equal(4000, output.Written.Count);
        Assert.Equal("Playback finished.", vm.Status);
    }

    [Fact]
    public async Task Discovery_reports_an_unplayable_recording_instead_of_crashing()
    {
        OpenInProgramTab();
        var wav = Directory.GetFiles(_card.PathOf("discovery/Conventional/Session0001_Run0001/851012500_NFM_NFF"))[0];
        File.WriteAllText(wav, "garbage");
        var vm = await Ready(new DiscoveryViewModel(_t.App, new ActivityRecordingPlayer(() => new FakeOutput())));
        vm.SetSelection(vm.Items.Where(i => i.Item.FrequencyHz == 851_012_500).ToList());
        await vm.PlayCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.StartsWith("Couldn't play", vm.Status);
        Assert.False(vm.IsPlaying);
    }

    // ------------------------------------------------------------ Activity → Import from card

    [Fact]
    public async Task Activity_import_from_card_reports_and_is_idempotent()
    {
        var vm = new ActivityViewModel(_t.App, post: null, now: () => new DateTime(2026, 10, 18));
        var report = await vm.ImportFromCardAsync(_card.Card);
        Assert.NotNull(report);
        Assert.Equal("Imported from the SDS200's card (ESN 00000-000000000-001)", report!.Title);
        Assert.Equal(3, report.Counts.Single(c => c.Label == "Activity logs read").Value);
        Assert.Equal(5, report.Counts.Single(c => c.Label == "Recordings imported (copied)").Value);
        Assert.Equal(5, report.Counts.Single(c => c.Label == "Skipped").Value);
        Assert.Contains(report.Rows, r => r.IsSkipped && r.Where.Contains("unnamed.wav"));
        Assert.True(report.HasRecordingsText);
        Assert.Contains("5 calls imported", vm.Status);
        Assert.Contains("The imported hits are from 11/24/2018 to 10/03/2026", vm.Status); // outside "Last 7 days"

        var again = await vm.ImportFromCardAsync(_card.Card);
        Assert.Equal(0, again!.Result.Imported);
        Assert.Equal(10, await _t.App.Live.Activity.CountBySourceAsync(SdsStudio.Services.HitSources.CardImport));
    }

    // ------------------------------------------------------------ Database freshness

    [Fact]
    public async Task Database_header_shows_versions_and_turns_amber_when_old()
    {
        _t.App.Card = _card.Card;
        var vm = new DatabaseViewModel(_t.App) { Clock = () => new DateTime(2026, 10, 18) };
        await vm.FreshnessTask.WaitAsync(TimeSpan.FromSeconds(10));
        vm.ApplyFreshness();
        Assert.Equal("SDS200 · firmware 1.25.00 · ZIP table 1.00.00 · City table 1.00.00 · database 17 days old", vm.FreshnessText);
        Assert.False(vm.IsDatabaseOld);

        vm.Clock = () => new DateTime(2026, 11, 20);
        vm.ApplyFreshness();
        Assert.True(vm.IsDatabaseOld);
        Assert.Contains("50 days old", vm.DatabaseOldText);
        Assert.Contains("older than the 30 days set in Preferences", vm.DatabaseOldText);

        _t.Store.Update(s => s with { CardCheck = new CardCheckSettings { DatabaseWarningDays = 60 } }); // raises Changed
        Assert.False(vm.IsDatabaseOld);
        _t.Store.Update(s => s with { CardCheck = new CardCheckSettings { DatabaseWarningDays = 0 } });  // 0 = never warn
        Assert.False(vm.IsDatabaseOld);
    }

    [Fact]
    public async Task Database_header_without_scanner_inf_or_card()
    {
        var vm = new DatabaseViewModel(_t.App);
        await vm.FreshnessTask.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("", vm.FreshnessText);

        File.Delete(_card.PathOf("scanner.inf"));
        _t.App.Card = _card.Card;
        await vm.FreshnessTask.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.StartsWith("firmware unknown (no scanner.inf)", vm.FreshnessText);
    }

    [Fact]
    public async Task Preferences_saves_the_database_warning_days_without_touching_other_sections()
    {
        _t.Store.Update(s => s with { RadioReference = s.RadioReference with { Username = "ke4con" } });
        var vm = new PreferencesViewModel(_t.App);
        Assert.Equal(CardCheckSettings.DefaultDatabaseWarningDays, vm.DatabaseWarningDays);
        vm.DatabaseWarningDays = 45;
        Assert.True(vm.HasUnsavedChanges);
        await vm.SaveCommand.ExecuteAsync(null);
        var saved = _t.Store.Load();
        Assert.Equal(45, saved.CardCheck.DatabaseWarningDays);
        Assert.Equal("ke4con", saved.RadioReference.Username);
        Assert.False(vm.CardCheckDirty);
    }

    private sealed class FakeOutput : IAudioStreamOutput
    {
        public int SampleRate;
        public readonly List<short> Written = new();
        public void Start(int sampleRateHz, string? deviceName = null) => SampleRate = sampleRateHz;
        public void Write(short[] pcmFrame) { lock (Written) Written.AddRange(pcmFrame); }
        public void Stop() { }
        public void Dispose() { }
    }
}
