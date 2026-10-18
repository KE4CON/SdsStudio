using System.Globalization;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Validation;
using V = SdsStudio.Core.Settings.SettingsValues;

namespace SdsStudio.Core.Settings;

/// <summary>A per-column value rule. Returns null when the value is acceptable.</summary>
public sealed record FieldRule(int Column, string Label, Func<string, ScannerModel, (Severity Severity, string Message)?> Check);

/// <summary>
/// Checks profile.cfg / discvery.cfg values against the ranges and enumerations in the SDS File
/// Specification v2.00. Issues use the same <see cref="ValidationIssue"/> shape as the favorites
/// <see cref="Validator"/>: Path names the record (e.g. "GlobalSetting", "ToneOut 'Station 3'"),
/// Message names the field. Empty fields are not flagged (the spec does not say which may be empty).
/// </summary>
public static class SettingsValidator
{
    /// <summary>Validates a profile against the model named in its own ProductName.</summary>
    public static IReadOnlyList<ValidationIssue> Validate(ProfileConfig profile) => Validate(profile, profile.Model);

    /// <summary>Validates a profile against an explicit model (e.g. from scanner.inf).</summary>
    public static IReadOnlyList<ValidationIssue> Validate(ProfileConfig profile, ScannerModel model)
    {
        var issues = new List<ValidationIssue>();
        if (model == ScannerModel.Unknown)
            issues.Add(new(Severity.Info, ProfileConfig.ProductNameKeyword,
                $"Scanner model '{profile.ProductName}' is not SDS100 or SDS200; volume and squelch are checked against the wider SDS200 limits."));

        foreach (var rec in profile.File.Records)
        {
            if (!ProfileRules.TryGetValue(rec.Keyword, out var rules)) continue;
            Apply(rec, PathOf(rec), rules, model, issues);
        }

        foreach (var s in profile.CustomSearches)
            CheckRange(s.Record, CustomSearchRange.LowerColumn, CustomSearchRange.UpperColumn, PathOf(s.Record), issues);

        var cb = profile.BroadcastScreen.Custom;
        if (cb is not null)
            for (int b = 0; b < BroadcastScreen.CustomBands; b++)
                if (string.Equals(cb.Get(BroadcastScreen.EnableColumn(b)), V.On, StringComparison.OrdinalIgnoreCase))
                    CheckRange(cb, BroadcastScreen.LowerColumn(b), BroadcastScreen.UpperColumn(b), $"{BroadcastScreen.CustomKeyword} band {b}", issues);

        CheckCount(profile.CustomSearches.Count, CustomSearchRange.MaxRanges, CustomSearchRange.Keyword, issues);
        CheckCount(profile.ToneOuts.Count, ToneOutChannel.MaxChannels, ToneOutChannel.Keyword, issues);
        CheckDuplicateIds(profile.File.FindAll(CustomSearchRange.Keyword), issues);
        CheckDuplicateIds(profile.File.FindAll(ToneOutChannel.Keyword), issues);
        CheckDuplicateIds(profile.File.FindAll(WxSameGroup.Keyword), issues);
        return issues;
    }

    public static IReadOnlyList<ValidationIssue> Validate(DiscoveryConfig discovery)
    {
        var issues = new List<ValidationIssue>();
        foreach (var s in discovery.Conventional)
        {
            var path = $"{ConvDiscoverySession.Keyword} '{s.Name}'";
            Apply(s.Record, path, ConvDiscoveryRules, ScannerModel.Unknown, issues);
            CheckRange(s.Record, ConvDiscoverySession.LowerColumn, ConvDiscoverySession.UpperColumn, path, issues);
        }
        foreach (var s in discovery.Trunk)
            Apply(s.Record, $"{s.Record.Keyword} '{s.Name}'", TrunkDiscoveryRules, ScannerModel.Unknown, issues);
        return issues;
    }

    /// <summary>The rules for one profile.cfg keyword (empty if the keyword is not validated).</summary>
    public static IReadOnlyList<FieldRule> RulesFor(string keyword) =>
        ProfileRules.TryGetValue(keyword, out var r) ? r
        : keyword == ConvDiscoverySession.Keyword ? ConvDiscoveryRules
        : TrunkDiscoverySession.IsKeyword(keyword) ? TrunkDiscoveryRules
        : Array.Empty<FieldRule>();

