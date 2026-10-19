using System.Globalization;
using System.Text;

using Microsoft.Data.Sqlite;

namespace SdsStudio.Services.Activity;

/// <summary>Where the activity database lives. Load from the user's settings; null means the default.</summary>
public sealed record ActivitySettings
{
    public const string AppFolderName = "SdsStudio";
    public const string DefaultFileName = "activity.db";

    /// <summary>Full path of the SQLite file; null/empty → <see cref="DefaultDatabasePath"/>.</summary>
    public string? DatabasePath { get; init; }

    /// <summary>&lt;OS app-data&gt;/SdsStudio/activity.db (e.g. %APPDATA%\SdsStudio on Windows, ~/.config/SdsStudio on Linux).</summary>
    public static string DefaultDatabasePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        AppFolderName, DefaultFileName);

    public string ResolveDatabasePath() => string.IsNullOrWhiteSpace(DatabasePath) ? DefaultDatabasePath : DatabasePath;
}

/// <summary>
/// The local SQLite hit log — the activity backup-of-record (see CLAUDE.md). Every hit is inserted here
/// before any network integration sees it. The database uses write-ahead logging (WAL) so several
/// writers (desktop app, station server, several scanners) and readers can share it; SQLite serializes
/// writers and Microsoft.Data.Sqlite retries while the file is busy (up to <see cref="BusyTimeout"/>).
/// Each call opens a pooled connection, so the store is safe to use from any thread.
/// </summary>
public sealed class ActivityStore : IHitSink, IDisposable
{
    /// <summary>Text format of stored times: local wall-clock time, sortable, millisecond precision.</summary>
    public const string TimeFormat = "yyyy-MM-dd HH:mm:ss.fff";

    /// <summary>
    /// Schema migrations; index + 1 = the schema version (stored in PRAGMA user_version).
    /// Append only — never edit a migration that has shipped.
    /// </summary>
    private static readonly string[] Migrations =
    {
        // v1 — hits + unit names.
        """
        CREATE TABLE hits (
            id             INTEGER PRIMARY KEY AUTOINCREMENT,
            start_time     TEXT    NOT NULL,
            end_time       TEXT    NOT NULL,
            duration_ms    INTEGER NOT NULL,
            hour           INTEGER NOT NULL,
            day_of_week    INTEGER NOT NULL,
            scanner_id     TEXT    NOT NULL DEFAULT '',
            scanner_name   TEXT    NOT NULL DEFAULT '',
            favorites_list TEXT    NOT NULL DEFAULT '',
            system         TEXT    NOT NULL DEFAULT '',
            department     TEXT    NOT NULL DEFAULT '',
            channel        TEXT    NOT NULL DEFAULT '',
            frequency      TEXT    NOT NULL DEFAULT '',
            tgid           TEXT    NOT NULL DEFAULT '',
            service_type   TEXT    NOT NULL DEFAULT '',
            unit_id        INTEGER NULL,
            recording_path TEXT    NULL,
            transcript     TEXT    NULL
        );
        CREATE INDEX ix_hits_start ON hits(start_time);
        CREATE INDEX ix_hits_system_start ON hits(system, start_time);
        CREATE INDEX ix_hits_unit ON hits(system, unit_id) WHERE unit_id IS NOT NULL;
        CREATE TABLE unit_names (
            system  TEXT    NOT NULL,
            unit_id INTEGER NOT NULL,
            name    TEXT    NOT NULL,
            PRIMARY KEY (system, unit_id)
        );
        """,
        // v2 — where a hit came from ("" = heard live, "card import"), and the key that makes card
        // imports idempotent (unique when present; live hits have none).
        """
        ALTER TABLE hits ADD COLUMN source TEXT NOT NULL DEFAULT '';
        ALTER TABLE hits ADD COLUMN import_key TEXT NULL;
        CREATE UNIQUE INDEX ux_hits_import_key ON hits(import_key) WHERE import_key IS NOT NULL;
        """,
    };

