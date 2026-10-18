using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace SdsStudio.Protocol;

/// <summary>Analyze modes of AST / APR ("Analize Command" sheet of the Remote Command Specification).</summary>
public enum AnalyzeMode
{
    CurrentActivity,
    LcnMonitor,
    ActivityLog,
    LcnFinder,
    BandScope,
    RawDataOutput,
    SystemStatus,
    RfPowerPlot,
}

/// <summary>
/// One row of AST,CURRENT_ACTIVITY. Control-channel rows carry SystemID/SiteID; voice-channel rows
/// carry TGID/UnitID/MOD. Absent attributes are null.
/// </summary>
/// <param name="Frequency">"Freq" as sent, e.g. "851.0125" (spec: "Frequency"; the example is MHz without a unit).</param>
/// <param name="SystemId">"SystemID" — hex as sent, e.g. "0001h".</param>
/// <param name="Modulation">"MOD": Analog / Digital / Encrypted.</param>
/// <param name="TgidType">"TgidType": Control Channel / Encrypted / Patch / Unknown / TGID / I-CALL.</param>
public sealed record CurrentActivityRow(
    int? Lcn, string Frequency, string? SystemId, int? SiteId, int? Tgid, int? UnitId, string? Modulation, string? TgidType)
{
    public bool IsControlChannel => TgidType == "Control Channel";
}

/// <summary>One row of AST,LCN_MONITOR. "ReceiveStaus" (sic, spec spelling) is 1 or 0.</summary>
public sealed record LcnMonitorRow(int? Lcn, string Frequency, bool Receiving);

/// <summary>
/// One frequency row of AST,LCN_FINDER. <see cref="Accuracy"/> holds the digits of "AccuracyStatus"
/// ("Accuracy Level (Total 30 status)": 0 Unknown, 1-4 Level 1-4, 5 Found, 6 Disable).
/// The spec does not say what each of the 30 positions refers to (presumably candidate LCNs) —
/// unverified on hardware, so the digits are exposed as-is.
/// </summary>
public sealed record LcnFinderRow(string Frequency, string AccuracyStatus, IReadOnlyList<int> Accuracy);

/// <summary>
/// One XML frame of AST data (CURRENT_ACTIVITY every 200 ms, LCN_MONITOR every 1 s, LCN_FINDER every 500 ms).
/// Only the row lists for the running mode are non-empty.
/// </summary>
public sealed record AnalyzeReport(
    IReadOnlyList<CurrentActivityRow> CurrentActivity,
    IReadOnlyList<LcnMonitorRow> LcnMonitor,
    IReadOnlyList<LcnFinderRow> LcnFinder,
    string? LcnFinderCondition,
    string Xml)
{
    public const string ConditionSearching = "Searching", ConditionAllLcnFound = "All Lcn Found";
}

/// <summary>
/// One line of AST,ACTIVITY_LOG: <c>AST,ACTIVITY_LOG,[Time],[Data],[Message],[Description1..5]</c>.
/// The number of descriptions depends on the message type and system type.
/// Each description is "Label:value" (e.g. "Tid:1001"); see <see cref="Get"/>.
/// </summary>
public sealed record ActivityLogEntry(DateTime? Time, string TimeText, string Data, string Message, IReadOnlyList<string> Descriptions, string Raw)
{
    /// <summary>Spec: "MM/DD/YYYY hh:mm:ss".</summary>
    public const string TimeFormat = "MM/dd/yyyy HH:mm:ss";

    /// <summary>Value of the first description whose label matches (case-insensitive), e.g. Get("Tid").</summary>
    public string? Get(string label)
    {
        foreach (var d in Descriptions)
        {
            var colon = d.IndexOf(':');
            if (colon > 0 && string.Equals(d[..colon].Trim(), label, StringComparison.OrdinalIgnoreCase))
                return d[(colon + 1)..].Trim();
        }
        return null;
    }

