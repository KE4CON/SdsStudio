using System.Globalization;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Settings;

// Typed views over profile.cfg records. Column numbers are 0-based indexes into HpdRecord.Fields
// (i.e. the first parameter after the keyword is column 0), taken from the "Profile.config" sheet
// of the SDS File Specification v2.00. The spec's tables were converted from a spreadsheet; where
// the conversion left a column position open to interpretation, the class says so. None of these
// layouts has yet been checked against a real Sentinel/scanner-written profile.cfg (Phase 4).

/// <summary>[GlobalSetting] — scanner-wide settings.</summary>
/// <remarks>
/// Column layout as read from the spec's four-row format table:
/// 0 ScanHpdb, 1 G-Attenuator, 2 Reserve, 3 Priority Scan mode, 4 Close Call mode,
/// 5 WX Priority mode, 6 Priority Interval, 7 Priority Max Channels, 8-10 Srch Key 1-3,
/// 11 Key Lock, 12 Key Beep, 13 Volume, 14 Squelch, 15 SearchWithScanList,
/// 16 SearchWithScan System Avoid, 17 Site NAC Operation, 18 Global Auto Filter, 19 Audio Off Time.
/// AMBIGUITY: the text conversion wraps the column-15 header as "Scan / SearchWithScan / List" and
/// the column-16 header as "Search With / Scan / System Avoid"; the parameter list names them
/// "SearchWithScanList" and "SearchWithScan System Avoid", which is the reading used here.
/// </remarks>
public sealed class GlobalSettings : SettingsRecord
{
    public const string Keyword = "GlobalSetting";
    public const int ScanHpdbColumn = 0, GlobalAttenuatorColumn = 1, PriorityScanModeColumn = 3,
        CloseCallModeColumn = 4, WxPriorityModeColumn = 5, PriorityIntervalColumn = 6,
        PriorityMaxChannelsColumn = 7, SearchKey1Column = 8, KeyLockColumn = 11, KeyBeepColumn = 12,
        VolumeColumn = 13, SquelchColumn = 14, SearchWithScanListColumn = 15,
        SearchWithScanSystemAvoidColumn = 16, SiteNacOperationColumn = 17, GlobalAutoFilterColumn = 18,
        AudioOffTimeColumn = 19;
    public const int SearchKeyCount = 3;

    public GlobalSettings(HpdRecord record) : base(record) { }

    public bool ScanHpdb { get => GetOnOff(ScanHpdbColumn); set => SetOnOff(ScanHpdbColumn, value); }
    public bool GlobalAttenuator { get => GetOnOff(GlobalAttenuatorColumn); set => SetOnOff(GlobalAttenuatorColumn, value); }
    /// <summary>Off / DND / Priority.</summary>
    public string PriorityScanMode { get => Get(PriorityScanModeColumn); set => Set(PriorityScanModeColumn, value); }
    /// <summary>Off / DND / Priority.</summary>
    public string CloseCallMode { get => Get(CloseCallModeColumn); set => Set(CloseCallModeColumn, value); }
    /// <summary>Off / Priority.</summary>
    public string WxPriorityMode { get => Get(WxPriorityModeColumn); set => Set(WxPriorityModeColumn, value); }
    /// <summary>1-10 seconds.</summary>
    public string PriorityInterval { get => Get(PriorityIntervalColumn); set => Set(PriorityIntervalColumn, value); }
    /// <summary>1-100.</summary>
    public string PriorityMaxChannels { get => Get(PriorityMaxChannelsColumn); set => Set(PriorityMaxChannelsColumn, value); }

    /// <summary>Search key 1-3: Off, Custom0-Custom9, ToneOut, CloseCall, Waterfall.</summary>
    public string GetSearchKey(int key) => Get(SearchKeyColumn(key));
    public void SetSearchKey(int key, string value) => Set(SearchKeyColumn(key), value);
    public static int SearchKeyColumn(int key) =>
        key is >= 1 and <= SearchKeyCount ? SearchKey1Column + key - 1 : throw new ArgumentOutOfRangeException(nameof(key), "Search key is 1-3.");

