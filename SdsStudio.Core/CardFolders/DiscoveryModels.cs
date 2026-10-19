using SdsStudio.Core.Import;

namespace SdsStudio.Core.CardFolders;

/// <summary>Conventional (frequencies) or Trunk (talkgroups) discovery.</summary>
public enum DiscoveryKind { Conventional, Trunk }

/// <summary>
/// One discovery run folder on the card: discovery/&lt;Conventional|Trunk&gt;/&lt;Session&gt;_Run&lt;nnnn&gt;.
/// The spec: "Sessionxxxx is Session name" — the part before "_Run" is the session's name.
/// </summary>
public sealed record DiscoveryRunInfo(DiscoveryKind Kind, string FolderPath, string FolderName, string SessionName, int? RunNumber)
{
    public string Label => RunNumber is { } n ? $"{SessionName} — run {n}" : SessionName;
}

/// <summary>A recording found in a discovered channel's folder.</summary>
public sealed record DiscoveryRecording(string Path, DateTime? Time)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// The first line of summary.log ("RunInfo_C" / "RunInfo_T"): what the scanner needs to resume the
/// run. Fields are kept raw; the few the UI shows are read by name.
/// </summary>
public sealed record DiscoveryRunSettings(DiscoveryKind Kind, IReadOnlyList<string> Fields)
{
    private string F(int i) => i < Fields.Count ? Fields[i].Trim() : "";

    public string Latitude => F(0);
    public string Longitude => F(1);
    public string Range => F(2);
    /// <summary>Conventional: Lower (Hz).</summary>
    public string Lower => Kind == DiscoveryKind.Conventional ? F(3) : "";
    /// <summary>Conventional: Upper (Hz).</summary>
    public string Upper => Kind == DiscoveryKind.Conventional ? F(4) : "";
    /// <summary>Conventional: AUTO/AM/NFM/FM/WFM/FMB.</summary>
    public string Modulation => Kind == DiscoveryKind.Conventional ? F(5) : "";
    /// <summary>Trunk: Fav Name (favorites list name, or empty when the run used the HPDB).</summary>
    public string FavoritesListName => Kind == DiscoveryKind.Trunk ? F(7) : "";
    /// <summary>Trunk: System Name.</summary>
    public string SystemName => Kind == DiscoveryKind.Trunk ? F(8) : "";
    /// <summary>Trunk: System Type (Motorola, P25Standard, ...).</summary>
    public string SystemType => Kind == DiscoveryKind.Trunk ? F(10) : "";
    /// <summary>Trunk: Site Name.</summary>
    public string SiteName => Kind == DiscoveryKind.Trunk ? F(12) : "";

    /// <summary>One line for the UI.</summary>
    public string Describe()
    {
        if (Kind == DiscoveryKind.Conventional)
        {
            var range = Frequency.TryParseHz(Lower, out var lo) && Frequency.TryParseHz(Upper, out var hi)
                ? $"{Frequency.FormatMHz(lo)}–{Frequency.FormatMHz(hi)} MHz" : "";
            return string.Join(" · ", new[] { range, Modulation }.Where(s => s.Length > 0));
        }
        return string.Join(" · ", new[] { SystemName, SiteName, SystemType, FavoritesListName.Length > 0 ? $"list {FavoritesListName}" : "" }
            .Where(s => s.Length > 0));
    }
}

/// <summary>
/// One channel (Conventional) or talkgroup (Trunk) found by a discovery run, merged from
/// summary.log, detail.log and its folder of recordings. Every value is optional because any of
/// the three may be missing or unreadable.
/// </summary>
public sealed class DiscoveryItem
{
    public DiscoveryItem(DiscoveryKind kind, string key) { Kind = kind; Key = key; }

    public DiscoveryKind Kind { get; }
    /// <summary>"&lt;Hz&gt;|&lt;tone key&gt;" for conventional, the TGID for trunk.</summary>
    public string Key { get; }

    public long? FrequencyHz { get; internal set; }
    public string Tgid { get; internal set; } = "";
    /// <summary>AM/NFM/FM/WFM/FMB (conventional).</summary>
    public string Modulation { get; internal set; } = "";
    public DiscoveryTone Tone { get; internal set; } = DiscoveryTone.None;
    /// <summary>ANALOG/DIGITAL (trunk).</summary>
    public string AudioMode { get; internal set; } = "";
    /// <summary>Name from the database when the scanner recognized the channel.</summary>
    public string Name { get; internal set; } = "";
    /// <summary>Conventional Type: S (site frequency) or C (conventional frequency).</summary>
    public string Type { get; internal set; } = "";
    /// <summary>Known: true = already in the database, false = new found.</summary>
    public bool? Known { get; internal set; }
    public bool? Avoid { get; internal set; }
    /// <summary>Hits from summary.log; null when summary.log had no line for this item.</summary>
    public int? SummaryHits { get; internal set; }
    /// <summary>Duration from summary.log (spec range 0-600).</summary>
    public int? SummaryDurationSeconds { get; internal set; }
    /// <summary>Number of detail.log lines for this item.</summary>
    public int DetailCount { get; internal set; }
    public DateTime? FirstHeard { get; internal set; }
    public DateTime? LastHeard { get; internal set; }
    /// <summary>Trunk detail: unit IDs seen (0 = "did not detect" is left out).</summary>
    public SortedSet<long> UnitIds { get; } = new();
    /// <summary>Trunk detail: site names seen.</summary>
    public SortedSet<string> SiteNames { get; } = new(StringComparer.Ordinal);
    /// <summary>Trunk detail: the NAC / Color Code / RAN / Area column, as written.</summary>
    public string DigitalCode { get; internal set; } = "";
    /// <summary>Trunk detail: TDMA slot 1/2/None.</summary>
    public string TdmaSlot { get; internal set; } = "";
    /// <summary>The channel folder's name, when there is one.</summary>
    public string FolderName { get; internal set; } = "";
    /// <summary>Trunk folder suffix after the TGID ("A" in "125_A"); its meaning is not in the spec.</summary>
    public string FolderSuffix { get; internal set; } = "";
    public List<DiscoveryRecording> Recordings { get; } = new();
    /// <summary>Which sources mentioned this item: "summary", "detail", "folder".</summary>
    public SortedSet<string> Sources { get; } = new(StringComparer.Ordinal);

    /// <summary>Best hit count: summary.log's, else the number of detail lines, else null.</summary>
    public int? Hits => SummaryHits ?? (DetailCount > 0 ? DetailCount : null);

    /// <summary>"154.4150 MHz" or "TGID 125".</summary>
    public string Display => Kind == DiscoveryKind.Conventional
        ? FrequencyHz is { } hz ? $"{Frequency.FormatMHz(hz)} MHz" : "?"
        : $"TGID {Tgid}";

    internal void Heard(DateTime t)
    {
        if (FirstHeard is null || t < FirstHeard) FirstHeard = t;
        if (LastHeard is null || t > LastHeard) LastHeard = t;
    }

    public override string ToString() => $"{Display} {Tone.Display} hits={Hits?.ToString() ?? "-"}";
}

/// <summary>A discovery run as read: its settings, the items found, and a report of what was read and skipped.</summary>
public sealed record DiscoveryRun(DiscoveryRunInfo Info, DiscoveryRunSettings? Settings, IReadOnlyList<DiscoveryItem> Items, ImportReport Report)
{
    public bool HasSummary { get; init; }
    public bool HasDetail { get; init; }
    public int SummaryLines { get; init; }
    public int DetailLines { get; init; }
    public int ChannelFolders { get; init; }
}