    public static ActivityLogEntry Parse(ScannerResponse r)
    {
        // Fields: [0]=ACTIVITY_LOG, [1]=Time, [2]=Data, [3]=Message, [4..]=Descriptions.
        var timeText = r.Field(1);
        DateTime? time = DateTime.TryParseExact(timeText.Trim(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
        var desc = r.Fields.Skip(4).ToList();
        while (desc.Count > 0 && desc[^1].Length == 0) desc.RemoveAt(desc.Count - 1);
        return new ActivityLogEntry(time, timeText, r.Field(2), r.Field(3), desc, r.Raw);
    }
}

/// <summary>
/// One AST,BAND_SCOPE data line: <c>AST,BAND_SCOPE,[Frequency],[RSSI_LEVEL]</c>, RSSI level 0-100.
/// The spec does not give the unit of the reply frequency, so it is kept raw (unverified on hardware).
/// </summary>
public sealed record BandScopeSample(string Frequency, int? RssiLevel, string Raw)
{
    public static BandScopeSample Parse(ScannerResponse r) =>
        new(r.Field(1), int.TryParse(r.Field(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null, r.Raw);
}

/// <summary>Parsers and spec tables for the Analyze commands.</summary>
public static partial class AnalyzeParser
{
    public static string WireName(AnalyzeMode mode) => mode switch
    {
        AnalyzeMode.CurrentActivity => ScannerCommands.AnalyzeModes.CurrentActivity,
        AnalyzeMode.LcnMonitor => ScannerCommands.AnalyzeModes.LcnMonitor,
        AnalyzeMode.ActivityLog => ScannerCommands.AnalyzeModes.ActivityLog,
        AnalyzeMode.LcnFinder => ScannerCommands.AnalyzeModes.LcnFinder,
        AnalyzeMode.BandScope => ScannerCommands.AnalyzeModes.BandScope,
        AnalyzeMode.RawDataOutput => ScannerCommands.AnalyzeModes.RawDataOutput,
        AnalyzeMode.SystemStatus => ScannerCommands.AnalyzeModes.SystemStatus,
        AnalyzeMode.RfPowerPlot => ScannerCommands.AnalyzeModes.RfPowerPlot,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>Modes the spec lists for APR (LCN_FINDER and BAND_SCOPE are not listed).</summary>
    public static readonly IReadOnlySet<AnalyzeMode> PausableModes = new HashSet<AnalyzeMode>
    {
        AnalyzeMode.SystemStatus, AnalyzeMode.RfPowerPlot, AnalyzeMode.CurrentActivity,
        AnalyzeMode.LcnMonitor, AnalyzeMode.ActivityLog, AnalyzeMode.RawDataOutput,
    };

    /// <summary>Frequency argument range of BAND_SCOPE / RAW_DATA_OUTPUT / RF_POWER_PLOT: "250000 - 13000000".</summary>
    public const long MinFrequencyArgument = 250_000, MaxFrequencyArgument = 13_000_000;

    /// <summary>
    /// Hz per unit of that frequency argument. The spec gives only the range; 100 Hz units
    /// (25 MHz - 1.3 GHz, the scanner's coverage) are inferred, matching the QSH/AVD assumption
    /// in CLAUDE.md — unverified on hardware.
    /// </summary>
    public const long FrequencyArgumentUnitHz = 100;

    /// <summary>
    /// BAND_SCOPE [Span] values as listed in the spec (two columns in the source table, merged here).
    /// Units are not stated. The table is annotated "Removed in SDS100" without saying which rows;
    /// that annotation is lost in the text conversion — unverified on hardware.
    /// </summary>
    public static readonly IReadOnlyList<int> BandScopeSpans =
        new[] { 200, 400, 600, 800, 1000, 2000, 4000, 6000, 8000, 10000, 20000, 40000, 60000, 80000, 100000, 200000 };

    /// <summary>BAND_SCOPE [Step] values as listed in the spec (units not stated).</summary>
    public static readonly IReadOnlyList<int> BandScopeSteps =
        new[] { 500, 625, 750, 833, 1000, 1500, 2000, 2500, 5000, 10000 };

    /// <summary>[Modulation] keywords of BAND_SCOPE / RAW_DATA_OUTPUT / RF_POWER_PLOT.</summary>
    public static readonly IReadOnlyList<string> Modulations = new[] { "Auto", "AM", "NFM", "FM", "WFM", "FMB" };

    /// <summary>RF_POWER_PLOT [Sampling Rate] values (the PSI RfPowerPlot element shows them as 100ms…800ms).</summary>
    public static readonly IReadOnlyList<int> RfPowerPlotSamplingRates = new[] { 100, 200, 400, 800 };

    // Deliberately tolerant row scanner rather than XmlReader: the spec's own LCN_FINDER example has
    // unterminated elements ("<LcnFinder Freq=… AccuracyStatus=…" with no "/>"), and the LCN_MONITOR
    // example has spaces around "=". Each "<Name attr="v" …" up to the next '<' or '>' is one row.
    [GeneratedRegex(@"<([A-Za-z_][\w\-.]*)\b([^<>]*)")]
    private static partial Regex ElementRegex();

    [GeneratedRegex(@"([A-Za-z_][\w\-.]*)\s*=\s*""([^""]*)""")]
    private static partial Regex AttributeRegex();

    public static AnalyzeReport ParseXml(string xml)
    {
        var activity = new List<CurrentActivityRow>();
        var monitor = new List<LcnMonitorRow>();
        var finder = new List<LcnFinderRow>();
        string? condition = null;

        foreach (Match m in ElementRegex().Matches(xml))
        {
            var name = m.Groups[1].Value;
            var a = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match am in AttributeRegex().Matches(m.Groups[2].Value))
                a[am.Groups[1].Value] = WebUtility.HtmlDecode(am.Groups[2].Value);
            string? A(string key) => a.TryGetValue(key, out var v) ? v.Trim() : null;

            switch (name)
            {
                case "CurrentActivity":
                    activity.Add(new CurrentActivityRow(
                        Int(A("LCN")), A("Freq") ?? "", A("SystemID"), Int(A("SiteID")), Int(A("TGID")), Int(A("UnitID")),
                        A("MOD"),
                        // "Tgidype" is a typo in the spec's own example row; accepted so that example parses.
                        A("TgidType") ?? A("Tgidype")));
                    break;
                case "LcnMonitor":
                    // "ReceiveStaus" is the spec's spelling; "ReceiveStatus" accepted in case firmware differs.
                    monitor.Add(new LcnMonitorRow(Int(A("LCN")), A("Freq") ?? "", (A("ReceiveStaus") ?? A("ReceiveStatus")) == "1"));
                    break;
                case "LcnFinder":
                    if (A("Condition") is { } c) condition = c;
                    if (A("Freq") is { } freq)
                    {
                        var status = A("AccuracyStatus") ?? "";
                        finder.Add(new LcnFinderRow(freq, status, status.Where(char.IsDigit).Select(ch => ch - '0').ToList()));
                    }
                    break;
            }
        }
        return new AnalyzeReport(activity, monitor, finder, condition, xml);
    }

    private static int? Int(string? s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
}