    public static int VolumeMax(ScannerModel model) => model.IsHandheld() ? V.VolumeMaxHandheld : V.VolumeMaxMobile;
    public static int SquelchMax(ScannerModel model) => model.IsHandheld() ? V.SquelchMaxHandheld : V.SquelchMaxMobile;

    // ---------------------------------------------------------------- rule tables

    private static readonly Dictionary<string, FieldRule[]> ProfileRules = new()
    {
        [GlobalSettings.Keyword] = new[]
        {
            OnOff(GlobalSettings.ScanHpdbColumn, "ScanHpdb"),
            OnOff(GlobalSettings.GlobalAttenuatorColumn, "Global Attenuator"),
            OneOf(GlobalSettings.PriorityScanModeColumn, "Priority Scan mode", V.PriorityModes),
            OneOf(GlobalSettings.CloseCallModeColumn, "Close Call mode", V.PriorityModes),
            OneOf(GlobalSettings.WxPriorityModeColumn, "WX Priority mode", V.WxPriorityModes),
            Int(GlobalSettings.PriorityIntervalColumn, "Priority Interval", V.PriorityIntervalMin, V.PriorityIntervalMax),
            Int(GlobalSettings.PriorityMaxChannelsColumn, "Priority Max Channels", V.PriorityMaxChannelsMin, V.PriorityMaxChannelsMax),
            OneOf(GlobalSettings.SearchKeyColumn(1), "Search Key 1", V.SearchKeys),
            OneOf(GlobalSettings.SearchKeyColumn(2), "Search Key 2", V.SearchKeys),
            OneOf(GlobalSettings.SearchKeyColumn(3), "Search Key 3", V.SearchKeys),
            OnOff(GlobalSettings.KeyLockColumn, "Key Lock"),
            Int(GlobalSettings.KeyBeepColumn, "Key Beep", 1, V.KeyBeepMax, V.Off, V.Auto),
            ModelInt(GlobalSettings.VolumeColumn, "Volume", VolumeMax),
            ModelInt(GlobalSettings.SquelchColumn, "Squelch", SquelchMax),
            OnOff(GlobalSettings.SearchWithScanListColumn, "SearchWithScanList"),
            OnOff(GlobalSettings.SearchWithScanSystemAvoidColumn, "SearchWithScan System Avoid"),
            OneOf(GlobalSettings.SiteNacOperationColumn, "Site NAC Operation", V.SiteNacOperations),
            OneOf(GlobalSettings.GlobalAutoFilterColumn, "Global Auto Filter", V.GlobalAutoFilters),
            OneOf(GlobalSettings.AudioOffTimeColumn, "Audio Off Time", V.AudioOffTimes),
        },
        [SearchCommonSettings.Keyword] = new[]
        {
            OnOff(SearchCommonSettings.RepeaterFindColumn, "Repeater Find"),
            OnOff(SearchCommonSettings.AttenuatorColumn, "Attenuator"),
            OneOf(SearchCommonSettings.DelayColumn, "Delay", V.Delays),
            OneOf(SearchCommonSettings.ModulationColumn, "Modulation", V.SearchModulations),
            OnOff(SearchCommonSettings.AnalogAgcColumn, "Analog AGC"),
            OnOff(SearchCommonSettings.DigitalAgcColumn, "Digital AGC"),
            Int(SearchCommonSettings.DigitalWaitingTimeColumn, "Digital Waiting Time", 0, V.DigitalWaitingTimeMax),
            OneOf(SearchCommonSettings.DigitalThresholdModeColumn, "Digital Threshold Mode", V.DigitalThresholdModes),
            Int(SearchCommonSettings.DigitalThresholdLevelColumn, "Digital Threshold Level", V.DigitalThresholdLevelMin, V.DigitalThresholdLevelMax),
            OneOf(SearchCommonSettings.FilterColumn, "Filter", V.SearchFilters),
        },
        [CustomSearchRange.Keyword] = new[]
        {
            Id(CustomSearchRange.IdColumn, "MyId", CustomSearchRange.IdPrefix, null, null),
            Name(CustomSearchRange.NameColumn, "Name", Validator.MaxNameLength),
            Hz(CustomSearchRange.LowerColumn, "Lower"),
            Hz(CustomSearchRange.UpperColumn, "Upper"),
            OneOf(CustomSearchRange.ModulationColumn, "Modulation", V.SearchModulations),
            OneOf(CustomSearchRange.StepColumn, "Step", V.SearchSteps),
            OneOf(CustomSearchRange.DelayColumn, "Delay", V.Delays),
            OnOff(CustomSearchRange.AttenuatorColumn, "Attenuator"),
            OnOff(CustomSearchRange.BankEnabledColumn, "BankStatus"),
            OnOff(CustomSearchRange.AvoidColumn, "Avoid"),
            Int(CustomSearchRange.HoldTimeColumn, "Hold Time", 0, V.HoldTimeMax),
            OnOff(CustomSearchRange.AnalogAgcColumn, "Analog AGC"),
            OnOff(CustomSearchRange.DigitalAgcColumn, "Digital AGC"),
            Int(CustomSearchRange.DigitalWaitingTimeColumn, "Digital Waiting Time", 0, V.DigitalWaitingTimeMax),
            OneOf(CustomSearchRange.DigitalThresholdModeColumn, "Digital Threshold Mode", V.DigitalThresholdModes),
            Int(CustomSearchRange.DigitalThresholdLevelColumn, "Digital Threshold Level", V.DigitalThresholdLevelMin, V.DigitalThresholdLevelMax),
        },
        [CloseCallSettings.Keyword] = new[]
        {
            OnOff(CloseCallSettings.AvoidColumn, "Avoid"),
            OneOf(CloseCallSettings.PauseTimeColumn, "Pause Time", V.CloseCallPauseTimes),
            AlertTone(CloseCallSettings.AlertToneColumn),
            AlertVolume(CloseCallSettings.AlertVolumeColumn),
            OneOf(CloseCallSettings.AlertColorColumn, "Alert Color", V.AlertColors),
            OneOf(CloseCallSettings.AlertPatternColumn, "Alert Pattern", V.AlertPatterns),
        }.Concat(Enum.GetValues<CloseCallBand>().Select(b => OnOff(CloseCallSettings.BandColumn(b), $"Band {b}")))
         .Append(Int(CloseCallSettings.HoldTimeColumn, "Hold Time", 0, V.HoldTimeMax)).ToArray(),
        [ToneOutChannel.Keyword] = new[]
        {
            Id(ToneOutChannel.IdColumn, "MyId", ToneOutChannel.IdPrefix, null, null),
            Name(ToneOutChannel.NameColumn, "Name", Validator.MaxNameLength),
            Hz(ToneOutChannel.FrequencyColumn, "Frequency"),
            OneOf(ToneOutChannel.ModulationColumn, "Modulation", V.ToneOutModulations),
            ToneTenths(ToneOutChannel.ToneAColumn, "Tone A"),
            ToneTenths(ToneOutChannel.ToneBColumn, "Tone B"),
            OnOff(ToneOutChannel.AttenuatorColumn, "Attenuator"),
            OneOf(ToneOutChannel.DelayColumn, "Delay", V.ToneOutDelays),
            OnOff(ToneOutChannel.AnalogAgcColumn, "Analog AGC"),
            AlertTone(ToneOutChannel.AlertToneColumn),
            AlertVolume(ToneOutChannel.AlertVolumeColumn),
            OneOf(ToneOutChannel.AlertColorColumn, "Alert Color", V.AlertColors),
            OneOf(ToneOutChannel.AlertPatternColumn, "Alert Pattern", V.AlertPatterns),
        },
        [WeatherSettings.Keyword] = new[]
        {
            OneOf(WeatherSettings.DelayColumn, "Delay", V.Delays),
            OnOff(WeatherSettings.AttenuatorColumn, "Attenuator"),
            OnOff(WeatherSettings.AnalogAgcColumn, "Analog AGC"),
        },
        [WxSameGroup.Keyword] = new[]
            {
                Id(WxSameGroup.IdColumn, "SameId", WxSameGroup.IdPrefix, V.WxSameIdMin, V.WxSameIdMax),
                Name(WxSameGroup.NameColumn, "Name", Validator.MaxNameLength),
            }.Concat(Enumerable.Range(0, WxSameGroup.FipsSlots).Select(i => Fips(WxSameGroup.FipsColumn(i), $"FIPS {i}"))).ToArray(),
        [CurrentLocation.Keyword] = new[]
        {
            Dec(CurrentLocation.LatitudeColumn, "Latitude", -90m, 90m, null),
            Dec(CurrentLocation.LongitudeColumn, "Longitude", -180m, 180m, null),
            Dec(CurrentLocation.RangeColumn, "Range", 0m, V.RangeMaxMiles, V.RangeStepMiles),
        },
        [ClockOptions.Keyword] = new[]
        {
            Dec(ClockOptions.TimeZoneColumn, "TimeZone", V.TimeZoneMin, V.TimeZoneMax, V.TimeZoneStep),
            OnOff(ClockOptions.DaylightSavingColumn, "Daylight Save"),
        },
        [DisplayOptions.Keyword] = new[]
        {
            OneOf(DisplayOptions.MotorolaTgidFormatColumn, "MotTgidFormat", V.TgidFormatsMotorola),
            OnOff(DisplayOptions.SimpleModeColumn, "Simple mode"),
            OneOf(DisplayOptions.EdacsTgidFormatColumn, "EdacTgidFormat", V.TgidFormatsEdacs),
            OneOf(DisplayOptions.ColorModeColumn, "Color Mode", V.ColorModes),
        },
        [BacklightSettings.Keyword] = new[]
        {
            OneOf(BacklightSettings.BrightnessColumn, "Brightness", V.BrightnessLevels),
            OnOff(BacklightSettings.KeyBacklightColumn, "Key Backlight"),
            OnOff(BacklightSettings.FlashLedColumn, "Flash LED"),
            OnOff(BacklightSettings.ExternalPowerLightColumn, "External Power Light"),
            OneOf(BacklightSettings.SquelchLightColumn, "SQ Light", V.SquelchLights),
            OneOf(BacklightSettings.KeyLightColumn, "Key Light", V.KeyLights),
            OneOf(BacklightSettings.DimmerModeColumn, "Dimmer Mode", V.DimmerModes),
            OneOf(BacklightSettings.AutoPolarityColumn, "Auto Polarity", V.AutoPolarities),
            OneOf(BacklightSettings.ManualLevelColumn, "Manual Level", V.ManualDimmerLevels),
            OneOf(BacklightSettings.DimmerLowColumn, "Dimmer Low", V.BrightnessLevels),
            OneOf(BacklightSettings.DimmerMiddleColumn, "Dimmer Middle", V.BrightnessLevels),
            OneOf(BacklightSettings.DimmerHighColumn, "Dimmer High", V.BrightnessLevels),
            OnOff(BacklightSettings.KeyBacklight2Column, "Key Backlight 2"),
        },
        [BatterySettings.Keyword] = new[]
        {
            OnOff(BatterySettings.BatterySaveColumn, "Battery Save"),
            Int(BatterySettings.AlertIntervalColumn, "Alert Interval", V.BatteryAlertIntervalMin, V.BatteryAlertIntervalMax),
            OneOf(BatterySettings.AlertToneColumn, "Alert Tone", V.BatteryAlertTones),
            Int(BatterySettings.AlertVolumeColumn, "Alert Volume", 1, V.AlertVolumeMax, V.Off, V.Auto),
        },
        [ServiceTypeFilter.Keyword] = Enumerable.Range(1, ServiceTypeFilter.StandardCount)
            .Select(id => OnOff(id - 1, Core.ServiceTypes.All.TryGetValue(id, out var n) ? $"Service type {id:00} ({n})" : $"Service type {id:00}")).ToArray(),
        [ServiceTypeFilter.CustomKeyword] = Enumerable.Range(0, ServiceTypeFilter.CustomCount)
            .Select(i => OnOff(i, Core.ServiceTypes.NameOf((ServiceTypeFilter.FirstCustomFuncTagId + i).ToString()))).ToArray(),
        [FrequencyList.IfxKeyword] = FrequencySlots(),
        [FrequencyList.AvoidKeyword] = FrequencySlots(),
        [BroadcastScreen.PresetKeyword] = Enum.GetValues<BroadcastPreset>().Select(p => OnOff((int)p, $"Preset {p}")).ToArray(),
        [BroadcastScreen.CustomKeyword] = Enumerable.Range(0, BroadcastScreen.CustomBands).SelectMany(b => new[]
        {
            OnOff(BroadcastScreen.EnableColumn(b), $"Band {b} Enable"),
            BroadcastEdge(BroadcastScreen.LowerColumn(b), $"Band {b} Lower"),
            BroadcastEdge(BroadcastScreen.UpperColumn(b), $"Band {b} Upper"),
        }).ToArray(),
    };

