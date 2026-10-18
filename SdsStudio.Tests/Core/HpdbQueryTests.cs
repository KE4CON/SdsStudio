using System.Diagnostics;
using System.Globalization;
using System.Text;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Hpdb;

namespace SdsStudio.Tests.Core;

public class HpdbQueryTests
{
    private static readonly GeoPoint Center = new(40.0, -90.0);
    private static readonly int[] BothStates = { HpdbFixture.Testland, HpdbFixture.Samplestate };

    private static string[] Names(IEnumerable<HpdbSystem> systems) => systems.Select(s => s.Name).ToArray();

    [Fact]
    public void Systems_by_state()
    {
        var c = HpdbFixture.Open();
        Assert.Equal(new[] { "Alpha County", "Testland State Police", "Testland Regional P25" }, Names(c.SystemsInState(1)));
        Assert.Equal(new[] { "Gamma County", "Gamma Metro" }, Names(c.SystemsInState(2)));
    }

    [Fact]
    public void Systems_by_county_use_AreaCounty_and_county_level_MyId()
    {
        var c = HpdbFixture.Open();
        Assert.Equal(new[] { "Alpha County", "Testland Regional P25" }, Names(c.SystemsInCounty(HpdbFixture.AlphaCounty)));
        Assert.Equal(new[] { "Testland Regional P25" }, Names(c.SystemsInCounty(HpdbFixture.BetaCounty)));
        Assert.Empty(c.SystemsInCounty(999));
        Assert.False(c.IsLoaded(2)); // Testland county queries never read Samplestate's file
        Assert.Equal(new[] { "Gamma County", "Gamma Metro" }, Names(c.SystemsInCounty(HpdbFixture.GammaCounty)));
        Assert.True(c.IsLoaded(2));
    }

    [Fact]
    public void County_query_can_include_statewide_systems()
    {
        var c = HpdbFixture.Open();
        Assert.Equal(new[] { "Testland State Police", "Testland Regional P25" },
            Names(c.SystemsInCounty(HpdbFixture.BetaCounty, includeStatewide: true)));
    }

    [Fact]
    public void Location_search_matches_overlapping_circles_and_rectangles_nearest_first()
    {
        var c = HpdbFixture.Open();
        var hits = c.FindNear(Center, 10, BothStates);
        Assert.Equal(new[] { "Alpha County", "Testland Regional P25", "Testland State Police" }, Names(hits.Select(h => h.System)));

        var alpha = hits[0];
        Assert.Equal(new[] { "Alpha Fire" }, alpha.Items.Select(i => i.Name));       // rectangle ~14.8 mi away: outside 10
        Assert.Equal(0, alpha.DistanceMiles!.Value, 6);
        var p25 = hits[1];
        Assert.Equal(new[] { "North Site", "Regional Law", "Regional Fire" }, p25.Items.Select(i => i.Name)); // South Site 34.5 mi, range 10
        var police = hits[2];
        Assert.Equal(new[] { "District 1" }, police.Items.Select(i => i.Name));
        Assert.True(police.DistanceMiles > 8 && police.DistanceMiles < 9);
    }

    [Fact]
    public void Wider_search_reaches_rectangle_and_more_sites_but_never_unlocated_items()
    {
        var c = HpdbFixture.Open();
        var hits = c.FindNear(Center, 25, BothStates);
        var alpha = hits.Single(h => h.System.Name == "Alpha County");
        Assert.Equal(new[] { "Alpha Fire", "Alpha Roads" }, alpha.Items.Select(i => i.Name));
        Assert.DoesNotContain(alpha.Items, i => i.Name == "Alpha Unlocated");
        var p25 = hits.Single(h => h.System.Name == "Testland Regional P25");
        Assert.Contains(p25.Items, i => i.Name == "South Site"); // 34.5 mi ≤ 25 + 10
        Assert.DoesNotContain(hits, h => h.System.Name.StartsWith("Gamma"));
    }

