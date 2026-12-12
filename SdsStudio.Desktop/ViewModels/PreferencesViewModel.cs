using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Services;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Maps;
using SdsStudio.Services.Settings;
using SdsStudio.Services.Updates;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// The Preferences tab: where files live (activity database, recordings, settings), transcription,
/// map tiles, update checks, and the RadioReference username.
///
/// Settings discipline (CLAUDE.md): edits are held here until Save, and Save goes through
/// <see cref="SettingsStore.Update"/> (load-then-modify) and only touches the sections the user
/// actually changed — so a value another tab saved meanwhile (the Live tab's scanner address, the
/// Alerts tab's MQTT broker, ...) is never overwritten with a stale copy. "Reset to defaults" works
/// per section and, like any other edit, takes effect on Save.
/// </summary>
public partial class PreferencesViewModel : ViewModelBase
{
    private readonly AppServices _app;
    private readonly Action<string> _openFolder;
    private bool _loading;

    public PreferencesViewModel(AppServices app) : this(app, null) { }

    /// <param name="updates">The window's update banner (shared so "Check now" can raise it).</param>
    /// <param name="openFolder">Opens a folder in the file manager; tests pass a fake.</param>
    public PreferencesViewModel(AppServices app, UpdateBannerViewModel? updates, Action<string>? openFolder = null)
    {
        _app = app;
        Updates = updates;
        _openFolder = openFolder ?? OpenWithShell;
        Reload();
    }

    public UpdateBannerViewModel? Updates { get; }
    public bool HasUpdates => Updates is not null;

    // ---------------------------------------------------------------- activity database
    /// <summary>Full path of the SQLite hit log; empty = the default location.</summary>
    [ObservableProperty] public partial string ActivityDatabasePath { get; set; } = "";
    public string DefaultActivityDatabasePath => ActivitySettings.DefaultDatabasePath;
    public string EffectiveActivityDatabasePath =>
        new ActivitySettings { DatabasePath = ActivityDatabasePath.Trim() }.ResolveDatabasePath();
    [ObservableProperty] public partial bool ActivityDirty { get; set; }

    // ---------------------------------------------------------------- recordings + transcription
    /// <summary>Empty = the default recordings folder.</summary>
    [ObservableProperty] public partial string RecordingsFolder { get; set; } = "";
    public string DefaultRecordingsFolder => AudioSettings.DefaultRecordingsFolder;
    /// <summary>0 = no size limit. decimal? because that is what NumericUpDown binds to.</summary>
    [ObservableProperty] public partial decimal? MaxRecordingsMegabytes { get; set; }
    /// <summary>0 = keep forever.</summary>
    [ObservableProperty] public partial decimal? MaxRecordingAgeDays { get; set; }
    [ObservableProperty] public partial bool TranscriptionEnabled { get; set; }
    [ObservableProperty] public partial string WhisperModelPath { get; set; } = "";
    [ObservableProperty] public partial string WhisperLanguage { get; set; } = "";
    [ObservableProperty] public partial bool RecordingsDirty { get; set; }

    // ---------------------------------------------------------------- map tiles
    [ObservableProperty] public partial bool TilesOnline { get; set; }
    [ObservableProperty] public partial string TileUrlTemplate { get; set; } = "";
    public string OsmAttribution => TileServerOptions.OpenStreetMapAttribution;
    public string TileCacheFolder => TileStore.DefaultCacheDirectory;
    [ObservableProperty] public partial bool MapDirty { get; set; }

    // ---------------------------------------------------------------- updates
    [ObservableProperty] public partial bool UpdatesEnabled { get; set; }
    [ObservableProperty] public partial bool UpdatesDirty { get; set; }

    // ---------------------------------------------------------------- RadioReference
    [ObservableProperty] public partial string RadioReferenceUsername { get; set; } = "";
    [ObservableProperty] public partial bool HasSavedRadioReferenceSecrets { get; set; }
    [ObservableProperty] public partial bool RadioReferenceDirty { get; set; }

    // ---------------------------------------------------------------- files
    public string SettingsFolder => _app.Settings.Folder;
    public string SettingsPath => _app.Settings.SettingsPath;
    public string SecretsPath => _app.Settings.SecretsPath;

    // ---------------------------------------------------------------- state
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial bool StatusIsError { get; set; }
    /// <summary>Shown when saving would restart a connected live session; the user confirms or cancels.</summary>
    [ObservableProperty] public partial bool NeedsDisconnectConfirm { get; set; }
    [ObservableProperty] public partial bool IsSaving { get; set; }