    public bool KeyLock { get => GetOnOff(KeyLockColumn); set => SetOnOff(KeyLockColumn, value); }
    /// <summary>Off / 1-15 / Auto.</summary>
    public string KeyBeep { get => Get(KeyBeepColumn); set => Set(KeyBeepColumn, value); }
    /// <summary>0-15 on the SDS100 (handheld), 0-29 on the SDS200 (mobile).</summary>
    public string Volume { get => Get(VolumeColumn); set => Set(VolumeColumn, value); }
    /// <summary>0-15 on the SDS100 (handheld), 0-19 on the SDS200 (mobile).</summary>
    public string Squelch { get => Get(SquelchColumn); set => Set(SquelchColumn, value); }
    public bool SearchWithScanList { get => GetOnOff(SearchWithScanListColumn); set => SetOnOff(SearchWithScanListColumn, value); }
    public bool SearchWithScanSystemAvoid { get => GetOnOff(SearchWithScanSystemAvoidColumn); set => SetOnOff(SearchWithScanSystemAvoidColumn, value); }
    /// <summary>Ignore / Compare.</summary>
    public string SiteNacOperation { get => Get(SiteNacOperationColumn); set => Set(SiteNacOperationColumn, value); }
    /// <summary>Normal / Invert / Auto / Wide Normal / Wide Invert / Wide Auto / Off.</summary>
    public string GlobalAutoFilter { get => Get(GlobalAutoFilterColumn); set => Set(GlobalAutoFilterColumn, value); }
    /// <summary>Milliseconds: 0 (infinite), 100, 500, 1000, 2000, 3000, 4000, 5000, 10000, 30000.</summary>
    public string AudioOffTime { get => Get(AudioOffTimeColumn); set => Set(AudioOffTimeColumn, value); }
}

/// <summary>[SearchCommon] — settings shared by Search and Close Call search.</summary>
/// <remarks>0 Reserve, 1 Repeater Find, 2 Attenuator, 3 Delay, 4 Modulation, 5 agc_analog,
/// 6 agc_digital, 7 Digital_waiting_time, 8 Digital_threshold_Mode, 9 Digital_threshold_Level, 10 Filter.</remarks>
public sealed class SearchCommonSettings : SettingsRecord
{
    public const string Keyword = "SearchCommon";
    public const int RepeaterFindColumn = 1, AttenuatorColumn = 2, DelayColumn = 3, ModulationColumn = 4,
        AnalogAgcColumn = 5, DigitalAgcColumn = 6, DigitalWaitingTimeColumn = 7,
        DigitalThresholdModeColumn = 8, DigitalThresholdLevelColumn = 9, FilterColumn = 10;

    public SearchCommonSettings(HpdRecord record) : base(record) { }

    public bool RepeaterFind { get => GetOnOff(RepeaterFindColumn); set => SetOnOff(RepeaterFindColumn, value); }
    public bool Attenuator { get => GetOnOff(AttenuatorColumn); set => SetOnOff(AttenuatorColumn, value); }
    public string Delay { get => Get(DelayColumn); set => Set(DelayColumn, value); }
    public string Modulation { get => Get(ModulationColumn); set => Set(ModulationColumn, value); }
    public bool AnalogAgc { get => GetOnOff(AnalogAgcColumn); set => SetOnOff(AnalogAgcColumn, value); }
    public bool DigitalAgc { get => GetOnOff(DigitalAgcColumn); set => SetOnOff(DigitalAgcColumn, value); }
    /// <summary>0-1000 ms.</summary>
    public string DigitalWaitingTime { get => Get(DigitalWaitingTimeColumn); set => Set(DigitalWaitingTimeColumn, value); }
    public string DigitalThresholdMode { get => Get(DigitalThresholdModeColumn); set => Set(DigitalThresholdModeColumn, value); }
    /// <summary>5-13.</summary>
    public string DigitalThresholdLevel { get => Get(DigitalThresholdLevelColumn); set => Set(DigitalThresholdLevelColumn, value); }
    public string Filter { get => Get(FilterColumn); set => Set(FilterColumn, value); }
}

