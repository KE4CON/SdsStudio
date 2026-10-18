using SdsStudio.Core;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Hpdb;

namespace SdsStudio.Tests.Core;

/// <summary>
/// Fixtures/Hpdb holds a SYNTHETIC HomePatrol database (invented states "Testland"/"Samplestate",
/// counties, systems and ids) built line by line from the SDS File Specification v2.00 column
/// layouts. It contains no Uniden/RadioReference data — CLAUDE.md forbids redistributing the HPDB.
/// </summary>
internal static class HpdbFixture
{
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Hpdb");
    public static HpdbCatalog Open() => HpdbCatalog.Load(Folder);
    public static string ReadText(string name) => File.ReadAllText(Path.Combine(Folder, name), HpdFile.FileEncoding);

    public const int Testland = 1, Samplestate = 2;
    public const int AlphaCounty = 101, BetaCounty = 102, GammaCounty = 201;

    public static HpdbSystem System(HpdbCatalog c, int state, string name) =>
        c.SystemsInState(state).Single(s => s.Name == name);
}

public class HpdbCatalogTests
{
    [Fact]
    public void Reads_states_counties_and_date()
    {
        var c = HpdbFixture.Open();
        Assert.Equal(new[] { 1, 2 }, c.StateIds);
        var tl = c.GetState(HpdbFixture.Testland)!;
        Assert.Equal("Testland", tl.Name);
        Assert.Equal("TL", tl.ShortName);
        Assert.Equal(1, tl.CountryId);
        Assert.Equal(3, c.Counties.Count);
        Assert.Equal(new[] { "Alpha County", "Beta County" }, c.CountiesIn(HpdbFixture.Testland).Select(x => x.Name));
        Assert.Equal(HpdbFixture.Samplestate, c.GetCounty(HpdbFixture.GammaCounty)!.StateId);
        Assert.Equal("10/01/2026 12:34:56", c.DateModifiedText);
        Assert.Equal(new DateTime(2026, 10, 1, 12, 34, 56), c.DateModified);
        Assert.Equal(new[] { "LM", "LM_Frequency" }, c.LocateMeRecords.Select(r => r.Keyword));
    }

    [Fact]
    public void FindState_matches_name_or_short_name_case_insensitively()
    {
        var c = HpdbFixture.Open();
        Assert.Equal(2, c.FindState("ss")!.Id);
        Assert.Equal(1, c.FindState(" testland ")!.Id);
        Assert.Null(c.FindState("Nowhere"));
    }

    [Fact]
    public void Config_round_trips_losslessly()
    {
        var c = HpdbFixture.Open();
        Assert.Equal(HpdbFixture.ReadText(HpdbCatalog.ConfigFileName), c.Config.ToString());
    }

    [Fact]
    public void State_files_load_lazily_and_are_cached()
    {
        var c = HpdbFixture.Open();
        Assert.False(c.IsLoaded(1));
        Assert.False(c.IsLoaded(2));
        var first = c.LoadState(1);
        Assert.True(c.IsLoaded(1));
        Assert.False(c.IsLoaded(2));
        Assert.Same(first, c.LoadState(1));
        c.Unload(1);
        Assert.False(c.IsLoaded(1));
        Assert.NotSame(first, c.LoadState(1));
    }

    [Fact]
    public async Task Async_loads_work()
    {
        var c = await HpdbCatalog.LoadAsync(HpdbFixture.Folder);
        var s = await c.LoadStateAsync(2);
        Assert.Equal(2, s!.Systems.Count);
    }

    [Fact]
    public void Missing_state_file_is_null_and_missing_config_throws()
    {
        var c = HpdbFixture.Open();
        Assert.Null(c.LoadState(99));
        Assert.Empty(c.SystemsInState(99));
        var empty = Directory.CreateTempSubdirectory("hpdb_none_").FullName;
        try
        {
            Assert.False(HpdbCatalog.Exists(empty));
            Assert.Throws<FileNotFoundException>(() => HpdbCatalog.Load(empty));
        }
        finally { Directory.Delete(empty, true); }
    }

    [Fact]
    public void State_file_name_is_state_id_zero_padded()
    {
        Assert.Equal("s_000001.hpd", HpdbCatalog.StateFileName(1));
        Assert.Equal("s_000181.hpd", HpdbCatalog.StateFileName(181));
        Assert.Equal("s_000017.avd", HpdbCatalog.AvoidFileName(17));
    }