    public bool HasUnsavedChanges => ActivityDirty || RecordingsDirty || MapDirty || UpdatesDirty || RadioReferenceDirty || CardCheckDirty;

    partial void OnActivityDatabasePathChanged(string value) { Touch(() => ActivityDirty = true); OnPropertyChanged(nameof(EffectiveActivityDatabasePath)); }
    partial void OnRecordingsFolderChanged(string value) => Touch(() => RecordingsDirty = true);
    partial void OnMaxRecordingsMegabytesChanged(decimal? value) => Touch(() => RecordingsDirty = true);
    partial void OnMaxRecordingAgeDaysChanged(decimal? value) => Touch(() => RecordingsDirty = true);
    partial void OnTranscriptionEnabledChanged(bool value) => Touch(() => RecordingsDirty = true);
    partial void OnWhisperModelPathChanged(string value) => Touch(() => RecordingsDirty = true);
    partial void OnWhisperLanguageChanged(string value) => Touch(() => RecordingsDirty = true);
    partial void OnTilesOnlineChanged(bool value) => Touch(() => MapDirty = true);
    partial void OnTileUrlTemplateChanged(string value) => Touch(() => MapDirty = true);
    partial void OnUpdatesEnabledChanged(bool value) => Touch(() => UpdatesDirty = true);
    partial void OnRadioReferenceUsernameChanged(string value) => Touch(() => RadioReferenceDirty = true);
    partial void OnActivityDirtyChanged(bool value) => OnPropertyChanged(nameof(HasUnsavedChanges));
    partial void OnRecordingsDirtyChanged(bool value) => OnPropertyChanged(nameof(HasUnsavedChanges));
    partial void OnMapDirtyChanged(bool value) => OnPropertyChanged(nameof(HasUnsavedChanges));
    partial void OnUpdatesDirtyChanged(bool value) => OnPropertyChanged(nameof(HasUnsavedChanges));
    partial void OnRadioReferenceDirtyChanged(bool value) => OnPropertyChanged(nameof(HasUnsavedChanges));

    private void Touch(Action markDirty)
    {
        if (_loading) return;
        markDirty();
        NeedsDisconnectConfirm = false;
    }

    /// <summary>Re-reads every section from settings.json (discarding unsaved edits).</summary>
    public void Reload()
    {
        var s = _app.Settings.Load();
        _loading = true;
        try
        {
            LoadActivity(s.Activity);
            LoadRecordings(s.Audio);
            LoadMap(s.Map);
            UpdatesEnabled = s.Updates.Enabled;
            RadioReferenceUsername = s.RadioReference.Username;
            LoadCardCheck(s.CardCheck);
        }
        finally { _loading = false; }
        var secrets = _app.Settings.LoadSecrets();
        HasSavedRadioReferenceSecrets = !string.IsNullOrEmpty(secrets.RadioReferencePassword) || !string.IsNullOrEmpty(secrets.RadioReferenceAppKey);
        ActivityDirty = RecordingsDirty = MapDirty = UpdatesDirty = RadioReferenceDirty = CardCheckDirty = false;
        NeedsDisconnectConfirm = false;
    }

    private void LoadActivity(ActivitySettings a) => ActivityDatabasePath = a.DatabasePath ?? "";

    private void LoadRecordings(AudioSettings a)
    {
        RecordingsFolder = a.RecordingsFolder;
        MaxRecordingsMegabytes = a.MaxRecordingsMegabytes;
        MaxRecordingAgeDays = a.MaxRecordingAgeDays;
        TranscriptionEnabled = a.TranscriptionEnabled;
        WhisperModelPath = a.WhisperModelPath;
        WhisperLanguage = a.WhisperLanguage;
    }

    private void LoadMap(TileServerOptions m)
    {
        TilesOnline = m.OnlineEnabled;
        TileUrlTemplate = m.UrlTemplate;
    }

