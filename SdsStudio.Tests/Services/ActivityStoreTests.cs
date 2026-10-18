using SdsStudio.Services;
using SdsStudio.Services.Activity;

namespace SdsStudio.Tests.Services;

/// <summary>A SQLite file in a fresh temp folder, deleted afterwards.</summary>
public sealed class TempDb : IDisposable
{
    public TempDb()
    {
        Folder = Path.Combine(Path.GetTempPath(), "sdsstudio-tests", Guid.NewGuid().ToString("N"));
        Path_ = System.IO.Path.Combine(Folder, "sub", "activity.db");
        Store = new ActivityStore(Path_);
    }

    public string Folder { get; }
    public string Path_ { get; }
    public ActivityStore Store { get; }

    public void Dispose()
    {
        Store.Dispose();
        try { Directory.Delete(Folder, recursive: true); } catch (IOException) { /* temp cleanup is best-effort */ }
    }
}

internal static class H
{
    // 2026-10-12 is a Monday.
    public static readonly DateTime Monday = new(2026, 10, 12);

    public static Hit Make(DateTime start, double seconds, string system = "Sample P25", string dept = "Law",
        string channel = "Sheriff Dispatch", string tgid = "1001", string freq = "851.0125MHz", int? unit = null,
        string svc = "Law Dispatch") =>
        new(start, start.AddSeconds(seconds), "Favs", system, dept, channel, freq, tgid, svc) { UnitId = unit, ScannerId = "sds200", ScannerName = "SDS200" };
}

public class ActivityStoreTests
{
    [Fact]
    public void Creates_schema_in_wal_mode_and_reopens()
    {
        using var db = new TempDb();
        Assert.True(File.Exists(db.Path_));
        Assert.Equal(ActivityStore.SchemaVersion, db.Store.GetSchemaVersion());
        Assert.Equal("wal", db.Store.GetJournalMode());
        using var again = new ActivityStore(db.Path_); // migrating an up-to-date file is a no-op
        Assert.Equal(ActivityStore.SchemaVersion, again.GetSchemaVersion());
    }

    // Regression: the recorder can save (and transcribe) before the station's background sink pump
    // inserts the hit row; the attach used to find no row and silently drop the link.
    [Fact]
    public async Task Recording_and_transcript_attached_before_the_insert_are_applied_on_insert()
    {
        using var db = new TempDb();
        var hit = H.Make(H.Monday.AddHours(9), 4);

        Assert.Null(await db.Store.AttachRecordingAsync(hit, "/rec/early.wav"));                 // deferred
        Assert.False(await db.Store.AttachTranscriptByRecordingAsync("/rec/early.wav", "Unit 7 en route")); // deferred
        Assert.Equal(2, db.Store.PendingAttachmentCount);

        db.Store.OnHitEnded(hit);                                                               // the pump catches up

        var stored = (await db.Store.RecentAsync()).Items.Single();
        Assert.Equal("/rec/early.wav", stored.Hit.RecordingPath);
        Assert.Equal("Unit 7 en route", stored.Hit.Transcript);
        Assert.Equal(0, db.Store.PendingAttachmentCount);
    }

    [Fact]
    public async Task Transcript_deferred_until_its_recording_is_attached_to_an_existing_row()
    {
        using var db = new TempDb();
        var hit = H.Make(H.Monday.AddHours(10), 3);
        var id = db.Store.Insert(hit);

        Assert.False(await db.Store.AttachTranscriptByRecordingAsync("/rec/b.wav", "Copy"));   // no row owns it yet
        Assert.Equal(id, await db.Store.AttachRecordingAsync(hit, "/rec/b.wav"));               // attached now

        var stored = await db.Store.GetAsync(id);
        Assert.Equal("/rec/b.wav", stored!.Hit.RecordingPath);
        Assert.Equal("Copy", stored.Hit.Transcript);
        Assert.Equal(0, db.Store.PendingAttachmentCount);
        Assert.True(await db.Store.AttachTranscriptByRecordingAsync("/rec/b.wav", "Copy that")); // normal order still works
        Assert.Equal("Copy that", (await db.Store.GetAsync(id))!.Hit.Transcript);
    }

