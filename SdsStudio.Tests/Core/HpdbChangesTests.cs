using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Hpdb;

namespace SdsStudio.Tests.Core;

/// <summary>
/// A synthetic HomePatrol database in a temp folder, shaped like a real card (2026-10-18): StateId 0
/// "_MultipleStates" with s_000000.hpd holding a two-state system marked statewide by
/// "[AreaCounty] CountyId=0", and the same county name ("Alpha County") in two states. All names and
/// frequencies are invented — no Uniden data.
/// </summary>
internal sealed class SyntheticHpdb : IDisposable
{
    public SyntheticHpdb()
    {
        Directory.CreateDirectory(Folder);
        Write(HpdbCatalog.ConfigFileName,
            "DateModified\t10/04/2026 08:00:00",
            "StateInfo\tStateId=0\tCountryId=0\t_MultipleStates\t",
            "StateInfo\tStateId=1\tCountryId=1\tTestland\tTL",
            "StateInfo\tStateId=2\tCountryId=1\tSamplestate\tSS",
            "CountyInfo\tCountyId=101\tStateId=1\tAlpha County",
            "CountyInfo\tCountyId=201\tStateId=2\tAlpha County");
        Write("s_000001.hpd",
            "Conventional\tCountyId=101\tStateId=1\tAlpha County\tOff\t\tConventional\t\t\t\t\t\t\t",
            "AreaState\tCountyId=101\tStateId=1",
            "AreaCounty\tCountyId=101\tCountyId=101",
            Group(1, 101, "Fire"),
            Freq(1, 1, "Fire Dispatch (Main)", 154415000, "TONE=C100.0", 3),
            Freq(2, 1, "Fire Tac", 154280000, "", 8),
            Freq(3, 1, "Fireground", 154430000, "TONE=C100.0", 8),
            Group(2, 101, "Public Works - Roads"),
            Freq(4, 2, "Roads 1", 155070000, "", 14),
            Freq(5, 2, "Roads 2", 155100000, "", 14),
            Group(3, 101, "Hospitals"),
            Freq(6, 3, "Patient Reports (Hosp A)", 155340000, "TONE=C100.0", 12),
            Freq(7, 3, "Patient Reports (Hosp B)", 155340000, "TONE=C151.4", 12));
        Write("s_000002.hpd",
            "Conventional\tCountyId=201\tStateId=2\tAlpha County\tOff\t\tConventional\t\t\t\t\t\t\t",
            "AreaState\tCountyId=201\tStateId=2",
            "AreaCounty\tCountyId=201\tCountyId=201",
            Group(50, 201, "Sheriff"),
            Freq(50, 50, "Sheriff Dispatch", 460000000, "", 2),
            "Conventional\tAgencyId=60\tStateId=2\tSamplestate Police\tOff\t\tConventional\t\t\t\t\t\t\t",
            "AreaState\tAgencyId=60\tStateId=2",
            Group(60, 60, "Troop A"),
            Freq(60, 60, "Troop A Dispatch", 460500000, "", 2));
        Write("s_000000.hpd",
            "Trunk\tTrunkId=9001\tStateId=0\tTwo-State Network\tOff\t\tP25Standard\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tNEXEDGE",
            "AreaState\tTrunkId=9001\tStateId=1",
            "AreaState\tTrunkId=9001\tStateId=2",
            "AreaCounty\tTrunkId=9001\tCountyId=0",
            Site(9101, "North Simulcast", "40.000000", "-90.000000", "20.0"),
            "BandPlan_P25\tSiteId=9101\t0\t0",
            TFreq(9101, 851012500), TFreq(9101, 851512500), TFreq(9101, 852000000),
            Site(9102, "East Site", "40.100000", "-89.900000", "15.0"),
            TFreq(9102, 853250000),
            Site(9103, "Far Site", "45.000000", "-80.000000", "15.0"),
            TFreq(9103, 854000000),
            Site(9104, "West Site (renamed)", "39.900000", "-90.300000", "10.0"),
            TFreq(9104, 853000000), TFreq(9104, 853500000),
            "T-Group\tTGroupId=9201\tTrunkId=9001\tLaw\tOff\t40.000000\t-90.000000\t30.0\tCircle\tOff",
            Tg(1, 9201, "Sheriff Dispatch", "1001", 2),
            Tg(2, 9201, "Sheriff Tac 2", "1002", 7),
            Tg(3, 9201, "Sheriff Car-to-Car", "1003", 7),
            "T-Group\tTGroupId=9202\tTrunkId=9001\tFire\tOff\t40.000000\t-90.000000\t30.0\tCircle\tOff",
            Tg(4, 9202, "Fire Ops", "2001", 8),
            Tg(5, 9202, "Fire Tac", "2002", 8));
    }

    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "sds-dbchanges-" + Guid.NewGuid().ToString("N"));

    public HpdbCatalog Open() => HpdbCatalog.Load(Folder);

    private void Write(string name, params string[] lines) =>
        File.WriteAllText(Path.Combine(Folder, name),
            string.Join("\r\n", new[] { "TargetModel\tBCDx36HP", "FormatVersion\t1.00" }.Concat(lines)) + "\r\n", HpdFile.FileEncoding);

    private static string Group(int id, int county, string name) =>
        $"C-Group\tCGroupId={id}\tCountyId={county}\t{name}\tOff\t40.000000\t-90.000000\t10.0\tCircle\tOff\tGlobal";
    private static string Freq(int id, int group, string name, long hz, string tone, int svc) =>
        $"C-Freq\tCFreqId={id}\tCGroupId={group}\t{name}\tOff\t{hz}\tNFM\t{tone}\t{svc}\tOff\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff";
    private static string Site(int id, string name, string lat, string lon, string range) =>
        $"Site\tSiteId={id}\tTrunkId=9001\t{name}\tOff\t{lat}\t{lon}\t{range}\tAUTO\tStandard\tWide\tCircle\tOff\t400\tManual\t8\tOff\tSrch\tGlobal";
    private static string TFreq(int site, long hz) => $"T-Freq\tTFreqId=0\tSiteId={site}\t\tOff\t{hz}\t0\tSrch";
    private static string Tg(int id, int group, string name, string tgid, int svc) =>
        $"TGID\tTid={id}\tTGroupId={group}\t{name}\tOff\t{tgid}\tALL\t{svc}\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff\tAny";

    public void Dispose()
    {
        try { Directory.Delete(Folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

public sealed class HpdbChangesTests : IDisposable
{
    private readonly SyntheticHpdb _db = new();

    public void Dispose() => _db.Dispose();

    // A favorites list made from the database some time ago (no HPDB ids, as copies and Sentinel lists have).
    internal static string FavoritesText(string trunkMyId = "", string trunkName = "Two-State Network") => string.Join("\r\n", new[]
    {
        "TargetModel\tBCDx36HP",
        "FormatVersion\t1.00",
        "Conventional\t\t\tAlpha County\tOff\t\tConventional\tOff\tOff\t0\tOff\tOff\t400\tManual\t8",
        "C-Group\t\t\tFire\tOff\t40.000000\t-90.000000\t10.0\tCircle\tOff\tGlobal",
        Freq("Fire Dispatch", 154415000, "TONE=C100.0", 3),
        Freq("Fire Tac", 154280000, "", 8),
        Freq("Old Fire Channel", 153000000, "", 8),
        "C-Group\t\t\tRoads\tOff\t40.000000\t-90.000000\t10.0\tCircle\tOff\tGlobal",
        Freq("Roads 1", 155070000, "", 14),
        Freq("Roads 2", 155100000, "", 14),
        "C-Group\t\t\tHospitals\tOff\t40.000000\t-90.000000\t10.0\tCircle\tOff\tGlobal",
        Freq("Patient Reports", 155340000, "TONE=C151.4", 12),
        $"Trunk\t{trunkMyId}\t\t{trunkName}\tOff\t\tP25Standard\tOff\tOff\tAuto\tIgnore\tSrch\tOff\tOff\t0\tOff\tOff\tIgnore\tOn\tOff\tOn\t",
        "Site\t\t\tNorth Simulcast\tOff\t40.000000\t-90.000000\t20.0\tAUTO\tStandard\tWide\tCircle\tOff\t400\tManual\t8\tOff\tSrch\tGlobal",
        "T-Freq\tTFreqId=0\t\t\tOff\t851012500\t0\tSrch",
        "T-Freq\tTFreqId=0\t\t\tOff\t851512500\t0\tSrch",
        "T-Freq\tTFreqId=0\t\t\tOff\t851999000\t0\tSrch",
        "Site\t\t\tWest Site\tOff\t0.000000\t0.000000\t0.0\tAUTO\tStandard\tWide\tCircle\tOff\t400\tManual\t8\tOff\tSrch\tGlobal",
        "T-Freq\tTFreqId=0\t\t\tOff\t853000000\t0\tSrch",
        "T-Freq\tTFreqId=0\t\t\tOff\t853500000\t0\tSrch",
        "Site\t\t\tOld Site\tOff\t0.000000\t0.000000\t0.0\tAUTO\tStandard\tWide\tCircle\tOff\t400\tManual\t8\tOff\tSrch\tGlobal",
        "T-Freq\tTFreqId=0\t\t\tOff\t859000000\t0\tSrch",
        "T-Group\t\t\tLaw\tOff\t40.000000\t-90.000000\t30.0\tCircle\tOff",
        Tg("Sheriff Dispatch", "1001", 2),
        Tg("Sheriff Tac", "1002", 7),
        Tg("Old Talkgroup", "1004", 7),
        Tg("Fire Tac", "2002", 8),
        "T-Group\t\t\tFire\tOff\t40.000000\t-90.000000\t30.0\tCircle\tOff",
        Tg("Fire Ops", "2001", 3),
        "T-Group\t\t\tRetired Dept\tOff\t40.000000\t-90.000000\t30.0\tCircle\tOff",
        Tg("Gone TG", "3001", 7),
        "Conventional\t\t\tMy Own Stuff\tOff\t\tConventional\tOff\tOff\t0\tOff\tOff\t400\tManual\t8",
        "C-Group\t\t\tSimplex\tOff\t0.000000\t0.000000\t0.0\tCircle\tOff\tGlobal",
        Freq("Calling", 146520000, "", 13),
        "",
    });

    private static string Freq(string name, long hz, string tone, int svc) =>
        $"C-Freq\t\t\t{name}\tOff\t{hz}\tNFM\t{tone}\t{svc}\tOff\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff";
    private static string Tg(string name, string tgid, int svc) =>
        $"TGID\t\t\t{name}\tOff\t{tgid}\tALL\t{svc}\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff\tAny";

    private DbChangeReport Check(FavoritesList list, DbChangeOptions? o = null) => new HpdbChanges(_db.Open()).Check(list, o);

    private static DbChange One(DbChangeReport r, DbChangeKind kind, string item) =>
        Assert.Single(r.AllChanges, c => c.Kind == kind && c.Item == item);

    // ---------------------------------------------------------------- systems

    [Fact]
    public void Multi_state_system_is_found_in_s_000000_and_described_as_statewide()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()));
        var trunk = r.Systems.Single(s => s.Name == "Two-State Network");
        Assert.NotNull(trunk.Match);
        Assert.Equal(HpdbCatalog.MultipleStatesId, trunk.Match!.StateFileId);
        Assert.Contains("s_000000.hpd", trunk.MatchNote);
        Assert.Contains("TL, SS", trunk.MatchNote);
        Assert.Contains("statewide", trunk.MatchNote);
        Assert.Equal("10/04/2026 08:00:00", r.DatabaseDate);
    }

    [Fact]
    public void Same_named_systems_in_two_states_are_told_apart_by_content()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()));
        var county = r.Systems.Single(s => s.Name == "Alpha County");
        Assert.Equal(1, county.Match!.StateFileId);
        Assert.Contains("s_000001.hpd (TL), Alpha County", county.MatchNote);
        Assert.DoesNotContain("closest match", county.MatchNote); // content made it a clear winner
    }

    [Fact]
    public void A_tie_goes_to_the_state_the_other_systems_were_found_in()
    {
        var list = FavoritesList.Parse(string.Join("\r\n",
            "TargetModel\tBCDx36HP", "FormatVersion\t1.00",
            "Conventional\t\t\tSamplestate Police\tOff\t\tConventional\tOff\tOff\t0\tOff\tOff\t400\tManual\t8",
            "Conventional\t\t\tAlpha County\tOff\t\tConventional\tOff\tOff\t0\tOff\tOff\t400\tManual\t8",
            "C-Group\t\t\tMine\tOff\t0.000000\t0.000000\t0.0\tCircle\tOff\tGlobal",
            Freq("Nothing in common", 162550000, "", 13), ""));
        var county = Check(list).Systems.Single(s => s.Name == "Alpha County");
        Assert.Equal(2, county.Match!.StateFileId);
        Assert.Contains("2 database systems have this name, the closest match was used", county.MatchNote);
    }

    [Fact]
    public void State_filter_limits_the_candidates()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()), new DbChangeOptions { StateIds = new[] { 2 } });
        Assert.Equal(2, r.Systems.Single(s => s.Name == "Alpha County").Match!.StateFileId);
        Assert.NotNull(r.Systems.Single(s => s.Name == "Two-State Network").Match); // multi-state covers SS too
    }

    [Fact]
    public void A_system_not_in_the_database_is_one_note()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()));
        var own = r.Systems.Single(s => s.Name == "My Own Stuff");
        Assert.Null(own.Match);
        var c = Assert.Single(own.Changes);
        Assert.Equal(DbChangeKind.SystemNotFound, c.Kind);
        Assert.Equal(DbChangeCategory.Info, c.Category);
        Assert.False(c.CanApply);
    }

    [Fact]
    public void Hpdb_id_in_MyId_matches_even_after_a_system_rename()
    {
        var r = Check(FavoritesList.Parse(FavoritesText("TrunkId=9001", "Old Network Name")));
        var trunk = r.Systems.Single(s => s.Name == "Old Network Name");
        Assert.Equal("Two-State Network", trunk.Match!.Name);
        Assert.Contains("database id TrunkId=9001", trunk.MatchNote);
    }

    // ---------------------------------------------------------------- talkgroups and channels

    [Fact]
    public void Talkgroup_changes_are_flagged()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()));
        var renamed = One(r, DbChangeKind.ChannelRenamed, "Sheriff Tac (TGID 1002)");
        Assert.Equal("Sheriff Tac 2", renamed.NewValue);
        Assert.True(renamed.CanApply);
        Assert.Equal("Law", renamed.Department);

        Assert.False(One(r, DbChangeKind.ChannelGone, "Old Talkgroup (TGID 1004)").CanApply);
        Assert.Contains("now under the department \"Fire\"", One(r, DbChangeKind.ChannelMoved, "Fire Tac (TGID 2002)").Description);
        var added = One(r, DbChangeKind.ChannelNew, "Sheriff Car-to-Car (TGID 1003)");
        Assert.True(added.CanApply);
        Assert.Equal("Law", added.Department);
        // 2002 is in your Law department, so the database's Fire 2002 is not "new".
        Assert.DoesNotContain(r.AllChanges, c => c.Kind == DbChangeKind.ChannelNew && c.Item.Contains("2002"));
        var svc = One(r, DbChangeKind.ServiceTypeChanged, "Fire Ops (TGID 2001)");
        Assert.Equal(("3", "8"), (svc.OldValue, svc.NewValue));
        Assert.False(svc.CanApply);
    }

    [Fact]
    public void Conventional_changes_are_flagged_by_frequency()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()));
        Assert.Equal("Fire Dispatch (Main)", One(r, DbChangeKind.ChannelRenamed, "Fire Dispatch (154.4150 MHz)").NewValue);
        One(r, DbChangeKind.ChannelGone, "Old Fire Channel (153.0000 MHz)");
        One(r, DbChangeKind.ChannelNew, "Fireground (154.4300 MHz)");
        // Two database channels on 155.34: the one with the same tone is the match.
        Assert.Equal("Patient Reports (Hosp B)", One(r, DbChangeKind.ChannelRenamed, "Patient Reports (155.3400 MHz)").NewValue);
        Assert.DoesNotContain(r.AllChanges, c => c.Kind == DbChangeKind.ChannelRenamed && c.Item.StartsWith("Fire Tac ("));
    }

    [Fact]
    public void Departments_are_matched_by_name_then_content()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()));
        var dept = One(r, DbChangeKind.DepartmentRenamed, "Roads");
        Assert.Equal("Public Works - Roads", dept.NewValue);
        Assert.Contains("2 of its 2", dept.Description);
        var gone = One(r, DbChangeKind.DepartmentGone, "Retired Dept");
        Assert.Contains("None of its channels", gone.Description);
        // Channels in a renamed department are still compared (no "gone" for Roads 1/2).
        Assert.DoesNotContain(r.AllChanges, c => c.Item.StartsWith("Roads 1"));
    }

    // ---------------------------------------------------------------- sites

    [Fact]
    public void Site_changes_are_flagged()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()));
        Assert.Equal("West Site (renamed)", One(r, DbChangeKind.SiteRenamed, "West Site").NewValue);
        One(r, DbChangeKind.SiteRemoved, "Old Site");
        Assert.Contains("from your site \"North Simulcast\"", One(r, DbChangeKind.SiteAdded, "East Site").Description);
        Assert.DoesNotContain(r.AllChanges, c => c.Kind == DbChangeKind.SiteAdded && c.Item == "Far Site");
        var newFreq = One(r, DbChangeKind.SiteFrequencyNew, "852.0000 MHz");
        Assert.Equal("North Simulcast", newFreq.Department);
        One(r, DbChangeKind.SiteFrequencyGone, "851.9990 MHz");
    }

    [Fact]
    public void All_sites_option_lists_far_sites_too()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()), new DbChangeOptions { NewSitesNearbyOnly = false });
        One(r, DbChangeKind.SiteAdded, "Far Site");
        One(r, DbChangeKind.SiteAdded, "East Site");
    }

    [Fact]
    public void Counts_by_category()
    {
        var r = Check(FavoritesList.Parse(FavoritesText()));
        // Renamed: Fire Dispatch, Patient Reports, Roads (dept), Sheriff Tac, West Site.
        Assert.Equal(5, r.Renamed);
        // Gone: Old Fire Channel, Old Talkgroup, Retired Dept, Old Site, 851.999.
        Assert.Equal(5, r.Gone);
        // New: Fireground, Sheriff Car-to-Car, East Site, 852.0.
        Assert.Equal(4, r.New);
        Assert.Equal(1, r.Changed);
        Assert.Equal(2, r.Info); // Fire Tac moved, My Own Stuff not found
        Assert.Equal(9, r.Applicable);
        Assert.Contains("5 renamed, 5 gone, 4 new", r.Summary);
    }

    // ---------------------------------------------------------------- applying

    [Fact]
    public void Apply_runs_as_one_undoable_step_and_the_check_then_comes_back_clean()
    {
        var list = FavoritesList.Parse(FavoritesText());
        var original = list.ToString();
        var checker = new HpdbChanges(_db.Open());
        var report = checker.Check(list);
        var history = new EditHistory(list);

        var applied = history.Do(l => HpdbChanges.Apply(l, report.AllChanges), n => $"Apply {n} database changes");
        Assert.Equal(9, applied);
        Assert.True(history.CanUndo);

        var trunk = list.TrunkSystems.Single();
        var law = trunk.Groups.Single(g => g.Name == "Law");
        Assert.Contains(law.Talkgroups, t => t.Name == "Sheriff Tac 2");
        var added = Assert.Single(law.Talkgroups, t => t.Tgid == "1003");
        Assert.Equal("", added.MyId);      // database ids are blanked, as when copying from the Database tab
        Assert.Equal("", added.ParentId);
        Assert.Equal("Sheriff Car-to-Car", added.Name);
        // The new site sits before the first department, with its frequencies, ids blanked.
        var sites = trunk.Children.TakeWhile(c => c is not TalkgroupGroup).OfType<Site>().Select(s => s.Name).ToList();
        Assert.Contains("East Site", sites);
        var east = trunk.Sites.Single(s => s.Name == "East Site");
        Assert.Equal("", east.MyId);
        Assert.Equal("", Assert.Single(east.Frequencies).ParentId);
        Assert.Contains(trunk.Sites.Single(s => s.Name == "North Simulcast").Frequencies, f => f.FrequencyHz == 852000000);
        Assert.Contains(list.ConventionalSystems.First().Groups, g => g.Name == "Public Works - Roads");

        var again = checker.Check(list);
        Assert.Equal(0, again.Applicable);
        Assert.Equal(0, again.Renamed);
        Assert.Equal(0, again.New);

        Assert.True(history.Undo());
        Assert.Equal(original, list.ToString()); // byte-for-byte back
    }

    [Fact]
    public void Apply_skips_rows_from_another_list_and_rows_that_are_not_safe()
    {
        var list = FavoritesList.Parse(FavoritesText());
        var report = Check(list);
        var other = FavoritesList.Parse(FavoritesText());
        Assert.Equal(0, HpdbChanges.Apply(other, report.AllChanges));
        Assert.Equal(FavoritesText(), other.ToString());
        Assert.Equal(0, HpdbChanges.Apply(list, report.AllChanges.Where(c => !c.CanApply)));
    }

    [Fact]
    public void CopyItem_cleans_ids_and_leaves_the_database_untouched()
    {
        var catalog = _db.Open();
        var file = catalog.LoadState(0)!;
        var before = file.ToString();
        var site = file.Systems.Single().Sites.First();
        var copy = HpdbFavorites.CopyItem(site);
        Assert.Equal("", copy.MyId);
        Assert.Equal("", copy.ParentId);
        Assert.All(copy.Frequencies, f => Assert.Equal("TFreqId=0", f.MyId)); // spec: always TFreqId=0
        Assert.Equal("", Assert.Single(copy.RawChildren).Get(0));              // BandPlan_P25's SiteId blanked
        Assert.Equal(before, file.ToString());
    }
}