/// <summary>
/// [LimitSearch] — one Custom Search range ("bank"). The directory map describes profile.cfg as
/// "Profile ... and Limit Search", GlobalSetting's search keys name "Custom0"-"Custom9", and
/// app_data.cfg's [CustomSearch] stores "Bank 0-9": so the user's custom search ranges are the
/// LimitSearch records. AMBIGUITY: the spec does not say whether SrchId numbering starts at 0 or 1,
/// so the SrchId ↔ CustomN mapping is not assumed here.
/// </summary>
/// <remarks>0 MyId, 1 Name, 2 Lower, 3 Upper, 4 Modulation, 5 Step, 6 Delay, 7 Attenuator,
/// 8 BankStatus, 9 Avoid, 10-13 Reserve, 14 Hold Time, 15 Analog AGC, 16 Digital AGC,
/// 17 Digital Waiting Time, 18 Digital Threshold Mode, 19 Digital Threshold Level.</remarks>
public sealed class CustomSearchRange : SettingsRecord
{
    public const string Keyword = "LimitSearch";
    public const string IdPrefix = "SrchId=";
    public const int MaxRanges = 10; // Custom0-Custom9 / app_data "Bank 0-9"
    public const int IdColumn = 0, NameColumn = 1, LowerColumn = 2, UpperColumn = 3, ModulationColumn = 4,
        StepColumn = 5, DelayColumn = 6, AttenuatorColumn = 7, BankEnabledColumn = 8, AvoidColumn = 9,
        HoldTimeColumn = 14, AnalogAgcColumn = 15, DigitalAgcColumn = 16, DigitalWaitingTimeColumn = 17,
        DigitalThresholdModeColumn = 18, DigitalThresholdLevelColumn = 19;

    public CustomSearchRange(HpdRecord record) : base(record) { }

    /// <summary>"SrchId=xx".</summary>
    public string Id => Get(IdColumn);
    public string Name { get => Get(NameColumn); set => Set(NameColumn, value); }
    public long LowerHz { get => GetHz(LowerColumn); set => SetHz(LowerColumn, value); }
    public long UpperHz { get => GetHz(UpperColumn); set => SetHz(UpperColumn, value); }
    public string Modulation { get => Get(ModulationColumn); set => Set(ModulationColumn, value); }
    /// <summary>Auto or step in Hz.</summary>
    public string Step { get => Get(StepColumn); set => Set(StepColumn, value); }
    public string Delay { get => Get(DelayColumn); set => Set(DelayColumn, value); }
    public bool Attenuator { get => GetOnOff(AttenuatorColumn); set => SetOnOff(AttenuatorColumn, value); }
    /// <summary>"BankStatus" — whether this range is included when custom search runs.</summary>
    public bool BankEnabled { get => GetOnOff(BankEnabledColumn); set => SetOnOff(BankEnabledColumn, value); }
    public bool Avoid { get => GetOnOff(AvoidColumn); set => SetOnOff(AvoidColumn, value); }
    /// <summary>0-255.</summary>
    public string HoldTime { get => Get(HoldTimeColumn); set => Set(HoldTimeColumn, value); }
    public bool AnalogAgc { get => GetOnOff(AnalogAgcColumn); set => SetOnOff(AnalogAgcColumn, value); }
    public bool DigitalAgc { get => GetOnOff(DigitalAgcColumn); set => SetOnOff(DigitalAgcColumn, value); }
    public string DigitalWaitingTime { get => Get(DigitalWaitingTimeColumn); set => Set(DigitalWaitingTimeColumn, value); }
    public string DigitalThresholdMode { get => Get(DigitalThresholdModeColumn); set => Set(DigitalThresholdModeColumn, value); }
    public string DigitalThresholdLevel { get => Get(DigitalThresholdLevelColumn); set => Set(DigitalThresholdLevelColumn, value); }
}

/// <summary>The seven Close Call bands, in file column order.</summary>
/// <remarks>The spec names the bands (band_vhf_l1 ... band_800) but gives no frequency limits.</remarks>
public enum CloseCallBand { VhfLow1, VhfLow2, Air, VhfHigh1, VhfHigh2, Uhf, Band800 }

/// <summary>[CloseCall] — Close Call band and alert settings (the mode itself is GlobalSetting "Close Call mode").</summary>
/// <remarks>
/// 0-1 Reserve, 2 Avoid, 3 pause_time, 4 Alert Type, 5 Alert Volume, 6 Alert Color, 7 Alert Pattern,
/// 8 band_vhf_l1, 9 band_vhf_l2, 10 band_air, 11 band_vhf_h1, 12 band_vhf_h2, 13 band_uhf,
/// 14 band_800, 15-16 Reserve, 17 Hold Time.
/// Note: the spec's description line for this record ("Motorola's Custom Band Plan parameter for
/// C-Chan only Custom Search") is evidently copied from another record; the format table is used.
/// </remarks>
public sealed class CloseCallSettings : SettingsRecord
{
    public const string Keyword = "CloseCall";
    public const int AvoidColumn = 2, PauseTimeColumn = 3, AlertToneColumn = 4, AlertVolumeColumn = 5,
        AlertColorColumn = 6, AlertPatternColumn = 7, FirstBandColumn = 8, HoldTimeColumn = 17;

