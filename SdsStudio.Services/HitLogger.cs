using System.Text;

using SdsStudio.Protocol;

namespace SdsStudio.Services;

/// <summary>One transmission heard by the scanner.</summary>
public sealed record Hit(
    DateTime Start, DateTime End, string FavoritesList, string System, string Department,
    string Channel, string Frequency, string Tgid, string ServiceType)
{
    public TimeSpan Duration => End - Start;

    public static string CsvHeader => "Start,End,Seconds,FavoritesList,System,Department,Channel,Frequency,TGID,ServiceType";

    public string ToCsv() => string.Join(',', new[]
    {
        Start.ToString("yyyy-MM-dd HH:mm:ss"), End.ToString("yyyy-MM-dd HH:mm:ss"), ((int)Duration.TotalSeconds).ToString(),
        FavoritesList, System, Department, Channel, Frequency, Tgid, ServiceType,
    }.Select(Quote));

    private static string Quote(string s) => s.IndexOfAny(new[] { ',', '"' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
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

    public event Action<ScannerInfo>? HitStarted;
    public event Action<Hit>? HitEnded;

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

        if (key == _openKey) return;
        Close(now);
        if (key.Length > 0)
        {
            _openKey = key;
            _openInfo = info;
            _openStart = now;
            HitStarted?.Invoke(info);
        }
    }

    /// <summary>Ends any open hit (call on disconnect).</summary>
    public void Close(DateTime? at = null)
    {
        if (_openInfo is null) return;
        var i = _openInfo;
        var hit = new Hit(_openStart, at ?? DateTime.Now, i.MonitorList?.Name ?? "", i.System?.Name ?? "",
            i.Department?.Name ?? "", i.ChannelLabel, i.Frequency, i.Tgid, i.ServiceType);
        _openInfo = null;
        _openKey = "";
        if (hit.Duration < MinimumDuration) return;
        if (CsvPath is not null)
        {
            var exists = File.Exists(CsvPath);
            File.AppendAllText(CsvPath, (exists ? "" : Hit.CsvHeader + "\n") + hit.ToCsv() + "\n", Encoding.UTF8);
        }
        HitEnded?.Invoke(hit);
    }
}
