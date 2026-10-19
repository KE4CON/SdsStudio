using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SdsStudio.Core;
using SdsStudio.Core.CardFolders;
using SdsStudio.Services.Audio;

namespace SdsStudio.Services.Activity;

/// <summary>Something on the card that was not imported, and why. <paramref name="Count"/> &gt; 1 groups many lines with one reason.</summary>
public sealed record CardImportSkip(string Where, string Reason, int Count = 1)
{
    public override string ToString() => Count > 1 ? $"{Where}: {Count} lines — {Reason}" : $"{Where}: {Reason}";
}

/// <summary>What one "Import from card" did.</summary>
public sealed class CardActivityImportResult
{
    public string ScannerId { get; init; } = "";
    public string ScannerName { get; init; } = "";
    public string Esn { get; init; } = "";
    public string RecordingsFolder { get; init; } = "";

    public int LogFiles { get; set; }
    public int LogCallsFound { get; set; }
    public int LogCallsImported { get; set; }
    public int LogCallsAlreadyImported { get; set; }
    public int RecordingsFound { get; set; }
    public int RecordingsImported { get; set; }
    public int RecordingsAlreadyImported { get; set; }
    public List<CardImportSkip> Skipped { get; } = new();
    public List<string> Notes { get; } = new();
    /// <summary>Start time of the earliest / latest hit imported by this run (null when nothing was imported).</summary>
    public DateTime? Earliest { get; private set; }
    public DateTime? Latest { get; private set; }

    internal void NoteImported(DateTime start)
    {
        if (Earliest is null || start < Earliest) Earliest = start;
        if (Latest is null || start > Latest) Latest = start;
    }

    /// <summary>Lines and files skipped, counting grouped lines one by one.</summary>
    public int SkippedCount => Skipped.Sum(s => s.Count);
    public int Imported => LogCallsImported + RecordingsImported;
    public int AlreadyImported => LogCallsAlreadyImported + RecordingsAlreadyImported;

    public string Summary =>
        $"{Plural(LogFiles, "activity log", "activity logs")} read: {Plural(LogCallsImported, "call", "calls")} imported" +
        (LogCallsAlreadyImported > 0 ? $" ({LogCallsAlreadyImported} already imported)" : "") +
        $"; {Plural(RecordingsImported, "recording", "recordings")} imported" +
        (RecordingsAlreadyImported > 0 ? $" ({RecordingsAlreadyImported} already imported)" : "") +
        $"; {SkippedCount} skipped.";

    public override string ToString() => string.Join(Environment.NewLine,
        new[] { Summary }.Concat(Skipped.Select(s => "Skipped — " + s)).Concat(Notes.Select(n => "Note — " + n)));

    internal static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}

/// <summary>
/// Imports the scanner's own activity logs and recordings from its SD card into the activity
/// database, so history recorded while SDS Studio was not connected shows on the Activity tab.
/// <list type="bullet">
/// <item>activity_log/*.log → one hit per talkgroup call (see <see cref="ActivityLogReader"/> — the
/// line format is not in the spec and is read on an assumption);</item>
/// <item>audio/user_rec, audio/inner_rec and alert/*.wav → one hit per recording, the file COPIED into
/// the app's recordings folder (under <see cref="ImportFolderName"/>) — never linked to the card;</item>
/// <item>every hit is marked <see cref="HitSources.CardImport"/> and tagged with the radio's model and ESN
/// from scanner.inf.</item>
/// </list>
/// Idempotent: each line / file gets an import key (radio + path + content), stored under a unique index,
/// so importing the same card again adds nothing. The card is only read.
/// </summary>
public sealed class CardActivityImporter
{
    /// <summary>Card recordings are copied to &lt;recordings folder&gt;/card-import/&lt;radio&gt;/&lt;path on the card&gt;.</summary>
    public const string ImportFolderName = "card-import";
    public const string ScannerIdPrefix = "card:";
    public const string UnknownEsn = "unknown";
    public const string RecordingsSystem = "Card recordings";

    private readonly ActivityStore _store;
    private readonly string _recordingsFolder;
    private readonly Func<DateTime> _utcNow;