    public CloseCallSettings(HpdRecord record) : base(record) { }

    /// <summary>"for search with scan".</summary>
    public bool Avoid { get => GetOnOff(AvoidColumn); set => SetOnOff(AvoidColumn, value); }
    /// <summary>3, 5, 10, 15, 30, 45, 60, Infinite (seconds).</summary>
    public string PauseTime { get => Get(PauseTimeColumn); set => Set(PauseTimeColumn, value); }
    public string AlertTone { get => Get(AlertToneColumn); set => Set(AlertToneColumn, value); }
    public string AlertVolume { get => Get(AlertVolumeColumn); set => Set(AlertVolumeColumn, value); }
    public string AlertColor { get => Get(AlertColorColumn); set => Set(AlertColorColumn, value); }
    public string AlertPattern { get => Get(AlertPatternColumn); set => Set(AlertPatternColumn, value); }
    /// <summary>0-255, "for search with scan".</summary>
    public string HoldTime { get => Get(HoldTimeColumn); set => Set(HoldTimeColumn, value); }

    public static int BandColumn(CloseCallBand band) => FirstBandColumn + (int)band;
    public bool IsBandEnabled(CloseCallBand band) => GetOnOff(BandColumn(band));
    public void SetBandEnabled(CloseCallBand band, bool enabled) => SetOnOff(BandColumn(band), enabled);
}

/// <summary>[ToneOut] — one fire tone-out (two-tone sequential paging) channel.</summary>
/// <remarks>0 MyId, 1 Name Tag, 2 Reserve, 3 Frequency, 4 Modulation, 5 Tone A, 6 Tone B,
/// 7 Attenuator, 8 Delay, 9 agc_analog, 10 Alert Tone, 11 Alert Volume, 12 Alert Color, 13 Alert Pattern.</remarks>
public sealed class ToneOutChannel : SettingsRecord
{
    public const string Keyword = "ToneOut";
    public const string IdPrefix = "ToneOutId=";
    /// <summary>
    /// Inferred, not stated for profile.cfg: app_data.cfg's [ToneOut] record says "Channel 1 - 32".
    /// </summary>
    public const int MaxChannels = 32;
    public const int IdColumn = 0, NameColumn = 1, FrequencyColumn = 3, ModulationColumn = 4, ToneAColumn = 5,
        ToneBColumn = 6, AttenuatorColumn = 7, DelayColumn = 8, AnalogAgcColumn = 9, AlertToneColumn = 10,
        AlertVolumeColumn = 11, AlertColorColumn = 12, AlertPatternColumn = 13;

    public ToneOutChannel(HpdRecord record) : base(record) { }

    /// <summary>"ToneOutId=xx".</summary>
    public string Id => Get(IdColumn);
    public string Name { get => Get(NameColumn); set => Set(NameColumn, value); }
    public long FrequencyHz { get => GetHz(FrequencyColumn); set => SetHz(FrequencyColumn, value); }
    /// <summary>AUTO / NFM / FM.</summary>
    public string Modulation { get => Get(ModulationColumn); set => Set(ModulationColumn, value); }
    /// <summary>Raw tone A in 0.1 Hz units ("0, 2500-35000").</summary>
    public string ToneA { get => Get(ToneAColumn); set => Set(ToneAColumn, value); }
    /// <summary>Raw tone B in 0.1 Hz units ("0, 2500-35000").</summary>
    public string ToneB { get => Get(ToneBColumn); set => Set(ToneBColumn, value); }
    /// <summary>Tone A in Hz (e.g. 1032.5); null when unparseable. 0 = unused.</summary>
    public decimal? ToneAHz { get => TenthsToHz(ToneA); set => ToneA = HzToTenths(value); }
    /// <summary>Tone B in Hz (e.g. 1092.4); null when unparseable. 0 = unused.</summary>
    public decimal? ToneBHz { get => TenthsToHz(ToneB); set => ToneB = HzToTenths(value); }
    public bool Attenuator { get => GetOnOff(AttenuatorColumn); set => SetOnOff(AttenuatorColumn, value); }
    /// <summary>0, 1, 2, 3, 4, 5, 10, 30, Infinite.</summary>
    public string Delay { get => Get(DelayColumn); set => Set(DelayColumn, value); }
    public bool AnalogAgc { get => GetOnOff(AnalogAgcColumn); set => SetOnOff(AnalogAgcColumn, value); }
    public string AlertTone { get => Get(AlertToneColumn); set => Set(AlertToneColumn, value); }
    public string AlertVolume { get => Get(AlertVolumeColumn); set => Set(AlertVolumeColumn, value); }
    public string AlertColor { get => Get(AlertColorColumn); set => Set(AlertColorColumn, value); }
    public string AlertPattern { get => Get(AlertPatternColumn); set => Set(AlertPatternColumn, value); }

