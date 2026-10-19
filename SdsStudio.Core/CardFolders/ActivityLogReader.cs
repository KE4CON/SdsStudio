using System.Globalization;
using System.Text.RegularExpressions;

namespace SdsStudio.Core.CardFolders;

/// <summary>One talkgroup call read from an activity_log file.</summary>
/// <param name="Line">1-based line number in the file.</param>
/// <param name="Text">The line exactly as read (used to recognise it on a later import).</param>
public sealed record ActivityLogEntry(int Line, string Text, DateTime Time, string Talkgroup, int? UnitId, string Message, string Data);

/// <summary>A line of an activity log that was not imported, and why.</summary>
public sealed record ActivityLogSkip(int Line, string Reason);

/// <summary>One activity_log file as read.</summary>
public sealed record ActivityLogFile(string Path, DateTime? Started, string SystemName,
    IReadOnlyList<ActivityLogEntry> Entries, IReadOnlyList<ActivityLogSkip> Skipped, int HeaderLines)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// Reads the scanner's activity_log/*.log files ("YYYY-MM-DD_hh-mm-ss_SystemName.log").
///
/// THE LINE FORMAT IS NOT IN THE FILE SPECIFICATION — it gives only the folder and file names. The
/// closest documented format is the Remote Command Specification's Activity Log analyze output
/// (<c>AST,ACTIVITY_LOG,[Time],[Data],[Message],[Description1-5]</c>, time "MM/DD/YYYY hh:mm:ss",
/// descriptions such as "Tid:", "Uid:", "Gad:", "Sad:"), so lines are read on that assumption, as
/// tolerantly as possible:
/// <list type="bullet">
/// <item>fields split on TAB, else on commas (<see cref="CardLogLines.Split"/>);</item>
/// <item>the time is the first field (or any text) in "MM/DD/YYYY hh:mm:ss" form;</item>
/// <item>a line is a talkgroup call when it carries "Tid:" (Motorola, EDACS, LTR, DMR) or "Gad:" (P25);
/// the unit is "Uid:" / "Sad:" / "Uid Src:" when present;</item>
/// <item>everything else (control-channel messages, unreadable lines) is skipped with a reason.</item>
/// </list>
/// Listed in CLAUDE.md "Unverified on hardware" until a real file is seen.
/// </summary>
public static partial class ActivityLogReader
{
    [GeneratedRegex(@"\b(?<t>\d{1,2}/\d{1,2}/\d{4}\s+\d{1,2}:\d{2}:\d{2})\b")]
    private static partial Regex AnyTimePattern();

    /// <summary>Talkgroup: "Tid:" (Motorola/EDACS/LTR/DMR) or "Gad:" (P25 group address), value up to the next separator.</summary>
    [GeneratedRegex(@"(?<![A-Za-z])(?:Tid|Gad)\s*:\s*(?<v>[0-9A-Fa-f][0-9A-Za-z\-]*)")]
    private static partial Regex TalkgroupPattern();

    /// <summary>Unit: "Uid:" / "Uid Src:" (Motorola, EDACS, DMR) or "Sad:" (P25 source address).</summary>
    [GeneratedRegex(@"(?<![A-Za-z])(?:Uid(?:\s+Src)?|Sad)\s*:\s*(?<v>\d+)")]
    private static partial Regex UnitPattern();

    public const string NoTimeReason = "no date and time (MM/DD/YYYY hh:mm:ss) on the line";
    public const string NotACallReason = "not a talkgroup call (no Tid: or Gad: on the line)";

    /// <summary>The activity_log folder of a card's data root, or null.</summary>
    public static string? FindFolder(string dataRoot) => CardPaths.FindFolder(dataRoot, CardPaths.ActivityLogFolder);

    /// <summary>Every *.log file in activity_log, sorted by name (= by start time).</summary>
    public static IReadOnlyList<string> FindFiles(string dataRoot) =>
        CardPaths.FilesWithExtension(FindFolder(dataRoot), CardPaths.ActivityLogExtension);

    /// <summary>Reads one file. Throws only for I/O errors (the caller reports them).</summary>
    public static ActivityLogFile Read(string path, CancellationToken ct = default)
    {
        var entries = new List<ActivityLogEntry>();
        var skipped = new List<ActivityLogSkip>();
        int headers = 0;
        CardTimeNames.TryParseActivityLogName(Path.GetFileName(path), out var started, out var system);
        bool named = started != default;

        foreach (var (number, text) in CardLogLines.Read(path, ct))
        {
            if (text.Trim().Length == 0) continue;
            var fields = CardLogLines.Split(text);
            if (CardLogLines.IsHeader(fields[0].Trim())) { headers++; continue; }
            if (ParseLine(number, text, fields) is { } entry) entries.Add(entry);
            else skipped.Add(new ActivityLogSkip(number, FindTime(fields, text) is null ? NoTimeReason : NotACallReason));
        }
        return new ActivityLogFile(path, named ? started : null, system, entries, skipped, headers);
    }

    /// <summary>Parses one line; null when it is not a timed talkgroup call.</summary>
    public static ActivityLogEntry? ParseLine(int number, string text, string[]? fields = null)
    {
        fields ??= CardLogLines.Split(text);
        if (FindTime(fields, text) is not { } time) return null;
        var tg = TalkgroupPattern().Match(text);
        if (!tg.Success) return null;
        var unit = UnitPattern().Match(text);
        int? uid = unit.Success && int.TryParse(unit.Groups["v"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var u) && u > 0 ? u : null;
        // [Time],[Data],[Message],... — Data and Message are the next two fields when the line splits that way.
        var timeIndex = Array.FindIndex(fields, f => CardTimeNames.TryParseLogTime(f, out _));
        string data = "", message = "";
        if (timeIndex >= 0)
        {
            data = timeIndex + 1 < fields.Length ? fields[timeIndex + 1].Trim() : "";
            message = timeIndex + 2 < fields.Length ? fields[timeIndex + 2].Trim() : "";
            if (message.Contains(':')) message = ""; // that's already a description, not a message name
        }
        return new ActivityLogEntry(number, text, time, tg.Groups["v"].Value, uid, message, data);
    }

    private static DateTime? FindTime(string[] fields, string text)
    {
        foreach (var f in fields)
            if (CardTimeNames.TryParseLogTime(f, out var t)) return t;
        var m = AnyTimePattern().Match(text);
        return m.Success && DateTime.TryParseExact(Regex.Replace(m.Groups["t"].Value, @"\s+", " "),
            new[] { "M/d/yyyy H:mm:ss", CardTimeNames.LogTimeFormat }, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var any)
            ? DateTime.SpecifyKind(any, DateTimeKind.Local) : null;
    }
}
