namespace SdsStudio.Core.Editing;

/// <summary>
/// Allowed value sets for the columns the editing tools write, copied from the SDS File
/// Specification v2.00 ("hpd file format" sheet, [C-Freq] / [TGID] parameter tables, and the
/// "Basic Rule" sections "Alert Tone Type", "Alert Tone Volume", "Alert Light Color",
/// "Alert Light Pattern"). Each list holds the exact spelling written to the file.
/// </summary>
public static class SpecValues
{
    public const string On = "On";
    public const string Off = "Off";
    public const string Auto = "Auto";
    public const string Any = "Any";

    /// <summary>Avoid / Attenuator / Priority Channel: "On/Off".</summary>
    public static readonly IReadOnlyList<string> OnOff = new[] { Off, On };

    /// <summary>Delay: "30,10,5,4,3,2,1,0,-5,-10".</summary>
    public static readonly IReadOnlyList<string> Delays = new[] { "30", "10", "5", "4", "3", "2", "1", "0", "-5", "-10" };

    /// <summary>Volume Offset: "-3/-2/-1/0/1/2/3".</summary>
    public static readonly IReadOnlyList<string> VolumeOffsets = new[] { "-3", "-2", "-1", "0", "1", "2", "3" };

    /// <summary>
    /// Alert Tone on C-Freq/TGID: "Off/1-9". (The [Trunk] system's emergency Alert Tone lists
    /// "Off/0/1/…/9"; channels and talkgroups do not include 0, and that is what is used here.)
    /// </summary>
    public static readonly IReadOnlyList<string> AlertTones =
        new[] { Off }.Concat(Enumerable.Range(1, 9).Select(i => i.ToString())).ToArray();

    /// <summary>Alert Volume: "Auto/1-15".</summary>
    public static readonly IReadOnlyList<string> AlertVolumes =
        new[] { Auto }.Concat(Enumerable.Range(1, 15).Select(i => i.ToString())).ToArray();

    /// <summary>Alert Light Color.</summary>
    public static readonly IReadOnlyList<string> AlertColors =
        new[] { Off, "Blue", "Red", "Magenta", "Green", "Cyan", "Yellow", "White" };

    /// <summary>
    /// Alert Light Pattern. The spec prints "On / Slow Blink / Fast Blink" but gives no file
    /// example of the two blink values, so whether real files spell them with a space is
    /// unverified on hardware — the spec's spelling is used.
    /// </summary>
    public static readonly IReadOnlyList<string> AlertPatterns = new[] { On, "Slow Blink", "Fast Blink" };

    /// <summary>C-Freq Modulation: "AUTO/AM/NFM/FM".</summary>
    public static readonly IReadOnlyList<string> ConventionalModulations = new[] { "AUTO", "AM", "NFM", "FM" };

    /// <summary>TGID Audio Type: "ALL/ANALOG/DIGITAL".</summary>
    public static readonly IReadOnlyList<string> AudioTypes = new[] { "ALL", "ANALOG", "DIGITAL" };

    /// <summary>TGID TDMA Slot: "1/2/Any".</summary>
    public static readonly IReadOnlyList<string> TdmaSlots = new[] { "1", "2", Any };

    /// <summary>Quick keys of lists, systems, departments and sites: "Off/0-99".</summary>
    public const int QuickKeyMin = 0, QuickKeyMax = 99, QuickKeyCount = 100;

    /// <summary>Favorites-list and system Number tag: "Off/0-99".</summary>
    public const int SystemNumberTagMax = 99;

    /// <summary>C-Freq / TGID Number tag: "Off/0-999".</summary>
    public const int ChannelNumberTagMax = 999;

    /// <summary>
    /// Matches user input against an allowed set, ignoring case and surrounding spaces, and
    /// returns the set's own spelling — or null when the value is not allowed.
    /// </summary>
    public static string? Match(IReadOnlyList<string> allowed, string? input)
    {
        var t = (input ?? "").Trim();
        return allowed.FirstOrDefault(a => string.Equals(a, t, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Parses a quick key / number tag column: null for Off or blank, the number when valid, otherwise false.</summary>
    internal static bool TryParseKey(string raw, int max, out int? key)
    {
        key = null;
        var t = raw.Trim();
        if (t.Length == 0 || t.Equals(Off, StringComparison.OrdinalIgnoreCase)) return true;
        if (t.All(char.IsAsciiDigit) && int.TryParse(t, out var k) && k <= max) { key = k; return true; }
        return false;
    }
}