    [Fact]
    public async Task Pending_attachments_do_not_leak_onto_other_hits()
    {
        using var db = new TempDb();
        var hit = H.Make(H.Monday.AddHours(11), 3);
        await db.Store.AttachRecordingAsync(hit, "/rec/c.wav");
        db.Store.OnHitEnded(H.Make(H.Monday.AddHours(11), 3, channel: "Other"));               // different channel
        Assert.Null((await db.Store.RecentAsync()).Items.Single().Hit.RecordingPath);
        Assert.Equal(1, db.Store.PendingAttachmentCount);
    }

    [Fact]
    public void Native_sqlite_is_patched_for_CVE_2025_6965()
    {
        using var db = new TempDb();
        var version = Version.Parse(db.Store.GetSqliteVersion());
        Assert.True(version >= new Version(3, 50, 2), $"Loaded SQLite {version} is vulnerable to CVE-2025-6965; check the SQLitePCLRaw.lib.e_sqlite3 pin.");
    }

    [Fact]
    public void Default_path_is_in_app_data()
    {
        var p = new ActivitySettings().ResolveDatabasePath();
        Assert.EndsWith(Path.Combine("SdsStudio", "activity.db"), p);
        Assert.Equal("/x/y.db", new ActivitySettings { DatabasePath = "/x/y.db" }.ResolveDatabasePath());
    }

    [Fact]
    public async Task Insert_round_trips_every_field()
    {
        using var db = new TempDb();
        var start = H.Monday.AddHours(8).AddMilliseconds(250);
        var stored = new Hit(start, start.AddSeconds(4.5), "Favs", "Sys", "Dept", "Chan", " 154.4150MHz", "", "Fire Dispatch")
        {
            ScannerId = "a", ScannerName = "Scanner A", UnitId = 77, RecordingPath = "/rec/1.wav", Transcript = "engine 5 responding",
        };
        var id = db.Store.Insert(stored);
        var back = await db.Store.GetAsync(id);
        Assert.NotNull(back);
        Assert.Equal(stored, back!.Hit);
        Assert.Equal(TimeSpan.FromSeconds(4.5), back.Duration);
    }

    [Fact]
    public async Task Concurrent_writers_all_land()
    {
        using var db = new TempDb();
        using var second = new ActivityStore(db.Path_); // a second "process" on the same file
        var tasks = Enumerable.Range(0, 8).Select(w => Task.Run(() =>
        {
            var store = w % 2 == 0 ? db.Store : second;
            for (int i = 0; i < 25; i++) store.Insert(H.Make(H.Monday.AddMinutes(w * 100 + i), 2));
        }));
        await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(200, (await db.Store.RecentAsync(pageSize: 1)).TotalCount);
    }

    private static async Task<TempDb> Seeded()
    {
        var db = new TempDb();
        var m = H.Monday;
        await db.Store.InsertManyAsync(new[]
        {
            // Sheriff Dispatch: 3 hits, 30 s, voice frequency varies (trunked → grouped by TGID).
            H.Make(m.AddHours(8), 10, unit: 101),
            H.Make(m.AddHours(8).AddMinutes(5), 10, freq: "851.5125MHz", unit: 102),
            H.Make(m.AddDays(1).AddHours(9), 10, unit: 101),
            // Sheriff Tac: 1 long hit, 100 s.
            H.Make(m.AddDays(1).AddHours(22), 100, channel: "Sheriff Tac", tgid: "1002", unit: 103),
            // Conventional fire: 2 hits, 20 s, Sunday.
            H.Make(m.AddDays(6).AddHours(8), 12, system: "Sample County", dept: "Fire", channel: "Fire Dispatch", tgid: "", freq: " 154.4150MHz", svc: "Fire Dispatch"),
            H.Make(m.AddDays(6).AddHours(8).AddMinutes(1), 8, system: "Sample County", dept: "Fire", channel: "Fire Dispatch", tgid: "", freq: " 154.4150MHz", svc: "Fire Dispatch"),
            // Outside the report range (previous week).
            H.Make(m.AddDays(-3), 500, channel: "Old", tgid: "9"),
        });
        return db;
    }