    /// <param name="recordingsFolder">The app's recordings folder (<see cref="AudioSettings.EffectiveRecordingsFolder"/>).</param>
    public CardActivityImporter(ActivityStore store, string recordingsFolder, Func<DateTime>? utcNow = null)
    {
        _store = store;
        _recordingsFolder = recordingsFolder;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
    }

    public static string DepartmentFor(CardRecordingKind kind) => kind switch
    {
        CardRecordingKind.User => "User recordings",
        CardRecordingKind.Replay => "Replay recordings",
        _ => "Alert recordings",
    };

    public async Task<CardActivityImportResult> ImportAsync(SdCard card, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var info = await Task.Run(() => CardInfo.Read(card, ct), ct).ConfigureAwait(false);
        var esn = info.Esn.Length > 0 ? info.Esn : UnknownEsn;
        var result = new CardActivityImportResult
        {
            ScannerId = ScannerIdPrefix + esn,
            ScannerName = info.ModelName.Length > 0 ? info.ModelName : "Scanner",
            Esn = info.Esn,
            RecordingsFolder = Path.Combine(_recordingsFolder, ImportFolderName, HitRecorder.SanitizeFileName(esn)),
        };
        if (!info.HasScannerInfo)
            result.Notes.Add("This card has no readable scanner.inf, so the imported hits are tagged with an unknown radio. " +
                             "Importing the same card again still won't duplicate anything.");

        await ImportLogsAsync(card, result, progress, ct).ConfigureAwait(false);
        await ImportRecordingsAsync(card, result, progress, ct).ConfigureAwait(false);

        if (result.LogFiles == 0 && result.RecordingsFound == 0)
            result.Notes.Add("Nothing to import: the card's activity_log, audio and alert folders are empty or missing.");
        return result;
    }

    // ---------------------------------------------------------------- activity logs

    private async Task ImportLogsAsync(SdCard card, CardActivityImportResult result, IProgress<string>? progress, CancellationToken ct)
    {
        foreach (var path in ActivityLogReader.FindFiles(card.DataRoot))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Relative(card, path);
            progress?.Report($"Reading {rel}…");
            ActivityLogFile file;
            try { file = await Task.Run(() => ActivityLogReader.Read(path, ct), ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result.Skipped.Add(new CardImportSkip(rel, $"couldn't be read: {ex.Message}"));
                continue;
            }
            result.LogFiles++;
            if (file.Started is null)
                result.Notes.Add($"{rel}: the name isn't YYYY-MM-DD_hh-mm-ss_SystemName.log, so the system name is unknown.");

            foreach (var group in file.Skipped.GroupBy(s => s.Reason))
            {
                var lines = group.Select(s => s.Line).ToList();
                var shown = string.Join(", ", lines.Take(5)) + (lines.Count > 5 ? ", …" : "");
                result.Skipped.Add(new CardImportSkip($"{rel} line{(lines.Count == 1 ? "" : "s")} {shown}", group.Key, lines.Count));
            }

            var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
            var batch = new List<(Hit, string)>();
            foreach (var e in file.Entries)
            {
                var hash = Hash(e.Text);
                var n = occurrences[hash] = occurrences.GetValueOrDefault(hash) + 1;
                var key = $"{result.ScannerId}|{rel}|{hash}|{n.ToString(CultureInfo.InvariantCulture)}";
                var hit = new Hit(e.Time, e.Time, "", file.SystemName, "", $"TGID {e.Talkgroup}", "", e.Talkgroup, "")
                {
                    ScannerId = result.ScannerId,
                    ScannerName = result.ScannerName,
                    UnitId = e.UnitId,
                    Source = HitSources.CardImport,
                };
                batch.Add((hit, key));
            }
            result.LogCallsFound += batch.Count;
            var inserted = batch.Count == 0 ? 0 : await _store.InsertImportedManyAsync(batch, ct).ConfigureAwait(false);
            if (inserted > 0) foreach (var (h, _) in batch) result.NoteImported(h.Start);
            result.LogCallsImported += inserted;
            result.LogCallsAlreadyImported += batch.Count - inserted;
        }
    }

