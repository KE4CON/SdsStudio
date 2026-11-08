using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Maps;
using SdsStudio.Services.Settings;
using SdsStudio.Services.Updates;

namespace SdsStudio.Tests.Desktop;

public class PreferencesViewModelTests
{
    /// <summary>Settings other tabs own, to prove the Preferences tab never resets them.</summary>
    private static AppSettings Seed(AppSettings s) => s with
    {
        LastCardPath = "/cards/sds200",
        Connection = s.Connection with { Host = "192.168.1.50", UseNetwork = true },
        Audio = s.Audio with { ScannerHost = "192.168.1.50", Volume = 0.4, RecordingEnabled = true, MaxRecordingAgeDays = 10 },
        Mqtt = s.Mqtt with { Host = "broker.local" },
        MqttEnabled = true,
        Map = s.Map with { OnlineEnabled = false },
        RadioReference = s.RadioReference with { Username = "ke4con", IncludeEncrypted = true },
    };

    [Fact]
    public async Task Loads_current_values_and_starts_clean()
    {
        await using var t = TempApp.Create(Seed);
        var vm = new PreferencesViewModel(t.App);
        Assert.Equal(10m, vm.MaxRecordingAgeDays);
        Assert.False(vm.TilesOnline);
        Assert.Equal("ke4con", vm.RadioReferenceUsername);
        Assert.Equal(Path.Combine(t.Dir, "activity.db"), vm.EffectiveActivityDatabasePath);
        Assert.False(vm.HasUnsavedChanges);
        Assert.Equal(t.Store.SettingsPath, vm.SettingsPath);
        Assert.Equal(t.Store.SecretsPath, vm.SecretsPath);
    }

    [Fact]
    public async Task Changing_one_section_leaves_every_other_setting_intact()
    {
        await using var t = TempApp.Create(Seed);
        var before = t.Store.Load();
        var vm = new PreferencesViewModel(t.App);

        vm.MaxRecordingsMegabytes = 500;
        vm.TranscriptionEnabled = true;
        vm.WhisperModelPath = "/models/ggml-base.en.bin";
        Assert.True(vm.RecordingsDirty);
        Assert.False(vm.MapDirty);
        await vm.SaveAsync();

        var after = t.Store.Load();
        Assert.Equal(before with
        {
            Audio = before.Audio with { MaxRecordingsMegabytes = 500, TranscriptionEnabled = true, WhisperModelPath = "/models/ggml-base.en.bin" },
        }, after);
        Assert.False(vm.HasUnsavedChanges);
        Assert.StartsWith("Saved.", vm.Status);
    }

    [Fact]
    public async Task Unchanged_sections_do_not_overwrite_what_another_tab_saved_meanwhile()
    {
        await using var t = TempApp.Create(Seed);
        var vm = new PreferencesViewModel(t.App);
        // Another tab (e.g. Live) changes a recordings value after Preferences loaded.
        t.Store.Update(s => s with { Audio = s.Audio with { RecordingsFolder = "/elsewhere" } });

        vm.UpdatesEnabled = false;
        await vm.SaveAsync();

        var after = t.Store.Load();
        Assert.False(after.Updates.Enabled);
        Assert.Equal("/elsewhere", after.Audio.RecordingsFolder);
    }

    [Fact]
    public async Task Reset_is_per_section_and_only_saved_on_save()
    {
        await using var t = TempApp.Create(Seed);
        var vm = new PreferencesViewModel(t.App);

        vm.ResetMap();
        Assert.True(vm.TilesOnline);
        Assert.Equal(TileServerOptions.OpenStreetMapUrl, vm.TileUrlTemplate);
        Assert.True(vm.MapDirty);
        Assert.False(t.Store.Load().Map.OnlineEnabled); // not saved yet

        vm.ResetRecordings();
        Assert.Equal(new AudioSettings().MaxRecordingAgeDays, (int)vm.MaxRecordingAgeDays!.Value);
        await vm.SaveAsync();

        var after = t.Store.Load();
        Assert.True(after.Map.OnlineEnabled);
        Assert.Equal(30, after.Audio.MaxRecordingAgeDays);
        Assert.Equal("192.168.1.50", after.Audio.ScannerHost); // non-Preferences audio values kept
        Assert.Equal(0.4, after.Audio.Volume);
        Assert.True(after.Audio.RecordingEnabled);
        Assert.Equal("ke4con", after.RadioReference.Username); // other sections untouched
        Assert.Contains("next time SDS Studio starts", vm.Status);
    }

