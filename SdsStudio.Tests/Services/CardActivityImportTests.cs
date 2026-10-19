using Microsoft.Data.Sqlite;
using SdsStudio.Services;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Audio;

namespace SdsStudio.Tests.Services;

/// <summary>"Import from card": the radio's own activity logs and recordings into the activity database.</summary>
public class CardActivityImportTests
{
    private sealed class Env : IDisposable
    {
        public CardFolderFixture Card { get; } = new();
        public TempDb Db { get; } = new();
        public string Recordings => Path.Combine(Db.Folder, "Recordings");
        public CardActivityImporter Importer() => new(Db.Store, Recordings, () => new DateTime(2026, 10, 18, 12, 0, 0, DateTimeKind.Utc));
        public void Dispose() { Db.Dispose(); Card.Dispose(); }
    }

    [Fact]
    public async Task Imports_log_calls_and_recordings_tagged_with_the_radio()
    {
        using var env = new Env();
        var result = await env.Importer().ImportAsync(env.Card.Card);

        Assert.Equal("card:00000-000000000-001", result.ScannerId);
        Assert.Equal("SDS200", result.ScannerName);
        Assert.Equal(3, result.LogFiles);
        Assert.Equal(5, result.LogCallsImported);   // 3 + 1 + 1; the duplicate line in the P25 log is its own call
        Assert.Equal(7, result.RecordingsFound);
        Assert.Equal(5, result.RecordingsImported); // unnamed.wav (no time) and the text file are skipped
        Assert.Contains(result.Skipped, s => s.Where.Contains("unnamed.wav"));
        Assert.Contains(result.Skipped, s => s.Where.Contains("2026-10-03_18-05-00.wav") && s.Reason.Contains("not a readable WAV"));
        Assert.Contains(result.Skipped, s => s.Reason == "not a talkgroup call (no Tid: or Gad: on the line)");
        Assert.Equal(2 + 3, result.SkippedCount); // 2 files + 3 log lines (P25: 1 control message + 1 with no time; Fire: 1 control message)
        Assert.Contains("5 calls imported", result.Summary);

        var page = await env.Db.Store.SearchAsync(new HitQuery { PageSize = 1000 });
        Assert.Equal(10, page.TotalCount);
        Assert.All(page.Items, h => Assert.Equal(HitSources.CardImport, h.Source));
        Assert.All(page.Items, h => Assert.Equal("card:00000-000000000-001", h.Hit.ScannerId));
        Assert.Equal(10, await env.Db.Store.CountBySourceAsync(HitSources.CardImport));

        var call = page.Items.First(h => h.Tgid == "125" && h.System == "Sample P25");
        Assert.Equal(1_234_567, call.UnitId);
        Assert.Equal(new DateTime(2026, 10, 1, 8, 0, 5), call.Start);

        var user = page.Items.Single(h => h.Channel == "2018-11-24_13-37-24");
        Assert.Equal("User recordings", user.Department);
        Assert.Equal(TimeSpan.FromSeconds(1), user.Duration);
        Assert.NotNull(user.Hit.RecordingPath);
        Assert.StartsWith(Path.Combine(env.Recordings, CardActivityImporter.ImportFolderName), user.Hit.RecordingPath);
        Assert.True(File.Exists(user.Hit.RecordingPath));
        // Copied, not linked: the card copy is untouched and the app's copy stands alone.
        Assert.NotEqual(env.Card.PathOf("audio/user_rec/4D786CAC/2018-11-24_13-37-24.wav"), user.Hit.RecordingPath);
        Assert.Equal(new DateTime(2026, 10, 18, 12, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(user.Hit.RecordingPath!));

        // Searching for the source text finds card imports.
        Assert.Equal(10, (await env.Db.Store.SearchAsync(new HitQuery { Text = "card import" })).TotalCount);
    }

    [Fact]
    public async Task Importing_the_same_card_twice_adds_nothing()
    {
        using var env = new Env();
        var first = await env.Importer().ImportAsync(env.Card.Card);
        var copies = Directory.GetFiles(env.Recordings, "*", SearchOption.AllDirectories).Length;

        var second = await env.Importer().ImportAsync(env.Card.Card);
        Assert.Equal(0, second.Imported);
        Assert.Equal(first.Imported, second.AlreadyImported);
        Assert.Equal(10, (await env.Db.Store.SearchAsync(new HitQuery { PageSize = 1000 })).TotalCount);
        Assert.Equal(copies, Directory.GetFiles(env.Recordings, "*", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task New_lines_and_recordings_on_the_card_are_picked_up_next_time()
    {
        using var env = new Env();
        await env.Importer().ImportAsync(env.Card.Card);
        File.AppendAllText(env.Card.PathOf("activity_log/2026-10-02_18-00-00_County_Fire.log"),
            "10/02/2026 18:09:00,0300/0/126,Talkgroup Voice Channel Grant,Tid:126,Uid:4022,Lcn:4\r\n");
        File.Copy(env.Card.PathOf("audio/inner_rec/2026-10-02_09-15-00.wav"), env.Card.PathOf("audio/inner_rec/2026-10-04_10-00-00.wav"));

        var again = await env.Importer().ImportAsync(env.Card.Card);
        Assert.Equal(1, again.LogCallsImported);
        Assert.Equal(1, again.RecordingsImported);
        Assert.Equal(12, (await env.Db.Store.SearchAsync(new HitQuery { PageSize = 1000 })).TotalCount);
    }

    [Fact]
    public async Task An_empty_card_imports_nothing_and_says_so()
    {
        using var env = new Env();
        foreach (var d in new[] { "activity_log", "audio", "alert" }) Directory.Delete(env.Card.PathOf(d), recursive: true);
        var result = await env.Importer().ImportAsync(env.Card.Card);
        Assert.Equal(0, result.Imported);
        Assert.Contains(result.Notes, n => n.StartsWith("Nothing to import"));
    }

    [Fact]
    public async Task A_card_without_scanner_inf_still_imports_under_an_unknown_radio()
    {
        using var env = new Env();
        File.Delete(env.Card.PathOf("scanner.inf"));
        var result = await env.Importer().ImportAsync(env.Card.Card);
        Assert.Equal("card:unknown", result.ScannerId);
        Assert.True(result.Imported > 0);
        Assert.Contains(result.Notes, n => n.Contains("scanner.inf"));
    }

    [Fact]
    public async Task A_version_1_database_is_migrated_and_keeps_its_hits()
    {
        var folder = Path.Combine(Path.GetTempPath(), "sdsstudio-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "v1.db");
        try
        {
            using (var c = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE hits (id INTEGER PRIMARY KEY AUTOINCREMENT, start_time TEXT NOT NULL, end_time TEXT NOT NULL,
                      duration_ms INTEGER NOT NULL, hour INTEGER NOT NULL, day_of_week INTEGER NOT NULL,
                      scanner_id TEXT NOT NULL DEFAULT '', scanner_name TEXT NOT NULL DEFAULT '', favorites_list TEXT NOT NULL DEFAULT '',
                      system TEXT NOT NULL DEFAULT '', department TEXT NOT NULL DEFAULT '', channel TEXT NOT NULL DEFAULT '',
                      frequency TEXT NOT NULL DEFAULT '', tgid TEXT NOT NULL DEFAULT '', service_type TEXT NOT NULL DEFAULT '',
                      unit_id INTEGER NULL, recording_path TEXT NULL, transcript TEXT NULL);
                    CREATE TABLE unit_names (system TEXT NOT NULL, unit_id INTEGER NOT NULL, name TEXT NOT NULL, PRIMARY KEY (system, unit_id));
                    INSERT INTO hits (start_time, end_time, duration_ms, hour, day_of_week, system, channel)
                      VALUES ('2026-10-01 08:00:00.000', '2026-10-01 08:00:05.000', 5000, 8, 4, 'Old', 'Live hit');
                    PRAGMA user_version = 1;
                    """;
                cmd.ExecuteNonQuery();
            }
            using var store = new ActivityStore(path);
            Assert.Equal(ActivityStore.SchemaVersion, store.GetSchemaVersion());
            var hit = Assert.Single((await store.SearchAsync(new HitQuery())).Items);
            Assert.Equal("Live hit", hit.Channel);
            Assert.Equal(HitSources.Live, hit.Source);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task Import_keys_are_unique_even_when_inserted_twice()
    {
        using var db = new TempDb();
        var hit = H.Make(H.Monday, 1) with { Source = HitSources.CardImport };
        Assert.True(await db.Store.InsertImportedAsync(hit, "k1"));
        Assert.False(await db.Store.InsertImportedAsync(hit, "k1"));
        Assert.Equal(1, await db.Store.InsertImportedManyAsync(new[] { (hit, "k1"), (hit, "k2"), (hit, "k2") }));
        Assert.True(await db.Store.HasImportKeyAsync("k2"));
        Assert.False(await db.Store.HasImportKeyAsync("k3"));
        // Live hits have no key and never collide.
        db.Store.Insert(hit);
        db.Store.Insert(hit);
        Assert.Equal(4, (await db.Store.SearchAsync(new HitQuery())).TotalCount);
    }

    [Fact]
    public void Wav_header_gives_the_length_of_any_format()
    {
        using var fx = new CardFolderFixture();
        var h = WavInfo.TryRead(fx.PathOf("audio/user_rec/4D786CAC/2018-11-24_13-37-24.wav"), out var problem);
        Assert.Null(problem);
        Assert.True(h!.IsPcm16);
        Assert.Equal(8000, h.SampleRate);
        Assert.Equal(TimeSpan.FromSeconds(1), h.Duration);
        Assert.Null(WavInfo.TryRead(fx.PathOf("alert/2026-10-03_18-05-00.wav"), out var bad));
        Assert.Equal("not a RIFF/WAVE file", bad);
        Assert.Null(WavInfo.TryRead(fx.PathOf("nope.wav"), out _));
    }
}
