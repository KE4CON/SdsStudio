using SdsStudio.Core.Hpd;
using SdsStudio.Tests.Core;

namespace SdsStudio.Tests.Services;

/// <summary><c>sds export-ics214</c> and <c>sds db-changes</c> end to end (exit code and files; the console text is not captured).</summary>
public class ReportsCliTests
{
    [Fact]
    public async Task Export_ics214_writes_html_and_csv_for_the_date_range()
    {
        using var db = new TempDb();
        await db.Store.InsertManyAsync(new[] { H.Make(H.Monday.AddHours(9), 30), H.Make(H.Monday.AddDays(3), 30, channel: "Other Day") });
        var html = Path.Combine(db.Folder, "out.html");
        var csv = Path.Combine(db.Folder, "out.csv");

        Assert.Equal(0, await Cli.RunAsync(new[] { "export-ics214", "--db", db.Path_, "--from", "2026-10-12", "--to", "2026-10-12",
            "--incident", "Fox River Flood", "--position", "Net Control", "--no-transcripts", html }));
        var text = await File.ReadAllTextAsync(html);
        Assert.Contains("Fox River Flood", text);
        Assert.Contains("Net Control", text);
        Assert.Contains("Sheriff Dispatch — TGID 1001 — 0:30", text);
        Assert.DoesNotContain("Other Day", text);
        Assert.Contains("Date From: 10/12/2026", text);
        Assert.Contains("Time To: 23:59", text);

        Assert.Equal(0, await Cli.RunAsync(new[] { "export-ics214", "--db", db.Path_, "--from", "2026-10-12", "--to", "2026-10-16", "--collapse", "5", csv }));
        var lines = (await File.ReadAllTextAsync(csv)).Split("\r\n");
        Assert.Contains("10/12/2026 09:00,Sample P25 Sheriff Dispatch — TGID 1001 — 0:30", lines); // several days: the date is shown
        Assert.Contains(lines, l => l.Contains("Other Day"));
    }

    [Fact]
    public async Task Export_ics214_rejects_bad_arguments()
    {
        using var db = new TempDb();
        var out_ = Path.Combine(db.Folder, "x.html");
        Assert.Equal(2, await Cli.RunAsync(new[] { "export-ics214", "--db", db.Path_, "--from", "yesterday", out_ }));
        Assert.Equal(2, await Cli.RunAsync(new[] { "export-ics214", "--db", db.Path_, "out.txt" }));
        Assert.Equal(2, await Cli.RunAsync(new[] { "export-ics214", "--db", db.Path_, "--from", "2026-10-12", "--to", "2026-10-11", out_ }));
        Assert.False(File.Exists(out_));
    }

    [Fact]
    public async Task Db_changes_runs_on_a_card_and_only_reads()
    {
        using var hpdb = new SyntheticHpdb();
        var root = Path.Combine(Path.GetTempPath(), "sds-dbchanges-card-" + Guid.NewGuid().ToString("N"));
        try
        {
            var data = Path.Combine(root, "BCDx36HP");
            Directory.CreateDirectory(Path.Combine(data, "HPDB"));
            foreach (var f in Directory.GetFiles(hpdb.Folder)) File.Copy(f, Path.Combine(data, "HPDB", Path.GetFileName(f)));
            Directory.CreateDirectory(Path.Combine(data, "favorites_lists"));
            var list = Path.Combine(data, "favorites_lists", "f_000001.hpd");
            File.WriteAllText(list, HpdbChangesTests.FavoritesText(), HpdFile.FileEncoding);

            Assert.Equal(0, await Cli.RunAsync(new[] { "db-changes", root, "f_000001.hpd" }));
            Assert.Equal(0, await Cli.RunAsync(new[] { "db-changes", root, list, "--state", "SS", "--all-sites" }));
            Assert.Equal(HpdbChangesTests.FavoritesText(), File.ReadAllText(list, HpdFile.FileEncoding));
            Assert.Equal(2, await Cli.RunAsync(new[] { "db-changes", root, "f_999999.hpd" }));
            Assert.Equal(2, await Cli.RunAsync(new[] { "db-changes", root, "f_000001.hpd", "--state", "Nowhere" }));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task A_damaged_zip_table_is_a_plain_error_not_a_crash()
    {
        var root = Directory.CreateTempSubdirectory("sds_badzip_").FullName;
        try
        {
            var card = SdsStudio.Core.SdCard.CreateEmpty(root);
            Directory.CreateDirectory(card.HpdbFolder);
            foreach (var f in Directory.GetFiles(HpdbFixture.Folder)) File.Copy(f, Path.Combine(card.HpdbFolder, Path.GetFileName(f)));
            Directory.CreateDirectory(card.FirmwareFolder);
            await File.WriteAllTextAsync(Path.Combine(card.FirmwareFolder, "ZipTable_V1_00_00.dat"), "not a zip table");
            // Before 2026-10-20 the InvalidDataException escaped as an unhandled crash.
            Assert.Equal(2, await Cli.RunAsync(new[] { "trip", root, "--stops", "60098,53703" }));
            Assert.Equal(2, await Cli.RunAsync(new[] { "db", root, "--zip", "60098" }));
        }
        finally { Directory.Delete(root, true); }
    }
}