    private static decimal? TenthsToHz(string raw) =>
        int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) ? t / 10m : null;

    private static string HzToTenths(decimal? hz) =>
        hz is null ? string.Empty : ((int)Math.Round(hz.Value * 10m, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);
}

/// <summary>[Weather] — weather-scan receive settings.</summary>
/// <remarks>0 Reserve, 1 Delay, 2 Attenuator, 3 agc_analog.</remarks>
public sealed class WeatherSettings : SettingsRecord
{
    public const string Keyword = "Weather";
    public const int DelayColumn = 1, AttenuatorColumn = 2, AnalogAgcColumn = 3;
    public WeatherSettings(HpdRecord record) : base(record) { }
    public string Delay { get => Get(DelayColumn); set => Set(DelayColumn, value); }
    public bool Attenuator { get => GetOnOff(AttenuatorColumn); set => SetOnOff(AttenuatorColumn, value); }
    public bool AnalogAgc { get => GetOnOff(AnalogAgcColumn); set => SetOnOff(AnalogAgcColumn, value); }
}

/// <summary>[WxSameList] — one of the five SAME county groups (up to eight FIPS codes each).</summary>
/// <remarks>0 SameId ("SameId=1".."SameId=5"), 1 Name, 2-9 FIPS 0-7 ("000000"-"999999" or "------" = none).</remarks>
public sealed class WxSameGroup : SettingsRecord
{
    public const string Keyword = "WxSameList";
    public const string IdPrefix = "SameId=";
    public const int IdColumn = 0, NameColumn = 1, FirstFipsColumn = 2, FipsSlots = 8;

    public WxSameGroup(HpdRecord record) : base(record) { }

    public string Id => Get(IdColumn);
    public string Name { get => Get(NameColumn); set => Set(NameColumn, value); }

    public static int FipsColumn(int slot) =>
        slot is >= 0 and < FipsSlots ? FirstFipsColumn + slot : throw new ArgumentOutOfRangeException(nameof(slot), "FIPS slot is 0-7.");
    public string GetFips(int slot) => Get(FipsColumn(slot));
    public void SetFips(int slot, string? code) => Set(FipsColumn(slot), string.IsNullOrEmpty(code) ? SettingsValues.NoFips : code);

    /// <summary>The FIPS codes that are set (slots holding "------" or empty are skipped).</summary>
    public IReadOnlyList<string> FipsCodes => Enumerable.Range(0, FipsSlots).Select(GetFips)
        .Where(f => f.Length > 0 && f != SettingsValues.NoFips).ToList();
}

/// <summary>[CurrentLocation] — the location used for location-based scanning.</summary>
/// <remarks>0 latitude, 1 longitude (decimal degrees, up to six decimals per "Latitude/Longitude"), 2 Range (0.0-50.0 miles, 0.5 step).</remarks>
public sealed class CurrentLocation : SettingsRecord
{
    public const string Keyword = "CurrentLocation";
    public const int LatitudeColumn = 0, LongitudeColumn = 1, RangeColumn = 2;
    public CurrentLocation(HpdRecord record) : base(record) { }
    public string Latitude { get => Get(LatitudeColumn); set => Set(LatitudeColumn, value); }
    public string Longitude { get => Get(LongitudeColumn); set => Set(LongitudeColumn, value); }
    public string RangeMiles { get => Get(RangeColumn); set => Set(RangeColumn, value); }

    /// <summary>Writes lat/lon with six decimals, as the spec's "Latitude/Longitude" rule allows.</summary>
    public void SetPosition(double latitude, double longitude)
    {
        Latitude = latitude.ToString("0.000000", CultureInfo.InvariantCulture);
        Longitude = longitude.ToString("0.000000", CultureInfo.InvariantCulture);
    }
}

