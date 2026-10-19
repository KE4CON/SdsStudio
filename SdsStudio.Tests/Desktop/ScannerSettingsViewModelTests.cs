using SdsStudio.Core;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Validation;
using SdsStudio.Desktop;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.Settings;
using SdsStudio.Tests.Core;

namespace SdsStudio.Tests.Desktop;

public sealed class ScannerSettingsViewModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SdsStudioSettingsTests_" + Guid.NewGuid().ToString("N"));
    // Keep the activity database in the temp folder too — never the real ~/.config/SdsStudio (another
    // process's newer activity.db there once broke these tests, 2026-10-18).
    private SettingsStore IsolatedStore()
    {
        var store = new SettingsStore(Path.Combine(_root, "settings"));
        store.Update(s => s with { Activity = s.Activity with { DatabasePath = Path.Combine(_root, "activity.db") } });
        return store;
    }

    private string DataRoot => Path.Combine(_root, "card", SdCard.DataFolderName);
    private string ProfilePath => Path.Combine(DataRoot, ProfileConfig.FileName);
    private string DiscoveryPath => Path.Combine(DataRoot, DiscoveryConfig.FileName);
    private string AppDataPath => Path.Combine(DataRoot, "app_data.cfg");

    public ScannerSettingsViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(DataRoot, "favorites_lists"));
        File.Copy(HpdFileTests.Fixture("f_list.cfg"), Path.Combine(DataRoot, "favorites_lists", "f_list.cfg"));
        File.Copy(HpdFileTests.Fixture("sample_favorites.hpd"), Path.Combine(DataRoot, "favorites_lists", "f_000001.hpd"));
        File.Copy(HpdFileTests.Fixture("profile.cfg"), ProfilePath);
        File.Copy(HpdFileTests.Fixture("discvery.cfg"), DiscoveryPath);
        File.WriteAllText(AppDataPath, "resume state");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* best effort temp cleanup */ }
    }

    private (ScannerSettingsViewModel Vm, AppServices App) Opened(string? productName = null)
    {
        if (productName is not null)
            File.WriteAllText(ProfilePath, File.ReadAllText(ProfilePath).Replace("ProductName\tSDS100", $"ProductName\t{productName}"));
        var app = new AppServices(IsolatedStore());
        var vm = new ScannerSettingsViewModel(app);
        app.Card = SdCard.Open(Path.Combine(_root, "card"));
        return (vm, app);
    }

    private static SettingFieldViewModel Field(ScannerSettingsViewModel vm, string section, string label) =>
        vm.Sections.Single(s => s.Title == section).AllFields.Single(f => f.Label == label);

    private static SettingsTableViewModel Table(ScannerSettingsViewModel vm, string section, string header) =>
        vm.Sections.Single(s => s.Title == section).Tables.Single(t => t.Header == header);

    private static List<List<string>> Snapshot(HpdFile file) => file.Records.Select(r => r.Fields.ToList()).ToList();

    /// <summary>(record index, field index) of every cell that differs.</summary>
    private static List<(int Record, int Field)> Diff(List<List<string>> a, List<List<string>> b)
    {
        Assert.Equal(a.Count, b.Count);
        var d = new List<(int, int)>();
        for (var r = 0; r < a.Count; r++)
            for (var f = 0; f < Math.Max(a[r].Count, b[r].Count); f++)
                if ((f < a[r].Count ? a[r][f] : null) != (f < b[r].Count ? b[r][f] : null)) d.Add((r, f));
        return d;
    }

    private int RecordIndex(ScannerSettingsViewModel vm, string keyword, int nth = 0) =>
        vm.Profile!.File.Records.Select((r, i) => (r, i)).Where(x => x.r.Keyword == keyword).ElementAt(nth).i;

    [Fact]
    public void Without_a_card_it_asks_for_one()
    {
        var vm = new ScannerSettingsViewModel(new AppServices(IsolatedStore()));
        Assert.False(vm.HasProfile);
        Assert.Equal(ScannerSettingsViewModel.NoCardText, vm.Message);
        Assert.Empty(vm.Sections);
        Assert.False(vm.CanSave);
    }

    [Fact]
    public void Opening_a_card_loads_both_files_and_the_model_with_nothing_changed()
    {
        var (vm, app) = Opened();
        Assert.True(vm.HasProfile);
        Assert.Equal(ScannerModel.SDS100, vm.Model);
        Assert.NotNull(vm.Discovery);
        Assert.Equal(File.ReadAllText(ProfilePath, HpdFile.FileEncoding), vm.Profile!.ToString());
        Assert.False(vm.IsDirty);
        Assert.False(vm.CanSave);
        Assert.DoesNotContain(vm.Issues, i => i.Severity == Severity.Error);
        Assert.Equal(2, Table(vm, "Fire tone-out", "Tone-out channels").Rows.Count);
        Assert.Equal(2, Table(vm, "Custom search ranges", "Ranges").Rows.Count);
        Assert.Single(Table(vm, "Discovery sessions", "Conventional discovery").Rows);
        Assert.Equal(2, Table(vm, "Discovery sessions", "Trunked discovery").Rows.Count);

        app.Card = null;
        Assert.False(vm.HasProfile);
        Assert.Equal(ScannerSettingsViewModel.NoCardText, vm.Message);
    }

    [Fact]
    public void Showing_values_writes_nothing()
    {
        var (vm, _) = Opened();
        // Read every editor's display property, as the view would.
        foreach (var f in vm.AllFields) { _ = f.SelectedOption; _ = f.IsOn; _ = f.Text; }
        Assert.False(vm.IsDirty);
        Assert.Equal(File.ReadAllText(ProfilePath, HpdFile.FileEncoding), vm.Profile!.ToString());
    }

    [Fact]
    public void Changing_volume_changes_exactly_one_column()
    {
        var (vm, _) = Opened();
        var before = Snapshot(vm.Profile!.File);
        Field(vm, "General", "Volume").SelectedOption = "12";
        var diff = Diff(before, Snapshot(vm.Profile.File));
        Assert.Equal(new[] { (RecordIndex(vm, GlobalSettings.Keyword), GlobalSettings.VolumeColumn) }, diff);
        Assert.Equal("12", vm.Profile.Global!.Volume);
        Assert.True(vm.IsDirty);
        Assert.True(vm.CanSave);
    }

    [Fact]
    public void Tone_in_hertz_is_stored_in_tenths_in_one_column()
    {
        var (vm, _) = Opened();
        var before = Snapshot(vm.Profile!.File);
        var row = Table(vm, "Fire tone-out", "Tone-out channels").Rows[0];
        var toneA = row.Cells.Single(c => c.Label == "Tone A Hz");
        Assert.Equal("1032.5", toneA.Text);
        toneA.Text = "1100.4";
        Assert.Equal(new[] { (RecordIndex(vm, ToneOutChannel.Keyword), ToneOutChannel.ToneAColumn) }, Diff(before, Snapshot(vm.Profile.File)));
        Assert.Equal("11004", vm.Profile.ToneOuts[0].ToneA);
    }

    [Fact]
    public void Toggle_and_case_only_choice_behave()
    {
        var (vm, _) = Opened();
        var before = Snapshot(vm.Profile!.File);
        // "AUTO" in the file vs "Auto" in the list is the same value: no write.
        var mod = Table(vm, "Fire tone-out", "Tone-out channels").Rows[1].Cells.Single(c => c.Label == "Mod.");
        mod.SelectedOption = "auto";
        Assert.Empty(Diff(before, Snapshot(vm.Profile.File)));
        Assert.False(vm.IsDirty);

        var band = Field(vm, "Close Call", "Air");
        Assert.False(band.IsOn);
        band.IsOn = true;
        Assert.Equal(new[] { (RecordIndex(vm, CloseCallSettings.Keyword), CloseCallSettings.BandColumn(CloseCallBand.Air)) }, Diff(before, Snapshot(vm.Profile.File)));
    }

    [Fact]
    public void Validation_errors_show_and_block_saving()
    {
        var (vm, _) = Opened();
        var max = Field(vm, "General", "Priority max channels");
        max.Text = "500";
        Assert.True(max.HasError);
        Assert.True(vm.HasErrors);
        Assert.False(vm.CanSave);
        Assert.Contains(vm.Issues, i => i.Severity == Severity.Error && i.Path == GlobalSettings.Keyword && i.Message.Contains("Priority Max Channels"));

        var original = File.ReadAllText(ProfilePath);
        vm.Save();
        Assert.Equal(original, File.ReadAllText(ProfilePath));
        Assert.True(File.Exists(AppDataPath));
        Assert.Contains("fix the errors", vm.Status);

        max.Text = "50";
        Assert.False(vm.HasErrors);
        Assert.True(vm.CanSave);
    }

    [Fact]
    public void Text_that_cannot_be_converted_is_not_written_and_blocks_saving()
    {
        var (vm, _) = Opened();
        var before = Snapshot(vm.Profile!.File);
        var lower = Table(vm, "Custom search ranges", "Ranges").Rows[0].Cells.Single(c => c.Label == "Lower MHz");
        lower.Text = "abc";
        Assert.NotNull(lower.InputError);
        Assert.Empty(Diff(before, Snapshot(vm.Profile.File)));
        Assert.True(vm.HasErrors);
        Assert.Contains(vm.Issues, i => i.Severity == Severity.Error && i.Path == "Custom search ranges");

        lower.Text = "118.0";
        Assert.Null(lower.InputError);
        Assert.Equal(118_000_000, vm.Profile.CustomSearches[0].LowerHz);
        Assert.False(vm.HasErrors);
    }

    [Fact]
    public void Lower_edge_above_upper_is_an_error()
    {
        var (vm, _) = Opened();
        var row = Table(vm, "Custom search ranges", "Ranges").Rows[0];
        row.Cells.Single(c => c.Label == "Lower MHz").Text = "140";
        Assert.True(vm.HasErrors);
        Assert.False(vm.CanSave);
    }

    [Fact]
    public void Save_backs_up_first_writes_the_change_and_deletes_app_data()
    {
        var (vm, app) = Opened();
        var originalProfile = File.ReadAllText(ProfilePath);
        var originalDiscovery = File.ReadAllText(DiscoveryPath);
        Field(vm, "General", "Squelch").SelectedOption = "5";

        vm.SaveCommand.Execute(null);

        Assert.False(File.Exists(AppDataPath));
        var saved = ProfileConfig.Load(ProfilePath);
        Assert.Equal("5", saved.Global!.Squelch);
        Assert.Equal(originalProfile.Replace("|10|3|On|".Replace('|', '\t'), "|10|5|On|".Replace('|', '\t')), File.ReadAllText(ProfilePath));

        var backup = app.Card!.SettingsBackupPaths[ProfileConfig.FileName];
        Assert.Equal(originalProfile, File.ReadAllText(backup));
        Assert.StartsWith(app.Card.BackupRoot, backup);
        Assert.NotNull(app.Card.LastBackupPath); // favorites_lists backed up too
        Assert.Contains(app.Card.BackupRoot, vm.Status);

        // discvery.cfg was not changed, so it was neither rewritten nor backed up.
        Assert.Equal(originalDiscovery, File.ReadAllText(DiscoveryPath));
        Assert.False(app.Card.SettingsBackupPaths.ContainsKey(DiscoveryConfig.FileName));
        Assert.False(vm.IsDirty);
        Assert.False(vm.CanSave);
    }

    [Fact]
    public void Discovery_edits_save_discvery_cfg()
    {
        var (vm, app) = Opened();
        var name = Table(vm, "Discovery sessions", "Conventional discovery").Rows[0].Cells.Single(c => c.Label == "Name");
        name.Text = "Fire VHF 2";
        Assert.True(vm.CanSave);
        vm.Save();
        Assert.Equal("Fire VHF 2", DiscoveryConfig.Load(DiscoveryPath).Conventional[0].Name);
        Assert.True(app.Card!.SettingsBackupPaths.ContainsKey(DiscoveryConfig.FileName));
        Assert.False(app.Card.SettingsBackupPaths.ContainsKey(ProfileConfig.FileName));
        Assert.False(File.Exists(AppDataPath));
    }

    [Fact]
    public void Trunk_discovery_system_and_site_are_read_only()
    {
        var (vm, _) = Opened();
        var row = Table(vm, "Discovery sessions", "Trunked discovery").Rows[0];
        var system = row.Cells.Single(c => c.Label == "System");
        Assert.True(system.IsReadOnly);
        Assert.Equal("McHenry County", system.Text);
        system.Text = "Other";
        Assert.Equal("McHenry County", vm.Discovery!.Trunk[0].SystemName);
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public void Revert_reloads_from_the_card()
    {
        var (vm, _) = Opened();
        Field(vm, "General", "Volume").SelectedOption = "1";
        Assert.True(vm.IsDirty);
        vm.RevertCommand.Execute(null);
        Assert.False(vm.IsDirty);
        Assert.Equal("10", vm.Profile!.Global!.Volume);
        Assert.Equal("10", Field(vm, "General", "Volume").SelectedOption);
    }

    [Fact]
    public void Tone_out_add_copies_the_last_channel_with_the_next_id_and_respects_the_limit()
    {
        var (vm, _) = Opened();
        var table = Table(vm, "Fire tone-out", "Tone-out channels");
        table.AddCommand.Execute(null);
        Assert.Equal(3, vm.Profile!.ToneOuts.Count);
        var added = vm.Profile.ToneOuts[2];
        Assert.Equal(ToneOutChannel.IdPrefix + "3", added.Id);
        Assert.Equal("0", added.ToneA);
        Assert.Equal(vm.Profile.ToneOuts[1].Record.Fields.Count, added.Record.Fields.Count);
        Assert.True(vm.IsDirty);

        while (table.CanAdd) table.AddCommand.Execute(null);
        Assert.Equal(ToneOutChannel.MaxChannels, vm.Profile.ToneOuts.Count);
        Assert.Equal(ToneOutChannel.MaxChannels, table.Rows.Count);

        table.RemoveCommand.Execute(table.Rows[0]);
        Assert.Equal(ToneOutChannel.MaxChannels - 1, vm.Profile.ToneOuts.Count);
        Assert.Equal("ToneOutId=2", vm.Profile.ToneOuts[0].Id);
        Assert.True(table.CanAdd);
    }

    [Fact]
    public void Custom_search_ranges_stop_at_ten()
    {
        var (vm, _) = Opened();
        var table = Table(vm, "Custom search ranges", "Ranges");
        while (table.CanAdd) table.AddCommand.Execute(null);
        Assert.Equal(CustomSearchRange.MaxRanges, vm.Profile!.CustomSearches.Count);
        Assert.False(vm.HasErrors); // copies get unique ids
    }

    [Fact]
    public void Sds100_shows_handheld_settings_only()
    {
        var (vm, _) = Opened();
        var backlight = vm.Sections.Single(s => s.Title == "Display & backlight").AllFields.Select(f => f.Label).ToList();
        Assert.Contains("Brightness", backlight);
        Assert.Contains("External power light", backlight);
        Assert.DoesNotContain("Dimmer mode", backlight);
        Assert.Contains(vm.Sections, s => s.Title == "Battery");
        Assert.Equal(SettingsValues.VolumeMaxHandheld.ToString(), Field(vm, "General", "Volume").Options[^1]);
        Assert.Equal(SettingsValues.SquelchMaxHandheld.ToString(), Field(vm, "General", "Squelch").Options[^1]);
        Assert.Equal("SDS100 only", Field(vm, "Display & backlight", "Brightness").ModelNote);
    }

    [Fact]
    public void Sds200_shows_mobile_settings_only()
    {
        var (vm, _) = Opened("SDS200");
        Assert.Equal(ScannerModel.SDS200, vm.Model);
        var backlight = vm.Sections.Single(s => s.Title == "Display & backlight").AllFields.Select(f => f.Label).ToList();
        Assert.DoesNotContain("Brightness", backlight);
        Assert.DoesNotContain("External power light", backlight);
        Assert.Contains("Dimmer mode", backlight);
        Assert.Contains("Dimmer high (%)", backlight);
        Assert.DoesNotContain(vm.Sections, s => s.Title.StartsWith("Battery"));
        Assert.Equal(SettingsValues.VolumeMaxMobile.ToString(), Field(vm, "General", "Volume").Options[^1]);
        Assert.Equal(SettingsValues.SquelchMaxMobile.ToString(), Field(vm, "General", "Squelch").Options[^1]);
    }

    [Fact]
    public void Unknown_model_shows_both_with_model_labels()
    {
        var (vm, _) = Opened("BCD436HP");
        Assert.Equal(ScannerModel.Unknown, vm.Model);
        Assert.Equal("SDS100 only", Field(vm, "Display & backlight", "Brightness").ModelNote);
        Assert.Equal("SDS200 only", Field(vm, "Display & backlight", "Dimmer mode").ModelNote);
        Assert.Contains(vm.Sections, s => s.Title == "Battery (SDS100 only)");
    }

    [Fact]
    public void Ambiguous_sections_carry_the_check_on_scanner_note()
    {
        var (vm, _) = Opened();
        var display = vm.Sections.Single(s => s.Title == "Display & backlight");
        Assert.True(display.HasCaution);
        Assert.Contains(ScannerSettingsViewModel.CheckOnScannerText, display.Caution);
        Assert.All(vm.AllFields, f => Assert.False(string.IsNullOrWhiteSpace(f.Tooltip)));
    }

    [Fact]
    public void Avoid_slot_accepts_mhz_and_blank_clears_it()
    {
        var (vm, _) = Opened();
        var before = Snapshot(vm.Profile!.File);
        var avoid = vm.Sections.Single(s => s.Title == "Avoid & IFX lists").Groups[0].Fields;
        Assert.Equal("162.5500", avoid[0].Text);
        avoid[1].Text = "155.475";
        Assert.Equal(new[] { (RecordIndex(vm, FrequencyList.AvoidKeyword), FrequencyList.SlotColumn(2)) }, Diff(before, Snapshot(vm.Profile.File)));
        avoid[1].Text = "";
        Assert.Empty(Diff(before, Snapshot(vm.Profile.File)));
        Assert.False(vm.IsDirty);
    }

    [Fact]
    public void Service_type_toggle_changes_its_own_column()
    {
        var (vm, _) = Opened();
        var before = Snapshot(vm.Profile!.File);
        var law = vm.Sections.Single(s => s.Title == "Service types").AllFields.Single(f => f.Label == "02 Law Dispatch");
        Assert.True(law.IsOn);
        law.IsOn = false;
        Assert.Equal(new[] { (RecordIndex(vm, ServiceTypeFilter.Keyword), 1) }, Diff(before, Snapshot(vm.Profile.File)));
    }
}
