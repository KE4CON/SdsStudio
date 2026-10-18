using SdsStudio.Core;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Validation;

namespace SdsStudio.Tests.Core;

public class SettingsValidationTests
{
    private static string ProfileText(string product = "SDS100")
    {
        var text = File.ReadAllText(HpdFileTests.Fixture("profile.cfg"), HpdFile.FileEncoding);
        return text.Replace("ProductName\tSDS100", "ProductName\t" + product);
    }

    private static ProfileConfig Profile(string product = "SDS100") => ProfileConfig.Parse(ProfileText(product));

    private static IReadOnlyList<ValidationIssue> Errors(IReadOnlyList<ValidationIssue> all) =>
        all.Where(i => i.Severity == Severity.Error).ToList();

    [Fact]
    public void Fixture_profile_is_clean_for_both_models()
    {
        Assert.Empty(SettingsValidator.Validate(Profile("SDS100")));
        Assert.Empty(SettingsValidator.Validate(Profile("SDS200")));
    }

    [Fact]
    public void Fixture_discovery_is_clean()
    {
        var d = DiscoveryConfig.Parse(File.ReadAllText(HpdFileTests.Fixture("discvery.cfg"), HpdFile.FileEncoding));
        Assert.Empty(SettingsValidator.Validate(d));
    }

    [Theory]
    [InlineData("SDS100", "15", true)]
    [InlineData("SDS100", "16", false)]
    [InlineData("SDS200", "29", true)]
    [InlineData("SDS200", "30", false)]
    [InlineData("SDS200", "-1", false)]
    public void Volume_limit_depends_on_model(string product, string volume, bool ok)
    {
        var p = Profile(product);
        p.Global!.Volume = volume;
        var errors = Errors(SettingsValidator.Validate(p));
        Assert.Equal(ok, !errors.Any(e => e.Message.StartsWith("Volume")));
    }

    [Theory]
    [InlineData("SDS100", "15", true)]
    [InlineData("SDS100", "16", false)]
    [InlineData("SDS200", "19", true)]
    [InlineData("SDS200", "20", false)]
    public void Squelch_limit_depends_on_model(string product, string squelch, bool ok)
    {
        var p = Profile(product);
        p.Global!.Squelch = squelch;
        Assert.Equal(ok, !Errors(SettingsValidator.Validate(p)).Any(e => e.Message.StartsWith("Squelch")));
    }

    [Fact]
    public void Explicit_model_overrides_product_name()
    {
        var p = Profile("SDS200");
        p.Global!.Volume = "20";
        Assert.Empty(Errors(SettingsValidator.Validate(p)));
        Assert.Contains(SettingsValidator.Validate(p, ScannerModel.SDS100), i => i.Message.Contains("on the SDS100"));
    }

    [Fact]
    public void Unknown_model_is_reported_and_checked_against_wider_limits()
    {
        var p = Profile("SDS150");
        p.Global!.Volume = "25";
        var issues = SettingsValidator.Validate(p);
        Assert.Contains(issues, i => i.Severity == Severity.Info && i.Path == ProfileConfig.ProductNameKeyword);
        Assert.Empty(Errors(issues));
    }

    public static TheoryData<string, Action<ProfileConfig>, string> BadValues() => new()
    {
        { "KeyBeep", p => p.Global!.KeyBeep = "16", "Key Beep" },
        { "PriorityInterval", p => p.Global!.PriorityInterval = "11", "Priority Interval" },
        { "PriorityMax", p => p.Global!.PriorityMaxChannels = "0", "Priority Max Channels" },
        { "SearchKey", p => p.Global!.SetSearchKey(1, "Custom10"), "Search Key 1" },
        { "AudioOff", p => p.Global!.AudioOffTime = "250", "Audio Off Time" },
        { "CcMode", p => p.Global!.CloseCallMode = "On", "Close Call mode" },
        { "SearchDelay", p => p.SearchCommon!.Delay = "7", "Delay" },
        { "SearchMod", p => p.SearchCommon!.Modulation = "USB", "Modulation" },
        { "ThresholdLevel", p => p.SearchCommon!.DigitalThresholdLevel = "14", "Digital Threshold Level" },
        { "WaitingTime", p => p.SearchCommon!.DigitalWaitingTime = "1001", "Digital Waiting Time" },
        { "LimitStep", p => p.CustomSearches[0].Step = "9000", "Step" },
        { "LimitHold", p => p.CustomSearches[0].HoldTime = "256", "Hold Time" },
        { "CcPause", p => p.CloseCall!.PauseTime = "20", "Pause Time" },
        { "CcAlertTone", p => p.CloseCall!.AlertTone = "10", "Alert Tone" },
        { "CcAlertVolume", p => p.CloseCall!.AlertVolume = "16", "Alert Volume" },
        { "CcColor", p => p.CloseCall!.AlertColor = "Orange", "Alert Color" },
        { "ToneLow", p => p.ToneOuts[0].ToneA = "2499", "Tone A" },
        { "ToneHigh", p => p.ToneOuts[0].ToneB = "35001", "Tone B" },
        { "ToneMod", p => p.ToneOuts[0].Modulation = "AM", "Modulation" },
        { "ToneDelay", p => p.ToneOuts[0].Delay = "-5", "Delay" },
        { "Fips", p => p.WxSameGroups[0].SetFips(2, "17111"), "FIPS 2" },
        { "WxDelay", p => p.Weather!.Delay = "6", "Delay" },
        { "Latitude", p => p.CurrentLocation!.Latitude = "91.0", "Latitude" },
        { "RangeStep", p => p.CurrentLocation!.RangeMiles = "10.3", "Range" },
        { "RangeMax", p => p.CurrentLocation!.RangeMiles = "50.5", "Range" },
        { "TimeZone", p => p.Clock!.TimeZone = "-6.25", "TimeZone" },
        { "ColorMode", p => p.Display!.ColorMode = "RED", "Color Mode" },
        { "Brightness", p => p.Backlight!.Brightness = "55", "Brightness" },
        { "KeyLight", p => p.Backlight!.KeyLight = "45", "Key Light" },
        { "BatteryInterval", p => p.Battery!.AlertInterval = "61", "Alert Interval" },
        { "OnOff", p => p.Global!.Record.Set(GlobalSettings.KeyLockColumn, "Yes"), "Key Lock" },
        { "Ifx", p => p.IfxFrequencies!.Record.Set(FrequencyList.SlotColumn(2), "abc"), "Freq 2" },
        { "BroadcastEdge", p => p.BroadcastScreen.SetCustomBand(1, true, 0, 1_300_000_001), "Band 1 Upper" },
    };

