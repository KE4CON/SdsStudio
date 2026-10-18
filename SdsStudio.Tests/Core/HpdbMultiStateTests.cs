using SdsStudio.Core.Geo;
using SdsStudio.Core;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Hpdb;

namespace SdsStudio.Tests.Core;

/// <summary>
/// Two layouts first seen on a real SDS200 card (2026-10-18) and absent from the spec:
/// StateId 0 "_MultipleStates" with its own s_000000.hpd holding every multi-state system, and
/// "[AreaCounty] CountyId=0" marking a system as statewide. The fixture is the synthetic Hpdb
/// fixture plus an invented s_000000.hpd — no Uniden data.
/// </summary>
public sealed class HpdbMultiStateTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "sds-hpdb-multi-" + Guid.NewGuid().ToString("N"));

    public HpdbMultiStateTests()
    {
        Directory.CreateDirectory(_folder);
        foreach (var f in Directory.GetFiles(HpdbFixture.Folder)) File.Copy(f, Path.Combine(_folder, Path.GetFileName(f)));
        var cfg = Path.Combine(_folder, HpdbCatalog.ConfigFileName);
        var text = File.ReadAllText(cfg, HpdFile.FileEncoding);
        // Real cards list StateId=0 first.
        text = text.Replace("StateInfo\tStateId=1", "StateInfo\tStateId=0\tCountryId=0\t_MultipleStates\t\r\nStateInfo\tStateId=1");
        File.WriteAllText(cfg, text, HpdFile.FileEncoding);
        File.WriteAllText(Path.Combine(_folder, "s_000000.hpd"), string.Join("\r\n", new[]
        {
            "TargetModel\tBCDx36HP",
            "FormatVersion\t1.00",
            // Statewide in both states (CountyId=0), with a site near the Alpha County fixture center.
            "Trunk\tTrunkId=9001\tStateId=0\tTwo-State Network\tOff\t\tP25Standard\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tNEXEDGE",
            "AreaState\tTrunkId=9001\tStateId=1",
            "AreaState\tTrunkId=9001\tStateId=2",
            "AreaCounty\tTrunkId=9001\tCountyId=0",
            "Site\tSiteId=9101\tTrunkId=9001\tAlpha Simulcast\tOff\t40.010000\t-90.010000\t20.0\tAUTO\tStandard\tWide\tCircle\t\t\t\t\t\t140\tGlobal\tFDMA",
            "T-Freq\tTFreqId=0\tSiteId=9101\t\tOff\t851737500\t1\tSrch",
            "T-Group\tTGroupId=9201\tTrunkId=9001\tState Patrol\tOff\t40.000000\t-90.000000\t200.0\tCircle\tOff",
            "TGID\tTid=1\tTGroupId=9201\tPatrol Dispatch\tOff\t1284\tALL\t7\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff\tAny",
            // Only in Samplestate: must never show up in a Testland search.
            "Trunk\tTrunkId=9002\tStateId=0\tSamplestate Border Net\tOff\t\tP25Standard\t\t\t\t\t\t\t\t\t\t\t\t\t\t\tNEXEDGE",
            "AreaState\tTrunkId=9002\tStateId=2",
            "AreaCounty\tTrunkId=9002\tCountyId=201",
            "Site\tSiteId=9102\tTrunkId=9002\tBorder Site\tOff\t40.010000\t-90.010000\t20.0\tAUTO\tStandard\tWide\tCircle\t\t\t\t\t\t\tGlobal\tFDMA",
            "",
        }), HpdFile.FileEncoding);
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private HpdbCatalog Open() => HpdbCatalog.Load(_folder);

    [Fact]
    public void Multiple_states_entry_is_not_offered_as_a_state()
    {
        var c = Open();
        Assert.Contains(c.States, s => s.Id == HpdbCatalog.MultipleStatesId);
        Assert.Equal(new[] { HpdbFixture.Testland, HpdbFixture.Samplestate }, c.SelectableStates.Select(s => s.Id));
    }

    [Fact]
    public void State_search_includes_multi_state_systems_that_list_the_state()
    {
        var names = Open().SystemsInState(HpdbFixture.Testland).Select(s => s.Name).ToList();
        Assert.Contains("Two-State Network", names);
        Assert.DoesNotContain("Samplestate Border Net", names);
        Assert.Contains("Testland Regional P25", names); // the state's own file is still searched
    }

    [Fact]
    public void County_zero_marks_a_system_statewide()
    {
        var c = Open();
        var net = c.SystemsInState(HpdbFixture.Testland).Single(s => s.Name == "Two-State Network");
        Assert.True(net.IsStatewide(HpdbFixture.Testland));
        Assert.True(net.IsStatewide(HpdbFixture.Samplestate));
        Assert.False(net.CoversCounty(HpdbFixture.AlphaCounty)); // explicit county match only

        var withStatewide = c.SystemsInCounty(HpdbFixture.AlphaCounty, includeStatewide: true).Select(s => s.Name);
        var without = c.SystemsInCounty(HpdbFixture.AlphaCounty, includeStatewide: false).Select(s => s.Name);
        Assert.Contains("Two-State Network", withStatewide);
        Assert.DoesNotContain("Two-State Network", without);
    }

    [Fact]
    public void County_search_finds_multi_state_system_naming_that_county()
    {
        var names = Open().SystemsInCounty(HpdbFixture.GammaCounty).Select(s => s.Name);
        Assert.Contains("Samplestate Border Net", names);
    }

    [Fact]
    public void Location_and_name_searches_include_the_multi_state_file_filtered_by_state()
    {
        var c = Open();
        var near = c.FindNear(new GeoPoint(40.0, -90.0), 5, new[] { HpdbFixture.Testland }).Select(m => m.System.Name).ToList();
        Assert.Contains("Two-State Network", near);
        Assert.DoesNotContain("Samplestate Border Net", near);

        var byName = c.SearchByName("simulcast", new[] { HpdbFixture.Testland }).Select(m => m.System.Name);
        Assert.Contains("Two-State Network", byName);
        Assert.Empty(c.SearchByName("border", new[] { HpdbFixture.Testland }));
        Assert.Single(c.SearchByName("border", new[] { HpdbFixture.Samplestate }));
    }
}