    // ---------------------------------------------------------------- reset (per section; saved on Save)
    [RelayCommand] public void ResetActivity() { LoadActivity(new ActivitySettings()); ActivityDirty = true; ResetNote(); }
    [RelayCommand] public void ResetRecordings() { LoadRecordings(new AudioSettings()); RecordingsDirty = true; ResetNote(); }
    [RelayCommand] public void ResetMap() { LoadMap(new TileServerOptions()); MapDirty = true; ResetNote(); }
    [RelayCommand] public void ResetUpdates() { UpdatesEnabled = UpdateCheckOptions.Default.Enabled; UpdatesDirty = true; ResetNote(); }
    [RelayCommand] public void ResetRadioReference() { RadioReferenceUsername = new RadioReferenceSettings().Username; RadioReferenceDirty = true; ResetNote(); }

    private void ResetNote() { Status = "Defaults filled in — click Save to keep them, or Undo changes."; StatusIsError = false; }

    [RelayCommand]
    public void UndoChanges() { Reload(); Status = "Changes undone."; StatusIsError = false; }

    /// <summary>Removes the remembered RadioReference password and app key right away.</summary>
    [RelayCommand]
    public void ForgetRadioReferenceSecrets()
    {
        _app.Settings.UpdateSecrets(s => s with { RadioReferencePassword = null, RadioReferenceAppKey = null });
        HasSavedRadioReferenceSecrets = false;
        Status = "The saved RadioReference password and app key were removed from this computer.";
        StatusIsError = false;
    }

    // ---------------------------------------------------------------- validation
    /// <summary>Plain-words problem with the current edits, or null when they can be saved.</summary>
    public string? Validate()
    {
        if (MapDirty)
        {
            var url = TileUrlTemplate.Trim();
            if (!Uri.TryCreate(url.Replace("{z}", "0").Replace("{x}", "0").Replace("{y}", "0"), UriKind.Absolute, out var u)
                || (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp))
                return "The tile server address must start with https:// (for example " + TileServerOptions.OpenStreetMapUrl + ").";
            if (!url.Contains("{z}") || !url.Contains("{x}") || !url.Contains("{y}"))
                return "The tile server address must contain {z}, {x} and {y} — that is where the map fills in the zoom level and tile numbers.";
        }
        if (RecordingsDirty)
        {
            if (MaxRecordingsMegabytes is < 0) return "Maximum recordings size can't be negative (use 0 for no limit).";
            if (MaxRecordingAgeDays is < 0) return "Keep recordings for can't be negative days (use 0 to keep them forever).";
            if (TranscriptionEnabled && string.IsNullOrWhiteSpace(WhisperModelPath))
                return "Transcription is on but no Whisper model file is chosen. Click Browse… beside Model file, or turn transcription off.";
        }
        if (ActivityDirty && ActivityDatabasePath.Trim() is { Length: > 0 } p && !Path.IsPathFullyQualified(p))
            return "The activity database location must be a full path, for example " + DefaultActivityDatabasePath + ".";
        return null;
    }

    // ---------------------------------------------------------------- save
    /// <summary>
    /// Saves the changed sections. Moving the activity database restarts the live session; when the
    /// scanner is connected the user is asked first (<see cref="NeedsDisconnectConfirm"/>).
    /// </summary>
    [RelayCommand]
    public Task SaveAsync() => SaveCoreAsync(confirmed: false);

    /// <summary>"Save and disconnect" on the warning strip.</summary>
    [RelayCommand]
    public Task ConfirmSaveAsync() => SaveCoreAsync(confirmed: true);

    [RelayCommand]
    public void CancelSave() { NeedsDisconnectConfirm = false; Status = "Not saved."; StatusIsError = false; }