/// <summary>[ClockOption].</summary>
/// <remarks>0 Reserve, 1 TimeZone (-14.0..14.0, 0.5 step), 2 Daylight Save.</remarks>
public sealed class ClockOptions : SettingsRecord
{
    public const string Keyword = "ClockOption";
    public const int TimeZoneColumn = 1, DaylightSavingColumn = 2;
    public ClockOptions(HpdRecord record) : base(record) { }
    /// <summary>Hours from UTC, e.g. "-6.0" (0.5 = 30 minutes).</summary>
    public string TimeZone { get => Get(TimeZoneColumn); set => Set(TimeZoneColumn, value); }
    public bool DaylightSaving { get => GetOnOff(DaylightSavingColumn); set => SetOnOff(DaylightSavingColumn, value); }
}

/// <summary>[DisplayOption].</summary>
/// <remarks>
/// AMBIGUITY (significant): the format table is badly mangled by text conversion. Read as:
/// 0-4 Reserve, 5 MotTgidFormat, 6-7 Reserve, 8 Reserve (Upside_down), 9 Reserve,
/// 10 Simple mode (3 Line mode), 11 EdacTgidFormat, 12 Color Mode.
/// The parameter list also names "ScnDisp Mode (Mode 1/Mode 2)", which does not appear in the
/// format table at all, so it is not exposed. Treat these column positions as unverified.
/// </remarks>
public sealed class DisplayOptions : SettingsRecord
{
    public const string Keyword = "DisplayOption";
    public const int MotorolaTgidFormatColumn = 5, SimpleModeColumn = 10, EdacsTgidFormatColumn = 11, ColorModeColumn = 12;
    public DisplayOptions(HpdRecord record) : base(record) { }
    /// <summary>DEC / HEX.</summary>
    public string MotorolaTgidFormat { get => Get(MotorolaTgidFormatColumn); set => Set(MotorolaTgidFormatColumn, value); }
    public bool SimpleMode { get => GetOnOff(SimpleModeColumn); set => SetOnOff(SimpleModeColumn, value); }
    /// <summary>AFS / DEC.</summary>
    public string EdacsTgidFormat { get => Get(EdacsTgidFormatColumn); set => Set(EdacsTgidFormatColumn, value); }
    /// <summary>COLOR / BLACK / WHITE.</summary>
    public string ColorMode { get => Get(ColorModeColumn); set => Set(ColorModeColumn, value); }
}

/// <summary>[Backlight].</summary>
/// <remarks>
/// 0-4 Reserve (the spec numbers these 0-4 above the table), 5 Brightness*, 6 Key_Backlight*,
/// 7 FlashLed, 8 Ext_PWR_Light*, 9 SQ Light, 10 Key Light, 11 Dimmer_mode†, 12 Auto_Polarity†,
/// 13 Manual_Level†, 14 Dimmer_L†, 15 Dimmer_M†, 16 Dimmer_H†, 17 Key_Backlight2†.
/// * Only SDS100. † Only SDS200.
/// </remarks>
public sealed class BacklightSettings : SettingsRecord
{
    public const string Keyword = "Backlight";
    public const int BrightnessColumn = 5, KeyBacklightColumn = 6, FlashLedColumn = 7, ExternalPowerLightColumn = 8,
        SquelchLightColumn = 9, KeyLightColumn = 10, DimmerModeColumn = 11, AutoPolarityColumn = 12,
        ManualLevelColumn = 13, DimmerLowColumn = 14, DimmerMiddleColumn = 15, DimmerHighColumn = 16,
        KeyBacklight2Column = 17;

    public BacklightSettings(HpdRecord record) : base(record) { }