    public static int SchemaVersion => Migrations.Length;

    private const string HitColumns =
        "id, start_time, end_time, scanner_id, scanner_name, favorites_list, system, department, channel, " +
        "frequency, tgid, service_type, unit_id, recording_path, transcript, source";

    private readonly string _connectionString;
    private int _disposed;

    public ActivityStore(ActivitySettings settings) : this(settings.ResolveDatabasePath()) { }

    /// <summary>Opens (creating if needed) the database and brings its schema up to date.</summary>
    public ActivityStore(string databasePath)
    {
        DatabasePath = Path.GetFullPath(databasePath);
        if (Path.GetDirectoryName(DatabasePath) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
            Pooling = true,
            DefaultTimeout = (int)BusyTimeout.TotalSeconds,
        }.ToString();
        Migrate();
    }

    public string DatabasePath { get; }

    /// <summary>How long a writer waits for another writer before giving up.</summary>
    public static TimeSpan BusyTimeout { get; } = TimeSpan.FromSeconds(30);

    /// <summary>The most recent insert failure (the store is used as a sink; HitLogger also reports it).</summary>
    public Exception? LastError { get; private set; }

    private SqliteConnection Open()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        var c = new SqliteConnection(_connectionString);
        c.Open();
        using var cmd = c.CreateCommand();
        // NORMAL is safe with WAL (no corruption on power loss; at most the last transaction is lost).
        cmd.CommandText = "PRAGMA synchronous=NORMAL;";
        cmd.ExecuteNonQuery();
        return c;
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        var c = new SqliteConnection(_connectionString);
        await c.OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA synchronous=NORMAL;";
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        return c;
    }

    private void Migrate()
    {
        using var c = Open();
        using (var wal = c.CreateCommand())
        {
            wal.CommandText = "PRAGMA journal_mode=WAL;"; // persistent: stored in the database file
            wal.ExecuteNonQuery();
        }
        // BeginTransaction is BEGIN IMMEDIATE: a second process migrating at the same moment waits here.
        using var tx = c.BeginTransaction();
        var version = UserVersion(c, tx);
        if (version > Migrations.Length)
            throw new NotSupportedException(
                $"Activity database '{DatabasePath}' has schema version {version}, newer than this app supports ({Migrations.Length}).");
        for (var v = version; v < Migrations.Length; v++)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = Migrations[v] + $"\nPRAGMA user_version = {v + 1};";
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    private static int UserVersion(SqliteConnection c, SqliteTransaction? tx = null)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>The schema version recorded in the file.</summary>
    public int GetSchemaVersion()
    {
        using var c = Open();
        return UserVersion(c);
    }

    /// <summary>
    /// Version of the native SQLite library actually loaded. Must be 3.50.2 or newer (CVE-2025-6965);
    /// the SQLitePCLRaw.lib.e_sqlite3 pin in SdsStudio.Services.csproj guarantees it.
    /// </summary>
    public string GetSqliteVersion()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT sqlite_version();";
        return Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>The journal mode in effect ("wal" expected).</summary>
    public string GetJournalMode()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode;";
        return Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
    }

    // ---------------------------------------------------------------- writing

    /// <summary>Stores a hit and returns its row id.</summary>
    public long Insert(Hit hit)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        BuildInsert(cmd, WithPendingAttachments(hit));
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public async Task<long> InsertAsync(Hit hit, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = c.CreateCommand();
        BuildInsert(cmd, WithPendingAttachments(hit));
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture);
    }

    /// <summary>Stores many hits in one transaction (imports, tests).</summary>
    public async Task InsertManyAsync(IEnumerable<Hit> hits, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(ct).ConfigureAwait(false);
        foreach (var hit in hits)
        {
            await using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            BuildInsert(cmd, hit);
            await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        }
        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    /// <param name="importKey">Card imports only: stored in import_key, and the row is skipped (INSERT OR IGNORE)
    /// when that key already exists; the command then returns changes() instead of the new row id.</param>
    private static void BuildInsert(SqliteCommand cmd, Hit h, string? importKey = null)
    {
        var imported = importKey is not null;
        cmd.CommandText =
            (imported ? "INSERT OR IGNORE INTO hits (import_key, " : "INSERT INTO hits (") +
            "start_time, end_time, duration_ms, hour, day_of_week, scanner_id, scanner_name, " +
            "favorites_list, system, department, channel, frequency, tgid, service_type, unit_id, recording_path, transcript, source) " +
            (imported ? "VALUES ($ikey, " : "VALUES (") +
            "$start, $end, $dur, $hour, $dow, $sid, $sname, $fl, $sys, $dept, $ch, $freq, $tgid, $svc, $uid, $rec, $tx, $src); " +
            (imported ? "SELECT changes();" : "SELECT last_insert_rowid();");
        var p = cmd.Parameters;
        if (imported) p.AddWithValue("$ikey", importKey);
        p.AddWithValue("$start", Fmt(h.Start));
        p.AddWithValue("$end", Fmt(h.End));
        p.AddWithValue("$dur", (long)Math.Max(0, h.Duration.TotalMilliseconds));
        p.AddWithValue("$hour", h.Start.Hour);
        p.AddWithValue("$dow", (int)h.Start.DayOfWeek);
        p.AddWithValue("$sid", h.ScannerId);
        p.AddWithValue("$sname", h.ScannerName);
        p.AddWithValue("$fl", h.FavoritesList);
        p.AddWithValue("$sys", h.System);
        p.AddWithValue("$dept", h.Department);
        p.AddWithValue("$ch", h.Channel);
        p.AddWithValue("$freq", h.Frequency);
        p.AddWithValue("$tgid", h.Tgid);
        p.AddWithValue("$svc", h.ServiceType);
        p.AddWithValue("$uid", (object?)h.UnitId ?? DBNull.Value);
        p.AddWithValue("$rec", (object?)h.RecordingPath ?? DBNull.Value);
        p.AddWithValue("$tx", (object?)h.Transcript ?? DBNull.Value);
        p.AddWithValue("$src", h.Source ?? "");
    }

    // ---- card imports (idempotent) -----------------------------------------------------------

    /// <summary>True when a hit with this import key is already stored.</summary>
    public async Task<bool> HasImportKeyAsync(string importKey, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM hits WHERE import_key = $k LIMIT 1";
        cmd.Parameters.AddWithValue("$k", importKey);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not null;
    }

    /// <summary>
    /// Stores an imported hit unless one with the same <paramref name="importKey"/> is already stored
    /// (the unique index makes this safe even if two imports race). Returns true when inserted.
    /// </summary>
    public async Task<bool> InsertImportedAsync(Hit hit, string importKey, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(importKey);
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = c.CreateCommand();
        BuildInsert(cmd, hit, importKey);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>
    /// Stores many imported hits in one transaction, skipping any whose import key is already stored.
    /// Returns how many were inserted.
    /// </summary>
    public async Task<int> InsertImportedManyAsync(IEnumerable<(Hit Hit, string ImportKey)> hits, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(ct).ConfigureAwait(false);
        var inserted = 0;
        foreach (var (hit, key) in hits)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            await using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            BuildInsert(cmd, hit, key);
            if (Convert.ToInt64(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture) > 0) inserted++;
        }
        await tx.CommitAsync(ct).ConfigureAwait(false);
        return inserted;
    }

    /// <summary>How many stored hits came from <paramref name="source"/> (e.g. <see cref="HitSources.CardImport"/>).</summary>
    public async Task<int> CountBySourceAsync(string source, CancellationToken ct = default) =>
        (await QueryAsync("SELECT COUNT(*) FROM hits WHERE source = $s", new (string, object?)[] { ("$s", source) },
            r => r.GetInt32(0), ct).ConfigureAwait(false))[0];

    /// <summary>Attaches a recording file to a stored hit (Phase 12).</summary>
    public Task SetRecordingPathAsync(long id, string? path, CancellationToken ct = default) =>
        ExecAsync("UPDATE hits SET recording_path = $v WHERE id = $id", ct, ("$v", path), ("$id", id));

    // ---- deferred attachments ----------------------------------------------------------------
    // A recording (or its transcript) can be ready BEFORE its hit row exists: the station host
    // inserts hits from a background pump, while HitRecorder saves on HitEnded directly — with no
    // post-roll, or a capped recording, the file is closed at once. Attachments that find no row are
    // remembered here and applied when the row is inserted, so they are never silently lost.
    // No lock is held across database calls: the pending entry is recorded BEFORE the UPDATE is
    // tried, so whichever of "insert" and "attach" runs second links the two.

    /// <summary>Pending attachments older than this are dropped (their hit row never arrived).</summary>
    public static TimeSpan PendingAttachmentLifetime { get; } = TimeSpan.FromHours(1);
    /// <summary>At most this many pending attachments of each kind are kept.</summary>
    public const int MaxPendingAttachments = 512;

    private readonly object _pendingLock = new();
    private readonly Dictionary<(string ScannerId, string Start, string Channel), (string Path, DateTime AddedUtc)> _pendingRecordings = new();
    private readonly Dictionary<string, (string Text, DateTime AddedUtc)> _pendingTranscripts = new(StringComparer.Ordinal);

    /// <summary>Recordings/transcripts waiting for their hit row (for status and tests).</summary>
    public int PendingAttachmentCount { get { lock (_pendingLock) return _pendingRecordings.Count + _pendingTranscripts.Count; } }

    private static (string, string, string) RecordingKey(Hit hit) => (hit.ScannerId, Fmt(hit.Start), hit.Channel);

    private static void Prune<TKey, TValue>(Dictionary<TKey, TValue> map, Func<TValue, DateTime> added) where TKey : notnull
    {
        var cutoff = DateTime.UtcNow - PendingAttachmentLifetime;
        foreach (var key in map.Where(kv => added(kv.Value) < cutoff).Select(kv => kv.Key).ToList()) map.Remove(key);
        while (map.Count >= MaxPendingAttachments)
            map.Remove(map.MinBy(kv => added(kv.Value)).Key);
    }

    /// <summary>Folds any pending recording (and that recording's pending transcript) into a hit being inserted.</summary>
    private Hit WithPendingAttachments(Hit hit)
    {
        lock (_pendingLock)
        {
            if (_pendingRecordings.Count == 0 || !_pendingRecordings.Remove(RecordingKey(hit), out var rec)) return hit;
            var transcript = _pendingTranscripts.Remove(rec.Path, out var tx) ? tx.Text : hit.Transcript;
            return hit with { RecordingPath = rec.Path, Transcript = transcript };
        }
    }

    /// <summary>
    /// Attaches a recording to the stored row for <paramref name="hit"/> (matched on scanner id, start
    /// time and channel — the newest match wins). The recorder only knows the Hit, not the row id.
    /// If the row is not stored yet (the recorder can finish before the store's insert runs), the
    /// attachment is remembered and applied when the row is inserted. Returns the row id when attached
    /// now, or null when deferred.
    /// </summary>
    public async Task<long?> AttachRecordingAsync(Hit hit, string path, CancellationToken ct = default)
    {
        var key = RecordingKey(hit);
        lock (_pendingLock)
        {
            Prune(_pendingRecordings, v => v.AddedUtc);
            _pendingRecordings[key] = (path, DateTime.UtcNow);
        }

        await using var conn = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "SELECT id FROM hits WHERE scanner_id = $sid AND start_time = $start AND channel = $ch ORDER BY id DESC LIMIT 1";
        cmd.Parameters.AddWithValue("$sid", hit.ScannerId);
        cmd.Parameters.AddWithValue("$start", key.Item2);
        cmd.Parameters.AddWithValue("$ch", hit.Channel);
        if (await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not long id) return null; // deferred to insert
        await SetRecordingPathAsync(id, path, ct).ConfigureAwait(false);

        string? pendingTranscript = null;
        lock (_pendingLock)
        {
            // The row exists, so an insert can no longer consume this entry; drop it (if still ours).
            if (_pendingRecordings.TryGetValue(key, out var cur) && cur.Path == path) _pendingRecordings.Remove(key);
            if (_pendingTranscripts.Remove(path, out var tx)) pendingTranscript = tx.Text;
        }
        if (pendingTranscript is not null) await SetTranscriptAsync(id, pendingTranscript, ct).ConfigureAwait(false);
        return id;
    }

    /// <summary>
    /// Attaches a transcript to whichever stored hit owns <paramref name="recordingPath"/>. If no row
    /// owns that recording yet (its attach is still deferred), the transcript is remembered and applied
    /// together with the recording. Returns true when attached now, false when deferred.
    /// </summary>
    public async Task<bool> AttachTranscriptByRecordingAsync(string recordingPath, string text, CancellationToken ct = default)
    {
        lock (_pendingLock)
        {
            Prune(_pendingTranscripts, v => v.AddedUtc);
            _pendingTranscripts[recordingPath] = (text, DateTime.UtcNow);
        }
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = c.CreateCommand();
        cmd.CommandText = "UPDATE hits SET transcript = $v WHERE recording_path = $p";
        cmd.Parameters.AddWithValue("$v", text);
        cmd.Parameters.AddWithValue("$p", recordingPath);
        if (await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 0) return false;
        lock (_pendingLock)
            if (_pendingTranscripts.TryGetValue(recordingPath, out var cur) && cur.Text == text) _pendingTranscripts.Remove(recordingPath);
        return true;
    }

    /// <summary>Attaches a transcript to a stored hit (Phase 12).</summary>
    public Task SetTranscriptAsync(long id, string? text, CancellationToken ct = default) =>
        ExecAsync("UPDATE hits SET transcript = $v WHERE id = $id", ct, ("$v", text), ("$id", id));

    /// <summary>
    /// IHitSink: called from the <see cref="Station.StationHost"/> background hit pump (or by a
    /// <see cref="HitLogger"/> directly, when the store is added to its Sinks) — never on the scanner
    /// polling loop when hosted by StationHost. Synchronous on purpose — this is the record, and a local
    /// insert takes well under a millisecond in WAL mode. Failures are recorded in <see cref="LastError"/>
    /// and rethrown so the caller can surface them (both the pump and HitLogger catch sink exceptions).
    /// </summary>
    public void OnHitEnded(Hit hit)
    {
        try { Insert(hit); }
        catch (Exception ex) { LastError = ex; throw; }
    }

    // ---------------------------------------------------------------- unit names

    /// <summary>Names a unit on a system; an empty name removes it.</summary>
    public async Task SetUnitNameAsync(string system, int unitId, string? name, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
            await ExecAsync("DELETE FROM unit_names WHERE system = $s AND unit_id = $u", ct, ("$s", system), ("$u", unitId)).ConfigureAwait(false);
        else
            await ExecAsync("INSERT INTO unit_names (system, unit_id, name) VALUES ($s, $u, $n) " +
                            "ON CONFLICT(system, unit_id) DO UPDATE SET name = excluded.name",
                ct, ("$s", system), ("$u", unitId), ("$n", name.Trim())).ConfigureAwait(false);
    }

    public async Task<string?> GetUnitNameAsync(string system, int unitId, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name FROM unit_names WHERE system = $s AND unit_id = $u";
        cmd.Parameters.AddWithValue("$s", system);
        cmd.Parameters.AddWithValue("$u", unitId);
        return await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) as string;
    }

    /// <summary>All named units, optionally for one system, ordered by system then unit ID.</summary>
    public async Task<IReadOnlyList<UnitName>> GetUnitNamesAsync(string? system = null, CancellationToken ct = default)
    {
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT system, unit_id, name FROM unit_names" +
                          (system is null ? "" : " WHERE system = $s") + " ORDER BY system, unit_id";
        if (system is not null) cmd.Parameters.AddWithValue("$s", system);
        var list = new List<UnitName>();
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false))
            list.Add(new UnitName(r.GetString(0), r.GetInt32(1), r.GetString(2)));
        return list;
    }

    // ---------------------------------------------------------------- reports

    /// <summary>
    /// Busiest channels/talkgroups between <paramref name="from"/> (inclusive) and <paramref name="to"/>
    /// (exclusive). Talkgroups are grouped regardless of voice frequency; conventional channels by frequency.
    /// </summary>
    public async Task<IReadOnlyList<ChannelActivity>> TopChannelsAsync(
        DateTime? from = null, DateTime? to = null, ActivityOrder orderBy = ActivityOrder.HitCount,
        int limit = 25, string? system = null, CancellationToken ct = default)
    {
        var where = new Where(from, to, system);
        var order = orderBy == ActivityOrder.Airtime ? "airtime DESC, hits DESC" : "hits DESC, airtime DESC";
        var sql =
            "SELECT system, department, channel, tgid, CASE WHEN tgid <> '' THEN '' ELSE frequency END AS freq_key, " +
            "COUNT(*) AS hits, SUM(duration_ms) AS airtime, MAX(start_time) " +
            $"FROM hits {where.Sql} GROUP BY system, department, channel, tgid, freq_key " +
            $"ORDER BY {order}, system, department, channel LIMIT $limit";
        return await QueryAsync(sql, where.With(("$limit", limit)), r => new ChannelActivity(
            r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
            r.GetInt32(5), Ms(r.GetInt64(6)), Parse(r.GetString(7))), ct).ConfigureAwait(false);
    }

    /// <summary>Hits and airtime for each hour 0-23 (all 24 rows, zero-filled).</summary>
    public async Task<IReadOnlyList<HourActivity>> ActivityByHourAsync(
        DateTime? from = null, DateTime? to = null, string? system = null, CancellationToken ct = default)
    {
        var where = new Where(from, to, system);
        var rows = await QueryAsync($"SELECT hour, COUNT(*), SUM(duration_ms) FROM hits {where.Sql} GROUP BY hour",
            where.With(), r => (Hour: r.GetInt32(0), Hits: r.GetInt32(1), Ms: r.GetInt64(2)), ct).ConfigureAwait(false);
        return Enumerable.Range(0, 24).Select(h =>
        {
            var row = rows.FirstOrDefault(x => x.Hour == h);
            return new HourActivity(h, row.Hits, Ms(row.Ms));
        }).ToList();
    }

    /// <summary>Hits and airtime for each day of the week, Sunday first (all 7 rows, zero-filled).</summary>
    public async Task<IReadOnlyList<DayOfWeekActivity>> ActivityByDayOfWeekAsync(
        DateTime? from = null, DateTime? to = null, string? system = null, CancellationToken ct = default)
    {
        var where = new Where(from, to, system);
        var rows = await QueryAsync($"SELECT day_of_week, COUNT(*), SUM(duration_ms) FROM hits {where.Sql} GROUP BY day_of_week",
            where.With(), r => (Day: r.GetInt32(0), Hits: r.GetInt32(1), Ms: r.GetInt64(2)), ct).ConfigureAwait(false);
        return Enumerable.Range(0, 7).Select(d =>
        {
            var row = rows.FirstOrDefault(x => x.Day == d);
            return new DayOfWeekActivity((DayOfWeek)d, row.Hits, Ms(row.Ms));
        }).ToList();
    }

    /// <summary>Per-system totals, busiest first.</summary>
    public async Task<IReadOnlyList<SystemSummary>> SystemSummariesAsync(
        DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var where = new Where(from, to, null);
        var sql = "SELECT system, COUNT(*) AS hits, SUM(duration_ms), COUNT(DISTINCT channel), COUNT(DISTINCT unit_id), " +
                  $"MIN(start_time), MAX(start_time) FROM hits {where.Sql} GROUP BY system ORDER BY hits DESC, system";
        return await QueryAsync(sql, where.With(), r => new SystemSummary(
            r.GetString(0), r.GetInt32(1), Ms(r.GetInt64(2)), r.GetInt32(3), r.GetInt32(4),
            Parse(r.GetString(5)), Parse(r.GetString(6))), ct).ConfigureAwait(false);
    }

    /// <summary>Units heard (hits with a unit ID), joined with their names, busiest first.</summary>
    public async Task<IReadOnlyList<UnitActivity>> UnitsHeardAsync(
        string? system = null, DateTime? from = null, DateTime? to = null, CancellationToken ct = default)
    {
        var where = new Where(from, to, system, "h.");
        var cond = where.Sql.Length == 0 ? "WHERE h.unit_id IS NOT NULL" : where.Sql + " AND h.unit_id IS NOT NULL";
        var sql = "SELECT h.system, h.unit_id, n.name, COUNT(*) AS hits, SUM(h.duration_ms), MIN(h.start_time), MAX(h.start_time) " +
                  $"FROM hits h LEFT JOIN unit_names n ON n.system = h.system AND n.unit_id = h.unit_id {cond} " +
                  "GROUP BY h.system, h.unit_id ORDER BY hits DESC, h.system, h.unit_id";
        return await QueryAsync(sql, where.With(), r => new UnitActivity(
            r.GetString(0), r.GetInt32(1), r.IsDBNull(2) ? null : r.GetString(2), r.GetInt32(3), Ms(r.GetInt64(4)),
            Parse(r.GetString(5)), Parse(r.GetString(6))), ct).ConfigureAwait(false);
    }

    /// <summary>Hits matching <paramref name="query"/>, newest first, one page at a time.</summary>
    public async Task<HitPage> SearchAsync(HitQuery query, CancellationToken ct = default)
    {
        var where = new Where(query.From, query.To, query.System);
        var sb = new StringBuilder(where.Sql);
        void And(string cond) => sb.Append(sb.Length == 0 ? "WHERE " : " AND ").Append(cond);
        var extra = new List<(string, object?)>();
        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            And("(system LIKE $text ESCAPE '\\' OR department LIKE $text ESCAPE '\\' OR channel LIKE $text ESCAPE '\\' " +
                "OR frequency LIKE $text ESCAPE '\\' OR tgid LIKE $text ESCAPE '\\' OR service_type LIKE $text ESCAPE '\\' " +
                "OR favorites_list LIKE $text ESCAPE '\\' OR transcript LIKE $text ESCAPE '\\' OR source LIKE $text ESCAPE '\\' " +
                "OR CAST(unit_id AS TEXT) LIKE $text ESCAPE '\\' " +
                "OR EXISTS (SELECT 1 FROM unit_names n WHERE n.system = hits.system AND n.unit_id = hits.unit_id " +
                "AND n.name LIKE $text ESCAPE '\\'))");
            extra.Add(("$text", "%" + EscapeLike(query.Text.Trim()) + "%"));
        }
        if (!string.IsNullOrEmpty(query.ScannerId)) { And("scanner_id = $scanner"); extra.Add(("$scanner", query.ScannerId)); }
        if (query.UnitId is { } uid) { And("unit_id = $uid"); extra.Add(("$uid", uid)); }

        var pageSize = Math.Clamp(query.PageSize, 1, 10_000);
        var page = Math.Max(0, query.Page);
        var parameters = where.With(extra.ToArray());
        var total = (await QueryAsync($"SELECT COUNT(*) FROM hits {sb}", parameters, r => r.GetInt32(0), ct).ConfigureAwait(false))[0];
        var items = await QueryAsync(
            $"SELECT {HitColumns} FROM hits {sb} ORDER BY start_time DESC, id DESC LIMIT $limit OFFSET $offset",
            parameters.Concat(new (string, object?)[] { ("$limit", pageSize), ("$offset", (long)page * pageSize) }).ToArray(),
            ReadHit, ct).ConfigureAwait(false);
        return new HitPage(items, total, page, pageSize);
    }

    /// <summary>The newest hits (page 0 = most recent).</summary>
    public Task<HitPage> RecentAsync(int page = 0, int pageSize = 100, CancellationToken ct = default) =>
        SearchAsync(new HitQuery { Page = page, PageSize = pageSize }, ct);

    public async Task<StoredHit?> GetAsync(long id, CancellationToken ct = default) =>
        (await QueryAsync($"SELECT {HitColumns} FROM hits WHERE id = $id", new (string, object?)[] { ("$id", id) }, ReadHit, ct)
            .ConfigureAwait(false)).FirstOrDefault();

    // ---------------------------------------------------------------- helpers

    private static StoredHit ReadHit(SqliteDataReader r) => new(r.GetInt64(0),
        new Hit(Parse(r.GetString(1)), Parse(r.GetString(2)), r.GetString(5), r.GetString(6), r.GetString(7),
            r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11))
        {
            ScannerId = r.GetString(3),
            ScannerName = r.GetString(4),
            UnitId = r.IsDBNull(12) ? null : r.GetInt32(12),
            RecordingPath = r.IsDBNull(13) ? null : r.GetString(13),
            Transcript = r.IsDBNull(14) ? null : r.GetString(14),
            Source = r.GetString(15),
        });

    private static string Fmt(DateTime t) => t.ToString(TimeFormat, CultureInfo.InvariantCulture);
    private static DateTime Parse(string s) => DateTime.ParseExact(s, TimeFormat, CultureInfo.InvariantCulture);
    private static TimeSpan Ms(long ms) => TimeSpan.FromMilliseconds(ms);
    private static string EscapeLike(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    /// <summary>Shared date-range / system filter.</summary>
    private readonly struct Where
    {
        private readonly List<(string, object?)> _params = new();

        public Where(DateTime? from, DateTime? to, string? system, string alias = "")
        {
            var parts = new List<string>();
            if (from is { } f) { parts.Add($"{alias}start_time >= $from"); _params.Add(("$from", Fmt(f))); }
            if (to is { } t) { parts.Add($"{alias}start_time < $to"); _params.Add(("$to", Fmt(t))); }
            if (!string.IsNullOrEmpty(system)) { parts.Add($"{alias}system = $system"); _params.Add(("$system", system)); }
            Sql = parts.Count == 0 ? "" : "WHERE " + string.Join(" AND ", parts);
        }

        public string Sql { get; }
        public (string, object?)[] With(params (string, object?)[] more) => _params.Concat(more).ToArray();
    }

    private async Task<List<T>> QueryAsync<T>(string sql, (string Name, object? Value)[] parameters,
        Func<SqliteDataReader, T> read, CancellationToken ct)
    {
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var list = new List<T>();
        await using var r = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await r.ReadAsync(ct).ConfigureAwait(false)) list.Add(read(r));
        return list;
    }

    private async Task ExecAsync(string sql, CancellationToken ct, params (string Name, object? Value)[] parameters)
    {
        await using var c = await OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Releases pooled connections so the file can be moved or deleted.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        using var c = new SqliteConnection(_connectionString);
        SqliteConnection.ClearPool(c);
    }
}
