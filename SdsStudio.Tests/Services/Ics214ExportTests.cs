using SdsStudio.Core.Import;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Documents;

namespace SdsStudio.Tests.Services;

/// <summary>The activity-log side of the ICS 214 export, and the optional LibreOffice PDF step.</summary>
public class Ics214ExportTests
{
    [Fact]
    public async Task Reads_every_matching_hit_oldest_first_and_maps_its_fields()
    {
        using var db = new TempDb();
        var day = H.Monday.AddHours(14);
        await db.Store.InsertManyAsync(new[]
        {
            H.Make(day.AddMinutes(5), 30) with { Transcript = "Unit 14 on scene" },
            H.Make(day, 42, system: "Sample County", dept: "Fire", channel: "Fire Dispatch", tgid: "", freq: "0154.4150MHz"),
            H.Make(day.AddDays(1), 10),                                       // outside the range
            H.Make(day.AddMinutes(9), 10, system: "Other System"),            // only left out by a system filter
        });

        var all = await Ics214Export.LoadHitsAsync(db.Store, new HitQuery { From = H.Monday, To = H.Monday.AddDays(1) });
        Assert.Equal(3, all.Count);
        Assert.True(all.Select(h => h.Start).SequenceEqual(all.Select(h => h.Start).Order()));

        var filtered = await Ics214Export.LoadHitsAsync(db.Store, new HitQuery { From = H.Monday, To = H.Monday.AddDays(1), System = "Sample P25" });
        var hit = Ics214Export.ToIcs214Hit(Assert.Single(filtered));
        Assert.Equal(new Ics214Hit(day.AddMinutes(5), TimeSpan.FromSeconds(30), "Sample P25", "Law", "Sheriff Dispatch", "851.0125MHz", "1001", "Unit 14 on scene"), hit);

        var rows = await Ics214Export.BuildEntriesAsync(db.Store, new HitQuery { From = H.Monday, To = H.Monday.AddDays(1), Text = "fire" }, new Ics214Options());
        Assert.Equal("Sample County Fire Dispatch — 154.4150 — 0:42", Assert.Single(rows).Activity);
    }

    [Fact]
    public async Task Reads_past_one_page_of_results()
    {
        using var db = new TempDb();
        var n = Ics214Export.ReadPageSize + 7;
        await db.Store.InsertManyAsync(Enumerable.Range(0, n).Select(i => H.Make(H.Monday.AddSeconds(i * 10), 2)));
        var all = await Ics214Export.LoadHitsAsync(db.Store, new HitQuery { From = H.Monday, To = H.Monday.AddDays(1) });
        Assert.Equal(n, all.Count);
        Assert.Equal(H.Monday, all[0].Start);
    }

    [Fact]
    public async Task Pdf_is_made_when_LibreOffice_is_installed_and_explains_itself_when_not()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sds-ics214-pdf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var pdf = Path.Combine(dir, "log.pdf");
            var html = Ics214.ExportHtml(new Ics214Header { IncidentName = "Test" },
                Ics214.BuildEntries(new[] { new Ics214Hit(H.Monday, TimeSpan.FromSeconds(5), "S", "D", "C", "155.0000", "") }));
            // A first LibreOffice run creates its profile; allow it plenty of time.
            var result = await LibreOfficePdf.ConvertHtmlTextAsync(html, pdf, TimeSpan.FromMinutes(3));
            if (!LibreOfficePdf.IsAvailable)
            {
                Assert.False(result.Ok);
                Assert.Contains("LibreOffice is not installed", result.Error);
                return;
            }
            Assert.True(result.Ok, result.Error);
            var head = new byte[5];
            await using (var f = File.OpenRead(pdf)) await f.ReadExactlyAsync(head);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(head));
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }
}