    [Fact]
    public async Task Undo_restores_saved_values()
    {
        await using var t = TempApp.Create(Seed);
        var vm = new PreferencesViewModel(t.App);
        vm.RadioReferenceUsername = "someone";
        vm.UndoChanges();
        Assert.Equal("ke4con", vm.RadioReferenceUsername);
        Assert.False(vm.HasUnsavedChanges);
    }

    [Theory]
    [InlineData("tile.example.com/{z}/{x}/{y}.png", "must start with https://")]
    [InlineData("https://tile.example.com/{z}/{x}.png", "must contain {z}, {x} and {y}")]
    public async Task Bad_tile_url_blocks_save(string url, string message)
    {
        await using var t = TempApp.Create();
        var vm = new PreferencesViewModel(t.App) { TileUrlTemplate = url };
        await vm.SaveAsync();
        Assert.True(vm.StatusIsError);
        Assert.Contains(message, vm.Status);
        Assert.Equal(TileServerOptions.OpenStreetMapUrl, t.Store.Load().Map.UrlTemplate);
    }

    [Fact]
    public async Task Transcription_without_model_blocks_save()
    {
        await using var t = TempApp.Create();
        var vm = new PreferencesViewModel(t.App) { TranscriptionEnabled = true };
        await vm.SaveAsync();
        Assert.True(vm.StatusIsError);
        Assert.Contains("no Whisper model file", vm.Status);
        Assert.False(t.Store.Load().Audio.TranscriptionEnabled);
    }

    [Fact]
    public async Task Moving_activity_database_reloads_live_session()
    {
        await using var t = TempApp.Create();
        var oldLive = t.App.Live;
        var vm = new PreferencesViewModel(t.App);
        var newPath = Path.Combine(t.Dir, "sub", "hits.db");
        vm.ActivityDatabasePath = newPath;
        Assert.Equal(newPath, vm.EffectiveActivityDatabasePath);
        await vm.SaveAsync();

        Assert.NotSame(oldLive, t.App.Live);
        Assert.Equal(Path.GetFullPath(newPath), t.App.Live.Activity.DatabasePath);
        Assert.Equal(newPath, t.Store.Load().Activity.DatabasePath);
        Assert.False(vm.NeedsDisconnectConfirm); // not connected → no warning needed
    }

    [Fact]
    public async Task Relative_activity_path_is_rejected_and_blank_means_default()
    {
        await using var t = TempApp.Create();
        var vm = new PreferencesViewModel(t.App) { ActivityDatabasePath = "hits.db" };
        Assert.NotNull(vm.Validate());
        vm.ActivityDatabasePath = "";
        Assert.Null(vm.Validate());
        Assert.Equal(ActivitySettings.DefaultDatabasePath, vm.EffectiveActivityDatabasePath);
    }

    [Fact]
    public async Task Forget_secrets_removes_only_radioreference_secrets()
    {
        await using var t = TempApp.Create(secrets: s => s with
        {
            RadioReferencePassword = "pw", RadioReferenceAppKey = "key", MqttPassword = "mqtt-pw",
        });
        var vm = new PreferencesViewModel(t.App);
        Assert.True(vm.HasSavedRadioReferenceSecrets);
        vm.ForgetRadioReferenceSecrets();
        var s = t.Store.LoadSecrets();
        Assert.Null(s.RadioReferencePassword);
        Assert.Null(s.RadioReferenceAppKey);
        Assert.Equal("mqtt-pw", s.MqttPassword);
        Assert.False(vm.HasSavedRadioReferenceSecrets);
    }

    [Fact]
    public async Task Open_folder_uses_the_injected_opener()
    {
        await using var t = TempApp.Create();
        var opened = new List<string>();
        var vm = new PreferencesViewModel(t.App, null, opened.Add);
        vm.OpenActivityFolder();
        vm.OpenSettingsFolder();
        Assert.Equal(new[] { t.Dir, t.Dir }, opened);
    }

    [Fact]
    public async Task About_shows_the_gpl_notice_and_opens_the_license_and_source()
    {
        await using var t = TempApp.Create();
        var opened = new List<string>();
        var vm = new PreferencesViewModel(t.App, null, opened.Add);
        Assert.StartsWith("SDS Studio ", vm.AboutNameAndVersion);
        Assert.Equal(SdsStudio.Services.AppInfo.Copyright, vm.AboutCopyright);
        Assert.Contains("ABSOLUTELY NO WARRANTY", vm.AboutLicense);
        vm.OpenLicense();
        vm.OpenSource();
        Assert.Equal(new[] { SdsStudio.Services.AppInfo.LicenseUrl, SdsStudio.Services.AppInfo.SourceUrl }, opened);
    }