    private static readonly FieldRule[] ConvDiscoveryRules =
    {
        Name(ConvDiscoverySession.NameColumn, "Name", V.DiscoveryNameMax),
        Hz(ConvDiscoverySession.LowerColumn, "Lower"),
        Hz(ConvDiscoverySession.UpperColumn, "Upper"),
        OneOf(ConvDiscoverySession.ModulationColumn, "Modulation", V.SearchModulations),
        OneOf(ConvDiscoverySession.StepColumn, "Step", V.SearchSteps),
        OneOf(ConvDiscoverySession.DelayColumn, "Delay", V.DiscoveryDelays),
        OneOf(ConvDiscoverySession.LoggingColumn, "Logging", V.DiscoveryLogging),
        OnOff(ConvDiscoverySession.CompareDbColumn, "Compare DB"),
        OneOf(ConvDiscoverySession.DurationColumn, "Duration", V.DiscoveryDurations),
        OneOf(ConvDiscoverySession.TimeOutColumn, "Time-Out", V.DiscoveryTimeOuts),
        OnOff(ConvDiscoverySession.AutoStoreColumn, "Auto Store"),
    };

    private static readonly FieldRule[] TrunkDiscoveryRules =
    {
        Name(TrunkDiscoverySession.NameColumn, "Name", V.DiscoveryNameMax),
        OneOf(TrunkDiscoverySession.DelayColumn, "Delay", V.DiscoveryDelays),
        OneOf(TrunkDiscoverySession.LoggingColumn, "Logging", V.DiscoveryLogging),
        OnOff(TrunkDiscoverySession.CompareDbColumn, "Compare DB"),
        OneOf(TrunkDiscoverySession.DurationColumn, "Duration", V.DiscoveryDurations),
        OneOf(TrunkDiscoverySession.TimeOutColumn, "Time-Out", V.DiscoveryTimeOuts),
        OnOff(TrunkDiscoverySession.AutoStoreColumn, "Auto Store"),
    };

