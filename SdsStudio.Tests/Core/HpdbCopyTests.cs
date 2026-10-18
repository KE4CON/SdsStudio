using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Hpdb;
using SdsStudio.Core.Validation;

namespace SdsStudio.Tests.Core;

public class HpdbCopyTests
{
    private static void AssertValidAndRoundTrips(FavoritesList list)
    {
        var errors = Validator.Validate(list).Where(i => i.Severity == Severity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));
        var text = list.ToString();
        Assert.Equal(text, FavoritesList.Parse(text).ToString());
    }

    private static IEnumerable<HpdRecord> AllRecords(FavoritesList list) => list.ToHpdFile().Records;

    private static void AssertNoHpdbIds(FavoritesList list)
    {
        foreach (var r in AllRecords(list))
        {
            Assert.DoesNotContain(r.Keyword, new[] { "AreaState", "AreaCounty" });
            if (r.Keyword == SiteFrequency.Keyword)
            {
                Assert.Equal("TFreqId=0", r.Get(0)); // spec: Reserve(MyId) is always TFreqId=0
                Assert.Equal("", r.Get(1));
            }
            else
            {
                Assert.False(HpdbId.LooksLikeId(r.Get(0)), $"{r} still has an HPDB MyId");
                if (r.Keyword is "Conventional" or "Trunk" or "Site" or "C-Group" or "T-Group" or "C-Freq" or "TGID")
                    Assert.Equal("", r.Get(1));
            }
        }
    }

    [Fact]
    public void Whole_conventional_system_is_copied_with_ids_blanked_and_areas_dropped()
    {
        var c = HpdbFixture.Open();
        var alpha = HpdbFixture.System(c, 1, "Alpha County");
        var list = FavoritesList.CreateNew();

        var result = HpdbFavorites.CopyToFavorites(list, new HpdbSelection(alpha));

        var sys = Assert.IsType<ConventionalSystem>(Assert.Single(result.AddedSystems));
        Assert.Same(sys, list.Systems.Single());
        Assert.Equal("Alpha County", sys.Name);
        Assert.Equal(new[] { "Alpha Fire", "Alpha Roads", "Alpha Unlocated" }, sys.Groups.Select(g => g.Name));
        Assert.Equal(4, sys.Groups.Sum(g => g.Channels.Count()));
        Assert.Equal("Tone=C100.0", sys.Groups.First().Channels.First().AudioOption);

        // Rectangle kept under its department, MyId blanked, coordinates untouched.
        var rect = sys.Groups.ElementAt(1).RawChildren.Single();
        Assert.Equal("Rectangle\t\t40.500000\t-90.500000\t40.200000\t-90.100000", rect.ToLine());

        AssertNoHpdbIds(list);
        AssertValidAndRoundTrips(list);
    }

    [Fact]
    public void Copy_does_not_modify_the_database()
    {
        var c = HpdbFixture.Open();
        var state = c.LoadState(1)!;
        var before = state.ToString();
        HpdbFavorites.CopyToFavorites(FavoritesList.CreateNew(), state.Systems.Select(s => new HpdbSelection(s)));
        Assert.Equal(before, state.ToString());
        Assert.Equal("CountyId=101", state.Systems[0].Node.MyId);
    }

    [Fact]
    public void Partial_copy_takes_only_chosen_departments_in_file_order()
    {
        var c = HpdbFixture.Open();
        var police = HpdbFixture.System(c, 1, "Testland State Police");
        var alpha = HpdbFixture.System(c, 1, "Alpha County");
        var list = FavoritesList.CreateNew();

        HpdbFavorites.CopyToFavorites(list, new[]
        {
            new HpdbSelection(police, police.Departments.Where(d => d.Name == "District 9").ToList()),
            // chosen out of order: output still follows the database's order
            new HpdbSelection(alpha, alpha.Departments.Reverse().Where(d => d.Name != "Alpha Unlocated").ToList()),
        });

        Assert.Equal(new[] { "Testland State Police", "Alpha County" }, list.Systems.Select(s => s.Name));
        Assert.Equal(new[] { "District 9" }, ((ConventionalSystem)list.Systems.First()).Groups.Select(g => g.Name));
        Assert.Equal(new[] { "Alpha Fire", "Alpha Roads" }, ((ConventionalSystem)list.Systems.Last()).Groups.Select(g => g.Name));
        AssertNoHpdbIds(list);
        AssertValidAndRoundTrips(list);
    }

    [Fact]
    public void Whole_trunk_system_keeps_sites_band_plan_and_extra_columns()
    {
        var c = HpdbFixture.Open();
        var p25 = HpdbFixture.System(c, 1, "Testland Regional P25");
        var list = FavoritesList.CreateNew();

        HpdbFavorites.CopyToFavorites(list, new HpdbSelection(p25));

        var ts = Assert.IsType<TrunkSystem>(list.Systems.Single());
        Assert.Equal("P25Standard", ts.SystemType);
        Assert.Equal(new[] { "North Site", "South Site" }, ts.Sites.Select(s => s.Name));
        Assert.Equal(new[] { "Regional Law", "Regional Fire" }, ts.Groups.Select(g => g.Name));
        var north = ts.Sites.First();
        Assert.Equal(new[] { 851_012_500L, 851_512_500L }, north.Frequencies.Select(f => f.FrequencyHz));
        Assert.Equal("FDMA", north.Record.Get(18));                       // P25 CCH Type (v2.00) column preserved
        var bandPlan = north.RawChildren.Single(r => r.Keyword == "BandPlan_P25");
        Assert.Equal("", bandPlan.Get(0));
        Assert.Equal(33, bandPlan.Fields.Count);
        Assert.Equal(3, ts.Groups.Sum(g => g.Talkgroups.Count()));
        AssertNoHpdbIds(list);
        AssertValidAndRoundTrips(list);
    }

    [Fact]
    public void Trunk_departments_only_bring_all_sites_by_default()
    {
        var c = HpdbFixture.Open();
        var p25 = HpdbFixture.System(c, 1, "Testland Regional P25");
        var law = p25.Departments.Where(d => d.Name == "Regional Law").ToList();

        var list = FavoritesList.CreateNew();
        HpdbFavorites.CopyToFavorites(list, new HpdbSelection(p25, law));
        var ts = (TrunkSystem)list.Systems.Single();
        Assert.Equal(new[] { "North Site", "South Site" }, ts.Sites.Select(s => s.Name));
        Assert.Equal(new[] { "Regional Law" }, ts.Groups.Select(g => g.Name));
        AssertValidAndRoundTrips(list);

        // With the option off the copy has no site — which the validator rightly rejects.
        var bare = FavoritesList.CreateNew();
        HpdbFavorites.CopyToFavorites(bare, new HpdbSelection(p25, law), new HpdbCopyOptions { IncludeAllSitesWhenNoneChosen = false });
        Assert.Empty(((TrunkSystem)bare.Systems.Single()).Sites);
        Assert.Contains(Validator.Validate(bare), i => i.Severity == Severity.Error && i.Message.Contains("no sites"));
    }

    [Fact]
    public void Trunk_with_one_chosen_site_copies_only_that_site()
    {
        var c = HpdbFixture.Open();
        var p25 = HpdbFixture.System(c, 1, "Testland Regional P25");
        var nearNorthSite = new SdsStudio.Core.Geo.GeoPoint(40.05, -90.05);
        var hit = c.FindNear(nearNorthSite, 1, new[] { 1 }).Single(m => m.System == p25);
        // Near the north site only North Site and the two wide departments match.
        var list = FavoritesList.CreateNew();
        HpdbFavorites.CopyToFavorites(list, hit.ToSelection());
        var ts = (TrunkSystem)list.Systems.Single();
        Assert.Equal(new[] { "North Site" }, ts.Sites.Select(s => s.Name));
        Assert.Equal(new[] { "Regional Law", "Regional Fire" }, ts.Groups.Select(g => g.Name));
        AssertValidAndRoundTrips(list);
    }

    [Fact]
    public void Motorola_system_keeps_fleet_map_and_custom_band_plan()
    {
        var c = HpdbFixture.Open();
        var metro = HpdbFixture.System(c, 2, "Gamma Metro");
        var list = FavoritesList.CreateNew();
        HpdbFavorites.CopyToFavorites(list, new HpdbSelection(metro));

        var ts = (TrunkSystem)list.Systems.Single();
        var fleet = ts.RawChildren.Single(r => r.Keyword == "FleetMap");
        Assert.Equal("FleetMap\t\t0\t0\t0\t0\t0\t0\t0\t0", fleet.ToLine());
        var bp = ts.Sites.Single().RawChildren.Single(r => r.Keyword == "BandPlan_Mot");
        Assert.Equal("", bp.Get(0));
        Assert.Equal("851000000", bp.Get(1));
        Assert.Equal("Custom", ts.Sites.Single().Record.Get(8));
        AssertNoHpdbIds(list);
        AssertValidAndRoundTrips(list);
    }

    [Fact]
    public void Merge_adds_into_same_named_system_and_skips_duplicates()
    {
        var c = HpdbFixture.Open();
        var police = HpdbFixture.System(c, 1, "Testland State Police");
        var d1 = police.Departments.Where(d => d.Name == "District 1").ToList();
        var d9 = police.Departments.Where(d => d.Name == "District 9").ToList();
        var merge = new HpdbCopyOptions { MergeIntoExistingSystem = true };
        var list = FavoritesList.CreateNew();

        var r1 = HpdbFavorites.CopyToFavorites(list, new HpdbSelection(police, d1), merge);
        var r2 = HpdbFavorites.CopyToFavorites(list, new HpdbSelection(police, d9), merge);
        var r3 = HpdbFavorites.CopyToFavorites(list, new HpdbSelection(police), merge);

        Assert.Single(r1.AddedSystems);
        Assert.Empty(r2.AddedSystems);
        Assert.Same(r1.AddedSystems[0], r2.MergedSystems.Single());
        Assert.Equal(2, r3.Skipped.Count); // both districts already there
        var sys = (ConventionalSystem)list.Systems.Single();
        Assert.Equal(new[] { "District 1", "District 9" }, sys.Groups.Select(g => g.Name));
        AssertValidAndRoundTrips(list);
    }

    [Fact]
    public void Merge_puts_new_sites_before_departments()
    {
        var c = HpdbFixture.Open();
        var p25 = HpdbFixture.System(c, 1, "Testland Regional P25");
        var merge = new HpdbCopyOptions { MergeIntoExistingSystem = true };
        var list = FavoritesList.CreateNew();
        HpdbFavorites.CopyToFavorites(list, new HpdbSelection(p25, p25.Sites.Take(1).Concat<HpdNode>(p25.Departments).ToList()), merge);
        HpdbFavorites.CopyToFavorites(list, new HpdbSelection(p25, p25.Sites.Skip(1).ToList<HpdNode>()), merge);

        var ts = (TrunkSystem)list.Systems.Single();
        Assert.Equal(new[] { "North Site", "South Site", "Regional Law", "Regional Fire" },
            ts.Children.OfType<HpdNode>().Select(n => n.Name));
        AssertValidAndRoundTrips(list);
    }

    [Fact]
    public void Without_merge_same_named_system_is_added_again_and_merge_needs_same_kind()
    {
        var c = HpdbFixture.Open();
        var alpha = HpdbFixture.System(c, 1, "Alpha County");
        var list = FavoritesList.CreateNew();
        list.AddTrunkSystem("alpha county", "P25Standard"); // same name, different kind
        HpdbFavorites.CopyToFavorites(list, new HpdbSelection(alpha));
        HpdbFavorites.CopyToFavorites(list, new HpdbSelection(alpha), new HpdbCopyOptions { MergeIntoExistingSystem = true });
        Assert.Equal(2, list.Systems.Count()); // the trunk + one conventional (the second copy merged into it)
        Assert.Single(list.ConventionalSystems);
        Assert.Equal(3, list.ConventionalSystems.Single().Groups.Count());

        HpdbFavorites.CopyToFavorites(list, new HpdbSelection(alpha)); // merge off: a second copy
        Assert.Equal(2, list.ConventionalSystems.Count());
    }

    [Fact]
    public void Copy_into_an_existing_list_keeps_its_content_and_validates()
    {
        var text = File.ReadAllText(HpdFileTests.Fixture("sample_favorites.hpd"), HpdFile.FileEncoding);
        var list = FavoritesList.Parse(text);
        var c = HpdbFixture.Open();
        HpdbFavorites.CopyToFavorites(list, c.SystemsInState(2).Select(s => new HpdbSelection(s)));

        Assert.StartsWith(text, list.ToString()); // original lines untouched, copies appended
        Assert.Equal(new[] { "Sample County", "Sample P25", "Gamma County", "Gamma Metro" }, list.Systems.Select(s => s.Name));
        AssertValidAndRoundTrips(list);
    }

    [Fact]
    public void Item_from_another_system_is_rejected()
    {
        var c = HpdbFixture.Open();
        var alpha = HpdbFixture.System(c, 1, "Alpha County");
        var police = HpdbFixture.System(c, 1, "Testland State Police");
        Assert.Throws<ArgumentException>(() =>
            HpdbFavorites.CopyToFavorites(FavoritesList.CreateNew(), new HpdbSelection(alpha, police.Departments.Take(1).ToList<HpdNode>())));
        var channel = alpha.Departments.First().Children.OfType<HpdNode>().First();
        Assert.Throws<ArgumentException>(() =>
            HpdbFavorites.CopyToFavorites(FavoritesList.CreateNew(), new HpdbSelection(alpha, new[] { channel })));
    }

    [Fact]
    public void Copied_list_survives_save_and_load()
    {
        var c = HpdbFixture.Open();
        var list = FavoritesList.CreateNew();
        HpdbFavorites.CopyToFavorites(list, c.SystemsInState(1).Concat(c.SystemsInState(2)).Select(s => new HpdbSelection(s)));
        var path = Path.Combine(Path.GetTempPath(), $"hpdb_copy_{Guid.NewGuid():N}.hpd");
        try
        {
            list.Save(path);
            var back = FavoritesList.Load(path);
            Assert.Equal(list.ToString(), back.ToString());
            Assert.Equal(5, back.Systems.Count());
            AssertNoHpdbIds(back);
            AssertValidAndRoundTrips(back);
        }
        finally { File.Delete(path); }
    }
}
