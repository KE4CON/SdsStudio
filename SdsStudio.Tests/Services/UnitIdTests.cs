using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Protocol;
using SdsStudio.Services;
using SdsStudio.Services.Activity;
using SdsStudio.Tests.Core;
using SdsStudio.Tests.Protocol;

namespace SdsStudio.Tests.Services;

public class UnitIdParsingTests
{
    [Theory]
    [InlineData("UID 1234", 1234)]
    [InlineData("UID:1234", 1234)]
    [InlineData(" UID  16777215 ", 16777215)]
    [InlineData("42", 42)]
    [InlineData("None", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("UID 0", null)]
    [InlineData("UID 16777216", null)]
    [InlineData("UID abc", null)]
    [InlineData("UID -5", null)]
    public void Parses_U_Id_values(string? text, int? expected) => Assert.Equal(expected, UnitIdParser.Parse(text));

    internal static string GsiWithUnit(string uid, string mute = "Unmute") =>
        Samples.Gsi(mute).Replace("IFX=\"Off\" />", $"IFX=\"Off\" U_Id=\"{uid}\" />");

    [Fact]
    public void Reads_U_Id_from_the_channel_element()
    {
        Assert.Equal(5150, UnitIdParser.FromInfo(ScannerInfo.Parse(GsiWithUnit("UID 5150"))));
        Assert.Null(UnitIdParser.FromInfo(ScannerInfo.Parse(GsiWithUnit("None"))));
        Assert.Null(UnitIdParser.FromInfo(ScannerInfo.Parse(Samples.Gsi())));
    }

    [Fact]
    public void Reads_U_Id_from_a_discovery_element()
    {
        var xml = "<ScannerInfo Mode=\"Trunking Discovery\"><TrunkingDiscovery SystemName=\"S\" TGID=\"1\" U_Id=\"UID 777\" /></ScannerInfo>";
        Assert.Equal(777, UnitIdParser.FromInfo(ScannerInfo.Parse(xml)));
    }
}

public class HitLoggerSinkTests
{
    private sealed class RecordingSink : IHitSink
    {
        public List<Hit> Started { get; } = new();
        public List<Hit> Ended { get; } = new();
        public void OnHitStarted(Hit provisional) => Started.Add(provisional);
        public void OnHitEnded(Hit hit) => Ended.Add(hit);
    }

    private sealed class ThrowingSink : IHitSink
    {
        public void OnHitStarted(Hit provisional) => throw new InvalidOperationException("boom start");
        public void OnHitEnded(Hit hit) => throw new InvalidOperationException("boom end");
    }

    [Fact]
    public void Captures_unit_id_seen_after_the_hit_starts_and_stamps_scanner()
    {
        var sink = new RecordingSink();
        var log = new HitLogger { ScannerId = "sds200", ScannerName = "Shack SDS200" };
        log.Sinks.Add(sink);
        var t0 = new DateTime(2026, 10, 18, 12, 0, 0);
        log.Observe(ScannerInfo.Parse(UnitIdParsingTests.GsiWithUnit("None")), t0);
        log.Observe(ScannerInfo.Parse(UnitIdParsingTests.GsiWithUnit("UID 4321")), t0.AddSeconds(1));
        log.Observe(ScannerInfo.Parse(UnitIdParsingTests.GsiWithUnit("None", mute: "Mute")), t0.AddSeconds(3));

        var started = Assert.Single(sink.Started);
        Assert.Null(started.UnitId);
        Assert.Equal(started.Start, started.End);
        var hit = Assert.Single(sink.Ended);
        Assert.Equal(4321, hit.UnitId);
        Assert.Equal("sds200", hit.ScannerId);
        Assert.Equal("Shack SDS200", hit.ScannerName);
        Assert.Equal(TimeSpan.FromSeconds(3), hit.Duration);
    }

    [Fact]
    public async Task A_throwing_sink_never_stops_the_store_or_the_caller()
    {
        using var db = new TempDb();
        var log = new HitLogger();
        var faults = new List<Exception>();
        log.SinkFaulted += (_, ex) => faults.Add(ex);
        log.Sinks.Add(new ThrowingSink());
        log.Sinks.Add(db.Store);
        var t0 = new DateTime(2026, 10, 18, 12, 0, 0);
        log.Observe(ScannerInfo.Parse(Samples.Gsi()), t0);
        log.Observe(ScannerInfo.Parse(Samples.Gsi("Mute")), t0.AddSeconds(2));

        Assert.Equal(2, faults.Count);
        Assert.NotNull(log.LastSinkError);
        Assert.Equal(1, (await db.Store.RecentAsync()).TotalCount);
    }

    [Fact]
    public void Csv_failure_is_reported_not_thrown()
    {
        var log = new HitLogger { CsvPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing-dir", "hits.csv") };
        Exception? fault = null;
        log.SinkFaulted += (_, ex) => fault = ex;
        var ended = 0;
        log.HitEnded += _ => ended++;
        var t0 = new DateTime(2026, 10, 18, 12, 0, 0);
        log.Observe(ScannerInfo.Parse(Samples.Gsi()), t0);
        log.Observe(ScannerInfo.Parse(Samples.Gsi("Mute")), t0.AddSeconds(2));
        Assert.NotNull(fault);
        Assert.Equal(1, ended);
    }
}

public class UnitIdExportTests
{
    private static FavoritesList Sample() => FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));