    // ---------------------------------------------------------------- rule builders

    private static (Severity, string)? Err(string label, string v, string allowed) => (Severity.Error, $"{label} '{v}' must be {allowed}.");

    private static FieldRule OneOf(int col, string label, string[] allowed) => new(col, label, (v, _) =>
        allowed.Contains(v, StringComparer.OrdinalIgnoreCase) ? null : Err(label, v, "one of " + string.Join(", ", allowed)));

    private static FieldRule OnOff(int col, string label) => OneOf(col, label, V.OnOff);

    private static bool TryInt(string v, out int n) => int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n);

    private static FieldRule Int(int col, string label, int lo, int hi, params string[] words) => new(col, label, (v, _) =>
        words.Contains(v, StringComparer.OrdinalIgnoreCase) || (TryInt(v, out var n) && n >= lo && n <= hi) ? null
        : Err(label, v, (words.Length > 0 ? string.Join(", ", words) + " or " : "") + $"{lo}-{hi}"));

    private static FieldRule ModelInt(int col, string label, Func<ScannerModel, int> max) => new(col, label, (v, m) =>
        TryInt(v, out var n) && n >= 0 && n <= max(m) ? null
        : Err(label, v, $"0-{max(m)}" + (m == ScannerModel.Unknown ? "" : $" on the {m}")));

    private static FieldRule AlertTone(int col) => Int(col, "Alert Tone", 1, V.AlertToneMax, V.Off);
    private static FieldRule AlertVolume(int col) => Int(col, "Alert Volume", 1, V.AlertVolumeMax, V.Auto);

    private static FieldRule Dec(int col, string label, decimal lo, decimal hi, decimal? step) => new(col, label, (v, _) =>
    {
        if (!decimal.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || d < lo || d > hi)
            return Err(label, v, $"a number from {lo} to {hi}");
        if (step is { } s && d % s != 0) return Err(label, v, $"a multiple of {s}");
        return null;
    });

    private static FieldRule Hz(int col, string label) => new(col, label, (v, _) =>
    {
        if (!Frequency.TryParseHz(v, out var hz)) return Err(label, v, "a frequency in Hz (e.g. 154415000)");
        return Frequency.InSdsCoverage(hz) ? null : (Severity.Warning, $"{label} {Frequency.FormatMHz(hz)} MHz is outside SDS100/SDS200 coverage.");
    });

    private static FieldRule[] FrequencySlots() => Enumerable.Range(1, FrequencyList.Slots).Select(i => new FieldRule(
        FrequencyList.SlotColumn(i), $"Freq {i}", (v, _) =>
            v == "0" ? null : Frequency.TryParseHz(v, out var slotHz) ? null : Err($"Freq {i}", v, "a frequency in Hz"))).ToArray();

    private static FieldRule BroadcastEdge(int col, string label) => new(col, label, (v, _) =>
        long.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var hz) && hz <= V.BroadcastScreenMaxHz ? null
        : Err(label, v, "0-1300 MHz, written in Hz"));

    private static FieldRule ToneTenths(int col, string label) => new(col, label, (v, _) =>
        TryInt(v, out var n) && (n == 0 || (n >= V.ToneTenthsMin && n <= V.ToneTenthsMax)) ? null
        : Err(label, v, "0 (unused) or 2500-35000 (tenths of a hertz: 250.0-3500.0 Hz)"));

    private static FieldRule Name(int col, string label, int max) => new(col, label, (v, _) =>
        v.Length > max ? Err(label, v, $"at most {max} characters")
        : v.Any(ch => ch < 0x20 || ch > 0x7E) ? (Severity.Error, $"{label} has characters the scanner can't display (ASCII 0x20-0x7E only).")
        : null);

    private static FieldRule Id(int col, string label, string prefix, int? lo, int? hi) => new(col, label, (v, _) =>
        v.StartsWith(prefix, StringComparison.Ordinal) && TryInt(v[prefix.Length..], out var n) && n >= (lo ?? 0) && n <= (hi ?? int.MaxValue)
            ? null : Err(label, v, $"{prefix}<number>" + (lo is null ? "" : $" with number {lo}-{hi}")));

    private static FieldRule Fips(int col, string label) => new(col, label, (v, _) =>
        v == V.NoFips || (v.Length == 6 && v.All(char.IsAsciiDigit)) ? null : Err(label, v, $"six digits (000000-999999) or {V.NoFips}"));

    // ---------------------------------------------------------------- helpers

    private static void Apply(HpdRecord rec, string path, IReadOnlyList<FieldRule> rules, ScannerModel model, List<ValidationIssue> issues)
    {
        foreach (var rule in rules)
        {
            var v = rec.Get(rule.Column);
            if (v.Length == 0) continue;
            if (rule.Check(v, model) is { } bad) issues.Add(new(bad.Severity, path, bad.Message));
        }
    }

    private static string PathOf(HpdRecord rec) => rec.Keyword switch
    {
        CustomSearchRange.Keyword or ToneOutChannel.Keyword or WxSameGroup.Keyword =>
            $"{rec.Keyword} {rec.Get(0)}" + (rec.Get(1).Length > 0 ? $" '{rec.Get(1)}'" : ""),
        _ => rec.Keyword,
    };

    private static void CheckRange(HpdRecord rec, int lowerCol, int upperCol, string path, List<ValidationIssue> issues)
    {
        if (long.TryParse(rec.Get(lowerCol), out var lo) && long.TryParse(rec.Get(upperCol), out var hi) && lo > hi)
            issues.Add(new(Severity.Error, path, $"Lower edge {Frequency.FormatMHz(lo)} MHz is above upper edge {Frequency.FormatMHz(hi)} MHz."));
    }

    private static void CheckCount(int count, int max, string keyword, List<ValidationIssue> issues)
    {
        if (count > max)
            issues.Add(new(Severity.Warning, keyword, $"{count} {keyword} records; the scanner is expected to use at most {max}."));
    }

    private static void CheckDuplicateIds(IEnumerable<HpdRecord> records, List<ValidationIssue> issues)
    {
        foreach (var dup in records.Where(r => r.Get(0).Length > 0).GroupBy(r => r.Get(0)).Where(g => g.Count() > 1))
            issues.Add(new(Severity.Error, dup.First().Keyword, $"Id '{dup.Key}' is used by {dup.Count()} records."));
    }
}