    [Fact]
    public void County_keyword_spelling_from_spec_format_line_is_also_accepted()
    {
        var dir = Directory.CreateTempSubdirectory("hpdb_cfg_").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "hpdb.cfg"),
                "TargetModel\tBCDx36HP\r\nDateModified\tnot a date\r\nStateInfo\tStateId=5\tCountryId=1\tFive\tFV\r\n" +
                "County\tCountyId=9\tStateId=5\tNine County\r\nCountyInfo\tCountyId=10\tStateId=5\tTen County\r\n");
            var c = HpdbCatalog.Load(dir);
            Assert.Equal(new[] { 9, 10 }, c.Counties.Select(x => x.Id));
            Assert.Null(c.DateModified);
            Assert.Equal("not a date", c.DateModifiedText);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void State_file_parses_systems_ids_and_areas()
    {
        var file = HpdbFixture.Open().LoadState(1)!;
        Assert.Equal("BCDx36HP", file.TargetModel);
        Assert.Equal(new[] { "Alpha County", "Testland State Police", "Testland Regional P25" }, file.Systems.Select(s => s.Name));

        var alpha = file.Systems[0];
        Assert.False(alpha.IsTrunked);
        Assert.Equal(new HpdbId(HpdbId.County, 101), alpha.Id);
        Assert.Equal(new HpdbId(HpdbId.State, 1), alpha.ParentId);
        Assert.Equal(new[] { 1 }, alpha.StateIds);
        Assert.Equal(new[] { 101 }, alpha.CountyIds);
        Assert.Equal(3, alpha.Departments.Count());

        var p25 = file.Systems[2];
        Assert.True(p25.IsTrunked);
        Assert.Equal("P25Standard", p25.SystemType);
        Assert.Equal(new[] { 101, 102 }, p25.CountyIds);
        Assert.Equal(new[] { "North Site", "South Site" }, p25.Sites.Select(s => s.Name));
        Assert.Equal(new[] { "Regional Law", "Regional Fire" }, p25.Departments.Select(d => d.Name));
        Assert.Equal(4, p25.Items.Count());
        Assert.Equal(2, p25.Sites.First().Frequencies.Count());

        var police = file.Systems[1];
        Assert.True(police.IsStatewide(1));
        Assert.False(alpha.IsStatewide(1));
    }

    [Theory]
    [InlineData("s_000001.hpd", 1)]
    [InlineData("s_000002.hpd", 2)]
    public void State_file_round_trips_byte_for_byte(string name, int id)
    {
        var bytes = File.ReadAllBytes(Path.Combine(HpdbFixture.Folder, name));
        var file = HpdbFixture.Open().LoadState(id)!;
        Assert.Equal(bytes, HpdFile.FileEncoding.GetBytes(file.ToString()));
        Assert.Equal(bytes, HpdFile.FileEncoding.GetBytes(file.File.ToString()));
    }

    [Fact]
    public void Avoid_file_is_parsed_into_levels()
    {
        var c = HpdbFixture.Open();
        var avoids = c.LoadAvoids(1);
        Assert.Equal(new[] { HpdbAvoidLevel.System, HpdbAvoidLevel.Site, HpdbAvoidLevel.Department, HpdbAvoidLevel.Channel },
            avoids.Entries.Select(e => e.Level));

        var police = HpdbFixture.System(c, 1, "Testland State Police");
        var alpha = HpdbFixture.System(c, 1, "Alpha County");
        var p25 = HpdbFixture.System(c, 1, "Testland Regional P25");
        Assert.True(avoids.IsAvoided(police));
        Assert.True(avoids.IsAvoided(police, police.Departments.First()));
        Assert.False(avoids.IsAvoided(alpha));
        Assert.True(avoids.IsAvoided(alpha, alpha.Departments.Single(d => d.Name == "Alpha Unlocated")));
        Assert.False(avoids.IsAvoided(alpha, alpha.Departments.Single(d => d.Name == "Alpha Fire"))); // only a channel in it is avoided
        Assert.True(avoids.IsAvoided(p25, p25.Sites.Single(s => s.Name == "South Site")));
        Assert.False(avoids.IsAvoided(p25, p25.Sites.Single(s => s.Name == "North Site")));

        Assert.Empty(c.LoadAvoids(2).Entries); // no .avd file for state 2
    }

    [Fact]
    public void SdCard_opens_its_hpdb()
    {
        var root = Directory.CreateTempSubdirectory("hpdb_card_").FullName;
        try
        {
            var card = SdCard.CreateEmpty(root);
            Assert.False(card.HasHpdb);
            Directory.CreateDirectory(card.HpdbFolder);
            foreach (var f in Directory.GetFiles(HpdbFixture.Folder))
                File.Copy(f, Path.Combine(card.HpdbFolder, Path.GetFileName(f)));
            Assert.True(card.HasHpdb);
            var catalog = SdCard.Open(root).OpenHpdb();
            Assert.Equal(2, catalog.States.Count);
            Assert.Equal(3, catalog.SystemsInState(1).Count);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("CountyId=5", "CountyId", 5)]
    [InlineData("TFreqId=0", "TFreqId", 0)]
    [InlineData("Tid=123456", "Tid", 123456)]
    public void HpdbId_parses(string text, string kind, int value)
    {
        Assert.True(HpdbId.TryParse(text, out var id));
        Assert.Equal(new HpdbId(kind, value), id);
        Assert.Equal(text, id.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("5")]
    [InlineData("CountyId=")]
    [InlineData("County=5")]
    [InlineData("CountyId=-5")]
    [InlineData("CountyId=x")]
    public void HpdbId_rejects_non_ids(string text) => Assert.False(HpdbId.TryParse(text, out _));

    [Fact]
    public void HpdbId_ValueOf_accepts_bare_numbers_and_checks_kind()
    {
        Assert.Equal(7, HpdbId.ValueOf("StateId=7", HpdbId.State));
        Assert.Equal(7, HpdbId.ValueOf("7", HpdbId.State));
        Assert.Null(HpdbId.ValueOf("CountyId=7", HpdbId.State));
        Assert.Null(HpdbId.ValueOf("", HpdbId.State));
    }
}

public class HpdStreamReaderTests
{
    [Theory]
    [InlineData("A\tb\r\nC\t\t\r\n")]      // CRLF, trailing empty fields
    [InlineData("A\tb\nC")]                 // LF, no final newline
    [InlineData("")]                        // empty file
    [InlineData("A\r\n\r\nB\r\n")]          // blank line in the middle
    [InlineData("A\r\nB\nC\r\n")]           // bare LF inside a CRLF file
    [InlineData("A\nB\r\nC\n")]             // CR inside an LF file
    [InlineData("A\r\n\r\n")]               // trailing blank line
    [InlineData("\r\n")]                    // just a newline
    [InlineData("no newline at all")]
    public void Round_trips_exactly(string text) =>
        Assert.Equal(text, HpdStreamReader.Read(new StringReader(text)).ToString());

    [Theory]
    [InlineData("A\tb\r\nC\t\t\r\n")]
    [InlineData("A\tb\nC")]
    [InlineData("A\r\n\r\nB\r\n")]
    public void Agrees_with_HpdFile_Parse_on_well_formed_files(string text)
    {
        var a = HpdStreamReader.Read(new StringReader(text));
        var b = HpdFile.Parse(text);
        Assert.Equal(b.Records.Select(r => r.ToLine()), a.Records.Select(r => r.ToLine()));
        Assert.Equal(b.NewLine, a.NewLine);
        Assert.Equal(b.EndsWithNewLine, a.EndsWithNewLine);
    }

    [Fact]
    public void Lines_spanning_buffer_boundaries_survive()
    {
        var longField = new string('x', 70_000); // longer than the 64 KiB read buffer
        var text = $"A\t{longField}\r\nB\tshort\r\nC\t{longField}y\r\n";
        var f = HpdStreamReader.Read(new StringReader(text));
        Assert.Equal(3, f.Records.Count);
        Assert.Equal(longField, f.Records[0].Get(0));
        Assert.Equal(text, f.ToString());
    }

    [Fact]
    public void Honors_cancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => HpdStreamReader.Read(new StringReader("A\r\n"), cts.Token));
    }
}
