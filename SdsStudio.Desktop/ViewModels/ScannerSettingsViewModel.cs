using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Core;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Validation;
using V = SdsStudio.Core.Settings.SettingsValues;
using F = SdsStudio.Desktop.ViewModels.SettingFieldViewModel;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// Scanner Settings tab (Phase 8): edits the scanner's own settings on the SD card —
/// profile.cfg (global settings, search, Close Call, tone-out, weather, location, display,
/// battery, service types, avoid/IFX lists, broadcast screen) and discvery.cfg (Discovery sessions).
/// All reading, writing and checking goes through the Core typed views, <see cref="SettingsValidator"/>
/// and <see cref="SdCard.SaveProfile"/>/<see cref="SdCard.SaveDiscovery"/> (backup first, then
/// app_data.cfg deleted). Every edit lands in exactly one column of the in-memory file.
/// </summary>
public partial class ScannerSettingsViewModel : ViewModelBase
{
    public const string NoCardText = "Open a card in the Program tab first.";
    public const string CheckOnScannerText = "Check these on your scanner after saving.";

    private readonly AppServices _app;
    private ProfileConfig? _profile;
    private DiscoveryConfig? _discovery;
    private bool _discoveryExistsOnCard;
    private string _profileOriginal = "";
    private string _discoveryOriginal = "";

