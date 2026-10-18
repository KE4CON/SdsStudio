using System.Globalization;
using System.Text;

using SdsStudio.Protocol;

namespace SdsStudio.Services.Audio;

public sealed class HitRecorderOptions
{
    public const string RecordingExtension = ".wav";

    public required string RecordingsFolder { get; init; }
    /// <summary>Audio kept from just before a hit starts (status polling lags the audio a little).</summary>
    public TimeSpan PreRoll { get; init; } = TimeSpan.FromSeconds(2);
    /// <summary>Audio kept after the hit ends, counted in received samples.</summary>
    public TimeSpan PostRoll { get; init; } = TimeSpan.FromSeconds(1);
    /// <summary>If audio stops arriving during post-roll, the file is closed after PostRoll + this.</summary>
    public TimeSpan PostRollGrace { get; init; } = TimeSpan.FromSeconds(2);
    /// <summary>A single file is capped at this length (a stuck-open channel can't fill the disk).</summary>
    public TimeSpan MaxRecordingLength { get; init; } = TimeSpan.FromMinutes(10);
    /// <summary>Total size cap for the folder (0 = unlimited); oldest recordings go first.</summary>
    public long MaxTotalBytes { get; init; } = 2L * 1024 * 1024 * 1024;
    /// <summary>Recordings older than this are deleted (null = keep).</summary>
    public TimeSpan? MaxAge { get; init; } = TimeSpan.FromDays(30);
    /// <summary>Clock for file names (tests inject a fixed time).</summary>
    public Func<DateTime> Clock { get; init; } = () => DateTime.Now;
}

/// <summary>One saved per-hit recording — the activity store links a hit to <see cref="Path"/>.</summary>
public sealed record HitRecording(Hit Hit, string Path, DateTime Start, TimeSpan Duration, long Bytes);

/// <summary>
/// Writes one WAV per hit. Listens to <see cref="HitLogger.HitStarted"/>/<see cref="HitLogger.HitEnded"/>
/// for boundaries and to an <see cref="IPcmSource"/> for audio. A ring buffer keeps the last
/// <see cref="HitRecorderOptions.PreRoll"/> of audio so the start of a transmission isn't clipped.
/// <para>
/// HitLogger drops hits shorter than its MinimumDuration WITHOUT raising HitEnded; a recording
/// still open when the next hit starts is therefore a dropped kerchunk and is deleted.
/// </para>
/// Files: <c>&lt;folder&gt;/yyyy-MM-dd/yyyyMMdd-HHmmss_&lt;channel&gt;.wav</c>. After each save, a
/// background pass enforces <see cref="HitRecorderOptions.MaxAge"/> and
/// <see cref="HitRecorderOptions.MaxTotalBytes"/> (deleting the matching <c>.txt</c> transcripts too).
/// Never throws into the audio or polling threads — failures go to <see cref="Error"/>.
/// </summary>
public sealed class HitRecorder : IDisposable
{
    public const int MaxChannelNameLength = 60;
    public const string DateFolderFormat = "yyyy-MM-dd";
    public const string FileTimeFormat = "yyyyMMdd-HHmmss";
    private static readonly char[] ForbiddenChars = "<>:\"/\\|?*".ToCharArray();
    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly HitLogger _logger;
    private readonly IPcmSource _source;
    private readonly HitRecorderOptions _options;
    private readonly TranscriptionQueue? _transcription;
    private readonly object _lock = new();
    private int _retentionRunning;

    private short[] _ring = Array.Empty<short>();
    private int _ringStart, _ringCount;
    private int _sampleRate;

    private WavWriter? _writer;
    private DateTime _writerStart;
    private Hit? _endedHit;
    private long _postRollRemaining;
    private bool _capped;
    private CancellationTokenSource? _postRollTimer;
    private bool _disposed;

    public HitRecorder(HitLogger logger, IPcmSource source, HitRecorderOptions options, TranscriptionQueue? transcription = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _transcription = transcription;
        _logger.HitStarted += OnHitStarted;
        _logger.HitEnded += OnHitEnded;
        _source.PcmAvailable += OnPcm;
    }

