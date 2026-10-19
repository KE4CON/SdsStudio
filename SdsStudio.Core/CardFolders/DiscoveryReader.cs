using System.Globalization;
using System.Text.RegularExpressions;
using SdsStudio.Core.Import;

namespace SdsStudio.Core.CardFolders;

/// <summary>
/// Reads the scanner's discovery results from the card (read-only):
/// <code>
///   BCDx36HP/discovery/Conventional/&lt;Session&gt;_Run0001/summary.log, detail.log,
///                                  225000000_FM_C100.0/ss-mm-hh_DD-MM-YYYY.wav ...
///   BCDx36HP/discovery/Trunk/&lt;Session&gt;_Run0001/summary.log, detail.log, 125_A/*.wav ...
/// </code>
/// Layouts are from SDS File Specification v2.00 (discovery directory image, [Run Info],
/// Summary_C_Log / Summary_T_Log, Detail_C_Log / Detail_T_Log, Sub Audio sheet). No real sample
/// exists yet, so the reader never throws for bad content: every line or folder it can't use is
/// recorded in the run's <see cref="ImportReport"/> with the reason, and the rest is still read.
/// </summary>
public static partial class DiscoveryReader
{
    public const string RunInfoConventionalKeyword = "RunInfo_C";
    public const string RunInfoTrunkKeyword = "RunInfo_T";
    public const string SummaryConventionalKeyword = "Summary_C_Log";
    public const string SummaryTrunkKeyword = "Summary_T_Log";
    public const string DetailConventionalKeyword = "Detail_C_Log";
    public const string DetailTrunkKeyword = "Detail_T_Log";