    [Fact]
    public async Task About_reports_a_browser_that_will_not_open()
    {
        await using var t = TempApp.Create();
        var vm = new PreferencesViewModel(t.App, null, _ => throw new InvalidOperationException("no browser"));
        vm.OpenLicense();
        Assert.True(vm.StatusIsError);
        Assert.Contains(SdsStudio.Services.AppInfo.LicenseUrl, vm.Status);
    }
}

public class UpdateBannerViewModelTests
{
    private static readonly UpdateInfo Newer = new("1.2.0", new Uri("https://github.com/KE4CON/SdsStudio/releases/tag/v1.2.0"), "notes");

    private sealed class FakeCheck
    {
        public int Calls;
        public UpdateCheckOptions? LastOptions;
        public UpdateCheckResult Result = new(null, null);
        public Task<UpdateCheckResult> Run(string current, UpdateCheckOptions o, CancellationToken ct)
        {
            Calls++;
            LastOptions = o;
            return Task.FromResult(Result);
        }
    }

    [Fact]
    public async Task Startup_check_shows_banner_when_newer_and_download_opens_release()
    {
        await using var t = TempApp.Create();
        var fake = new FakeCheck { Result = new(Newer, null) };
        var opened = new List<Uri>();
        var vm = new UpdateBannerViewModel(t.App, fake.Run, "1.0.0", opened.Add);
        Assert.False(vm.IsVisible);

        await vm.CheckOnStartupAsync();
        Assert.True(vm.IsVisible);
        Assert.Equal("SDS Studio 1.2.0 is available (you have 1.0.0).", vm.Message);

        vm.Download();
        Assert.Equal(Newer.Url, opened.Single());

        vm.Dismiss();
        Assert.False(vm.IsVisible);
    }

    [Fact]
    public async Task Startup_check_is_skipped_when_disabled_but_check_now_still_asks()
    {
        await using var t = TempApp.Create(s => s with { Updates = new UpdateCheckOptions(Enabled: false) });
        var fake = new FakeCheck();
        var vm = new UpdateBannerViewModel(t.App, fake.Run, "1.0.0", _ => { });

        await vm.CheckOnStartupAsync();
        Assert.Equal(0, fake.Calls);
        Assert.False(vm.IsVisible);

        await vm.CheckNowAsync(CancellationToken.None);
        Assert.Equal(1, fake.Calls);
        Assert.True(fake.LastOptions!.Enabled);
        Assert.Equal("You have the latest version (1.0.0).", vm.LastResult);
        Assert.False(vm.IsVisible);
    }

    [Fact]
    public async Task Errors_show_in_last_result_and_never_raise_the_banner()
    {
        await using var t = TempApp.Create();
        var fake = new FakeCheck { Result = new(null, "Update check timed out.") };
        var vm = new UpdateBannerViewModel(t.App, fake.Run, "1.0.0", _ => { });
        await vm.CheckNowAsync(CancellationToken.None);
        Assert.Equal("Couldn't check for updates: Update check timed out.", vm.LastResult);
        Assert.False(vm.IsVisible);

        var throwing = new UpdateBannerViewModel(t.App, (_, _, _) => throw new InvalidOperationException("boom"), "1.0.0", _ => { });
        await throwing.CheckNowAsync(CancellationToken.None);
        Assert.Equal("Couldn't check for updates: boom", throwing.LastResult);
    }

    [Fact]
    public async Task Browser_failure_is_reported_not_thrown()
    {
        await using var t = TempApp.Create();
        var fake = new FakeCheck { Result = new(Newer, null) };
        var vm = new UpdateBannerViewModel(t.App, fake.Run, "1.0.0",
            _ => throw new System.ComponentModel.Win32Exception("no browser"));
        await vm.CheckNowAsync(CancellationToken.None);
        vm.Download();
        Assert.Contains(Newer.Url.ToString(), vm.LastResult);
    }

    [Fact]
    public async Task Preferences_check_now_goes_through_the_shared_banner()
    {
        await using var t = TempApp.Create();
        var fake = new FakeCheck { Result = new(Newer, null) };
        var banner = new UpdateBannerViewModel(t.App, fake.Run, "1.0.0", _ => { });
        var prefs = new PreferencesViewModel(t.App, banner);
        Assert.True(prefs.HasUpdates);
        await prefs.Updates!.CheckNowCommand.ExecuteAsync(null);
        Assert.True(banner.IsVisible);
    }

    [Fact]
    public void Default_current_version_comes_from_the_assembly()
    {
        var v = UpdateChecker.GetCurrentVersion(typeof(UpdateBannerViewModel).Assembly);
        Assert.True(SemanticVersion.TryParse(v, out _), v);
    }
}