    [Fact]
    public async Task Top_channels_by_count_and_airtime()
    {
        using var db = await Seeded();
        var from = H.Monday; var to = H.Monday.AddDays(7);

        var byCount = await db.Store.TopChannelsAsync(from, to);
        Assert.Equal(new[] { "Sheriff Dispatch", "Fire Dispatch", "Sheriff Tac" }, byCount.Select(c => c.Channel));
        Assert.Equal(3, byCount[0].Hits);
        Assert.Equal(TimeSpan.FromSeconds(30), byCount[0].Airtime);
        Assert.Equal("", byCount[0].Frequency); // trunked: not split by voice frequency
        Assert.Equal("154.4150MHz", byCount[1].Frequency.Trim());
        Assert.Equal(H.Monday.AddDays(1).AddHours(9), byCount[0].LastHeard);

        var byAir = await db.Store.TopChannelsAsync(from, to, ActivityOrder.Airtime, limit: 2);
        Assert.Equal(new[] { "Sheriff Tac", "Sheriff Dispatch" }, byAir.Select(c => c.Channel));

        var oneSystem = await db.Store.TopChannelsAsync(from, to, system: "Sample County");
        Assert.Single(oneSystem);
    }

    [Fact]
    public async Task Activity_by_hour_and_day_of_week()
    {
        using var db = await Seeded();
        var hours = await db.Store.ActivityByHourAsync(H.Monday, H.Monday.AddDays(7));
        Assert.Equal(24, hours.Count);
        Assert.Equal(4, hours[8].Hits);
        Assert.Equal(TimeSpan.FromSeconds(40), hours[8].Airtime);
        Assert.Equal(1, hours[22].Hits);
        Assert.Equal(0, hours[3].Hits);

        var days = await db.Store.ActivityByDayOfWeekAsync(H.Monday, H.Monday.AddDays(7));
        Assert.Equal(7, days.Count);
        Assert.Equal(DayOfWeek.Sunday, days[0].Day);
        Assert.Equal(2, days[(int)DayOfWeek.Monday].Hits);
        Assert.Equal(2, days[(int)DayOfWeek.Tuesday].Hits);
        Assert.Equal(2, days[(int)DayOfWeek.Sunday].Hits);
        Assert.Equal(0, days[(int)DayOfWeek.Friday].Hits);
    }

    [Fact]
    public async Task System_summaries()
    {
        using var db = await Seeded();
        var s = await db.Store.SystemSummariesAsync(H.Monday, H.Monday.AddDays(7));
        Assert.Equal(2, s.Count);
        Assert.Equal("Sample P25", s[0].System);
        Assert.Equal(4, s[0].Hits);
        Assert.Equal(TimeSpan.FromSeconds(130), s[0].Airtime);
        Assert.Equal(2, s[0].Channels);
        Assert.Equal(3, s[0].Units);
        Assert.Equal(0, s[1].Units);
        Assert.Equal(H.Monday.AddHours(8), s[0].FirstHeard);
    }

