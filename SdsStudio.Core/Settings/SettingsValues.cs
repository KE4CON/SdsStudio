using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.Settings;

/// <summary>
/// Allowed parameter values for profile.cfg / discvery.cfg, copied from the SDS File
/// Specification v2.00 ("Profile.config" and "[Discovery]" sheets, plus the shared "Alert Tone
/// Type", "Alert Tone Volume", "Alert Light Color", "Alert Light Pattern", "Digital Threshold
/// Mode/Level" definitions). Enumerations are compared case-insensitively by the validator because
/// the spec itself spells the same value differently in different tables (e.g. "Auto" vs "AUTO").
/// </summary>
public static class SettingsValues
{
    public const string On = "On";
    public const string Off = "Off";
    public const string Auto = "Auto";
    public const string Infinite = "Infinite";

    public static readonly string[] OnOff = { Off, On };

    /// <summary>Delay used by SearchCommon, Weather, LimitSearch (seconds; negative = pre-delay).</summary>
    public static readonly string[] Delays = { "30", "10", "5", "4", "3", "2", "1", "0", "-5", "-10" };

    /// <summary>ToneOut delay: "It hasn't negative delay."</summary>
    public static readonly string[] ToneOutDelays = { "0", "1", "2", "3", "4", "5", "10", "30", Infinite };

    /// <summary>ConvDiscovery / TrunkDiscovery delay: "Not support minus delay".</summary>
    public static readonly string[] DiscoveryDelays = { "5", "4", "3", "2", "1", "0" };

    /// <summary>SearchCommon / LimitSearch / ConvDiscovery modulation.</summary>
    public static readonly string[] SearchModulations = { "Auto", "AM", "NFM", "FM", "WFM", "FMB" };

    /// <summary>ToneOut modulation: "It hasn't AM,WFM,FMB."</summary>
    public static readonly string[] ToneOutModulations = { "AUTO", "NFM", "FM" };

    /// <summary>LimitSearch / ConvDiscovery step (Hz) or Auto.</summary>
    public static readonly string[] SearchSteps =
        { "Auto", "5000", "6250", "7500", "8333", "10000", "12500", "15000", "20000", "25000", "50000", "100000" };

    public static readonly string[] PriorityModes = { "Off", "DND", "Priority" };
    public static readonly string[] WxPriorityModes = { "Off", "Priority" };

    /// <summary>GlobalSetting "Srch Key 1/2/3".</summary>
    public static readonly string[] SearchKeys =
        new[] { "Off" }.Concat(Enumerable.Range(0, 10).Select(i => $"Custom{i}"))
            .Concat(new[] { "ToneOut", "CloseCall", "Waterfall" }).ToArray();

    public static readonly string[] SiteNacOperations = { "Ignore", "Compare" };

    /// <summary>GlobalSetting "Global Auto Filter" (for SDS100/200).</summary>
    public static readonly string[] GlobalAutoFilters =
        { "Normal", "Invert", "Auto", "Wide Normal", "Wide Invert", "Wide Auto", "Off" };

    /// <summary>SearchCommon "Filter" = Global Auto Filter values plus "Global".</summary>
    public static readonly string[] SearchFilters = new[] { "Global" }.Concat(GlobalAutoFilters).ToArray();

    /// <summary>GlobalSetting "Audio Off Time" (ms; 0 means infinite).</summary>
    public static readonly string[] AudioOffTimes = { "0", "100", "500", "1000", "2000", "3000", "4000", "5000", "10000", "30000" };

    public static readonly string[] DigitalThresholdModes = { "Auto", "Manual", "Default" };
    public const int DigitalThresholdLevelMin = 5, DigitalThresholdLevelMax = 13;
    public const int DigitalWaitingTimeMax = 1000;
    public const int HoldTimeMax = 255;

    /// <summary>Volume / squelch / key-beep ceilings: "0-29 (Mobile) / 0-15 (Handy)", "0-19 (Mobile) / 0-15 (Handy)".</summary>
    public const int VolumeMaxHandheld = 15, VolumeMaxMobile = 29;
    public const int SquelchMaxHandheld = 15, SquelchMaxMobile = 19;
    public const int KeyBeepMax = 15;
    public const int PriorityIntervalMin = 1, PriorityIntervalMax = 10;
    public const int PriorityMaxChannelsMin = 1, PriorityMaxChannelsMax = 100;