    private async Task SaveCoreAsync(bool confirmed)
    {
        if (!HasUnsavedChanges) { Status = "Nothing to save."; StatusIsError = false; return; }
        if (Validate() is { } problem) { Status = problem; StatusIsError = true; return; }

        var restartsLive = ActivityDirty;
        var wasConnected = _app.Live.IsConnected;
        if (restartsLive && wasConnected && !confirmed)
        {
            NeedsDisconnectConfirm = true;
            Status = "The scanner is connected. Moving the activity database restarts the live connection, " +
                     "so the scanner will disconnect. Click \"Save and disconnect\" to go ahead.";
            StatusIsError = true;
            return;
        }

        IsSaving = true;
        try
        {
            var (act, rec, map, upd, rr) = (ActivityDirty, RecordingsDirty, MapDirty, UpdatesDirty, RadioReferenceDirty);
            var actPath = ActivityDatabasePath.Trim();
            var recFolder = RecordingsFolder.Trim();
            var maxMb = (long)(MaxRecordingsMegabytes ?? 0);
            var maxDays = (int)(MaxRecordingAgeDays ?? 0);
            var (tx, model, lang) = (TranscriptionEnabled, WhisperModelPath.Trim(), WhisperLanguage.Trim());
            var (online, url) = (TilesOnline, TileUrlTemplate.Trim());
            var updates = UpdatesEnabled;
            var user = RadioReferenceUsername.Trim();
            var (cc, warnDays) = (CardCheckDirty, DatabaseWarningDaysValue);

            _app.Settings.Update(s => s with
            {
                Activity = act ? s.Activity with { DatabasePath = actPath.Length > 0 ? actPath : null } : s.Activity,
                Audio = rec ? s.Audio with
                {
                    RecordingsFolder = recFolder, MaxRecordingsMegabytes = maxMb, MaxRecordingAgeDays = maxDays,
                    TranscriptionEnabled = tx, WhisperModelPath = model,
                    WhisperLanguage = lang.Length > 0 ? lang : WhisperTranscriber.DefaultLanguage,
                } : s.Audio,
                Map = map ? s.Map with { OnlineEnabled = online, UrlTemplate = url } : s.Map,
                Updates = upd ? s.Updates with { Enabled = updates } : s.Updates,
                RadioReference = rr ? s.RadioReference with { Username = user } : s.RadioReference,
                CardCheck = cc ? s.CardCheck with { DatabaseWarningDays = warnDays } : s.CardCheck,
            });

            var notes = new List<string> { "Saved." };
            if (restartsLive)
            {
                await _app.ReloadLiveSessionAsync();
                notes.Add(wasConnected
                    ? "The live connection was restarted — reconnect on the Live tab."
                    : "New hits will be logged to " + EffectiveActivityDatabasePath + ".");
            }
            if (map) notes.Add("Map tile changes take effect the next time SDS Studio starts.");
            if (rec) notes.Add("Recording and transcription changes apply the next time live audio starts.");
            Reload();
            Status = string.Join(" ", notes);
            StatusIsError = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Couldn't save settings: {ex.Message}";
            StatusIsError = true;
        }
        finally { IsSaving = false; }
    }

    // ---------------------------------------------------------------- open folders
    [RelayCommand] public void OpenActivityFolder() => OpenFolder(Path.GetDirectoryName(EffectiveActivityDatabasePath));
    [RelayCommand] public void OpenRecordingsFolder() =>
        OpenFolder(string.IsNullOrWhiteSpace(RecordingsFolder) ? DefaultRecordingsFolder : RecordingsFolder.Trim());
    [RelayCommand] public void OpenSettingsFolder() => OpenFolder(SettingsFolder);

    // ---------------------------------------------------------------- about / license
    /// <summary>"SDS Studio 1.2.3" — the desktop app's own version.</summary>
    public string AboutNameAndVersion { get; } = AppInfo.NameAndVersion(typeof(PreferencesViewModel).Assembly);
    public string AboutCopyright => AppInfo.Copyright;
    /// <summary>The GPL v3 warranty-and-license notice (GPL v3 section 5(d)).</summary>
    public string AboutLicense => AppInfo.LicenseNotice;

    /// <summary>Opens the GNU GPL v3 text in the web browser.</summary>
    [RelayCommand] public void OpenLicense() => OpenLink(AppInfo.LicenseUrl);

    /// <summary>Opens SDS Studio's source code page in the web browser.</summary>
    [RelayCommand] public void OpenSource() => OpenLink(AppInfo.SourceUrl);

    /// <summary>Help → User Manual (online): the always-current web manual in the browser.</summary>
    [RelayCommand] public void OpenManual() => OpenLink(AppInfo.ManualUrl);

    /// <summary>Help → What's new: the Change Log section of the web manual.</summary>
    [RelayCommand] public void OpenWhatsNew() => OpenLink(AppInfo.WhatsNewUrl);

    private void OpenLink(string url)
    {
        try { _openFolder(url); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException
                                       or PlatformNotSupportedException)
        {
            Status = $"Could not open the web browser ({ex.Message}). The address is {url}";
            StatusIsError = true;
        }
    }

    private void OpenFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        try
        {
            Directory.CreateDirectory(folder); // the default folders may not exist until first use
            _openFolder(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
                                       or InvalidOperationException or PlatformNotSupportedException)
        {
            Status = $"Couldn't open {folder}: {ex.Message}";
            StatusIsError = true;
        }
    }

    private static void OpenWithShell(string target) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
}