    [Fact]
    public void Location_search_only_reads_requested_states()
    {
        var c = HpdbFixture.Open();
        Assert.Empty(c.FindNear(new GeoPoint(41.0, -100.0), 1, new[] { 1 }));
        Assert.False(c.IsLoaded(2));
        var hits = c.FindNear(new GeoPoint(41.0, -100.0), 1, new[] { 2 });
        Assert.Equal(new[] { "Gamma County", "Gamma Metro" }, Names(hits.Select(h => h.System)));
    }

    [Fact]
    public void Negative_radius_is_rejected()
    {
        var c = HpdbFixture.Open();
        Assert.Throws<ArgumentOutOfRangeException>(() => c.FindNear(Center, -1, BothStates));
    }

    // ---- Distance edge cases, on small hand-built state files -----------------------------------

    private static HpdbSystem OneGroupSystem(string lat, string lon, string range, string locationType = "Circle", params string[] extraLines)
    {
        var text = new StringBuilder("TargetModel\tBCDx36HP\r\nFormatVersion\t1.00\r\n")
            .Append("Conventional\tAgencyId=1\tStateId=1\tEdge\tOff\t\tConventional\tOff\tOff\t0\tOff\tOff\t400\tManual\t8\r\n")
            .Append($"C-Group\tCGroupId=1\tAgencyId=1\tG\tOff\t{lat}\t{lon}\t{range}\t{locationType}\tOff\tGlobal\r\n");
        foreach (var l in extraLines) text.Append(l).Append("\r\n");
        return HpdbStateFile.Parse(text.ToString(), 1).Systems.Single();
    }

    private static readonly GeoPoint Item = new(40.0, -90.0);
    private static string F6(double v) => v.ToString("F6", CultureInfo.InvariantCulture);

    [Fact]
    public void Range_zero_is_a_point_that_must_be_inside_the_search_circle()
    {
        var sys = OneGroupSystem(F6(Item.Latitude), F6(Item.Longitude), "0.0");
        var from = new GeoPoint(40.1, -90.0);
        var d = Geodesy.DistanceMiles(from, Item); // ≈ 6.9 mi
        Assert.Null(HpdbLocationMatcher.Match(sys, from, d - 0.01));
        Assert.NotNull(HpdbLocationMatcher.Match(sys, from, d + 0.01));
        Assert.NotNull(HpdbLocationMatcher.Match(sys, Item, 0)); // radius 0 at the exact point
    }

    [Fact]
    public void Circles_overlap_when_centers_are_within_radius_plus_range()
    {
        var sys = OneGroupSystem(F6(Item.Latitude), F6(Item.Longitude), "5.0");
        var from = new GeoPoint(40.2, -90.0);
        var d = Geodesy.DistanceMiles(from, Item); // ≈ 13.8 mi
        Assert.Null(HpdbLocationMatcher.Match(sys, from, d - 5 - 0.01));
        var hit = HpdbLocationMatcher.Match(sys, from, d - 5 + 0.01);
        Assert.NotNull(hit);
        Assert.Equal(d, hit!.DistanceMiles!.Value, 6); // reported distance is center to center
    }

    [Theory]
    [InlineData("0.000000", "0.000000", "50.0")] // Uniden's "not set"
    [InlineData("", "", "50.0")]                   // blank
    [InlineData("abc", "-90.0", "50.0")]           // unparseable
    public void Items_without_a_location_never_match(string lat, string lon, string range)
    {
        var sys = OneGroupSystem(lat, lon, range);
        Assert.Null(HpdbLocationMatcher.Match(sys, new GeoPoint(0.01, 0.01), 5000));
    }

    [Fact]
    public void Blank_or_garbage_range_is_treated_as_zero()
    {
        var sys = OneGroupSystem("40.000000", "-90.000000", "far");
        Assert.Null(HpdbLocationMatcher.Match(sys, new GeoPoint(40.1, -90.0), 1));
        Assert.NotNull(HpdbLocationMatcher.Match(sys, new GeoPoint(40.1, -90.0), 7));
    }