    // Alert formats ("Alert Tone Type", "Alert Tone Volume", "Alert Light Color", "Alert Light Pattern").
    public const int AlertToneMax = 9;
    public const int AlertVolumeMax = 15;
    public static readonly string[] AlertColors = { "Off", "Blue", "Red", "Magenta", "Green", "Cyan", "Yellow", "White" };
    public static readonly string[] AlertPatterns = { "On", "Slow Blink", "Fast Blink" };

    /// <summary>CloseCall "pause_time".</summary>
    public static readonly string[] CloseCallPauseTimes = { "3", "5", "10", "15", "30", "45", "60", Infinite };

    /// <summary>ToneOut Tone A/B: "0, 2500-35000 (1=0.1Hz)" — i.e. 250.0-3500.0 Hz, 0 = unused.</summary>
    public const int ToneTenthsMin = 2500, ToneTenthsMax = 35000;

    public static readonly string[] TgidFormatsMotorola = { "DEC", "HEX" };
    public static readonly string[] TgidFormatsEdacs = { "AFS", "DEC" };
    public static readonly string[] ColorModes = { "COLOR", "BLACK", "WHITE" };

    public static readonly string[] BrightnessLevels = Enumerable.Range(1, 10).Select(i => (i * 10).ToString()).ToArray();
    public static readonly string[] SquelchLights = { "Off", "5", "10", "15", "OpenSquelch" };
    public static readonly string[] KeyLights = { "15", "30", "60", "120", Infinite };
    public static readonly string[] DimmerModes = { "Auto", "Manual" };
    public static readonly string[] AutoPolarities = { "Auto+", "Auto-" };
    public static readonly string[] ManualDimmerLevels = { "Low", "Middle", "High" };

    public const int BatteryAlertIntervalMin = 1, BatteryAlertIntervalMax = 60;
    public static readonly string[] BatteryAlertTones = { "640", "780", "920", "1060", "1200" };

    public const decimal TimeZoneMin = -14.0m, TimeZoneMax = 14.0m, TimeZoneStep = 0.5m;
    public const decimal RangeMaxMiles = 50.0m, RangeStepMiles = 0.5m;

    public const int WxSameIdMin = 1, WxSameIdMax = 5;
    /// <summary>WxSameList: ""------" is none."</summary>
    public const string NoFips = "------";

    public static readonly string[] DiscoveryLogging = { "All", "New" };
    public static readonly string[] DiscoveryDurations = { "0", "30", "60", "90", "120", "150", "180", "300", "600" };
    public static readonly string[] DiscoveryTimeOuts = { "0", "10", "30", "60" };
    public const int DiscoveryNameMax = 32;

    /// <summary>
    /// Custom Broadcast Screen band edges: "0-1300MHz". The spec's general rule is that frequencies
    /// are stored as 1 = 1 Hz, so this is taken as 0-1,300,000,000 Hz. Unverified on hardware.
    /// </summary>
    public const long BroadcastScreenMaxHz = 1_300_000_000;
}

/// <summary>
/// Base for a typed view over one profile.cfg / discvery.cfg record. Like the favorites
/// <c>HpdNode</c>s, every property reads/writes one column of <see cref="Record"/> in place, so
/// unknown and reserved columns survive untouched.
/// </summary>
public abstract class SettingsRecord
{
    protected SettingsRecord(HpdRecord record) => Record = record;

    public HpdRecord Record { get; }

    protected string Get(int column) => Record.Get(column);
    protected void Set(int column, string value) => Record.Set(column, value);

    protected bool GetOnOff(int column) => string.Equals(Get(column), SettingsValues.On, StringComparison.OrdinalIgnoreCase);
    protected void SetOnOff(int column, bool value) => Set(column, value ? SettingsValues.On : SettingsValues.Off);

    /// <summary>Frequency column (1 = 1 Hz). 0 when empty or unparseable.</summary>
    protected long GetHz(int column) => Frequency.TryParseHz(Get(column), out var hz) ? hz : 0;
    protected void SetHz(int column, long hz) => Set(column, hz.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public override string ToString() => Record.ToString();
}