    /// <summary>SDS100 only: 10-100 in steps of 10.</summary>
    public string Brightness { get => Get(BrightnessColumn); set => Set(BrightnessColumn, value); }
    /// <summary>SDS100 only.</summary>
    public bool KeyBacklight { get => GetOnOff(KeyBacklightColumn); set => SetOnOff(KeyBacklightColumn, value); }
    /// <summary>Flash the alert LED while the display backlight is off.</summary>
    public bool FlashLed { get => GetOnOff(FlashLedColumn); set => SetOnOff(FlashLedColumn, value); }
    /// <summary>SDS100 only.</summary>
    public bool ExternalPowerLight { get => GetOnOff(ExternalPowerLightColumn); set => SetOnOff(ExternalPowerLightColumn, value); }
    /// <summary>Off / 5 / 10 / 15 / OpenSquelch.</summary>
    public string SquelchLight { get => Get(SquelchLightColumn); set => Set(SquelchLightColumn, value); }
    /// <summary>15 / 30 / 60 / 120 / Infinite.</summary>
    public string KeyLight { get => Get(KeyLightColumn); set => Set(KeyLightColumn, value); }
    /// <summary>SDS200 only: Auto / Manual.</summary>
    public string DimmerMode { get => Get(DimmerModeColumn); set => Set(DimmerModeColumn, value); }
    /// <summary>SDS200 only: Auto+ / Auto-.</summary>
    public string AutoPolarity { get => Get(AutoPolarityColumn); set => Set(AutoPolarityColumn, value); }
    /// <summary>SDS200 only: Low / Middle / High.</summary>
    public string ManualLevel { get => Get(ManualLevelColumn); set => Set(ManualLevelColumn, value); }
    /// <summary>SDS200 only: 10-100 in steps of 10.</summary>
    public string DimmerLow { get => Get(DimmerLowColumn); set => Set(DimmerLowColumn, value); }
    public string DimmerMiddle { get => Get(DimmerMiddleColumn); set => Set(DimmerMiddleColumn, value); }
    public string DimmerHigh { get => Get(DimmerHighColumn); set => Set(DimmerHighColumn, value); }
    /// <summary>SDS200 only.</summary>
    public bool KeyBacklight2 { get => GetOnOff(KeyBacklight2Column); set => SetOnOff(KeyBacklight2Column, value); }
}

/// <summary>[Battery] — "effective only Handy model" (SDS100).</summary>
/// <remarks>0 Battery Save, 1-2 Reserve, 3 Alert Interval, 4 Alert Tone, 5 Alert Volume.</remarks>
public sealed class BatterySettings : SettingsRecord
{
    public const string Keyword = "Battery";
    public const int BatterySaveColumn = 0, AlertIntervalColumn = 3, AlertToneColumn = 4, AlertVolumeColumn = 5;
    public BatterySettings(HpdRecord record) : base(record) { }
    public bool BatterySave { get => GetOnOff(BatterySaveColumn); set => SetOnOff(BatterySaveColumn, value); }
    /// <summary>1-60 (the spec gives no unit).</summary>
    public string AlertInterval { get => Get(AlertIntervalColumn); set => Set(AlertIntervalColumn, value); }
    /// <summary>640, 780, 920, 1060, 1200 (Hz, by inference — the spec gives no unit).</summary>
    public string AlertTone { get => Get(AlertToneColumn); set => Set(AlertToneColumn, value); }
    /// <summary>Off / 1-15 / Auto.</summary>
    public string AlertVolume { get => Get(AlertVolumeColumn); set => Set(AlertVolumeColumn, value); }
}

/// <summary>
/// [ServiceType] (Id01-Id37) plus [CustomServiceType] (Custom 1-8, Racing Officials, Racing Teams):
/// which service types the scanner scans.
/// </summary>
public sealed class ServiceTypeFilter
{
    public const string Keyword = "ServiceType";
    public const string CustomKeyword = "CustomServiceType";
    public const int StandardCount = 37, CustomCount = 10;
    /// <summary>FuncTagId of Custom 1 (see <see cref="Core.ServiceTypes"/>); custom slot n is 208 + n.</summary>
    public const int FirstCustomFuncTagId = 208;

    public ServiceTypeFilter(HpdRecord? standard, HpdRecord? custom)
    {
        Standard = standard;
        Custom = custom;
    }

    public HpdRecord? Standard { get; }
    public HpdRecord? Custom { get; }

    /// <summary>Column holding the state of a FuncTagId, or null if the id has no switch.</summary>
    public static (bool IsCustom, int Column)? Locate(int funcTagId) => funcTagId switch
    {
        >= 1 and <= StandardCount => (false, funcTagId - 1),
        >= FirstCustomFuncTagId and < FirstCustomFuncTagId + CustomCount => (true, funcTagId - FirstCustomFuncTagId),
        _ => null,
    };

    public bool IsEnabled(int funcTagId)
    {
        var loc = Locate(funcTagId) ?? throw new ArgumentOutOfRangeException(nameof(funcTagId));
        var rec = loc.IsCustom ? Custom : Standard;
        return rec is not null && string.Equals(rec.Get(loc.Column), SettingsValues.On, StringComparison.OrdinalIgnoreCase);
    }

    public void SetEnabled(int funcTagId, bool enabled)
    {
        var loc = Locate(funcTagId) ?? throw new ArgumentOutOfRangeException(nameof(funcTagId));
        var rec = (loc.IsCustom ? Custom : Standard)
                  ?? throw new InvalidOperationException($"profile.cfg has no {(loc.IsCustom ? CustomKeyword : Keyword)} record.");
        rec.Set(loc.Column, enabled ? SettingsValues.On : SettingsValues.Off);
    }
}