    [Fact]
    public void Rectangles_location_uses_rectangle_and_ignores_circle()
    {
        // Circle says "anywhere within 500 miles of 0,1" — ignored because the type is Rectangles.
        var sys = OneGroupSystem("1.000000", "1.000000", "500.0", "Rectangles",
            "Rectangle\tCGroupId=1\t40.500000\t-90.500000\t40.200000\t-90.100000");
        Assert.Null(HpdbLocationMatcher.Match(sys, new GeoPoint(1.0, 1.0), 10));

        var inside = HpdbLocationMatcher.Match(sys, new GeoPoint(40.3, -90.3), 0);
        Assert.NotNull(inside);
        Assert.Equal(0, inside!.DistanceMiles);

        // Due south of the box: nearest point is straight north on the same meridian.
        var south = new GeoPoint(40.0, -90.3);
        var edge = Geodesy.DistanceMiles(south, new GeoPoint(40.2, -90.3)); // ≈ 13.8 mi
        Assert.Null(HpdbLocationMatcher.Match(sys, south, edge - 0.01));
        Assert.Equal(edge, HpdbLocationMatcher.Match(sys, south, edge + 0.01)!.DistanceMiles!.Value, 6);
    }

    [Fact]
    public void Rectangles_type_without_rectangle_records_falls_back_to_circle()
    {
        var sys = OneGroupSystem("40.000000", "-90.000000", "5.0", "Rectangles");
        Assert.NotNull(HpdbLocationMatcher.Match(sys, new GeoPoint(40.05, -90.0), 1));
    }

    [Fact]
    public void Circle_type_ignores_stray_rectangles()
    {
        var sys = OneGroupSystem("40.000000", "-90.000000", "1.0", "Circle",
            "Rectangle\tCGroupId=1\t10.000000\t10.000000\t11.000000\t11.000000");
        Assert.Null(HpdbLocationMatcher.Match(sys, new GeoPoint(10.5, 10.5), 1));
        Assert.NotNull(HpdbLocationMatcher.Match(sys, new GeoPoint(40.0, -90.0), 0));
    }

    [Fact]
    public void Distance_to_rect_is_zero_inside_and_on_edge()
    {
        var r = GeoRect.FromCorners(new GeoPoint(40, -91), new GeoPoint(41, -90));
        Assert.Equal(0, HpdbLocationMatcher.DistanceToRect(r, new GeoPoint(40.5, -90.5)));
        Assert.Equal(0, HpdbLocationMatcher.DistanceToRect(r, new GeoPoint(41, -90)));
        Assert.True(HpdbLocationMatcher.DistanceToRect(r, new GeoPoint(42, -90.5)) > 68);
    }

    // ---- Name search -----------------------------------------------------------------------

