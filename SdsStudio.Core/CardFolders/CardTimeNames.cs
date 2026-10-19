using System.Globalization;

namespace SdsStudio.Core.CardFolders;

/// <summary>
/// The time stamps the scanner writes into folder and file names on the card (SDS File
/// Specification v2.00, "microSD directory image" and "hexadecimal time stamp name format").
/// </summary>
public static class CardTimeNames
{
    /// <summary>audio/inner_rec, audio/user_rec/&lt;hex&gt;/ and alert/: "YYYY-MM-DD_hh-mm-ss.wav".</summary>
    public const string RecordingNameFormat = "yyyy-MM-dd_HH-mm-ss";

    /// <summary>
    /// discovery/&lt;kind&gt;/&lt;run&gt;/&lt;channel&gt;/: the spec draws these as "ss-mm-hh_DD-MM-YYYY.wav" —
    /// the reverse order of every other recording name. Taken as drawn (unverified on hardware);
    /// <see cref="TryParseRecordingName"/> accepts both orders.
    /// </summary>
    public const string DiscoveryRecordingNameFormat = "ss-mm-HH_dd-MM-yyyy";

    /// <summary>activity_log/: "YYYY-MM-DD_hh-mm-ss_SystemName.log" (the stamp is the first 19 characters).</summary>
    public const string ActivityLogStampFormat = "yyyy-MM-dd_HH-mm-ss";

    /// <summary>Discovery detail.log and the Basic Rules: "MM/DD/YYYY hh:mm:ss".</summary>
    public const string LogTimeFormat = "MM/dd/yyyy HH:mm:ss";

    /// <summary>
    /// Decodes a user_rec sub-folder name. The spec's bit layout (a FAT/DOS date-time packed into
    /// 32 bits, written in hexadecimal):
    /// <code>
    ///   31-25 YYYY-1980 | 24-21 MM | 20-16 DD | 15-11 hh | 10-5 mm | 4-0 ss÷2
    /// </code>
    /// Notes on the spec text (both checked by unit tests):
    /// <list type="bullet">
    /// <item>Its example "4D786CA → 2018-11-24_13-37-24" has lost its last digit: 2018-11-24 13:37:24
    /// packs to 0x4D786CAC. Read literally, 0x04D786CA is 1982-06-23 16:54:20.</item>
    /// <item>Its C sample parses the name with <c>strtol(source_name, NULL, 10)</c> — base 10 — which
    /// cannot read hexadecimal letters; the name is parsed as hexadecimal here.</item>
    /// </list>
    /// Returns null for a name that is not 1-8 hex digits or whose fields are not a real date/time.
    /// </summary>
    public static DateTime? DecodeHexTimestamp(string? name)
    {
        var text = name?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 8 ||
            !uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var fat))
            return null;
        int year = (int)((fat >> 25) & 0x7F) + 1980;
        int month = (int)((fat >> 21) & 0xF);
        int day = (int)((fat >> 16) & 0x1F);
        int hour = (int)((fat >> 11) & 0x1F);
        int minute = (int)((fat >> 5) & 0x3F);
        int second = (int)((fat << 1) & 0x3F);
        if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) ||
            hour > 23 || minute > 59 || second > 59)
            return null;
        return new DateTime(year, month, day, hour, minute, second, DateTimeKind.Local);
    }

    /// <summary>The inverse of <see cref="DecodeHexTimestamp"/> (8 upper-case hex digits); for tests and fixtures.</summary>
    public static string EncodeHexTimestamp(DateTime t)
    {
        if (t.Year is < 1980 or > 2107) throw new ArgumentOutOfRangeException(nameof(t), "FAT time stamps cover 1980-2107.");
        uint fat = ((uint)(t.Year - 1980) << 25) | ((uint)t.Month << 21) | ((uint)t.Day << 16) |
                   ((uint)t.Hour << 11) | ((uint)t.Minute << 5) | ((uint)t.Second >> 1);
        return fat.ToString("X8", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The start time from a recording's file name (extension optional), in either the
    /// "YYYY-MM-DD_hh-mm-ss" or the discovery "ss-mm-hh_DD-MM-YYYY" order. A "-1"-style suffix
    /// after the stamp is ignored.
    /// </summary>
    public static bool TryParseRecordingName(string? fileName, out DateTime start)
    {
        start = default;
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        var stem = Path.GetFileNameWithoutExtension(fileName.Trim());
        if (stem.Length < 19) return false;
        var head = stem[..19];
        return TryExact(head, RecordingNameFormat, out start) || TryExact(head, DiscoveryRecordingNameFormat, out start);
    }

    /// <summary>
    /// Splits an activity log file name ("YYYY-MM-DD_hh-mm-ss_SystemName.log") into its start time and
    /// system name. The spec: characters \ / : * ? " &lt; &gt; | in the system name become '_' and the
    /// whole name is cut at 64 characters — so the system name may be shortened or altered.
    /// </summary>
    public static bool TryParseActivityLogName(string? fileName, out DateTime start, out string systemName)
    {
        start = default;
        systemName = "";
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        var stem = Path.GetFileNameWithoutExtension(fileName.Trim()).TrimEnd();
        if (stem.Length < 19 || !TryExact(stem[..19], ActivityLogStampFormat, out start)) return false;
        systemName = stem.Length > 20 && stem[19] == '_' ? stem[20..].Trim() : "";
        return true;
    }

    /// <summary>"MM/DD/YYYY hh:mm:ss" (the spec's log/Basic Rules time format).</summary>
    public static bool TryParseLogTime(string? text, out DateTime time) =>
        TryExact(text?.Trim() ?? "", LogTimeFormat, out time);

    private static bool TryExact(string text, string format, out DateTime value)
    {
        var ok = DateTime.TryParseExact(text, format, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out value);
        if (ok) value = DateTime.SpecifyKind(value, DateTimeKind.Local);
        return ok;
    }
}