/// <summary>
/// A "Reserve, Freq 1 ... Freq 16" record: [IfxFreqs] (IF exchange frequencies) or [AvoidFreqs]
/// (frequencies avoided by Search and Close Call).
/// AMBIGUITY: the spec does not say how an unused slot is written (empty, "0", or a shorter
/// line). Reading treats empty and "0" as unused; clearing a slot writes an empty field.
/// </summary>
public sealed class FrequencyList : SettingsRecord
{
    public const string IfxKeyword = "IfxFreqs";
    public const string AvoidKeyword = "AvoidFreqs";
    public const int FirstSlotColumn = 1, Slots = 16;

    public FrequencyList(HpdRecord record) : base(record) { }

    public static int SlotColumn(int slot) =>
        slot is >= 1 and <= Slots ? FirstSlotColumn + slot - 1 : throw new ArgumentOutOfRangeException(nameof(slot), "Slot is 1-16.");

    /// <summary>Frequency in slot 1-16, or 0 when unused.</summary>
    public long GetSlot(int slot) => GetHz(SlotColumn(slot));
    public void SetSlot(int slot, long? hz) => Set(SlotColumn(slot), hz is > 0 ? hz.Value.ToString(CultureInfo.InvariantCulture) : string.Empty);
    public IReadOnlyList<long> Frequencies => Enumerable.Range(1, Slots).Select(GetSlot).Where(hz => hz > 0).ToList();
}

/// <summary>[PresetBroadcastScreen] + [CustomBroadcastScreen] — bands skipped by Search / Close Call.</summary>
/// <remarks>Preset: 0 Pager, 1 FM, 2 UHF TV, 3 VHF TV, 4 NOAA WX. Custom: band n (0-9) at columns
/// 3n (Enable), 3n+1 (Lower), 3n+2 (Upper).</remarks>
public sealed class BroadcastScreen
{
    public const string PresetKeyword = "PresetBroadcastScreen";
    public const string CustomKeyword = "CustomBroadcastScreen";
    public const int CustomBands = 10, ColumnsPerBand = 3;

    public BroadcastScreen(HpdRecord? preset, HpdRecord? custom)
    {
        Preset = preset;
        Custom = custom;
    }

    public HpdRecord? Preset { get; }
    public HpdRecord? Custom { get; }

    public static int EnableColumn(int band) => CheckBand(band) * ColumnsPerBand;
    public static int LowerColumn(int band) => CheckBand(band) * ColumnsPerBand + 1;
    public static int UpperColumn(int band) => CheckBand(band) * ColumnsPerBand + 2;

    public bool IsPresetEnabled(BroadcastPreset preset) =>
        Preset is not null && string.Equals(Preset.Get((int)preset), SettingsValues.On, StringComparison.OrdinalIgnoreCase);

    public void SetPresetEnabled(BroadcastPreset preset, bool on) =>
        Require(Preset, PresetKeyword).Set((int)preset, on ? SettingsValues.On : SettingsValues.Off);

    public bool IsCustomEnabled(int band) =>
        Custom is not null && string.Equals(Custom.Get(EnableColumn(band)), SettingsValues.On, StringComparison.OrdinalIgnoreCase);

    public (string Lower, string Upper) GetCustomBand(int band) =>
        Custom is null ? ("", "") : (Custom.Get(LowerColumn(band)), Custom.Get(UpperColumn(band)));

    public void SetCustomBand(int band, bool enabled, long lowerHz, long upperHz)
    {
        var rec = Require(Custom, CustomKeyword);
        rec.Set(EnableColumn(band), enabled ? SettingsValues.On : SettingsValues.Off);
        rec.Set(LowerColumn(band), lowerHz.ToString(CultureInfo.InvariantCulture));
        rec.Set(UpperColumn(band), upperHz.ToString(CultureInfo.InvariantCulture));
    }

    private static int CheckBand(int band) =>
        band is >= 0 and < CustomBands ? band : throw new ArgumentOutOfRangeException(nameof(band), "Band is 0-9.");

    private static HpdRecord Require(HpdRecord? r, string keyword) =>
        r ?? throw new InvalidOperationException($"profile.cfg has no {keyword} record.");
}

/// <summary>PresetBroadcastScreen columns.</summary>
public enum BroadcastPreset { Pager, FM, UhfTv, VhfTv, NoaaWx }