    [Theory]
    [MemberData(nameof(BadValues))]
    public void Out_of_range_values_are_errors(string name, Action<ProfileConfig> edit, string label)
    {
        var p = Profile();
        edit(p);
        var errors = Errors(SettingsValidator.Validate(p));
        Assert.True(errors.Any(e => e.Message.StartsWith(label + " ")), $"{name}: no error for {label}; got {string.Join(" | ", errors)}");
    }

    [Fact]
    public void Enum_values_match_case_insensitively()
    {
        var p = Profile();
        p.SearchCommon!.Modulation = "AUTO";   // spec writes "Auto" here and "AUTO" elsewhere
        p.ToneOuts[0].Modulation = "Auto";
        Assert.Empty(SettingsValidator.Validate(p));
    }

    [Fact]
    public void Inverted_search_range_is_an_error()
    {
        var p = Profile();
        p.CustomSearches[0].LowerHz = 140_000_000;
        var e = Assert.Single(Errors(SettingsValidator.Validate(p)));
        Assert.StartsWith("LimitSearch SrchId=1 'Air Band'", e.Path);
    }

    [Fact]
    public void Out_of_coverage_frequency_is_a_warning_not_an_error()
    {
        var p = Profile();
        p.ToneOuts[0].FrequencyHz = 600_000_000;
        var issues = SettingsValidator.Validate(p);
        Assert.Empty(Errors(issues));
        Assert.Contains(issues, i => i.Severity == Severity.Warning && i.Message.Contains("coverage"));
    }

    [Fact]
    public void Duplicate_ids_and_too_many_records_are_reported()
    {
        var p = Profile();
        p.File.Records.Add(p.ToneOuts[0].Record.Clone());
        Assert.Contains(Errors(SettingsValidator.Validate(p)), e => e.Message.Contains("ToneOutId=1"));

        var q = Profile();
        for (int i = 3; i <= 11; i++)
        {
            var r = q.CustomSearches[0].Record.Clone();
            r.Set(CustomSearchRange.IdColumn, CustomSearchRange.IdPrefix + i);
            q.File.Records.Add(r);
        }
        Assert.Contains(SettingsValidator.Validate(q), i => i.Severity == Severity.Warning && i.Path == CustomSearchRange.Keyword);
    }

    [Fact]
    public void Wx_same_id_must_be_1_to_5()
    {
        var p = Profile();
        p.WxSameGroups[0].Record.Set(WxSameGroup.IdColumn, "SameId=6");
        Assert.Contains(Errors(SettingsValidator.Validate(p)), e => e.Message.StartsWith("SameId"));
    }

    [Fact]
    public void Discovery_rules_reject_negative_delay_and_long_names()
    {
        var d = DiscoveryConfig.CreateNew();
        var c = d.AddConventional(new string('x', 33), 150_000_000, 151_000_000);
        c.Delay = "-5";
        c.Duration = "45";
        var t = d.AddTrunk("ok");
        t.TimeOut = "20";
        var errors = Errors(SettingsValidator.Validate(d));
        Assert.Contains(errors, e => e.Message.StartsWith("Name"));
        Assert.Contains(errors, e => e.Message.StartsWith("Delay"));
        Assert.Contains(errors, e => e.Message.StartsWith("Duration"));
        Assert.Contains(errors, e => e.Message.StartsWith("Time-Out") && e.Path.StartsWith(TrunkDiscoverySession.Keyword));
    }

    [Fact]
    public void Rules_exist_for_every_typed_keyword()
    {
        foreach (var k in new[]
                 {
                     GlobalSettings.Keyword, SearchCommonSettings.Keyword, CustomSearchRange.Keyword, CloseCallSettings.Keyword,
                     ToneOutChannel.Keyword, WeatherSettings.Keyword, WxSameGroup.Keyword, CurrentLocation.Keyword,
                     ClockOptions.Keyword, DisplayOptions.Keyword, BacklightSettings.Keyword, BatterySettings.Keyword,
                     ServiceTypeFilter.Keyword, ServiceTypeFilter.CustomKeyword, FrequencyList.IfxKeyword, FrequencyList.AvoidKeyword,
                     BroadcastScreen.PresetKeyword, BroadcastScreen.CustomKeyword, ConvDiscoverySession.Keyword,
                     TrunkDiscoverySession.Keyword, TrunkDiscoverySession.HeadingKeyword,
                 })
            Assert.NotEmpty(SettingsValidator.RulesFor(k));
    }
}
