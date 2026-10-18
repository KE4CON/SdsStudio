using SdsStudio.Core;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;

namespace SdsStudio.Tests.Core;

public class SettingsProfileTests
{
    private static string Fixture(string name) => HpdFileTests.Fixture(name);
    private static string ProfileText() => File.ReadAllText(Fixture("profile.cfg"), HpdFile.FileEncoding);
    private static string DiscoveryText() => File.ReadAllText(Fixture("discvery.cfg"), HpdFile.FileEncoding);

    [Fact]
    public void Profile_round_trips_byte_for_byte()
    {
        var bytes = File.ReadAllBytes(Fixture("profile.cfg"));
        var p = ProfileConfig.Parse(HpdFile.FileEncoding.GetString(bytes));
        // Touch every typed view (read-only) — reading must not change anything.
        _ = (p.Global?.Volume, p.SearchCommon?.Filter, p.CloseCall?.PauseTime, p.Weather?.Delay, p.CurrentLocation?.RangeMiles,
             p.Clock?.TimeZone, p.Display?.ColorMode, p.Backlight?.KeyLight, p.Battery?.AlertTone, p.IfxFrequencies?.Frequencies,
             p.AvoidFrequencies?.Frequencies, p.CustomSearches.Count, p.ToneOuts.Count, p.WxSameGroups.Count,
             p.ServiceTypes.IsEnabled(3), p.BroadcastScreen.IsCustomEnabled(0));
        Assert.Equal(bytes, HpdFile.FileEncoding.GetBytes(p.ToString()));
    }

    [Fact]
    public void Discovery_round_trips_byte_for_byte()
    {
        var bytes = File.ReadAllBytes(Fixture("discvery.cfg"));
        var d = DiscoveryConfig.Parse(HpdFile.FileEncoding.GetString(bytes));
        _ = (d.Conventional.Count, d.Trunk.Count);
        Assert.Equal(bytes, HpdFile.FileEncoding.GetBytes(d.ToString()));
    }

    [Fact]
    public void Unknown_records_are_kept_in_place()
    {
        var p = ProfileConfig.Parse(ProfileText());
        p.Global!.Volume = "5";
        var lines = p.ToString().Split("\r\n");
        Assert.Contains("FutureSetting\tx\t\ty\t", lines);
        Assert.Contains(lines, l => l.StartsWith("QuickKeys\tOn\tOff"));
    }