    [GeneratedRegex(@"^(?<session>.+)_Run(?<run>\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex RunFolderPattern();

    /// <summary>The discovery folder of a card's data root (BCDx36HP), or null when it has none.</summary>
    public static string? FindDiscoveryFolder(string dataRoot) => CardPaths.FindFolder(dataRoot, CardPaths.DiscoveryFolder);

    /// <summary>Every run folder under discovery/Conventional and discovery/Trunk, sorted by kind, session and run.</summary>
    public static IReadOnlyList<DiscoveryRunInfo> FindRuns(string dataRoot)
    {
        var root = FindDiscoveryFolder(dataRoot);
        var runs = new List<DiscoveryRunInfo>();
        foreach (var (kind, name) in new[] { (DiscoveryKind.Conventional, CardPaths.ConventionalFolder), (DiscoveryKind.Trunk, CardPaths.TrunkFolder) })
        {
            foreach (var dir in CardPaths.SubFolders(CardPaths.FindFolder(root, name)))
            {
                var folder = Path.GetFileName(dir);
                var m = RunFolderPattern().Match(folder);
                runs.Add(m.Success && int.TryParse(m.Groups["run"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var run)
                    ? new DiscoveryRunInfo(kind, dir, folder, m.Groups["session"].Value, run)
                    : new DiscoveryRunInfo(kind, dir, folder, folder, null));
            }
        }
        return runs
            .OrderBy(r => r.Kind)
            .ThenBy(r => r.SessionName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.RunNumber ?? int.MaxValue)
            .ToList();
    }

    /// <summary>Reads one run: summary.log, detail.log and the channel folders, merged into items.</summary>
    public static DiscoveryRun ReadRun(DiscoveryRunInfo info, CancellationToken ct = default)
    {
        var report = new ImportReport();
        var items = new Dictionary<string, DiscoveryItem>(StringComparer.Ordinal);
        DiscoveryRunSettings? settings = null;
        int summaryLines = 0, detailLines = 0, folders = 0;

        if (info.RunNumber is null)
            report.Note(null, $"The folder name \"{info.FolderName}\" doesn't end in _Run followed by a number; it was read anyway.");

        var summary = CardPaths.FindFile(info.FolderPath, CardPaths.SummaryLog);
        if (summary is null) report.Note(null, "This run has no summary.log, so hit counts come from detail.log or the recordings.");
        else summaryLines = ReadLog(summary, CardPaths.SummaryLog, info.Kind, items, report, ref settings, ct);

        var detail = CardPaths.FindFile(info.FolderPath, CardPaths.DetailLog);
        if (detail is null) report.Note(null, "This run has no detail.log, so there are no \"last heard\" times except from recording names.");
        else detailLines = ReadLog(detail, CardPaths.DetailLog, info.Kind, items, report, ref settings, ct);

        foreach (var dir in CardPaths.SubFolders(info.FolderPath))
        {
            ct.ThrowIfCancellationRequested();
            if (ReadChannelFolder(dir, info.Kind, items, report)) folders++;
        }

        foreach (var name in OtherFiles(info.FolderPath))
            report.Note(null, $"Ignored the file \"{name}\" (only summary.log, detail.log and channel folders are read).");

        foreach (var item in items.Values)
        {
            item.Recordings.Sort((a, b) => Nullable.Compare(a.Time, b.Time) is var c && c != 0 ? c : string.CompareOrdinal(a.Path, b.Path));
            foreach (var r in item.Recordings) if (r.Time is { } t) item.Heard(t);
        }

        var ordered = info.Kind == DiscoveryKind.Conventional
            ? items.Values.OrderBy(i => i.FrequencyHz ?? long.MaxValue).ThenBy(i => i.Tone.MatchKey, StringComparer.Ordinal)
            : items.Values.OrderBy(i => long.TryParse(i.Tgid, out var n) ? n : long.MaxValue).ThenBy(i => i.Tgid, StringComparer.Ordinal);
        var list = ordered.ToList();
        report.CountAdded(list.Count);
        return new DiscoveryRun(info, settings, list, report)
        {
            HasSummary = summary is not null,
            HasDetail = detail is not null,
            SummaryLines = summaryLines,
            DetailLines = detailLines,
            ChannelFolders = folders,
        };
    }

    private static IEnumerable<string> OtherFiles(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder).Select(Path.GetFileName).OfType<string>()
                .Where(n => !n.Equals(CardPaths.SummaryLog, StringComparison.OrdinalIgnoreCase) &&
                            !n.Equals(CardPaths.DetailLog, StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    // ---------------------------------------------------------------- logs

    /// <summary>Reads summary.log or detail.log; returns the number of lines used.</summary>
    private static int ReadLog(string path, string fileName, DiscoveryKind kind, Dictionary<string, DiscoveryItem> items,
        ImportReport report, ref DiscoveryRunSettings? settings, CancellationToken ct)
    {
        int used = 0;
        IEnumerable<(int Number, string Text)> lines;
        try { lines = CardLogLines.Read(path, ct).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Skip(null, $"Couldn't read {fileName}: {ex.Message}");
            return 0;
        }

        foreach (var (number, text) in lines)
        {
            if (text.Trim().Length == 0) continue;
            var f = CardLogLines.Split(text);
            var keyword = f[0].Trim();
            var p = f.Skip(1).ToArray();
            string? problem = keyword switch
            {
                _ when CardLogLines.IsHeader(keyword) => null,
                RunInfoConventionalKeyword or RunInfoTrunkKeyword => RunInfo(keyword, p, kind, ref settings),
                SummaryConventionalKeyword when kind == DiscoveryKind.Conventional => SummaryC(p, items),
                SummaryTrunkKeyword when kind == DiscoveryKind.Trunk => SummaryT(p, items),
                DetailConventionalKeyword when kind == DiscoveryKind.Conventional => DetailC(p, items),
                DetailTrunkKeyword when kind == DiscoveryKind.Trunk => DetailT(p, items),
                SummaryConventionalKeyword or SummaryTrunkKeyword or DetailConventionalKeyword or DetailTrunkKeyword =>
                    $"a {keyword} line in a {kind} run",
                _ => $"unknown line type \"{Shorten(keyword)}\"",
            };
            if (problem is null) { used++; continue; }
            report.Skip(number, $"{fileName}: {problem} — skipped.");
        }
        return used;
    }

    private static string? RunInfo(string keyword, string[] p, DiscoveryKind kind, ref DiscoveryRunSettings? settings)
    {
        var lineKind = keyword == RunInfoConventionalKeyword ? DiscoveryKind.Conventional : DiscoveryKind.Trunk;
        if (lineKind != kind) return $"a {keyword} line in a {kind} run";
        settings ??= new DiscoveryRunSettings(kind, p);
        return null;
    }

    // Summary_C_Log  Freq  AudioOption  Modulation  Duration  Hits  Name  Type  Known  Avoid
    private static string? SummaryC(string[] p, Dictionary<string, DiscoveryItem> items)
    {
        if (!Frequency.TryParseHz(Get(p, 0), out var hz)) return $"frequency \"{Shorten(Get(p, 0))}\" is not a number of Hz";
        var tone = DiscoveryTone.ParseLogOption(Get(p, 1));
        var item = Conventional(items, hz, tone);
        item.Sources.Add("summary");
        SetIfEmpty(item.Modulation, Get(p, 2), v => item.Modulation = v);
        if (TryInt(Get(p, 3), out var dur)) item.SummaryDurationSeconds = dur;
        if (TryInt(Get(p, 4), out var hits)) item.SummaryHits = (item.SummaryHits ?? 0) + hits;
        SetIfEmpty(item.Name, Get(p, 5), v => item.Name = v);
        SetIfEmpty(item.Type, Get(p, 6), v => item.Type = v);
        if (Flag(Get(p, 7)) is { } known) item.Known = known;
        if (Flag(Get(p, 8)) is { } avoid) item.Avoid = avoid;
        return null;
    }

    // Summary_T_Log  TGID  AudioMode  Duration  Hits  Name  Known  Avoid
    private static string? SummaryT(string[] p, Dictionary<string, DiscoveryItem> items)
    {
        var tgid = Get(p, 0).Trim();
        if (tgid.Length == 0) return "no TGID";
        var item = Trunk(items, tgid);
        item.Sources.Add("summary");
        SetIfEmpty(item.AudioMode, Get(p, 1), v => item.AudioMode = v);
        if (TryInt(Get(p, 2), out var dur)) item.SummaryDurationSeconds = dur;
        if (TryInt(Get(p, 3), out var hits)) item.SummaryHits = (item.SummaryHits ?? 0) + hits;
        SetIfEmpty(item.Name, Get(p, 4), v => item.Name = v);
        if (Flag(Get(p, 5)) is { } known) item.Known = known;
        if (Flag(Get(p, 6)) is { } avoid) item.Avoid = avoid;
        return null;
    }

    // Detail_C_Log  Time  Freq  AudioOption  Modulation  Duration  Name  Type
    private static string? DetailC(string[] p, Dictionary<string, DiscoveryItem> items)
    {
        if (!Frequency.TryParseHz(Get(p, 1), out var hz)) return $"frequency \"{Shorten(Get(p, 1))}\" is not a number of Hz";
        var item = Conventional(items, hz, DiscoveryTone.ParseLogOption(Get(p, 2)));
        item.Sources.Add("detail");
        item.DetailCount++;
        if (CardTimeNames.TryParseLogTime(Get(p, 0), out var t)) item.Heard(t);
        SetIfEmpty(item.Modulation, Get(p, 3), v => item.Modulation = v);
        SetIfEmpty(item.Name, Get(p, 5), v => item.Name = v);
        SetIfEmpty(item.Type, Get(p, 6), v => item.Type = v);
        return null;
    }

    // Detail_T_Log  Time  TGID  AudioMode  Duration  UnitID  Reserve  Name  NAC/ColorCode/RAN/Area  TDMASlot
    private static string? DetailT(string[] p, Dictionary<string, DiscoveryItem> items)
    {
        var tgid = Get(p, 1).Trim();
        if (tgid.Length == 0) return "no TGID";
        var item = Trunk(items, tgid);
        item.Sources.Add("detail");
        item.DetailCount++;
        if (CardTimeNames.TryParseLogTime(Get(p, 0), out var t)) item.Heard(t);
        SetIfEmpty(item.AudioMode, Get(p, 2), v => item.AudioMode = v);
        // Spec: "1-16777215, 0 (if HP-1 did not detected Unit ID)".
        if (long.TryParse(Get(p, 4).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var uid) && uid > 0) item.UnitIds.Add(uid);
        SetIfEmpty(item.Name, Get(p, 6), v => item.Name = v);
        var code = Get(p, 7).Trim();
        if (code.Length > 0 && !code.Equals("None", StringComparison.OrdinalIgnoreCase)) item.DigitalCode = code;
        var slot = Get(p, 8).Trim();
        if (slot.Length > 0 && !slot.Equals("None", StringComparison.OrdinalIgnoreCase)) item.TdmaSlot = slot;
        return null;
    }

    // ---------------------------------------------------------------- channel folders

    /// <summary>Conventional "225000000_FM_C100.0" / "25000000_AM_None"; trunk "125_A". Returns true when used.</summary>
    private static bool ReadChannelFolder(string dir, DiscoveryKind kind, Dictionary<string, DiscoveryItem> items, ImportReport report)
    {
        var name = Path.GetFileName(dir);
        var parts = name.Split('_');
        DiscoveryItem item;
        if (kind == DiscoveryKind.Conventional)
        {
            if (!Frequency.TryParseHz(parts[0], out var hz))
            {
                report.Skip(null, $"Folder \"{name}\": doesn't start with a frequency in Hz — skipped.");
                return false;
            }
            // Frequency + Modulation + CTCSS/DCS/NAC/ColorCode/RAN/Area; the tone part may be absent.
            var tone = DiscoveryTone.ParseFolderPart(parts.Length > 2 ? string.Join('_', parts.Skip(2)) : "");
            if (tone.Kind == DiscoveryToneKind.Unknown)
                report.Warn(null, $"Folder \"{name}\": the tone part \"{tone.Raw}\" isn't one the spec lists; the channel is shown with that text.");
            item = Conventional(items, hz, tone);
            if (parts.Length > 1) SetIfEmpty(item.Modulation, parts[1], v => item.Modulation = v);
        }
        else
        {
            var tgid = parts[0].Trim();
            if (tgid.Length == 0)
            {
                report.Skip(null, $"Folder \"{name}\": no talkgroup ID in the name — skipped.");
                return false;
            }
            item = Trunk(items, tgid);
            if (parts.Length > 1) item.FolderSuffix = string.Join('_', parts.Skip(1));
        }
        item.FolderName = name;
        item.Sources.Add("folder");

        IReadOnlyList<string> files;
        try { files = Directory.EnumerateFiles(dir).OrderBy(f => f, StringComparer.Ordinal).ToList(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            report.Warn(null, $"Folder \"{name}\": couldn't list its recordings: {ex.Message}");
            return true;
        }
        foreach (var f in files)
        {
            var fileName = Path.GetFileName(f);
            if (!string.Equals(Path.GetExtension(f), CardPaths.WavExtension, StringComparison.OrdinalIgnoreCase))
            {
                report.Note(null, $"Folder \"{name}\": ignored \"{fileName}\" (not a .wav recording).");
                continue;
            }
            DateTime? time = CardTimeNames.TryParseRecordingName(fileName, out var t) ? t : null;
            if (time is null) report.Warn(null, $"Folder \"{name}\": recording \"{fileName}\" has no time stamp in its name; it is listed without a time.");
            item.Recordings.Add(new DiscoveryRecording(f, time));
        }
        return true;
    }

    // ---------------------------------------------------------------- helpers

    private static DiscoveryItem Conventional(Dictionary<string, DiscoveryItem> items, long hz, DiscoveryTone tone)
    {
        var key = $"{hz}|{tone.MatchKey}";
        if (!items.TryGetValue(key, out var item))
        {
            item = new DiscoveryItem(DiscoveryKind.Conventional, key) { FrequencyHz = hz, Tone = tone };
            items[key] = item;
        }
        else if (!item.Tone.ToneLockout && tone.ToneLockout) item.Tone = item.Tone with { ToneLockout = true };
        return item;
    }

    private static DiscoveryItem Trunk(Dictionary<string, DiscoveryItem> items, string tgid)
    {
        if (!items.TryGetValue(tgid, out var item))
        {
            item = new DiscoveryItem(DiscoveryKind.Trunk, tgid) { Tgid = tgid };
            items[tgid] = item;
        }
        return item;
    }

    private static string Get(string[] p, int i) => i < p.Length ? p[i] : "";

    private static bool TryInt(string s, out int v) =>
        int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v);

    /// <summary>The spec's Known/Avoid columns: 1 / 0.</summary>
    private static bool? Flag(string s) => s.Trim() switch { "1" => true, "0" => false, _ => null };

    private static void SetIfEmpty(string current, string value, Action<string> set)
    {
        var v = value.Trim();
        if (current.Length == 0 && v.Length > 0) set(v);
    }

    private static string Shorten(string s) => s.Length > 40 ? s[..40] + "…" : s;
}