    /// <summary>Raised (on a background thread) after a file is closed; carries the path for the activity store.</summary>
    public event Action<HitRecording>? RecordingSaved;
    /// <summary>Plain-language error (disk full, folder missing...). Recording continues with the next hit.</summary>
    public event Action<string>? Error;

    public bool IsRecording { get { lock (_lock) return _writer is not null; } }
    public string? CurrentPath { get { lock (_lock) return _writer?.Path; } }

    // ---- events from the scanner and the audio stream ----

    private void OnHitStarted(ScannerInfo info)
    {
        HitRecording? saved = null;
        lock (_lock)
        {
            if (_disposed) return;
            if (_writer is not null)
            {
                if (_endedHit is not null) saved = FinishLocked();  // still in post-roll: keep it
                else DiscardLocked();                              // HitLogger dropped it (too short)
            }
            try
            {
                var start = _options.Clock();
                var path = BuildPath(_options.RecordingsFolder, start, info.ChannelLabel);
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                _writer = new WavWriter(path, _sampleRate > 0 ? _sampleRate : Protocol.Audio.G711.SampleRate);
                _writerStart = start;
                _capped = false;
                WriteRingLocked();
            }
            catch (Exception ex)
            {
                _writer = null;
                RaiseError($"Could not start a recording: {ex.Message}");
            }
        }
        if (saved is not null) Published(saved);
    }

    private void OnHitEnded(Hit hit)
    {
        HitRecording? saved = null;
        lock (_lock)
        {
            if (_writer is null || _disposed) return;
            _endedHit = hit;
            long post = (long)(_options.PostRoll.TotalSeconds * Math.Max(_sampleRate, 1));
            if (post <= 0 || _capped) saved = FinishLocked();
            else
            {
                _postRollRemaining = post;
                ArmPostRollTimerLocked();
            }
        }
        if (saved is not null) Published(saved);
    }

    private void OnPcm(short[] samples, int sampleRate)
    {
        HitRecording? saved = null;
        lock (_lock)
        {
            if (_disposed || samples.Length == 0) return;
            if (sampleRate != _sampleRate) ResetRingLocked(sampleRate);
            AppendRingLocked(samples);
            if (_writer is null || _capped) return;
            try
            {
                if (_endedHit is not null)
                {
                    int take = (int)Math.Min(samples.Length, _postRollRemaining);
                    _writer.Write(samples.AsSpan(0, take));
                    _postRollRemaining -= take;
                    if (_postRollRemaining <= 0) saved = FinishLocked();
                }
                else
                {
                    _writer.Write(samples);
                    if (_writer.Duration >= _options.MaxRecordingLength) _capped = true; // keep file open until the hit ends
                }
            }
            catch (Exception ex)
            {
                DiscardLocked();
                RaiseError($"Recording failed: {ex.Message}");
            }
        }
        if (saved is not null) Published(saved);
    }

    // ---- file lifecycle (all called under _lock) ----

    private HitRecording? FinishLocked()
    {
        CancelPostRollTimerLocked();
        var writer = _writer!;
        var hit = _endedHit;
        _writer = null;
        _endedHit = null;
        try
        {
            writer.Close();
            return hit is null ? null : new HitRecording(hit, writer.Path, _writerStart, writer.Duration, writer.FileLength);
        }
        catch (Exception ex)
        {
            RaiseError($"Could not finish recording {writer.Path}: {ex.Message}");
            return null;
        }
    }

    private void DiscardLocked()
    {
        CancelPostRollTimerLocked();
        var writer = _writer;
        _writer = null;
        _endedHit = null;
        if (writer is null) return;
        try
        {
            writer.Close();
            File.Delete(writer.Path);
        }
        catch (Exception ex)
        {
            RaiseError($"Could not remove discarded recording {writer.Path}: {ex.Message}");
        }
    }