    [Fact]
    public void Typed_views_read_spec_columns()
    {
        var p = ProfileConfig.Parse(ProfileText());
        Assert.Equal(ScannerModel.SDS100, p.Model);

        var g = p.Global!;
        Assert.True(g.ScanHpdb);
        Assert.Equal("Priority", g.CloseCallMode);
        Assert.Equal("Custom0", g.GetSearchKey(1));
        Assert.Equal("ToneOut", g.GetSearchKey(3));
        Assert.Equal("Auto", g.KeyBeep);
        Assert.Equal("10", g.Volume);
        Assert.Equal("3", g.Squelch);
        Assert.True(g.SearchWithScanList);
        Assert.Equal("Ignore", g.SiteNacOperation);
        Assert.Equal("Normal", g.GlobalAutoFilter);
        Assert.Equal("0", g.AudioOffTime);

        Assert.Equal("Global", p.SearchCommon!.Filter);
        Assert.Equal("400", p.SearchCommon.DigitalWaitingTime);

        var cs = p.CustomSearches;
        Assert.Equal(2, cs.Count);
        Assert.Equal("SrchId=1", cs[0].Id);
        Assert.Equal("Air Band", cs[0].Name);
        Assert.Equal(108_000_000, cs[0].LowerHz);
        Assert.Equal(137_000_000, cs[0].UpperHz);
        Assert.Equal("AM", cs[0].Modulation);
        Assert.True(cs[0].BankEnabled);
        Assert.False(cs[1].BankEnabled);
        Assert.Equal("5000", cs[1].Step);
        Assert.Equal("8", cs[1].DigitalThresholdLevel);

        var cc = p.CloseCall!;
        Assert.Equal("5", cc.PauseTime);
        Assert.Equal("Red", cc.AlertColor);
        Assert.Equal("Slow Blink", cc.AlertPattern);
        Assert.True(cc.IsBandEnabled(CloseCallBand.VhfLow1));
        Assert.False(cc.IsBandEnabled(CloseCallBand.Air));
        Assert.True(cc.IsBandEnabled(CloseCallBand.Band800));
        Assert.Equal("0", cc.HoldTime);

        var t = p.ToneOuts[0];
        Assert.Equal("ToneOutId=1", t.Id);
        Assert.Equal("Station 3", t.Name);
        Assert.Equal(154_130_000, t.FrequencyHz);
        Assert.Equal(1032.5m, t.ToneAHz);
        Assert.Equal(1092.4m, t.ToneBHz);
        Assert.Equal("2", t.Delay);
        Assert.Equal("Fast Blink", t.AlertPattern);
        Assert.Equal("Infinite", p.ToneOuts[1].Delay);

        Assert.Equal(new[] { "017111" }, p.WxSameGroups[0].FipsCodes);
        Assert.Equal(new[] { "017097", "017089" }, p.WxSameGroups[1].FipsCodes);
        Assert.Equal("2", p.Weather!.Delay);

        Assert.Equal("42.314800", p.CurrentLocation!.Latitude);
        Assert.Equal("10.5", p.CurrentLocation.RangeMiles);
        Assert.Equal("-6.0", p.Clock!.TimeZone);
        Assert.True(p.Clock.DaylightSaving);
        Assert.Equal("DEC", p.Display!.MotorolaTgidFormat);
        Assert.Equal("AFS", p.Display.EdacsTgidFormat);
        Assert.Equal("COLOR", p.Display.ColorMode);
        Assert.Equal("60", p.Backlight!.Brightness);
        Assert.Equal("30", p.Backlight.KeyLight);
        Assert.Equal("Auto+", p.Backlight.AutoPolarity);
        Assert.Equal("100", p.Backlight.DimmerHigh);
        Assert.Equal("920", p.Battery!.AlertTone);

        Assert.True(p.ServiceTypes.IsEnabled(3));
        Assert.False(p.ServiceTypes.IsEnabled(37));
        Assert.False(p.ServiceTypes.IsEnabled(208));
        Assert.True(p.ServiceTypes.IsEnabled(216)); // Racing Officials
        Assert.True(p.ServiceTypes.IsEnabled(217)); // Racing Teams

        Assert.Equal(new long[] { 452_950_000 }, p.IfxFrequencies!.Frequencies);
        Assert.Equal(new long[] { 162_550_000 }, p.AvoidFrequencies!.Frequencies);

        Assert.True(p.BroadcastScreen.IsPresetEnabled(BroadcastPreset.Pager));
        Assert.False(p.BroadcastScreen.IsPresetEnabled(BroadcastPreset.FM));
        Assert.True(p.BroadcastScreen.IsCustomEnabled(0));
        Assert.Equal(("88000000", "108000000"), p.BroadcastScreen.GetCustomBand(0));
    }

    public static TheoryData<string, Action<ProfileConfig>, string, int> SingleColumnEdits() => new()
    {
        { "Volume", p => p.Global!.Volume = "7", GlobalSettings.Keyword, GlobalSettings.VolumeColumn },
        { "Squelch", p => p.Global!.Squelch = "9", GlobalSettings.Keyword, GlobalSettings.SquelchColumn },
        { "SearchKey2", p => p.Global!.SetSearchKey(2, "Custom5"), GlobalSettings.Keyword, GlobalSettings.SearchKeyColumn(2) },
        { "CloseCallMode", p => p.Global!.CloseCallMode = "DND", GlobalSettings.Keyword, GlobalSettings.CloseCallModeColumn },
        { "KeyLock", p => p.Global!.KeyLock = true, GlobalSettings.Keyword, GlobalSettings.KeyLockColumn },
        { "SearchDelay", p => p.SearchCommon!.Delay = "-5", SearchCommonSettings.Keyword, SearchCommonSettings.DelayColumn },
        { "SearchFilter", p => p.SearchCommon!.Filter = "Wide Auto", SearchCommonSettings.Keyword, SearchCommonSettings.FilterColumn },
        { "LimitUpper", p => p.CustomSearches[1].UpperHz = 146_000_000, CustomSearchRange.Keyword, CustomSearchRange.UpperColumn },
        { "LimitBank", p => p.CustomSearches[1].BankEnabled = true, CustomSearchRange.Keyword, CustomSearchRange.BankEnabledColumn },
        { "LimitHold", p => p.CustomSearches[0].HoldTime = "5", CustomSearchRange.Keyword, CustomSearchRange.HoldTimeColumn },
        { "CcBandAir", p => p.CloseCall!.SetBandEnabled(CloseCallBand.Air, true), CloseCallSettings.Keyword, CloseCallSettings.BandColumn(CloseCallBand.Air) },
        { "CcPause", p => p.CloseCall!.PauseTime = "Infinite", CloseCallSettings.Keyword, CloseCallSettings.PauseTimeColumn },
        { "ToneA", p => p.ToneOuts[0].ToneAHz = 1500.2m, ToneOutChannel.Keyword, ToneOutChannel.ToneAColumn },
        { "ToneB", p => p.ToneOuts[0].ToneBHz = 349.0m, ToneOutChannel.Keyword, ToneOutChannel.ToneBColumn },
        { "ToneFreq", p => p.ToneOuts[0].FrequencyHz = 155_175_000, ToneOutChannel.Keyword, ToneOutChannel.FrequencyColumn },
        { "ToneName", p => p.ToneOuts[0].Name = "Station 4", ToneOutChannel.Keyword, ToneOutChannel.NameColumn },
        { "Fips", p => p.WxSameGroups[0].SetFips(1, "017037"), WxSameGroup.Keyword, WxSameGroup.FipsColumn(1) },
        { "WxAtt", p => p.Weather!.Attenuator = true, WeatherSettings.Keyword, WeatherSettings.AttenuatorColumn },
        { "Range", p => p.CurrentLocation!.RangeMiles = "2.5", CurrentLocation.Keyword, CurrentLocation.RangeColumn },
        { "TimeZone", p => p.Clock!.TimeZone = "-5.0", ClockOptions.Keyword, ClockOptions.TimeZoneColumn },
        { "ColorMode", p => p.Display!.ColorMode = "BLACK", DisplayOptions.Keyword, DisplayOptions.ColorModeColumn },
        { "KeyLight", p => p.Backlight!.KeyLight = "Infinite", BacklightSettings.Keyword, BacklightSettings.KeyLightColumn },
        { "ServiceType", p => p.ServiceTypes.SetEnabled(3, false), ServiceTypeFilter.Keyword, 2 },
        { "CustomServiceType", p => p.ServiceTypes.SetEnabled(210, true), ServiceTypeFilter.CustomKeyword, 2 },
        { "Ifx", p => p.IfxFrequencies!.SetSlot(3, 460_000_000), FrequencyList.IfxKeyword, FrequencyList.SlotColumn(3) },
        { "BroadcastPreset", p => p.BroadcastScreen.SetPresetEnabled(BroadcastPreset.NoaaWx, true), BroadcastScreen.PresetKeyword, 4 },
        { "BatteryTone", p => p.Battery!.AlertTone = "1200", BatterySettings.Keyword, BatterySettings.AlertToneColumn },
    };