    [Fact]
    public void Name_search_is_case_insensitive_substring_over_systems_departments_and_sites()
    {
        var c = HpdbFixture.Open();
        var hits = c.SearchByName("ALPHA", BothStates);
        Assert.Equal(new[] { "Alpha County", "Gamma Metro" }, Names(hits.Select(h => h.System)));
        Assert.True(hits[0].IsWholeSystem);                                   // system name matched
        Assert.Equal(new[] { "Alpha Mutual Aid" }, hits[1].Items.Select(i => i.Name)); // department matched

        var sites = c.SearchByName("site", BothStates).Single();
        Assert.Equal(new[] { "North Site", "South Site" }, sites.Items.Select(i => i.Name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no such thing")]
    public void Name_search_with_nothing_to_find_is_empty(string text) =>
        Assert.Empty(HpdbFixture.Open().SearchByName(text, BothStates));

    // ---- Performance ------------------------------------------------------------------------

    [Fact]
    public void Large_state_file_loads_queries_and_round_trips_within_bounds()
    {
        var dir = Directory.CreateTempSubdirectory("hpdb_big_").FullName;
        try
        {
            File.Copy(Path.Combine(HpdbFixture.Folder, "hpdb.cfg"), Path.Combine(dir, "hpdb.cfg"));
            var path = Path.Combine(dir, HpdbCatalog.StateFileName(1));
            var lines = WriteLargeStateFile(path, systems: 500, groupsPerSystem: 4, channelsPerGroup: 24);
            Assert.True(lines >= 50_000, $"generated only {lines} lines");

            var c = HpdbCatalog.Load(dir);
            var sw = Stopwatch.StartNew();
            var file = c.LoadState(1)!;
            var hits = c.FindNear(new GeoPoint(40.0, -99.5), 20, new[] { 1 });
            var named = c.SearchByName("System 0499", new[] { 1 });
            sw.Stop();

            Assert.Equal(500, file.Systems.Count);
            Assert.Equal(lines, file.File.Records.Count);
            Assert.NotEmpty(hits);
            Assert.Single(named);
            // Generous bound: a debug build on a slow CI runner does this in well under a second.
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(15), $"load+query took {sw.Elapsed}");

            var original = File.ReadAllText(path, HpdFile.FileEncoding);
            Assert.Equal(original, file.ToString());
        }
        finally { Directory.Delete(dir, true); }
    }

    /// <summary>
    /// Regression (2026-10-18): two searches load the same state at once; the first is cancelled.
    /// The shared load used to run under the FIRST caller's token, so its cancellation failed the
    /// second caller too (Database tab: a county auto-search cancelled by the Search button left
    /// the results empty). Now the shared load ignores caller tokens and each caller waits on its own.
    /// </summary>
    [Fact]
    public async Task Cancelling_one_caller_does_not_fail_another_loading_the_same_state()
    {
        var dir = Directory.CreateTempSubdirectory("hpdb_cancel_").FullName;
        try
        {
            File.Copy(Path.Combine(HpdbFixture.Folder, "hpdb.cfg"), Path.Combine(dir, "hpdb.cfg"));
            WriteLargeStateFile(Path.Combine(dir, HpdbCatalog.StateFileName(1)), systems: 500, groupsPerSystem: 4, channelsPerGroup: 24);
            var c = HpdbCatalog.Load(dir);

            using var first = new CancellationTokenSource();
            var cancelled = Task.Run(() => c.LoadState(1, first.Token));
            var other = Task.Run(() => c.LoadState(1));         // a second search, same state, no cancel
            first.Cancel();                                      // the first search is superseded

            // The first caller may finish before the cancel lands, or be cancelled — either is fine.
            try { await cancelled.WaitAsync(TimeSpan.FromSeconds(30)); } catch (OperationCanceledException) { }
            var file = await other.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.NotNull(file);
            Assert.Equal(500, file!.Systems.Count);
            Assert.True(c.IsLoaded(1));

            // And a caller that is cancelled before it starts gets its own cancellation, not a cached failure.
            using var already = new CancellationTokenSource();
            already.Cancel();
            Assert.ThrowsAny<OperationCanceledException>(() => c.LoadState(2, already.Token));
            Assert.NotNull(c.LoadState(1));
        }
        finally { Directory.Delete(dir, true); }
    }

    private static int WriteLargeStateFile(string path, int systems, int groupsPerSystem, int channelsPerGroup)
    {
        var count = 0;
        using var w = new StreamWriter(path, false, HpdFile.FileEncoding) { NewLine = "\r\n" };
        void L(string s) { w.WriteLine(s); count++; }
        L("TargetModel\tBCDx36HP");
        L("FormatVersion\t1.00");
        var freq = 0;
        for (var s = 0; s < systems; s++)
        {
            L($"Conventional\tAgencyId={s}\tStateId=1\tSystem {s:0000}\tOff\t\tConventional\tOff\tOff\t0\tOff\tOff\t400\tManual\t8");
            L($"AreaState\tAgencyId={s}\tStateId=1");
            L($"AreaCounty\tAgencyId={s}\tCountyId=101");
            for (var g = 0; g < groupsPerSystem; g++)
            {
                var gid = s * groupsPerSystem + g;
                var lat = 30 + (gid % 200) * 0.1;
                var lon = -100 + (gid / 200) * 0.1;
                L(string.Create(CultureInfo.InvariantCulture,
                    $"C-Group\tCGroupId={gid}\tAgencyId={s}\tGroup {gid}\tOff\t{lat:F6}\t{lon:F6}\t10.0\tCircle\tOff\tGlobal"));
                for (var ch = 0; ch < channelsPerGroup; ch++)
                {
                    var hz = 150_000_000 + (freq++ % 20_000) * 5_000;
                    L($"C-Freq\tCFreqId={freq}\tCGroupId={gid}\tChan {ch}\tOff\t{hz}\tNFM\t\t21\tOff\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff");
                }
            }
        }
        return count;
    }
}