    [Fact]
    public async Task Search_and_recent_pages()
    {
        using var db = await Seeded();
        var recent = await db.Store.RecentAsync(page: 0, pageSize: 3);
        Assert.Equal(7, recent.TotalCount);
        Assert.Equal(3, recent.PageCount);
        Assert.Equal(3, recent.Items.Count);
        Assert.Equal("Fire Dispatch", recent.Items[0].Channel); // newest first
        var last = await db.Store.RecentAsync(page: 2, pageSize: 3);
        Assert.Equal("Old", Assert.Single(last.Items).Channel);

        var fire = await db.Store.SearchAsync(new HitQuery { Text = "fire" });
        Assert.Equal(2, fire.TotalCount);
        var tac = await db.Store.SearchAsync(new HitQuery { Text = "tac", System = "Sample P25" });
        Assert.Equal("Sheriff Tac", Assert.Single(tac.Items).Channel);
        var dated = await db.Store.SearchAsync(new HitQuery { From = H.Monday, To = H.Monday.AddDays(1) });
        Assert.Equal(2, dated.TotalCount);
        var unit = await db.Store.SearchAsync(new HitQuery { UnitId = 101 });
        Assert.Equal(2, unit.TotalCount);
        // LIKE wildcards in user text are literal.
        Assert.Equal(0, (await db.Store.SearchAsync(new HitQuery { Text = "%" })).TotalCount);
    }

    [Fact]
    public async Task Search_text_matches_unit_ids_and_unit_names()
    {
        using var db = await Seeded();
        await db.Store.SetUnitNameAsync("Sample P25", 101, "Car 12");
        await db.Store.SetUnitNameAsync("Other", 102, "Engine 7"); // a name on another system must not match

        // Unit ID as text ("102" is not in any TGID, frequency or name in the seed data).
        var byId = await db.Store.SearchAsync(new HitQuery { Text = "102" });
        Assert.Equal(102, Assert.Single(byId.Items).UnitId);

        // Unit name, case-insensitive, scoped to the hit's own system.
        var byName = await db.Store.SearchAsync(new HitQuery { Text = "car 12" });
        Assert.Equal(2, byName.TotalCount);
        Assert.All(byName.Items, h => Assert.Equal(101, h.UnitId));
        Assert.Equal(0, (await db.Store.SearchAsync(new HitQuery { Text = "Engine 7" })).TotalCount);

        // Combines with the other filters.
        var narrowed = await db.Store.SearchAsync(new HitQuery { Text = "Car", From = H.Monday, To = H.Monday.AddDays(1) });
        Assert.Equal(1, narrowed.TotalCount);
    }

    [Fact]
    public async Task Unit_names_and_units_heard()
    {
        using var db = await Seeded();
        await db.Store.SetUnitNameAsync("Sample P25", 101, "Car 12");
        await db.Store.SetUnitNameAsync("Sample P25", 103, "Tac Lead");
        await db.Store.SetUnitNameAsync("Sample P25", 103, "Sgt Smith"); // rename
        await db.Store.SetUnitNameAsync("Other", 101, "Not this one");
        Assert.Equal("Sgt Smith", await db.Store.GetUnitNameAsync("Sample P25", 103));

        var units = await db.Store.UnitsHeardAsync("Sample P25");
        Assert.Equal(new[] { 101, 102, 103 }, units.Select(u => u.UnitId));
        Assert.Equal(2, units[0].Hits);
        Assert.Equal("Car 12", units[0].Name);
        Assert.Null(units[1].Name);
        Assert.Equal("UID 102", units[1].DisplayName);
        Assert.Equal("Sgt Smith (103)", units[2].DisplayName);

        await db.Store.SetUnitNameAsync("Sample P25", 101, "");
        Assert.Null(await db.Store.GetUnitNameAsync("Sample P25", 101));
        Assert.Single(await db.Store.GetUnitNamesAsync("Sample P25"));
    }

    [Fact]
    public async Task Recording_and_transcript_can_be_attached_later()
    {
        using var db = new TempDb();
        var id = await db.Store.InsertAsync(H.Make(H.Monday, 3));
        await db.Store.SetRecordingPathAsync(id, "/recordings/a.wav");
        await db.Store.SetTranscriptAsync(id, "units respond");
        var back = (await db.Store.GetAsync(id))!.Hit;
        Assert.Equal("/recordings/a.wav", back.RecordingPath);
        Assert.Equal("units respond", back.Transcript);
    }
}
