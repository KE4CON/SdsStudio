using System.Text;

using SdsStudio.Protocol;

namespace SdsStudio.Services;

/// <summary>One transmission heard by the scanner.</summary>
public sealed record Hit(
    DateTime Start, DateTime End, string FavoritesList, string System, string Department,
    string Channel, string Frequency, string Tgid, string ServiceType)
{
    public TimeSpan Duration => End - Start;

    // Additive fields (Phase 10). Init-only so existing positional construction keeps working.
    /// <summary>Stable id of the scanner that heard the hit (e.g. "sds200-1"); empty when only one scanner.</summary>
    public string ScannerId { get; init; } = "";
    /// <summary>Friendly scanner name for display.</summary>
    public string ScannerName { get; init; } = "";
    /// <summary>Radio unit ID seen during the hit (GSI/PSI U_Id attribute), when the scanner reported one.</summary>
    public int? UnitId { get; init; }
    /// <summary>Placeholder for Phase 12 per-hit audio recordings.</summary>
    public string? RecordingPath { get; init; }
    /// <summary>Placeholder for Phase 12 speech-to-text transcripts.</summary>
    public string? Transcript { get; init; }
    /// <summary>Where the hit came from: empty = heard live; <see cref="HitSources.CardImport"/> = read from a card.</summary>
    public string Source { get; init; } = "";

    public static string CsvHeader => "Start,End,Seconds,FavoritesList,System,Department,Channel,Frequency,TGID,ServiceType";

    public string ToCsv() => string.Join(',', new[]
    {
        Start.ToString("yyyy-MM-dd HH:mm:ss"), End.ToString("yyyy-MM-dd HH:mm:ss"), ((int)Duration.TotalSeconds).ToString(),
        FavoritesList, System, Department, Channel, Frequency, Tgid, ServiceType,
    }.Select(Quote));

    private static string Quote(string s) => s.IndexOfAny(new[] { ',', '"' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}

/// <summary>Values of <see cref="Hit.Source"/>.</summary>
public static class HitSources
{
    /// <summary>Heard live (the default; stored as an empty string).</summary>
    public const string Live = "";
    /// <summary>Imported from the scanner's own activity logs / recordings on its SD card.</summary>
    public const string CardImport = "card import";
}

/// <summary>
/// Turns a stream of status snapshots (PSI pushes or GSI polling) into discrete hits:
/// a hit starts when audio unmutes on a channel and ends when it mutes or the channel changes.
/// Sentinel and ARC536 don't keep this history; it's the basis for activity reports.
/// </summary>
public sealed class HitLogger
{
    private ScannerInfo? _openInfo;
    private DateTime _openStart;
    private string _openKey = "";
    private int? _openUnitId;

    public event Action<ScannerInfo>? HitStarted;
    public event Action<Hit>? HitEnded;

    /// <summary>
    /// Raised when a sink (or the CSV file) fails. The failure is caught here so it never reaches the
    /// scanner polling loop, and the remaining sinks still receive the hit.
    /// </summary>
    public event Action<IHitSink?, Exception>? SinkFaulted;

    /// <summary>
    /// Destinations for hits, called in order. Add the local <c>ActivityStore</c> first: it is the
    /// backup-of-record; network sinks (MQTT, alerts) are best-effort.
    /// </summary>
    public List<IHitSink> Sinks { get; } = new();

    /// <summary>The most recent sink/CSV failure, for status display.</summary>
    public Exception? LastSinkError { get; private set; }

    /// <summary>Stamped onto every hit (<see cref="Hit.ScannerId"/>).</summary>
    public string ScannerId { get; init; } = "";
    /// <summary>Stamped onto every hit (<see cref="Hit.ScannerName"/>).</summary>
    public string ScannerName { get; init; } = "";

    /// <summary>Optional CSV file; created with a header, then appended.</summary>
    public string? CsvPath { get; init; }

    /// <summary>Hits shorter than this are dropped (squelch kerchunks).</summary>
    public TimeSpan MinimumDuration { get; init; } = TimeSpan.FromMilliseconds(500);

    public void Observe(ScannerInfo info, DateTime? at = null)
    {
        var now = at ?? DateTime.Now;
        var key = info.IsReceiving && info.Channel is not null
            ? $"{info.System?.Index}|{info.Department?.Index}|{info.Channel.Index}|{info.Frequency}|{info.Tgid}"
            : "";

        if (key == _openKey)
        {
            // The unit ID often arrives a moment after the channel opens; keep the latest one seen.
            if (key.Length > 0 && Activity.UnitIdParser.FromInfo(info) is { } uid) _openUnitId = uid;
            return;
        }
        Close(now);
        if (key.Length > 0)
        {
            _openKey = key;
            _openInfo = info;
            _openStart = now;
            _openUnitId = Activity.UnitIdParser.FromInfo(info);
            HitStarted?.Invoke(info);
            if (Sinks.Count > 0)
            {
                var provisional = ToHit(info, now, now, _openUnitId);
                foreach (var sink in Sinks) Safe(sink, () => sink.OnHitStarted(provisional));
            }
        }
    }

    /// <summary>Builds a hit from a status snapshot (also used for the provisional hit sent at hit start).</summary>
    public Hit ToHit(ScannerInfo i, DateTime start, DateTime end, int? unitId) =>
        new(start, end, i.MonitorList?.Name ?? "", i.System?.Name ?? "", i.Department?.Name ?? "",
            i.ChannelLabel, i.Frequency, i.Tgid, i.ServiceType)
        {
            ScannerId = ScannerId,
            ScannerName = ScannerName,
            UnitId = unitId,
        };

    private void Safe(IHitSink? sink, Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            LastSinkError = ex;
            try { SinkFaulted?.Invoke(sink, ex); }
            catch (Exception handlerEx) { LastSinkError = new AggregateException(ex, handlerEx); }
        }
    }

    /// <summary>Ends any open hit (call on disconnect).</summary>
    public void Close(DateTime? at = null)
    {
        if (_openInfo is null) return;
        var hit = ToHit(_openInfo, _openStart, at ?? DateTime.Now, _openUnitId);
        _openInfo = null;
        _openKey = "";
        _openUnitId = null;
        if (hit.Duration < MinimumDuration) return;
        // Sinks first: the local activity store is the record and must not depend on CSV or events.
        foreach (var sink in Sinks) Safe(sink, () => sink.OnHitEnded(hit));
        if (CsvPath is not null)
        {
            Safe(null, () =>
            {
                var exists = File.Exists(CsvPath);
                File.AppendAllText(CsvPath, (exists ? "" : Hit.CsvHeader + "\n") + hit.ToCsv() + "\n", Encoding.UTF8);
            });
        }
        HitEnded?.Invoke(hit);
    }
}