    private void ArmPostRollTimerLocked()
    {
        CancelPostRollTimerLocked();
        var cts = new CancellationTokenSource();
        _postRollTimer = cts;
        var wait = _options.PostRoll + _options.PostRollGrace;
        _ = Task.Run(async () =>
        {
            try { await Task.Delay(wait, cts.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            HitRecording? saved = null;
            lock (_lock)
            {
                if (ReferenceEquals(_postRollTimer, cts) && _writer is not null && _endedHit is not null) saved = FinishLocked();
            }
            if (saved is not null) Published(saved);
        });
    }

    private void CancelPostRollTimerLocked()
    {
        _postRollTimer?.Cancel();
        _postRollTimer?.Dispose();
        _postRollTimer = null;
    }

    private void Published(HitRecording recording)
    {
        try { RecordingSaved?.Invoke(recording); }
        catch (Exception ex) { RaiseError($"RecordingSaved handler failed: {ex.Message}"); }
        _transcription?.Enqueue(recording.Path);
        if (Interlocked.CompareExchange(ref _retentionRunning, 1, 0) == 0)
        {
            _ = Task.Run(() =>
            {
                try { ApplyRetention(recording.Path); }
                finally { Volatile.Write(ref _retentionRunning, 0); }
            });
        }
    }

    // ---- pre-roll ring buffer ----

    private void ResetRingLocked(int sampleRate)
    {
        _sampleRate = sampleRate;
        _ring = new short[Math.Max(0, (int)(_options.PreRoll.TotalSeconds * sampleRate))];
        _ringStart = _ringCount = 0;
    }

    private void AppendRingLocked(ReadOnlySpan<short> samples)
    {
        int cap = _ring.Length;
        if (cap == 0) return;
        if (samples.Length >= cap)
        {
            samples[^cap..].CopyTo(_ring);
            _ringStart = 0;
            _ringCount = cap;
            return;
        }
        foreach (var s in samples)
        {
            int idx = (_ringStart + _ringCount) % cap;
            _ring[idx] = s;
            if (_ringCount < cap) _ringCount++;
            else _ringStart = (_ringStart + 1) % cap;
        }
    }

    private void WriteRingLocked()
    {
        if (_ringCount == 0 || _writer is null) return;
        int cap = _ring.Length;
        int first = Math.Min(_ringCount, cap - _ringStart);
        _writer.Write(_ring.AsSpan(_ringStart, first));
        if (_ringCount > first) _writer.Write(_ring.AsSpan(0, _ringCount - first));
    }

    // ---- naming ----

    /// <summary><c>&lt;folder&gt;/2026-10-18/20261018-142233_Fire_Dispatch.wav</c>, made unique with -1, -2...</summary>
    public static string BuildPath(string folder, DateTime start, string channel)
    {
        var dir = System.IO.Path.Combine(folder, start.ToString(DateFolderFormat, CultureInfo.InvariantCulture));
        var stem = $"{start.ToString(FileTimeFormat, CultureInfo.InvariantCulture)}_{SanitizeFileName(channel)}";
        var path = System.IO.Path.Combine(dir, stem + HitRecorderOptions.RecordingExtension);
        for (int n = 1; File.Exists(path); n++)
            path = System.IO.Path.Combine(dir, $"{stem}-{n}{HitRecorderOptions.RecordingExtension}");
        return path;
    }

    /// <summary>
    /// Makes a channel name safe as a file name on Windows, macOS and Linux (cards get copied between
    /// machines): forbidden and control characters and whitespace become '_', repeats collapse, the
    /// length is capped, and reserved Windows device names are prefixed.
    /// </summary>
    public static string SanitizeFileName(string? name)
    {
        var sb = new StringBuilder();
        foreach (var c in (name ?? "").Normalize(NormalizationForm.FormC))
        {
            bool bad = char.IsControl(c) || char.IsWhiteSpace(c) || Array.IndexOf(ForbiddenChars, c) >= 0
                       || Array.IndexOf(System.IO.Path.GetInvalidFileNameChars(), c) >= 0;
            char ch = bad ? '_' : c;
            if (ch == '_' && sb.Length > 0 && sb[^1] == '_') continue;
            sb.Append(ch);
        }
        var result = sb.ToString().Trim('_', '.', ' ');
        if (result.Length > MaxChannelNameLength) result = result[..MaxChannelNameLength].TrimEnd('_', '.', ' ');
        if (result.Length == 0) return "unknown";
        if (ReservedWindowsNames.Contains(result)) result = "_" + result;
        return result;
    }

    // ---- disk cap ----

    /// <summary>
    /// Deletes recordings (and their transcripts) older than MaxAge, then the oldest until the folder
    /// is under MaxTotalBytes. <paramref name="keep"/> and the file being written are never deleted.
    /// Returns the number of recordings deleted. Never throws.
    /// </summary>
    public int ApplyRetention(string? keep = null)
    {
        int deleted = 0;
        try
        {
            var root = _options.RecordingsFolder;
            if (!Directory.Exists(root)) return 0;
            var current = CurrentPath;
            var files = new DirectoryInfo(root)
                .EnumerateFiles("*" + HitRecorderOptions.RecordingExtension, SearchOption.AllDirectories)
                .Select(f => (File: f, Size: f.Length + SidecarLength(f.FullName)))
                .OrderBy(f => f.File.LastWriteTimeUtc)
                .ToList();
            bool Protected(FileInfo f) =>
                PathsEqual(f.FullName, keep) || PathsEqual(f.FullName, current);

            long total = files.Sum(f => f.Size);
            var now = DateTime.UtcNow;
            foreach (var (file, size) in files)
            {
                if (Protected(file)) continue;
                bool tooOld = _options.MaxAge is { } age && now - file.LastWriteTimeUtc > age;
                bool overCap = _options.MaxTotalBytes > 0 && total > _options.MaxTotalBytes;
                if (!tooOld && !overCap) continue;
                if (TryDeleteRecording(file.FullName)) { total -= size; deleted++; }
            }
            RemoveEmptyFolders(root);
        }
        catch (Exception ex)
        {
            RaiseError($"Recording cleanup failed: {ex.Message}");
        }
        return deleted;
    }

    private static long SidecarLength(string wav)
    {
        var txt = TranscriptionQueue.TranscriptPathFor(wav);
        return File.Exists(txt) ? new FileInfo(txt).Length : 0;
    }

    private bool TryDeleteRecording(string wav)
    {
        try
        {
            File.Delete(wav);
            var txt = TranscriptionQueue.TranscriptPathFor(wav);
            if (File.Exists(txt)) File.Delete(txt);
            return true;
        }
        catch (Exception ex)
        {
            RaiseError($"Could not delete old recording {wav}: {ex.Message}");
            return false;
        }
    }

    private static void RemoveEmptyFolders(string root)
    {
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); }
            catch (IOException) { /* in use or just filled: try next time */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static bool PathsEqual(string a, string? b) =>
        b is not null && string.Equals(System.IO.Path.GetFullPath(a), System.IO.Path.GetFullPath(b),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private void RaiseError(string message)
    {
        try { Error?.Invoke(message); }
        catch (Exception) { /* a handler's bug must not break recording */ }
    }

    /// <summary>Closes any open recording (saved if its hit had ended, otherwise kept as-is) and unsubscribes.</summary>
    public void Dispose()
    {
        HitRecording? saved = null;
        lock (_lock)
        {
            if (_disposed) return;
            _logger.HitStarted -= OnHitStarted;
            _logger.HitEnded -= OnHitEnded;
            _source.PcmAvailable -= OnPcm;
            if (_writer is not null) saved = FinishLocked();
            _disposed = true;
        }
        if (saved is not null)
        {
            try { RecordingSaved?.Invoke(saved); } catch (Exception) { /* shutting down */ }
            _transcription?.Enqueue(saved.Path);
        }
    }
}