    public ScannerSettingsViewModel(AppServices app)
    {
        _app = app;
        _app.PropertyChanged += OnAppPropertyChanged;
        Load();
    }

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AppServices.Card)) return;
        // AppServices.Card is set by the Program tab on the UI thread; when a test (no UI thread)
        // or a future background caller sets it, load directly — Load does no UI work itself.
        if (Avalonia.Application.Current is not null && !Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
            Avalonia.Threading.Dispatcher.UIThread.Post(Load);
        else
            Load();
    }

    public ObservableCollection<SettingsSectionViewModel> Sections { get; } = new();
    public ObservableCollection<ValidationIssue> Issues { get; } = new();

    [ObservableProperty] public partial SettingsSectionViewModel? SelectedSection { get; set; }
    [ObservableProperty] public partial bool HasProfile { get; set; }
    [ObservableProperty] public partial string Message { get; set; } = NoCardText;
    [ObservableProperty] public partial ScannerModel Model { get; set; }
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial string CardPath { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool HasErrors { get; set; }

    public bool CanSave => HasProfile && IsDirty && !HasErrors;
    public bool HasCard => _app.Card is not null;

    public string ModelText => Model switch
    {
        ScannerModel.SDS100 => "SDS100 (handheld)",
        ScannerModel.SDS200 => "SDS200 (base/mobile)",
        _ => "Unknown — showing the settings for both models",
    };

    partial void OnModelChanged(ScannerModel value) => OnPropertyChanged(nameof(ModelText));

    /// <summary>The loaded profile (tests use it to inspect the in-memory file).</summary>
    public ProfileConfig? Profile => _profile;
    public DiscoveryConfig? Discovery => _discovery;

    public IEnumerable<SettingFieldViewModel> AllFields => Sections.SelectMany(s => s.AllFields);

    // ================================================================== load / save

    [RelayCommand]
    public void Revert()
    {
        Load();
        if (HasProfile) Status = "Reloaded the settings from the card; unsaved changes were discarded.";
    }

    /// <summary>(Re)reads profile.cfg and discvery.cfg from <see cref="AppServices.Card"/>.</summary>
    public void Load()
    {
        var previous = SelectedSection?.Title;
        Sections.Clear();
        Issues.Clear();
        _profile = null;
        _discovery = null;
        IsDirty = false;
        HasErrors = false;
        Status = "";
        OnPropertyChanged(nameof(HasCard));

        var card = _app.Card;
        if (card is null)
        {
            HasProfile = false;
            CardPath = "";
            Model = ScannerModel.Unknown;
            Message = NoCardText;
            return;
        }

        CardPath = card.DataRoot;
        try
        {
            _profile = card.LoadProfile();
            _discovery = card.LoadDiscovery();
            Model = card.ReadScannerModel();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            HasProfile = false;
            Message = $"Could not read the settings files: {ex.Message}";
            return;
        }

        if (_profile is null)
        {
            HasProfile = false;
            Message = $"This card has no {ProfileConfig.FileName} in {card.DataRoot}. Turn the scanner on with the card in once so it writes one, then reopen the card.";
            return;
        }

        _discoveryExistsOnCard = _discovery is not null;
        _discovery ??= DiscoveryConfig.CreateNew();
        _profileOriginal = _profile.ToString();
        _discoveryOriginal = _discovery.ToString();
        HasProfile = true;
        Message = "";

        BuildSections(_profile, _discovery);
        SelectedSection = Sections.FirstOrDefault(s => s.Title == previous) ?? Sections.FirstOrDefault();
        Refresh();
        Status = $"Loaded {ProfileConfig.FileName}{(_discoveryExistsOnCard ? $" and {DiscoveryConfig.FileName}" : "")} from {card.DataRoot}.";
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    public void Save()
    {
        var card = _app.Card;
        if (card is null || _profile is null || _discovery is null) { Status = NoCardText; return; }
        Refresh();
        if (HasErrors) { Status = "Not saved — fix the errors listed below first."; return; }
        if (!IsDirty) { Status = "Nothing to save."; return; }

        var saved = new List<string>();
        try
        {
            if (_profile.ToString() != _profileOriginal)
            {
                card.SaveProfile(_profile);
                _profileOriginal = _profile.ToString();
                saved.Add(ProfileConfig.FileName);
            }
            if (_discovery.ToString() != _discoveryOriginal)
            {
                card.SaveDiscovery(_discovery);
                _discoveryOriginal = _discovery.ToString();
                _discoveryExistsOnCard = true;
                saved.Add(DiscoveryConfig.FileName);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Save failed: {ex.Message}";
            Refresh();
            return;
        }

        Refresh();
        var copies = saved.Select(n => card.SettingsBackupPaths.TryGetValue(n, out var b) ? Path.GetFileName(b) : null).OfType<string>().ToList();
        Status = $"Saved {string.Join(" and ", saved)}. Backup folder: {card.BackupRoot}" +
                 (copies.Count > 0 ? $" ({string.Join(", ", copies)})" : "") + ". " +
                 "app_data.cfg was removed so the scanner rebuilds it.";
    }

    /// <summary>Re-checks dirty state and validation after any edit.</summary>
    private void Refresh()
    {
        if (_profile is null || _discovery is null) return;
        IsDirty = _profile.ToString() != _profileOriginal || _discovery.ToString() != _discoveryOriginal;

        var issues = new List<ValidationIssue>(SettingsValidator.Validate(_profile, Model));
        if (_discoveryExistsOnCard || IsDiscoveryDirty) issues.AddRange(SettingsValidator.Validate(_discovery));
        foreach (var section in Sections)
            foreach (var f in section.AllFields)
            {
                f.Revalidate(Model);
                if (f.InputError is { } err) issues.Add(new ValidationIssue(Severity.Error, section.Title, $"{f.Label}: {err}"));
            }

        Issues.Clear();
        foreach (var i in issues.OrderByDescending(i => i.Severity)) Issues.Add(i);
        HasErrors = issues.Any(i => i.Severity == Severity.Error);
        if (IsDirty)
            Status = HasErrors ? "Unsaved changes — fix the errors listed below before saving." : "Unsaved changes.";
    }

    private bool IsDiscoveryDirty => _discovery is not null && _discovery.ToString() != _discoveryOriginal;

    private void Changed() => Refresh();

    // ================================================================== model helpers

    /// <summary>Show a model-specific setting when the card is that model or the model is unknown.</summary>
    private bool Applies(ScannerModel only) => Model == ScannerModel.Unknown || Model == only;

    private static string OnlyNote(ScannerModel only) => $"{only} only";

    private static string StripPrefix(string id, string prefix) =>
        id.StartsWith(prefix, StringComparison.Ordinal) ? id[prefix.Length..] : id;

    private static string[] Range(int lo, int hi, params string[] extra) =>
        Enumerable.Range(lo, hi - lo + 1).Select(i => i.ToString(CultureInfo.InvariantCulture)).Concat(extra).ToArray();

    // Allowed-value lists for the shared alert settings ("Alert Tone Type/Volume/Color/Pattern").
    private static readonly string[] AlertTones = new[] { V.Off }.Concat(Range(1, V.AlertToneMax)).ToArray();
    private static readonly string[] AlertVolumes = new[] { V.Auto }.Concat(Range(1, V.AlertVolumeMax)).ToArray();

    // ================================================================== sections

    private void BuildSections(ProfileConfig p, DiscoveryConfig d)
    {
        Sections.Add(General(p));
        Sections.Add(SearchCommon(p));
        Sections.Add(CustomSearch(p));
        Sections.Add(CloseCall(p));
        Sections.Add(ToneOut(p));
        Sections.Add(Weather(p));
        Sections.Add(LocationClock(p));
        Sections.Add(DisplayBacklight(p));
        if (Applies(ScannerModel.SDS100)) Sections.Add(Battery(p));
        Sections.Add(ServiceTypesSection(p));
        Sections.Add(AvoidIfx(p));
        Sections.Add(Broadcast(p));
        Sections.Add(DiscoverySection(d));
    }

    private static SettingsSectionViewModel Missing(SettingsSectionViewModel s, string keyword)
    {
        s.EmptyText = $"This card's {ProfileConfig.FileName} has no [{keyword}] record, so there is nothing to edit here. " +
                      "SDS Studio does not invent one; set this up on the scanner first.";
        return s;
    }

    // ------------------------------------------------------------------ General

    private SettingsSectionViewModel General(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("General",
            "Scanner-wide settings: what it scans, priority, keys, volume and squelch, and the receiver.");
        if (p.Global is not { } g) return Missing(s, GlobalSettings.Keyword);
        var r = g.Record;
        var volMax = SettingsValidator.VolumeMax(Model);
        var sqMax = SettingsValidator.SquelchMax(Model);
        var modelSuffix = Model == ScannerModel.Unknown ? " (0–15 on the SDS100, 0–29 on the SDS200)" : $" (0–{volMax} on the {Model})";
        var sqSuffix = Model == ScannerModel.Unknown ? " (0–15 on the SDS100, 0–19 on the SDS200)" : $" (0–{sqMax} on the {Model})";

        s.Groups.Add(new("Scanning", new[]
        {
            F.Toggle("Scan full database", "On: the scanner scans the full HomePatrol database for your location. Off: it scans only your favorites lists. (ScanHpdb)",
                () => g.ScanHpdb, v => g.ScanHpdb = v, Changed, r, GlobalSettings.ScanHpdbColumn),
            F.Choice("Priority scan", "How priority channels are handled. Off: no priority checks. Priority: the scanner keeps checking your priority channels and jumps to them when active. DND (Do Not Disturb): it checks priority channels only while no other transmission is playing.",
                () => g.PriorityScanMode, v => g.PriorityScanMode = v, V.PriorityModes, Changed, r, GlobalSettings.PriorityScanModeColumn),
            F.Choice("Priority interval (seconds)", "How often, in seconds (1–10), the scanner checks the priority channels.",
                () => g.PriorityInterval, v => g.PriorityInterval = v, Range(V.PriorityIntervalMin, V.PriorityIntervalMax), Changed, r, GlobalSettings.PriorityIntervalColumn),
            F.Entry("Priority max channels", "The most priority channels (1–100) the scanner checks in each priority pass.",
                () => g.PriorityMaxChannels, v => g.PriorityMaxChannels = v, Changed, r, GlobalSettings.PriorityMaxChannelsColumn).With(placeholder: "1–100"),
            F.Choice("Weather priority", "Off: no weather alert checks. Priority: the scanner periodically checks the NOAA weather channels for an alert tone while scanning.",
                () => g.WxPriorityMode, v => g.WxPriorityMode = v, V.WxPriorityModes, Changed, r, GlobalSettings.WxPriorityModeColumn),
        }));

        s.Groups.Add(new("Volume, squelch and keys", new[]
        {
            F.Choice("Volume", "Speaker volume" + modelSuffix + ".",
                () => g.Volume, v => g.Volume = v, Range(0, volMax), Changed, r, GlobalSettings.VolumeColumn),
            F.Choice("Squelch", "Squelch level" + sqSuffix + ". Higher values need a stronger signal before audio opens; 0 is always open.",
                () => g.Squelch, v => g.Squelch = v, Range(0, sqMax), Changed, r, GlobalSettings.SquelchColumn),
            F.Choice("Key beep", "Volume of the beep when you press a key: Off, 1–15, or Auto (follows the main volume).",
                () => g.KeyBeep, v => g.KeyBeep = v, new[] { V.Off }.Concat(Range(1, V.KeyBeepMax)).Append(V.Auto).ToArray(), Changed, r, GlobalSettings.KeyBeepColumn),
            F.Toggle("Key lock", "On: the keypad is locked so stray presses don't change anything.",
                () => g.KeyLock, v => g.KeyLock = v, Changed, r, GlobalSettings.KeyLockColumn),
            F.Choice("Search key 1", "What the scanner's first search key starts. Custom0–Custom9 are your custom search ranges; ToneOut, CloseCall and Waterfall start those modes; Off does nothing.",
                () => g.GetSearchKey(1), v => g.SetSearchKey(1, v), V.SearchKeys, Changed, r, GlobalSettings.SearchKeyColumn(1)),
            F.Choice("Search key 2", "What the second search key starts (see Search key 1).",
                () => g.GetSearchKey(2), v => g.SetSearchKey(2, v), V.SearchKeys, Changed, r, GlobalSettings.SearchKeyColumn(2)),
            F.Choice("Search key 3", "What the third search key starts (see Search key 1).",
                () => g.GetSearchKey(3), v => g.SetSearchKey(3, v), V.SearchKeys, Changed, r, GlobalSettings.SearchKeyColumn(3)),
        }));

        s.Groups.Add(new("Search with scan", new[]
        {
            F.Toggle("Search with scan list", "On: your search ranges are included while the scanner scans (\"search with scan\"). (SearchWithScanList)",
                () => g.SearchWithScanList, v => g.SearchWithScanList = v, Changed, r, GlobalSettings.SearchWithScanListColumn),
            F.Toggle("Search with scan: system avoid", "Whether the search-with-scan entry is avoided (skipped) when scanning. (SearchWithScan System Avoid)",
                () => g.SearchWithScanSystemAvoid, v => g.SearchWithScanSystemAvoid = v, Changed, r, GlobalSettings.SearchWithScanSystemAvoidColumn),
        }, note: "The names of these two settings are garbled in Uniden's specification. " + CheckOnScannerText));

        s.Groups.Add(new("Receiver", new[]
        {
            F.Toggle("Global attenuator", "On: reduces the strength of every incoming signal. Helps near strong transmitters; costs sensitivity.",
                () => g.GlobalAttenuator, v => g.GlobalAttenuator = v, Changed, r, GlobalSettings.GlobalAttenuatorColumn),
            F.Choice("Global filter", "The receive filter the scanner uses to cut interference and noise. Auto lets the scanner choose; Normal and Invert are fixed choices; the Wide versions are for wide or strong signals; Off disables the filter. Channels set to 'Global' use this.",
                () => g.GlobalAutoFilter, v => g.GlobalAutoFilter = v, V.GlobalAutoFilters, Changed, r, GlobalSettings.GlobalAutoFilterColumn),
            F.Choice("Site NAC operation", "Ignore: the scanner does not check the P25 Network Access Code. Compare: it checks a site's NAC against the database to confirm it is on the right site.",
                () => g.SiteNacOperation, v => g.SiteNacOperation = v, V.SiteNacOperations, Changed, r, GlobalSettings.SiteNacOperationColumn),
            F.Choice("Audio off time (ms)", "Audio Off Time, in milliseconds; 0 means infinite. Uniden's specification lists only these values and does not explain the setting further — see your scanner's manual.",
                () => g.AudioOffTime, v => g.AudioOffTime = v, V.AudioOffTimes, Changed, r, GlobalSettings.AudioOffTimeColumn),
        }));
        return s;
    }

    // ------------------------------------------------------------------ Search common

    private SettingsSectionViewModel SearchCommon(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Search & Close Call",
            "Receive settings shared by Search and Close Call searches.");
        if (p.SearchCommon is not { } c) return Missing(s, SearchCommonSettings.Keyword);
        var r = c.Record;
        s.Groups.Add(new("Search and Close Call common settings", new[]
        {
            F.Toggle("Repeater find", "On: when the scanner hears a repeater's input (the radios' talk-in frequency), it tries to find and switch to the repeater's output.",
                () => c.RepeaterFind, v => c.RepeaterFind = v, Changed, r, SearchCommonSettings.RepeaterFindColumn),
            F.Toggle("Attenuator", "On: reduces signal strength while searching. Helps near strong transmitters.",
                () => c.Attenuator, v => c.Attenuator = v, Changed, r, SearchCommonSettings.AttenuatorColumn),
            F.Choice("Delay (seconds)", "How long the scanner waits on a frequency after a transmission ends before moving on. Negative values (-5, -10) listen for that many seconds and then move on even if the transmission continues.",
                () => c.Delay, v => c.Delay = v, V.Delays, Changed, r, SearchCommonSettings.DelayColumn),
            F.Choice("Modulation", "How signals are demodulated while searching. Auto picks by band; AM for aircraft; NFM narrow FM; FM; WFM wide FM; FMB FM broadcast.",
                () => c.Modulation, v => c.Modulation = v, V.SearchModulations, Changed, r, SearchCommonSettings.ModulationColumn),
            F.Toggle("Analog AGC", "Automatic gain control for analog audio: evens out loud and quiet transmissions.",
                () => c.AnalogAgc, v => c.AnalogAgc = v, Changed, r, SearchCommonSettings.AnalogAgcColumn),
            F.Toggle("Digital AGC", "Automatic gain control for digital audio: evens out loud and quiet transmissions.",
                () => c.DigitalAgc, v => c.DigitalAgc = v, Changed, r, SearchCommonSettings.DigitalAgcColumn),
            F.Entry("Digital waiting time (ms)", "How long, in milliseconds (0–1000), the scanner waits for digital data on a signal before treating it as analog.",
                () => c.DigitalWaitingTime, v => c.DigitalWaitingTime = v, Changed, r, SearchCommonSettings.DigitalWaitingTimeColumn).With(placeholder: "0–1000"),
            F.Choice("Digital threshold mode", "How the scanner decides a digital signal is strong enough to decode. Auto: it adjusts itself. Manual: uses the level below. Default: factory setting.",
                () => c.DigitalThresholdMode, v => c.DigitalThresholdMode = v, V.DigitalThresholdModes, Changed, r, SearchCommonSettings.DigitalThresholdModeColumn),
            F.Choice("Digital threshold level", "The manual digital threshold (5–13), used when the mode is Manual.",
                () => c.DigitalThresholdLevel, v => c.DigitalThresholdLevel = v, Range(V.DigitalThresholdLevelMin, V.DigitalThresholdLevelMax), Changed, r, SearchCommonSettings.DigitalThresholdLevelColumn),
            F.Choice("Filter", "The receive filter for searches. Global uses the General tab's Global filter; the others override it.",
                () => c.Filter, v => c.Filter = v, V.SearchFilters, Changed, r, SearchCommonSettings.FilterColumn),
        }));
        return s;
    }

    // ------------------------------------------------------------------ Custom search ranges

    private SettingsSectionViewModel CustomSearch(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Custom search ranges",
            "Your own frequency ranges to search (the scanner's Custom 0–9 search banks).");
        var cols = new SettingsColumn[]
        {
            new("#", 45, "The range's number in the file (SrchId). Read-only."),
            new("Name", 150, "A name for the range (up to 64 characters)."),
            new("Lower MHz", 100, "The bottom edge of the range, in MHz."),
            new("Upper MHz", 100, "The top edge of the range, in MHz. Must not be below the lower edge."),
            new("Modulation", 95, "How signals are demodulated: Auto, AM, NFM, FM, WFM or FMB."),
            new("Step", 95, "Channel spacing in Hz (e.g. 12500 = 12.5 kHz), or Auto to use the band's normal step."),
            new("Delay", 70, "Seconds to wait after a transmission ends; negative = listen that long then move on."),
            new("Bank", 80, "On: this range is included when Custom Search runs. Off: it is skipped."),
            new("Atten.", 80, "On: reduce signal strength in this range."),
            new("Avoid", 80, "On: the range is avoided (skipped)."),
        };
        s.Tables.Add(new SettingsTableViewModel("Ranges", cols,
            () => p.CustomSearches,
            (o, _) =>
            {
                var x = (CustomSearchRange)o;
                var r = x.Record;
                return new[]
                {
                    F.ReadOnly("#", cols[0].Tooltip, () => StripPrefix(x.Id, CustomSearchRange.IdPrefix)).With(width: 45),
                    F.Entry("Name", cols[1].Tooltip, () => x.Name, v => x.Name = v, Changed, r, CustomSearchRange.NameColumn).With(width: 150),
                    F.Converted("Lower MHz", cols[2].Tooltip, () => r.Get(CustomSearchRange.LowerColumn), v => x.LowerHz = long.Parse(v, CultureInfo.InvariantCulture),
                        F.MHz.ToDisplay, F.MHz.FromDisplay, Changed, r, CustomSearchRange.LowerColumn).With(width: 100, placeholder: "MHz"),
                    F.Converted("Upper MHz", cols[3].Tooltip, () => r.Get(CustomSearchRange.UpperColumn), v => x.UpperHz = long.Parse(v, CultureInfo.InvariantCulture),
                        F.MHz.ToDisplay, F.MHz.FromDisplay, Changed, r, CustomSearchRange.UpperColumn).With(width: 100, placeholder: "MHz"),
                    F.Choice("Modulation", cols[4].Tooltip, () => x.Modulation, v => x.Modulation = v, V.SearchModulations, Changed, r, CustomSearchRange.ModulationColumn).With(width: 95),
                    F.Choice("Step", cols[5].Tooltip, () => x.Step, v => x.Step = v, V.SearchSteps, Changed, r, CustomSearchRange.StepColumn).With(width: 95),
                    F.Choice("Delay", cols[6].Tooltip, () => x.Delay, v => x.Delay = v, V.Delays, Changed, r, CustomSearchRange.DelayColumn).With(width: 70),
                    F.Toggle("Bank", cols[7].Tooltip, () => x.BankEnabled, v => x.BankEnabled = v, Changed, r, CustomSearchRange.BankEnabledColumn).With(width: 80),
                    F.Toggle("Atten.", cols[8].Tooltip, () => x.Attenuator, v => x.Attenuator = v, Changed, r, CustomSearchRange.AttenuatorColumn).With(width: 80),
                    F.Toggle("Avoid", cols[9].Tooltip, () => x.Avoid, v => x.Avoid = v, Changed, r, CustomSearchRange.AvoidColumn).With(width: 80),
                };
            },
            p.CustomSearches.Count > 0 ? () => AddCopy(p, CustomSearchRange.Keyword, CustomSearchRange.IdPrefix, CustomSearchRange.MaxRanges,
                rec => { var n = new CustomSearchRange(rec) { Name = "New range" }; n.BankEnabled = false; }) : null,
            o => p.File.Records.Remove(((CustomSearchRange)o).Record),
            CustomSearchRange.MaxRanges, "range", Changed,
            note: "Each range's hold time, AGC and digital settings are kept exactly as they are. " +
                  "A new range starts as a copy of the last one (Bank off) — change its name and edges. " +
                  "Uniden's specification doesn't say whether the scanner numbers these from 0 or 1, so " +
                  "which Custom key a range lands on is not certain. " + CheckOnScannerText));
        if (p.CustomSearches.Count == 0)
            s.EmptyText = "This card has no custom search ranges to edit or copy from. Set one up on the scanner first.";
        return s;
    }

    /// <summary>
    /// Adds a record by copying the last existing record of the same kind, so every column —
    /// including reserved ones the specification leaves unexplained — keeps the layout the scanner
    /// itself wrote. Only the id (next free number) and whatever <paramref name="init"/> sets change.
    /// </summary>
    private static object? AddCopy(ProfileConfig p, string keyword, string idPrefix, int max, Action<HpdRecord> init,
        int firstId = 1)
    {
        var existing = p.File.FindAll(keyword).ToList();
        if (existing.Count == 0 || existing.Count >= max) return null;
        var used = existing.Select(r => r.Get(0))
            .Where(id => id.StartsWith(idPrefix, StringComparison.Ordinal))
            .Select(id => int.TryParse(id[idPrefix.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : -1)
            .ToHashSet();
        var next = firstId;
        while (used.Contains(next)) next++;
        var copy = existing[^1].Clone();
        copy.Set(0, idPrefix + next.ToString(CultureInfo.InvariantCulture));
        init(copy);
        p.File.Records.Insert(p.File.Records.IndexOf(existing[^1]) + 1, copy);
        return copy;
    }

    // ------------------------------------------------------------------ Close Call

    private SettingsSectionViewModel CloseCall(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Close Call",
            "Close Call finds strong signals from nearby transmitters (a radio close to you) and tunes to them.");
        if (p.Global is { } g)
            s.Groups.Add(new("Mode", new[]
            {
                F.Choice("Close Call mode", "Off: Close Call is off. Priority: the scanner briefly checks for nearby transmissions every few seconds while scanning. DND (Do Not Disturb): it checks only when no other transmission is playing.",
                    () => g.CloseCallMode, v => g.CloseCallMode = v, V.PriorityModes, Changed, g.Record, GlobalSettings.CloseCallModeColumn),
            }));
        if (p.CloseCall is not { } c)
        {
            if (s.Groups.Count == 0) return Missing(s, CloseCallSettings.Keyword);
            return s;
        }
        var r = c.Record;
        string BandName(CloseCallBand b) => b switch
        {
            CloseCallBand.VhfLow1 => "VHF Low 1",
            CloseCallBand.VhfLow2 => "VHF Low 2",
            CloseCallBand.Air => "Air",
            CloseCallBand.VhfHigh1 => "VHF High 1",
            CloseCallBand.VhfHigh2 => "VHF High 2",
            CloseCallBand.Uhf => "UHF",
            _ => "800 MHz",
        };
        s.Groups.Add(new("Bands to check", Enum.GetValues<CloseCallBand>().Select(b =>
            F.Toggle(BandName(b), $"On: Close Call looks for nearby transmitters in the {BandName(b)} band. (Uniden's specification names the bands but does not give their frequency limits.)",
                () => c.IsBandEnabled(b), v => c.SetBandEnabled(b, v), Changed, r, CloseCallSettings.BandColumn(b))), columns: 4));
        s.Groups.Add(new("Alert when a hit is found", new[]
        {
            F.Choice("Alert tone", "The alert sound played on a Close Call hit: Off or tone 1–9.",
                () => c.AlertTone, v => c.AlertTone = v, AlertTones, Changed, r, CloseCallSettings.AlertToneColumn),
            F.Choice("Alert volume", "Alert loudness: Auto (follows the main volume) or 1–15.",
                () => c.AlertVolume, v => c.AlertVolume = v, AlertVolumes, Changed, r, CloseCallSettings.AlertVolumeColumn),
            F.Choice("Alert light color", "Color of the alert light on a hit (Off for none).",
                () => c.AlertColor, v => c.AlertColor = v, V.AlertColors, Changed, r, CloseCallSettings.AlertColorColumn),
            F.Choice("Alert light pattern", "How the alert light shows: steady On, Slow Blink or Fast Blink.",
                () => c.AlertPattern, v => c.AlertPattern = v, V.AlertPatterns, Changed, r, CloseCallSettings.AlertPatternColumn),
            F.Choice("Pause time (seconds)", "How long the scanner stays on a Close Call hit before resuming: 3–60 seconds or Infinite.",
                () => c.PauseTime, v => c.PauseTime = v, V.CloseCallPauseTimes, Changed, r, CloseCallSettings.PauseTimeColumn),
        }));
        s.Groups.Add(new("Search with scan", new[]
        {
            F.Toggle("Avoid", "On: Close Call is skipped when it is part of \"search with scan\".",
                () => c.Avoid, v => c.Avoid = v, Changed, r, CloseCallSettings.AvoidColumn),
            F.Entry("Hold time (seconds)", "How long (0–255 seconds) Close Call search runs each time its turn comes during search with scan.",
                () => c.HoldTime, v => c.HoldTime = v, Changed, r, CloseCallSettings.HoldTimeColumn).With(placeholder: "0–255"),
        }));
        return s;
    }

    // ------------------------------------------------------------------ Tone-out

    private SettingsSectionViewModel ToneOut(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Fire tone-out",
            "Tone-out watches a fire/EMS paging channel for a two-tone sequential page (Tone A then Tone B) and alerts you when your station's tones are sent.");
        var cols = new SettingsColumn[]
        {
            new("#", 45, "The channel's number in the file (ToneOutId). Read-only."),
            new("Name", 120, "A name for the station or unit being paged."),
            new("Freq MHz", 90, "The paging channel's frequency, in MHz."),
            new("Mod.", 90, "Modulation: AUTO, NFM or FM (tone-out does not use AM, WFM or FMB)."),
            new("Tone A Hz", 85, "The first tone of the page, in Hz (250.0–3500.0). 0 means not used."),
            new("Tone B Hz", 85, "The second tone of the page, in Hz (250.0–3500.0). 0 means not used."),
            new("Delay", 95, "Seconds to stay on the channel after the page (0–30 or Infinite)."),
            new("Tone", 75, "Alert sound when the page is detected: Off or tone 1–9."),
            new("Vol.", 80, "Alert loudness: Auto or 1–15."),
            new("Light", 85, "Alert light color (Off for none)."),
            new("Pattern", 110, "Alert light pattern: On, Slow Blink or Fast Blink."),
            new("Atten.", 65, "On: reduce signal strength on this channel."),
            new("AGC", 65, "Analog automatic gain control: evens out loud and quiet audio."),
        };
        s.Tables.Add(new SettingsTableViewModel("Tone-out channels", cols,
            () => p.ToneOuts,
            (o, _) =>
            {
                var x = (ToneOutChannel)o;
                var r = x.Record;
                return new[]
                {
                    F.ReadOnly("#", cols[0].Tooltip, () => StripPrefix(x.Id, ToneOutChannel.IdPrefix)).With(width: 45),
                    F.Entry("Name", cols[1].Tooltip, () => x.Name, v => x.Name = v, Changed, r, ToneOutChannel.NameColumn).With(width: 120),
                    F.Converted("Freq MHz", cols[2].Tooltip, () => r.Get(ToneOutChannel.FrequencyColumn), v => x.FrequencyHz = long.Parse(v, CultureInfo.InvariantCulture),
                        F.MHz.ToDisplay, F.MHz.FromDisplay, Changed, r, ToneOutChannel.FrequencyColumn).With(width: 90, placeholder: "MHz"),
                    F.Choice("Mod.", cols[3].Tooltip, () => x.Modulation, v => x.Modulation = v, V.ToneOutModulations, Changed, r, ToneOutChannel.ModulationColumn).With(width: 90),
                    F.Converted("Tone A Hz", cols[4].Tooltip, () => x.ToneA, v => x.ToneA = v, F.ToneHz.ToDisplay, F.ToneHz.FromDisplay, Changed, r, ToneOutChannel.ToneAColumn).With(width: 85, placeholder: "Hz"),
                    F.Converted("Tone B Hz", cols[5].Tooltip, () => x.ToneB, v => x.ToneB = v, F.ToneHz.ToDisplay, F.ToneHz.FromDisplay, Changed, r, ToneOutChannel.ToneBColumn).With(width: 85, placeholder: "Hz"),
                    F.Choice("Delay", cols[6].Tooltip, () => x.Delay, v => x.Delay = v, V.ToneOutDelays, Changed, r, ToneOutChannel.DelayColumn).With(width: 95),
                    F.Choice("Tone", cols[7].Tooltip, () => x.AlertTone, v => x.AlertTone = v, AlertTones, Changed, r, ToneOutChannel.AlertToneColumn).With(width: 75),
                    F.Choice("Vol.", cols[8].Tooltip, () => x.AlertVolume, v => x.AlertVolume = v, AlertVolumes, Changed, r, ToneOutChannel.AlertVolumeColumn).With(width: 80),
                    F.Choice("Light", cols[9].Tooltip, () => x.AlertColor, v => x.AlertColor = v, V.AlertColors, Changed, r, ToneOutChannel.AlertColorColumn).With(width: 85),
                    F.Choice("Pattern", cols[10].Tooltip, () => x.AlertPattern, v => x.AlertPattern = v, V.AlertPatterns, Changed, r, ToneOutChannel.AlertPatternColumn).With(width: 110),
                    F.Toggle("Atten.", cols[11].Tooltip, () => x.Attenuator, v => x.Attenuator = v, Changed, r, ToneOutChannel.AttenuatorColumn).With(width: 65),
                    F.Toggle("AGC", cols[12].Tooltip, () => x.AnalogAgc, v => x.AnalogAgc = v, Changed, r, ToneOutChannel.AnalogAgcColumn).With(width: 65),
                };
            },
            p.ToneOuts.Count > 0 ? () => AddCopy(p, ToneOutChannel.Keyword, ToneOutChannel.IdPrefix, ToneOutChannel.MaxChannels,
                rec => _ = new ToneOutChannel(rec) { Name = "New tone-out", ToneA = "0", ToneB = "0" }) : null,
            o => p.File.Records.Remove(((ToneOutChannel)o).Record),
            ToneOutChannel.MaxChannels, "channel", Changed,
            note: "The 32-channel limit is inferred from Uniden's specification, not stated for this file. " +
                  "A new channel starts as a copy of the last one with its tones cleared."));
        if (p.ToneOuts.Count == 0)
            s.EmptyText = "This card has no tone-out channels to edit or copy from. Set one up on the scanner first.";
        return s;
    }

    // ------------------------------------------------------------------ Weather & SAME

    private SettingsSectionViewModel Weather(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Weather & SAME",
            "NOAA weather radio settings, and SAME groups: the counties whose weather alerts you want to hear.");
        if (p.Weather is { } w)
        {
            var r = w.Record;
            s.Groups.Add(new("Weather scan", new[]
            {
                F.Choice("Delay (seconds)", "How long the scanner waits on a weather channel after the broadcast stops (negative = listen that long then move on).",
                    () => w.Delay, v => w.Delay = v, V.Delays, Changed, r, WeatherSettings.DelayColumn),
                F.Toggle("Attenuator", "On: reduce signal strength on weather channels.",
                    () => w.Attenuator, v => w.Attenuator = v, Changed, r, WeatherSettings.AttenuatorColumn),
                F.Toggle("Analog AGC", "Automatic gain control: evens out loud and quiet weather audio.",
                    () => w.AnalogAgc, v => w.AnalogAgc = v, Changed, r, WeatherSettings.AnalogAgcColumn),
            }));
        }

        var cols = new List<SettingsColumn>
        {
            new("#", 45, "The group's number (SameId 1–5). Read-only."),
            new("Name", 130, "A name for this group of counties."),
        };
        for (var i = 0; i < WxSameGroup.FipsSlots; i++)
            cols.Add(new($"County {i + 1}", 78, "A six-digit county FIPS code (e.g. 017111 for McHenry County, Illinois). Leave blank for none."));
        s.Tables.Add(new SettingsTableViewModel("SAME groups", cols,
            () => p.WxSameGroups,
            (o, _) =>
            {
                var x = (WxSameGroup)o;
                var r = x.Record;
                var cells = new List<SettingFieldViewModel>
                {
                    F.ReadOnly("#", cols[0].Tooltip, () => StripPrefix(x.Id, WxSameGroup.IdPrefix)).With(width: 45),
                    F.Entry("Name", cols[1].Tooltip, () => x.Name, v => x.Name = v, Changed, r, WxSameGroup.NameColumn).With(width: 130),
                };
                for (var i = 0; i < WxSameGroup.FipsSlots; i++)
                {
                    var slot = i;
                    cells.Add(F.Converted($"County {slot + 1}", cols[slot + 2].Tooltip, () => x.GetFips(slot), v => x.SetFips(slot, v.Length == 0 ? null : v),
                        raw => raw == V.NoFips ? "" : raw,
                        text => (true, text.Trim(), null),
                        Changed, r, WxSameGroup.FipsColumn(slot)).With(width: 78, placeholder: "------"));
                }
                return cells;
            },
            p.WxSameGroups.Count > 0 ? () => AddCopy(p, WxSameGroup.Keyword, WxSameGroup.IdPrefix, V.WxSameIdMax,
                rec => { var n = new WxSameGroup(rec) { Name = "New group" }; for (var i = 0; i < WxSameGroup.FipsSlots; i++) n.SetFips(i, null); },
                firstId: V.WxSameIdMin) : null,
            o => p.File.Records.Remove(((WxSameGroup)o).Record),
            V.WxSameIdMax, "group", Changed,
            note: "Each group holds up to 8 county codes. Find your county's code in the NOAA Weather Radio SAME county list."));
        if (s.Groups.Count == 0 && p.WxSameGroups.Count == 0) return Missing(s, WeatherSettings.Keyword);
        return s;
    }

    // ------------------------------------------------------------------ Location & clock

    private SettingsSectionViewModel LocationClock(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Location & clock",
            "Where you are (used for location-based scanning of the database) and the clock's time zone.");
        if (p.CurrentLocation is { } l)
        {
            var r = l.Record;
            s.Groups.Add(new("Location", new[]
            {
                F.Entry("Latitude", "Your latitude in decimal degrees, north positive (e.g. 42.314800). Up to six decimals.",
                    () => l.Latitude, v => l.Latitude = v, Changed, r, CurrentLocation.LatitudeColumn).With(placeholder: "e.g. 42.314800"),
                F.Entry("Longitude", "Your longitude in decimal degrees, west negative (e.g. -88.448100). Up to six decimals.",
                    () => l.Longitude, v => l.Longitude = v, Changed, r, CurrentLocation.LongitudeColumn).With(placeholder: "e.g. -88.448100"),
                F.Entry("Range (miles)", "How far around your location (0–50 miles, in 0.5 steps) the scanner includes database systems.",
                    () => l.RangeMiles, v => l.RangeMiles = v, Changed, r, CurrentLocation.RangeColumn).With(placeholder: "0.0–50.0"),
            }));
        }
        if (p.Clock is { } c)
        {
            var r = c.Record;
            s.Groups.Add(new("Clock", new[]
            {
                F.Entry("Time zone (hours from UTC)", "Hours from UTC, -14.0 to 14.0 in half-hour steps. US Central is -6.0, Eastern -5.0, Mountain -7.0, Pacific -8.0.",
                    () => c.TimeZone, v => c.TimeZone = v, Changed, r, ClockOptions.TimeZoneColumn).With(placeholder: "e.g. -6.0"),
                F.Toggle("Daylight saving", "On: the clock adds an hour for daylight saving time.",
                    () => c.DaylightSaving, v => c.DaylightSaving = v, Changed, r, ClockOptions.DaylightSavingColumn),
            }));
        }
        if (s.Groups.Count == 0) return Missing(s, CurrentLocation.Keyword);
        return s;
    }

    // ------------------------------------------------------------------ Display & backlight

    private SettingsSectionViewModel DisplayBacklight(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Display & backlight", "How the screen shows information, and the lights.")
        {
            Caution = "Uniden's specification for these two records is garbled, so SDS Studio's column map is a best reading. " + CheckOnScannerText,
        };
        if (p.Display is { } d)
        {
            var r = d.Record;
            s.Groups.Add(new("Display", new[]
            {
                F.Choice("Motorola talkgroup format", "How Motorola talkgroup IDs are shown: DEC (decimal) or HEX (hexadecimal).",
                    () => d.MotorolaTgidFormat, v => d.MotorolaTgidFormat = v, V.TgidFormatsMotorola, Changed, r, DisplayOptions.MotorolaTgidFormatColumn),
                F.Choice("EDACS talkgroup format", "How EDACS talkgroup IDs are shown: AFS (agency-fleet-subfleet) or DEC (decimal).",
                    () => d.EdacsTgidFormat, v => d.EdacsTgidFormat = v, V.TgidFormatsEdacs, Changed, r, DisplayOptions.EdacsTgidFormatColumn),
                F.Toggle("Simple mode", "On: the simpler 3-line display.",
                    () => d.SimpleMode, v => d.SimpleMode = v, Changed, r, DisplayOptions.SimpleModeColumn),
                F.Choice("Color mode", "The display's color scheme: COLOR, BLACK (dark background) or WHITE (light background).",
                    () => d.ColorMode, v => d.ColorMode = v, V.ColorModes, Changed, r, DisplayOptions.ColorModeColumn),
            }));
        }
        if (p.Backlight is { } b)
        {
            var r = b.Record;
            var fields = new List<SettingFieldViewModel>();
            if (Applies(ScannerModel.SDS100))
            {
                fields.Add(F.Choice("Brightness", "Display backlight brightness, 10–100 percent.",
                    () => b.Brightness, v => b.Brightness = v, V.BrightnessLevels, Changed, r, BacklightSettings.BrightnessColumn).With(modelNote: OnlyNote(ScannerModel.SDS100)));
                fields.Add(F.Toggle("Key backlight", "On: the keypad lights up with the display.",
                    () => b.KeyBacklight, v => b.KeyBacklight = v, Changed, r, BacklightSettings.KeyBacklightColumn).With(modelNote: OnlyNote(ScannerModel.SDS100)));
                fields.Add(F.Toggle("External power light", "On: the backlight stays on while the scanner runs on external power.",
                    () => b.ExternalPowerLight, v => b.ExternalPowerLight = v, Changed, r, BacklightSettings.ExternalPowerLightColumn).With(modelNote: OnlyNote(ScannerModel.SDS100)));
            }
            fields.Add(F.Toggle("Flash LED", "On: the alert light flashes while the display backlight is off.",
                () => b.FlashLed, v => b.FlashLed = v, Changed, r, BacklightSettings.FlashLedColumn));
            fields.Add(F.Choice("Squelch light (seconds)", "Turn the backlight on when squelch opens: Off, for 5/10/15 seconds, or for as long as the squelch is open (OpenSquelch).",
                () => b.SquelchLight, v => b.SquelchLight = v, V.SquelchLights, Changed, r, BacklightSettings.SquelchLightColumn));
            fields.Add(F.Choice("Key light (seconds)", "How long the backlight stays on after you press a key: 15–120 seconds or Infinite.",
                () => b.KeyLight, v => b.KeyLight = v, V.KeyLights, Changed, r, BacklightSettings.KeyLightColumn));
            if (Applies(ScannerModel.SDS200))
            {
                var note = OnlyNote(ScannerModel.SDS200);
                fields.Add(F.Choice("Dimmer mode", "Auto: the dimmer follows the vehicle's dimmer/headlight line. Manual: use the Manual level below.",
                    () => b.DimmerMode, v => b.DimmerMode = v, V.DimmerModes, Changed, r, BacklightSettings.DimmerModeColumn).With(modelNote: note));
                fields.Add(F.Choice("Auto polarity", "For Auto dimming: Auto+ dims when the dimmer line is high, Auto- when it is low.",
                    () => b.AutoPolarity, v => b.AutoPolarity = v, V.AutoPolarities, Changed, r, BacklightSettings.AutoPolarityColumn).With(modelNote: note));
                fields.Add(F.Choice("Manual level", "The dimmer step used in Manual mode: Low, Middle or High.",
                    () => b.ManualLevel, v => b.ManualLevel = v, V.ManualDimmerLevels, Changed, r, BacklightSettings.ManualLevelColumn).With(modelNote: note));
                fields.Add(F.Choice("Dimmer low (%)", "Brightness of the Low dimmer step, 10–100 percent.",
                    () => b.DimmerLow, v => b.DimmerLow = v, V.BrightnessLevels, Changed, r, BacklightSettings.DimmerLowColumn).With(modelNote: note));
                fields.Add(F.Choice("Dimmer middle (%)", "Brightness of the Middle dimmer step, 10–100 percent.",
                    () => b.DimmerMiddle, v => b.DimmerMiddle = v, V.BrightnessLevels, Changed, r, BacklightSettings.DimmerMiddleColumn).With(modelNote: note));
                fields.Add(F.Choice("Dimmer high (%)", "Brightness of the High dimmer step, 10–100 percent.",
                    () => b.DimmerHigh, v => b.DimmerHigh = v, V.BrightnessLevels, Changed, r, BacklightSettings.DimmerHighColumn).With(modelNote: note));
                fields.Add(F.Toggle("Key backlight", "On: the keypad lights up with the display.",
                    () => b.KeyBacklight2, v => b.KeyBacklight2 = v, Changed, r, BacklightSettings.KeyBacklight2Column).With(modelNote: note));
            }
            s.Groups.Add(new("Backlight", fields));
        }
        if (s.Groups.Count == 0) return Missing(s, DisplayOptions.Keyword);
        return s;
    }

    // ------------------------------------------------------------------ Battery

    private SettingsSectionViewModel Battery(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel(Model == ScannerModel.Unknown ? "Battery (SDS100 only)" : "Battery",
            "Battery settings for the SDS100 handheld. The SDS200 ignores them.");
        if (p.Battery is not { } b) return Missing(s, BatterySettings.Keyword);
        var r = b.Record;
        var note = OnlyNote(ScannerModel.SDS100);
        s.Groups.Add(new("Battery", new[]
        {
            F.Toggle("Battery save", "On: the scanner saves power by turning the receiver off for short moments while nothing is heard.",
                () => b.BatterySave, v => b.BatterySave = v, Changed, r, BatterySettings.BatterySaveColumn).With(modelNote: note),
            F.Entry("Low-battery alert interval", "How often the low-battery alert repeats, 1–60. Uniden's specification gives no unit (probably seconds).",
                () => b.AlertInterval, v => b.AlertInterval = v, Changed, r, BatterySettings.AlertIntervalColumn).With(modelNote: note, placeholder: "1–60"),
            F.Choice("Low-battery alert tone", "Pitch of the low-battery alert. The specification gives no unit; these look like hertz.",
                () => b.AlertTone, v => b.AlertTone = v, V.BatteryAlertTones, Changed, r, BatterySettings.AlertToneColumn).With(modelNote: note),
            F.Choice("Low-battery alert volume", "Loudness of the low-battery alert: Off, 1–15, or Auto (follows the main volume).",
                () => b.AlertVolume, v => b.AlertVolume = v, new[] { V.Off }.Concat(Range(1, V.AlertVolumeMax)).Append(V.Auto).ToArray(), Changed, r, BatterySettings.AlertVolumeColumn).With(modelNote: note),
        }));
        return s;
    }

    // ------------------------------------------------------------------ Service types

    private SettingsSectionViewModel ServiceTypesSection(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Service types",
            "Which kinds of channels the scanner plays. Turn a type Off to skip every channel tagged with it (in favorites and the database).");
        var st = p.ServiceTypes;
        if (st.Standard is { } std)
            s.Groups.Add(new("Standard service types", Enumerable.Range(1, ServiceTypeFilter.StandardCount).Select(id =>
            {
                var name = ServiceTypes.All.TryGetValue(id, out var n) ? n : "(unassigned)";
                return F.Toggle($"{id:00} {name}",
                    ServiceTypes.All.ContainsKey(id)
                        ? $"On: the scanner plays channels tagged \"{name}\". Off: they are skipped."
                        : $"Service type {id} has no name in Uniden's list; it is kept so the file stays complete.",
                    () => st.IsEnabled(id), v => st.SetEnabled(id, v), Changed, std, ServiceTypeFilter.Locate(id)!.Value.Column);
            }), columns: 3));
        if (st.Custom is { } cus)
            s.Groups.Add(new("Custom service types", Enumerable.Range(0, ServiceTypeFilter.CustomCount).Select(i =>
            {
                var id = ServiceTypeFilter.FirstCustomFuncTagId + i;
                var name = ServiceTypes.NameOf(id.ToString(CultureInfo.InvariantCulture));
                return F.Toggle(name, $"On: the scanner plays channels tagged \"{name}\". Off: they are skipped.",
                    () => st.IsEnabled(id), v => st.SetEnabled(id, v), Changed, cus, i);
            }), columns: 3));
        if (s.Groups.Count == 0) return Missing(s, ServiceTypeFilter.Keyword);
        return s;
    }

    // ------------------------------------------------------------------ Avoid / IFX

    private SettingsSectionViewModel AvoidIfx(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Avoid & IFX lists",
            "Frequencies Search and Close Call should skip, and frequencies that need the scanner's IF exchange.")
        {
            Caution = "Uniden's specification doesn't say how an empty slot is written; SDS Studio writes an empty field. " + CheckOnScannerText,
        };
        SettingsGroupViewModel Slots(FrequencyList list, string header, string tip) => new(header,
            Enumerable.Range(1, FrequencyList.Slots).Select(slot =>
                F.Converted($"Slot {slot}", tip,
                    () => list.Record.Get(FrequencyList.SlotColumn(slot)),
                    v => list.SetSlot(slot, v.Length == 0 ? null : long.Parse(v, CultureInfo.InvariantCulture)),
                    F.MHzOptional.ToDisplay, F.MHzOptional.FromDisplay, Changed, list.Record, FrequencyList.SlotColumn(slot))
                   .With(placeholder: "MHz")), columns: 4, labelWidth: 60);

        if (p.AvoidFrequencies is { } a)
            s.Groups.Add(Slots(a, "Search / Close Call avoid list (up to 16)",
                "A frequency (MHz) that Search and Close Call will skip — e.g. a birdie or a constant carrier. Leave blank for none."));
        if (p.IfxFrequencies is { } i)
            s.Groups.Add(Slots(i, "IFX frequencies (up to 16)",
                "A frequency (MHz) where the scanner uses IF exchange: it shifts its internal (intermediate) frequency to get rid of interference it causes itself. Leave blank for none."));
        if (s.Groups.Count == 0) return Missing(s, FrequencyList.AvoidKeyword);
        return s;
    }

    // ------------------------------------------------------------------ Broadcast screen

    private SettingsSectionViewModel Broadcast(ProfileConfig p)
    {
        var s = new SettingsSectionViewModel("Broadcast screen",
            "Bands with strong, always-on broadcast signals that Search and Close Call should ignore.");
        var bs = p.BroadcastScreen;
        if (bs.Preset is { } pre)
        {
            string Name(BroadcastPreset b) => b switch
            {
                BroadcastPreset.Pager => "Pagers",
                BroadcastPreset.FM => "FM broadcast",
                BroadcastPreset.UhfTv => "UHF TV",
                BroadcastPreset.VhfTv => "VHF TV",
                _ => "NOAA weather",
            };
            s.Groups.Add(new("Preset bands", Enum.GetValues<BroadcastPreset>().Select(b =>
                F.Toggle(Name(b), $"On: Search and Close Call ignore hits in the {Name(b)} band.",
                    () => bs.IsPresetEnabled(b), v => bs.SetPresetEnabled(b, v), Changed, pre, (int)b)), columns: 3));
        }
        if (bs.Custom is { } cus)
        {
            long Hz(string raw) => long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0;
            var cols = new SettingsColumn[]
            {
                new("#", 45, "Custom band number (0–9)."),
                new("Screen", 85, "On: Search and Close Call ignore hits between these edges."),
                new("Lower MHz", 110, "Bottom edge of the band to ignore, in MHz (0–1300)."),
                new("Upper MHz", 110, "Top edge of the band to ignore, in MHz (0–1300)."),
            };
            s.Tables.Add(new SettingsTableViewModel("Custom bands", cols,
                () => Enumerable.Range(0, BroadcastScreen.CustomBands).Cast<object>(),
                (o, _) =>
                {
                    var band = (int)o;
                    return new[]
                    {
                        F.ReadOnly("#", cols[0].Tooltip, () => band.ToString(CultureInfo.InvariantCulture)).With(width: 45),
                        F.Toggle("Screen", cols[1].Tooltip, () => bs.IsCustomEnabled(band),
                            v => { var (lo, hi) = bs.GetCustomBand(band); bs.SetCustomBand(band, v, Hz(lo), Hz(hi)); },
                            Changed, cus, BroadcastScreen.EnableColumn(band)).With(width: 85),
                        F.Converted("Lower MHz", cols[2].Tooltip, () => bs.GetCustomBand(band).Lower,
                            v => { var (_, hi) = bs.GetCustomBand(band); bs.SetCustomBand(band, bs.IsCustomEnabled(band), Hz(v), Hz(hi)); },
                            F.MHzOptional.ToDisplay, F.MHzOptional.FromDisplay, Changed, cus, BroadcastScreen.LowerColumn(band)).With(width: 110, placeholder: "MHz"),
                        F.Converted("Upper MHz", cols[3].Tooltip, () => bs.GetCustomBand(band).Upper,
                            v => { var (lo, _) = bs.GetCustomBand(band); bs.SetCustomBand(band, bs.IsCustomEnabled(band), Hz(lo), Hz(v)); },
                            F.MHzOptional.ToDisplay, F.MHzOptional.FromDisplay, Changed, cus, BroadcastScreen.UpperColumn(band)).With(width: 110, placeholder: "MHz"),
                    };
                },
                null, null, BroadcastScreen.CustomBands, "band", Changed,
                note: "Uniden's specification gives the range as 0–1300 MHz; SDS Studio stores the edges in hertz like every other frequency. " + CheckOnScannerText));
        }
        if (s.Groups.Count == 0 && s.Tables.Count == 0) return Missing(s, BroadcastScreen.PresetKeyword);
        return s;
    }

    // ------------------------------------------------------------------ Discovery

    private SettingsSectionViewModel DiscoverySection(DiscoveryConfig d)
    {
        var s = new SettingsSectionViewModel("Discovery sessions",
            "Discovery listens to a range or a trunked system and logs what it hears, so you can find active channels and talkgroups.");
        var conv = new SettingsColumn[]
        {
            new("Name", 130, "A name for the session (up to 32 characters)."),
            new("Lower MHz", 90, "Bottom of the range to listen to, in MHz."),
            new("Upper MHz", 90, "Top of the range to listen to, in MHz."),
            new("Mod.", 80, "Modulation: Auto, AM, NFM, FM, WFM or FMB."),
            new("Step", 90, "Channel spacing in Hz, or Auto."),
            new("Delay", 65, "Seconds to wait after a transmission ends (0–5)."),
            new("Logging", 80, "All: log every hit. New: log only frequencies not already logged."),
            new("Compare DB", 90, "On: compare hits with the database and mark the ones it doesn't know."),
            new("Record (s)", 80, "Seconds of audio to record for each hit (0 = no recording)."),
            new("Time-out", 75, "Stop the session after this many minutes with no new hits (0 = never)."),
            new("Auto store", 90, "On: new hits are stored automatically."),
        };
        s.Tables.Add(new SettingsTableViewModel("Conventional discovery", conv,
            () => d.Conventional,
            (o, _) =>
            {
                var x = (ConvDiscoverySession)o;
                var r = x.Record;
                return new[]
                {
                    F.Entry("Name", conv[0].Tooltip, () => x.Name, v => x.Name = v, Changed, r, ConvDiscoverySession.NameColumn).With(width: 130),
                    F.Converted("Lower MHz", conv[1].Tooltip, () => r.Get(ConvDiscoverySession.LowerColumn), v => x.LowerHz = long.Parse(v, CultureInfo.InvariantCulture),
                        F.MHz.ToDisplay, F.MHz.FromDisplay, Changed, r, ConvDiscoverySession.LowerColumn).With(width: 90, placeholder: "MHz"),
                    F.Converted("Upper MHz", conv[2].Tooltip, () => r.Get(ConvDiscoverySession.UpperColumn), v => x.UpperHz = long.Parse(v, CultureInfo.InvariantCulture),
                        F.MHz.ToDisplay, F.MHz.FromDisplay, Changed, r, ConvDiscoverySession.UpperColumn).With(width: 90, placeholder: "MHz"),
                    F.Choice("Mod.", conv[3].Tooltip, () => x.Modulation, v => x.Modulation = v, V.SearchModulations, Changed, r, ConvDiscoverySession.ModulationColumn).With(width: 80),
                    F.Choice("Step", conv[4].Tooltip, () => x.Step, v => x.Step = v, V.SearchSteps, Changed, r, ConvDiscoverySession.StepColumn).With(width: 90),
                    F.Choice("Delay", conv[5].Tooltip, () => x.Delay, v => x.Delay = v, V.DiscoveryDelays, Changed, r, ConvDiscoverySession.DelayColumn).With(width: 65),
                    F.Choice("Logging", conv[6].Tooltip, () => x.Logging, v => x.Logging = v, V.DiscoveryLogging, Changed, r, ConvDiscoverySession.LoggingColumn).With(width: 80),
                    F.Toggle("Compare DB", conv[7].Tooltip, () => x.CompareDb, v => x.CompareDb = v, Changed, r, ConvDiscoverySession.CompareDbColumn).With(width: 90),
                    F.Choice("Record (s)", conv[8].Tooltip, () => x.Duration, v => x.Duration = v, V.DiscoveryDurations, Changed, r, ConvDiscoverySession.DurationColumn).With(width: 80),
                    F.Choice("Time-out", conv[9].Tooltip, () => x.TimeOut, v => x.TimeOut = v, V.DiscoveryTimeOuts, Changed, r, ConvDiscoverySession.TimeOutColumn).With(width: 75),
                    F.Toggle("Auto store", conv[10].Tooltip, () => x.AutoStore, v => x.AutoStore = v, Changed, r, ConvDiscoverySession.AutoStoreColumn).With(width: 90),
                };
            },
            () => d.AddConventional("New session", 0, 0),
            o => d.Remove((SettingsRecord)o),
            null, "session", Changed,
            note: "A new session starts with no frequencies — enter its lower and upper edges. Its other settings are SDS Studio's starting choices, not Uniden's."));

        var trunk = new SettingsColumn[]
        {
            new("Name", 150, "A name for the session (up to 32 characters)."),
            new("Delay", 70, "Seconds to wait after a transmission ends (0–5)."),
            new("Logging", 85, "All: log every hit. New: log only talkgroups not already logged."),
            new("Compare DB", 95, "On: compare hits with the database and mark the ones it doesn't know."),
            new("Record (s)", 85, "Seconds of audio to record for each hit (0 = no recording)."),
            new("Time-out", 80, "Stop the session after this many minutes with no new hits (0 = never)."),
            new("Auto store", 95, "On: new hits are stored automatically."),
            new("System", 150, "The trunked system this session listens to. Chosen on the scanner — read-only here."),
            new("Site", 130, "The site this session listens to. Chosen on the scanner — read-only here."),
            new("Favorites list", 120, "The favorites list the system comes from (blank = the full database). Chosen on the scanner — read-only here."),
        };
        s.Tables.Add(new SettingsTableViewModel("Trunked discovery", trunk,
            () => d.Trunk,
            (o, _) =>
            {
                var x = (TrunkDiscoverySession)o;
                var r = x.Record;
                return new[]
                {
                    F.Entry("Name", trunk[0].Tooltip, () => x.Name, v => x.Name = v, Changed, r, TrunkDiscoverySession.NameColumn).With(width: 150),
                    F.Choice("Delay", trunk[1].Tooltip, () => x.Delay, v => x.Delay = v, V.DiscoveryDelays, Changed, r, TrunkDiscoverySession.DelayColumn).With(width: 70),
                    F.Choice("Logging", trunk[2].Tooltip, () => x.Logging, v => x.Logging = v, V.DiscoveryLogging, Changed, r, TrunkDiscoverySession.LoggingColumn).With(width: 85),
                    F.Toggle("Compare DB", trunk[3].Tooltip, () => x.CompareDb, v => x.CompareDb = v, Changed, r, TrunkDiscoverySession.CompareDbColumn).With(width: 95),
                    F.Choice("Record (s)", trunk[4].Tooltip, () => x.Duration, v => x.Duration = v, V.DiscoveryDurations, Changed, r, TrunkDiscoverySession.DurationColumn).With(width: 85),
                    F.Choice("Time-out", trunk[5].Tooltip, () => x.TimeOut, v => x.TimeOut = v, V.DiscoveryTimeOuts, Changed, r, TrunkDiscoverySession.TimeOutColumn).With(width: 80),
                    F.Toggle("Auto store", trunk[6].Tooltip, () => x.AutoStore, v => x.AutoStore = v, Changed, r, TrunkDiscoverySession.AutoStoreColumn).With(width: 95),
                    F.ReadOnly("System", trunk[7].Tooltip, () => x.SystemName).With(width: 150),
                    F.ReadOnly("Site", trunk[8].Tooltip, () => x.SiteName).With(width: 130),
                    F.ReadOnly("Favorites list", trunk[9].Tooltip, () => x.FavoritesListName).With(width: 120),
                };
            },
            () => d.AddTrunk("New session"),
            o => d.Remove((SettingsRecord)o),
            null, "session", Changed,
            note: "The system and site are chosen on the scanner, not here: a new session is saved without them and the scanner asks when you start it."));

        if (!_discoveryExistsOnCard)
            s.Groups.Add(new($"No {DiscoveryConfig.FileName} on this card yet", Array.Empty<SettingFieldViewModel>(),
                note: $"Add a session below and SDS Studio will create {DiscoveryConfig.FileName} when you save."));
        return s;
    }
}