    [Theory]
    [MemberData(nameof(SingleColumnEdits))]
    public void Typed_set_changes_exactly_one_column(string name, Action<ProfileConfig> edit, string keyword, int column)
    {
        var before = ProfileConfig.Parse(ProfileText());
        var after = ProfileConfig.Parse(ProfileText());
        edit(after);
        AssertOneColumnChanged(before.File, after.File, keyword, column, name);
    }

    public static TheoryData<string, Action<DiscoveryConfig>, int> DiscoveryEdits() => new()
    {
        { "ConvDelay", d => d.Conventional[0].Delay = "0", ConvDiscoverySession.DelayColumn },
        { "ConvLower", d => d.Conventional[0].LowerHz = 152_000_000, ConvDiscoverySession.LowerColumn },
        { "ConvAutoStore", d => d.Conventional[0].AutoStore = true, ConvDiscoverySession.AutoStoreColumn },
        { "TrunkDuration", d => d.Trunk[0].Duration = "600", TrunkDiscoverySession.DurationColumn },
        { "TrunkTimeOut", d => d.Trunk[0].TimeOut = "60", TrunkDiscoverySession.TimeOutColumn },
    };

    [Theory]
    [MemberData(nameof(DiscoveryEdits))]
    public void Discovery_typed_set_changes_exactly_one_column(string name, Action<DiscoveryConfig> edit, int column)
    {
        var before = DiscoveryConfig.Parse(DiscoveryText());
        var after = DiscoveryConfig.Parse(DiscoveryText());
        edit(after);
        var changed = Diff(before.File, after.File);
        var (rec, col) = Assert.Single(changed);
        Assert.Equal(column, col);
        Assert.True(rec.Keyword is ConvDiscoverySession.Keyword or TrunkDiscoverySession.Keyword, name);
    }

    [Fact]
    public void Tone_hz_round_trips_tenths()
    {
        var p = ProfileConfig.Parse(ProfileText());
        p.ToneOuts[0].ToneAHz = 1500.2m;
        Assert.Equal("15002", p.ToneOuts[0].ToneA);
        p.ToneOuts[0].ToneAHz = 0m;
        Assert.Equal("0", p.ToneOuts[0].ToneA);
    }

    [Fact]
    public void Wx_same_clear_slot_writes_none_marker()
    {
        var p = ProfileConfig.Parse(ProfileText());
        p.WxSameGroups[1].SetFips(1, null);
        Assert.Equal(SettingsValues.NoFips, p.WxSameGroups[1].GetFips(1));
        Assert.Equal(new[] { "017097" }, p.WxSameGroups[1].FipsCodes);
    }