    [Fact]
    public void Export_writes_spec_columns_and_round_trips_through_the_parser()
    {
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        var added = UnitIdExport.Export(trunk, new[]
        {
            new UnitName("Sample P25", 1201, "Car 12"),
            new UnitName("Sample P25", 16777215, "Max\tId"),     // tab cleaned
            new UnitName("Sample P25", 0, "Bad"),                // out of range → skipped
            new UnitName("Sample P25", 55, "   "),               // blank → skipped
        });
        Assert.Equal(2, added);

        var text = list.ToString();
        Assert.Contains("\r\nUnitIds\t\t\tCar 12\t1201\tOff\tAuto\tOff\tOn\r\n", text);
        Assert.Contains("UnitIds\t\t\tMax Id\t16777215\t", text);

        // Reparse: records are still children of the trunk system, in front of the first site, unchanged.
        var reparsed = FavoritesList.Parse(text);
        var t2 = reparsed.TrunkSystems.Single();
        var units = UnitIdExport.ReadUnitIds(t2);
        Assert.Equal(new int?[] { 1201, 16777215 }, units.Select(u => u.UnitId));
        Assert.Equal("Car 12", units[0].Name);
        Assert.Equal("Off", units[0].AlertTone);
        Assert.Equal("Auto", units[0].AlertVolume);
        Assert.Equal("Off", units[0].AlertColor);
        Assert.Equal("On", units[0].AlertPattern);
        Assert.Equal(text, reparsed.ToString());
        var lines = text.Split("\r\n").ToList();
        Assert.True(lines.FindIndex(l => l.StartsWith("UnitIds")) < lines.FindIndex(l => l.StartsWith("Site\t")));
        Assert.True(lines.FindIndex(l => l.StartsWith("UnitIds")) > lines.FindIndex(l => l.StartsWith("Trunk\t")));
    }

    // Regression: CleanName only replaced control characters, so "Ünit Ø — Chief" was written with
    // non-ASCII bytes into a Name Tag the spec defines as ASCII (and the Validator's 0x20-0x7E rule rejects).
    [Theory]
    [InlineData("Ünit 7 Ø — Chief", "Unit 7 O - Chief")]
    [InlineData("Car\t12\r\nSgt", "Car 12 Sgt")]
    [InlineData("消防 1", "?? 1")]
    public void Clean_name_is_printable_ascii(string raw, string expected)
    {
        var name = UnitIdExport.CleanName(raw);
        Assert.Equal(expected, name);
        Assert.All(name, ch => Assert.InRange(ch, (char)0x20, (char)0x7E));
    }

    [Fact]
    public void Clean_name_is_cut_to_the_validator_limit()
    {
        var name = UnitIdExport.CleanName(new string('é', 100));
        Assert.Equal(SdsStudio.Core.Validation.Validator.MaxNameLength, name.Length);
        Assert.All(name, ch => Assert.Equal('e', ch));
    }

    [Fact]
    public void Re_export_renames_in_place_and_keeps_alert_settings()
    {
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        UnitIdExport.Export(trunk, new[] { new UnitName("S", 1201, "Car 12") });
        var rec = UnitIdExport.ReadUnitIds(trunk).Single();
        rec.AlertTone = "3";
        rec.AlertColor = "Red";
        rec.Record.Fields.Add("future-column");

        Assert.Equal(1, UnitIdExport.Export(trunk, new[] { new UnitName("S", 1201, "Car 12 (Sgt)"), }));
        Assert.Equal(0, UnitIdExport.Export(trunk, new[] { new UnitName("S", 1201, "Car 12 (Sgt)"), }));
        var after = UnitIdExport.ReadUnitIds(trunk).Single();
        Assert.Equal("Car 12 (Sgt)", after.Name);
        Assert.Equal("3", after.AlertTone);
        Assert.Equal("Red", after.AlertColor);
        Assert.Equal("future-column", after.Record.Fields.Last());
    }

    [Fact]
    public async Task Exports_named_units_from_the_store()
    {
        using var db = new TempDb();
        await db.Store.SetUnitNameAsync("Sample P25", 300, "Engine 3");
        await db.Store.SetUnitNameAsync("Sample P25", 100, "Engine 1");
        await db.Store.SetUnitNameAsync("Other", 200, "Elsewhere");
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        Assert.Equal(2, await UnitIdExport.ExportAsync(db.Store, "Sample P25", trunk));
        Assert.Equal(new int?[] { 100, 300 }, UnitIdExport.ReadUnitIds(trunk).Select(u => u.UnitId));
    }

    [Fact]
    public void Unedited_list_with_unit_ids_round_trips_byte_for_byte()
    {
        var text = "TargetModel\tBCDx36HP\r\nFormatVersion\t1.00\r\nTrunk\t\t\tS\tOff\t\tP25Standard\r\n" +
                   "UnitIds\t\t\tA\t1\tOff\tAuto\tOff\tOn\r\nSite\t\t\tX\tOff\r\n";
        Assert.Equal(text, FavoritesList.Parse(text).ToString());
        Assert.Equal(new HpdRecord("UnitIds", new[] { "", "", "A", "1", "Off", "Auto", "Off", "On" }).ToLine(),
            UnitIdRecord.Create("A", 1).Record.ToLine());
    }
}