    // ---------------------------------------------------------------- recordings

    private async Task ImportRecordingsAsync(SdCard card, CardActivityImportResult result, IProgress<string>? progress, CancellationToken ct)
    {
        var recordings = await Task.Run(() => CardRecordings.Find(card.DataRoot), ct).ConfigureAwait(false);
        result.RecordingsFound = recordings.Count;
        var unplayable = 0;
        foreach (var rec in recordings)
        {
            ct.ThrowIfCancellationRequested();
            if (rec.Start is not { } start)
            {
                result.Skipped.Add(new CardImportSkip(rec.RelativePath, $"no start time: {rec.Problem}"));
                continue;
            }
            if (rec.Problem is not null) result.Notes.Add($"{rec.RelativePath}: {rec.Problem}.");

            long size;
            try { size = new FileInfo(rec.Path).Length; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result.Skipped.Add(new CardImportSkip(rec.RelativePath, $"couldn't be read: {ex.Message}"));
                continue;
            }
            var key = $"{result.ScannerId}|{rec.RelativePath}|{size.ToString(CultureInfo.InvariantCulture)}";
            if (await _store.HasImportKeyAsync(key, ct).ConfigureAwait(false))
            {
                result.RecordingsAlreadyImported++;
                continue;
            }

            progress?.Report($"Copying {rec.RelativePath}…");
            var header = WavInfo.TryRead(rec.Path, out var wavProblem);
            if (header is null)
            {
                result.Skipped.Add(new CardImportSkip(rec.RelativePath, $"not a readable WAV file ({wavProblem})"));
                continue;
            }
            if (!header.IsPcm16) unplayable++;

            string dest;
            try { dest = await CopyAsync(rec, result.RecordingsFolder, size, ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result.Skipped.Add(new CardImportSkip(rec.RelativePath, $"couldn't be copied to the recordings folder: {ex.Message}"));
                continue;
            }

            var hit = new Hit(start, start + header.Duration, "", RecordingsSystem, DepartmentFor(rec.Kind),
                Path.GetFileNameWithoutExtension(rec.FileName), "", "", "")
            {
                ScannerId = result.ScannerId,
                ScannerName = result.ScannerName,
                RecordingPath = dest,
                Source = HitSources.CardImport,
            };
            if (await _store.InsertImportedAsync(hit, key, ct).ConfigureAwait(false)) { result.RecordingsImported++; result.NoteImported(start); }
            else result.RecordingsAlreadyImported++;
        }
        if (unplayable > 0)
            result.Notes.Add($"{CardActivityImportResult.Plural(unplayable, "recording is", "recordings are")} not 16-bit PCM, so SDS Studio can't play " +
                             "them; they were still copied — open them from the recordings folder with another player.");
    }

    /// <summary>
    /// Copies a card recording to &lt;folder&gt;/&lt;path on the card&gt; (same size already there = reuse). The copy's
    /// time is set to now so the recordings folder's age limit counts from the import, not from the
    /// day the radio recorded it (otherwise old card recordings would be deleted at once).
    /// </summary>
    private async Task<string> CopyAsync(CardRecording rec, string folder, long size, CancellationToken ct)
    {
        var dest = Path.Combine(new[] { folder }.Concat(rec.RelativePath.Split('/').Select(HitRecorder.SanitizeFileName)).ToArray());
        if (!dest.EndsWith(CardPaths.WavExtension, StringComparison.OrdinalIgnoreCase)) dest += CardPaths.WavExtension;
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        if (!(File.Exists(dest) && new FileInfo(dest).Length == size))
        {
            var tmp = dest + ".part";
            await using (var src = new FileStream(rec.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true))
            await using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                await src.CopyToAsync(dst, ct).ConfigureAwait(false);
            File.Move(tmp, dest, overwrite: true);
        }
        File.SetLastWriteTimeUtc(dest, _utcNow());
        return dest;
    }

    private static string Relative(SdCard card, string path) => Path.GetRelativePath(card.DataRoot, path).Replace('\\', '/');

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];
}