    [Fact]
    public void Missing_records_give_null_views()
    {
        var p = ProfileConfig.Parse("TargetModel\tBCDx36HP\r\n");
        Assert.Null(p.Global);
        Assert.Null(p.CloseCall);
        Assert.Empty(p.ToneOuts);
        Assert.Equal(ScannerModel.Unknown, p.Model);
        Assert.False(p.ServiceTypes.IsEnabled(1));
        Assert.Throws<InvalidOperationException>(() => p.ServiceTypes.SetEnabled(1, true));
    }

    [Theory]
    [InlineData("SDS100", ScannerModel.SDS100)]
    [InlineData("SDS200", ScannerModel.SDS200)]
    [InlineData("sds200", ScannerModel.SDS200)]
    [InlineData("SDS150", ScannerModel.Unknown)]
    [InlineData("BCD536HP", ScannerModel.Unknown)]
    [InlineData(null, ScannerModel.Unknown)]
    public void Model_parses_only_supported_scanners(string? name, ScannerModel expected) =>
        Assert.Equal(expected, ScannerModels.Parse(name));

    [Fact]
    public void Discovery_reads_both_trunk_keywords_and_treats_hp_fields_as_read_only()
    {
        var d = DiscoveryConfig.Parse(DiscoveryText());
        var c = Assert.Single(d.Conventional);
        Assert.Equal("Fire VHF", c.Name);
        Assert.Equal(153_000_000, c.LowerHz);
        Assert.Equal("7500", c.Step);
        Assert.Equal("New", c.Logging);
        Assert.True(c.CompareDb);
        Assert.Equal("30", c.Duration);
        Assert.Equal("10", c.TimeOut);

        Assert.Equal(2, d.Trunk.Count);
        var t = d.Trunk[0];
        Assert.Equal("County P25", t.Name);
        Assert.Equal("Home", t.FavoritesListName);
        Assert.Equal("TrunkId=123", t.TrunkId);
        Assert.Equal("P25Standard", t.SystemType);
        Assert.Equal("SiteId=456", t.SiteId);
        Assert.Equal("Simulcast", t.SiteName);
        Assert.True(t.AutoStore);
        Assert.Equal(TrunkDiscoverySession.HeadingKeyword, d.Trunk[1].Record.Keyword);
        Assert.Equal("Legacy keyword", d.Trunk[1].Name);
        Assert.Null(typeof(TrunkDiscoverySession).GetProperty(nameof(TrunkDiscoverySession.SystemName))!.SetMethod);
    }

    [Fact]
    public void Discovery_add_sessions_use_spec_column_counts_and_null_hp_fields()
    {
        var d = DiscoveryConfig.CreateNew();
        var c = d.AddConventional("Test", 150_000_000, 151_000_000);
        var t = d.AddTrunk("Trunk test");
        Assert.Equal(ConvDiscoverySession.ColumnCount, c.Record.Fields.Count);
        Assert.Equal(TrunkDiscoverySession.ColumnCount, t.Record.Fields.Count);
        Assert.Equal("", t.SystemName);
        Assert.Equal("", t.TrunkId);
        var re = DiscoveryConfig.Parse(d.ToString());
        Assert.Single(re.Conventional);
        Assert.Single(re.Trunk);
        Assert.Empty(SettingsValidator.Validate(re));
        Assert.Equal("BCDx36HP", re.File.TargetModel);
        Assert.True(d.Remove(c));
        Assert.Empty(d.Conventional);
    }

    // ------------------------------------------------------------------ helpers

    internal static List<(HpdRecord Record, int Column)> Diff(HpdFile before, HpdFile after)
    {
        Assert.Equal(before.Records.Count, after.Records.Count);
        var changes = new List<(HpdRecord, int)>();
        for (int i = 0; i < before.Records.Count; i++)
        {
            var a = before.Records[i];
            var b = after.Records[i];
            Assert.Equal(a.Keyword, b.Keyword);
            for (int c = 0; c < Math.Max(a.Fields.Count, b.Fields.Count); c++)
                if (a.Get(c) != b.Get(c)) changes.Add((b, c));
            Assert.Equal(a.Fields.Count, b.Fields.Count); // never grows or shrinks a full-width line
        }
        return changes;
    }

    private static void AssertOneColumnChanged(HpdFile before, HpdFile after, string keyword, int column, string name)
    {
        var changes = Diff(before, after);
        var (rec, col) = Assert.Single(changes);
        Assert.Equal(keyword, rec.Keyword);
        Assert.True(column == col, $"{name}: expected column {column}, changed {col}");
    }
}
