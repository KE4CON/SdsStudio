using System.Globalization;
using SdsStudio.Core.Import;

namespace SdsStudio.Core.CardFolders;

/// <summary>What kind of sub-audio / digital code a discovered channel carries.</summary>
public enum DiscoveryToneKind { None, Search, Ctcss, Dcs, Nac, ColorCode, Ran, Area, CommonId, Unknown }

/// <summary>
/// A discovered channel's CTCSS / DCS / NAC / Color Code / RAN / Area, parsed from either the
/// channel folder name or a log's Audio Option column (SDS File Specification v2.00, "Sub Audio"
/// sheet, columns "Discovery Detail/Summary" and "Discovery folder name String").
/// </summary>
/// <param name="Kind">What the code is.</param>
/// <param name="Value">The code as written (e.g. "100.0", "023", "FF", "1"); empty for None/Search.</param>
/// <param name="Raw">The text this was parsed from, unchanged.</param>
/// <param name="ToneLockout">The spec: ",L/O" is appended after a CTCSS/DCS value when the channel is set to Tone L/O.</param>
public sealed record DiscoveryTone(DiscoveryToneKind Kind, string Value, string Raw, bool ToneLockout = false)
{
    public static readonly DiscoveryTone None = new(DiscoveryToneKind.None, "", "");

    /// <summary>Short text for the UI: "CTCSS 100.0", "DCS 023", "NAC FF", "Color Code 1", "None"...</summary>
    public string Display => Kind switch
    {
        DiscoveryToneKind.None => "None",
        DiscoveryToneKind.Search => "Search",
        DiscoveryToneKind.Ctcss => $"CTCSS {Value}",
        DiscoveryToneKind.Dcs => $"DCS {Value}",
        DiscoveryToneKind.Nac => $"NAC {Value}",
        DiscoveryToneKind.ColorCode => $"Color Code {Value}",
        DiscoveryToneKind.Ran => $"RAN {Value}",
        DiscoveryToneKind.Area => $"Area {Value}",
        DiscoveryToneKind.CommonId => $"Common ID {Value}",
        _ => Raw,
    } + (ToneLockout ? " L/O" : "");

    /// <summary>
    /// The favorites C-Freq "Audio Option" for this code ("" = all / none), or null when the code
    /// cannot be written there: the spec's C-Freq Audio Option lists Tone, NAC, ColorCode, RAN and
    /// Area only (no Common ID), and values outside the Sub Audio sheet are refused.
    /// </summary>
    public string? FavoritesAudioOption => Kind switch
    {
        DiscoveryToneKind.None or DiscoveryToneKind.Search => "",
        DiscoveryToneKind.Ctcss => decimal.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var hz) ? SubAudio.Ctcss(hz) : null,
        DiscoveryToneKind.Dcs => int.TryParse(Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code) ? SubAudio.Dcs(code) : null,
        DiscoveryToneKind.Nac => SubAudio.Nac(Value),
        DiscoveryToneKind.ColorCode => int.TryParse(Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cc) ? SubAudio.ColorCode(cc) : null,
        DiscoveryToneKind.Ran => int.TryParse(Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ran) ? SubAudio.Ran(ran) : null,
        DiscoveryToneKind.Area => Value is "0" or "1" ? AreaPrefix + Value : null,
        _ => null,
    };

    /// <summary>A key that is the same for the folder-name and log forms of one code ("C100.0", "NFF", "").</summary>
    public string MatchKey => Kind switch
    {
        DiscoveryToneKind.None or DiscoveryToneKind.Search => "",
        DiscoveryToneKind.Ctcss => "C" + NormalizeDecimal(Value),
        DiscoveryToneKind.Dcs => "D" + NormalizeInt(Value, "000"),
        DiscoveryToneKind.Nac => "N" + NormalizeHex(Value),
        DiscoveryToneKind.ColorCode => "CC" + NormalizeInt(Value, "0"),
        DiscoveryToneKind.Ran => "RAN" + NormalizeInt(Value, "0"),
        DiscoveryToneKind.Area => "AREA" + NormalizeInt(Value, "0"),
        DiscoveryToneKind.CommonId => "CID" + NormalizeInt(Value, "0"),
        _ => "?" + Raw.ToUpperInvariant(),
    };

    public const string AreaPrefix = "Area=";
    private const string LockoutSuffix = ",L/O";

    /// <summary>
    /// Parses a log Audio Option: "None", "TONE=C100.0", "TONE=D023", "NAC=1F3", "ColorCode=1" (summary)
    /// / "Color Code=1" (detail), "RAN=5", "Area=0", "Srch" — each optionally followed by ",L/O".
    /// Also accepts the C-Freq spelling "Tone=". Anything else comes back as <see cref="DiscoveryToneKind.Unknown"/>.
    /// </summary>
    public static DiscoveryTone ParseLogOption(string? text)
    {
        var raw = text ?? "";
        var t = raw.Trim();
        var lockout = false;
        if (t.EndsWith(LockoutSuffix, StringComparison.OrdinalIgnoreCase)) { lockout = true; t = t[..^LockoutSuffix.Length].Trim(); }
        if (t.Length == 0 || t.Equals("None", StringComparison.OrdinalIgnoreCase)) return new(DiscoveryToneKind.None, "", raw, lockout);
        if (t.Equals("Srch", StringComparison.OrdinalIgnoreCase)) return new(DiscoveryToneKind.Search, "", raw);
        var eq = t.IndexOf('=');
        if (eq <= 0) return new(DiscoveryToneKind.Unknown, t, raw, lockout);
        var key = t[..eq].Replace(" ", "").ToUpperInvariant();
        var value = t[(eq + 1)..].Trim();
        if (value.Equals("Srch", StringComparison.OrdinalIgnoreCase)) return new(DiscoveryToneKind.Search, "", raw);
        return key switch
        {
            "TONE" when value.Length > 1 && char.ToUpperInvariant(value[0]) == 'C' => new(DiscoveryToneKind.Ctcss, value[1..], raw, lockout),
            "TONE" when value.Length > 1 && char.ToUpperInvariant(value[0]) == 'D' => new(DiscoveryToneKind.Dcs, value[1..], raw, lockout),
            "NAC" => new(DiscoveryToneKind.Nac, value, raw),
            "COLORCODE" => new(DiscoveryToneKind.ColorCode, value, raw),
            "RAN" => new(DiscoveryToneKind.Ran, value, raw),
            "AREA" => new(DiscoveryToneKind.Area, value, raw),
            "COMMONID" => new(DiscoveryToneKind.CommonId, value, raw),
            _ => new(DiscoveryToneKind.Unknown, t, raw, lockout),
        };
    }

    /// <summary>
    /// Parses the third part of a conventional channel folder name ("225000000_FM_C100.0"):
    /// "C67.0", "D023", "N0".."NFFF", "ColorCode0", "RAN0", "Area0", "CommonID1", "None", or nothing.
    /// The spec's sheet also shows some DCS rows as "TONE=D006", so a "TONE=" prefix is accepted.
    /// </summary>
    public static DiscoveryTone ParseFolderPart(string? part)
    {
        var raw = part ?? "";
        var t = raw.Trim();
        if (t.StartsWith("TONE=", StringComparison.OrdinalIgnoreCase)) t = t[5..];
        if (t.Length == 0 || t.Equals("None", StringComparison.OrdinalIgnoreCase)) return new(DiscoveryToneKind.None, "", raw);
        if (StartsDigits(t, "ColorCode", out var cc)) return new(DiscoveryToneKind.ColorCode, cc, raw);
        if (StartsDigits(t, "CommonID", out var cid)) return new(DiscoveryToneKind.CommonId, cid, raw);
        if (StartsDigits(t, "Area", out var area)) return new(DiscoveryToneKind.Area, area, raw);
        if (StartsDigits(t, "RAN", out var ran)) return new(DiscoveryToneKind.Ran, ran, raw);
        var head = char.ToUpperInvariant(t[0]);
        var rest = t[1..];
        if (head == 'C' && decimal.TryParse(rest, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _))
            return new(DiscoveryToneKind.Ctcss, rest, raw);
        if (head == 'D' && rest.Length > 0 && rest.All(char.IsAsciiDigit)) return new(DiscoveryToneKind.Dcs, rest, raw);
        if (head == 'N' && rest.Length is > 0 and <= 3 && rest.All(char.IsAsciiHexDigit)) return new(DiscoveryToneKind.Nac, rest.ToUpperInvariant(), raw);
        return new(DiscoveryToneKind.Unknown, t, raw);
    }

    private static bool StartsDigits(string t, string prefix, out string digits)
    {
        digits = "";
        if (!t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var rest = t[prefix.Length..];
        if (rest.Length == 0 || !rest.All(char.IsAsciiDigit)) return false;
        digits = rest;
        return true;
    }

    private static string NormalizeDecimal(string v) =>
        decimal.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d.ToString("0.0", CultureInfo.InvariantCulture) : v;

    private static string NormalizeInt(string v, string format) =>
        int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i.ToString(format, CultureInfo.InvariantCulture) : v;

    private static string NormalizeHex(string v)
    {
        var h = v.Trim();
        if (h.EndsWith('h') || h.EndsWith('H')) h = h[..^1];
        return int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var i) ? i.ToString("X", CultureInfo.InvariantCulture) : v.ToUpperInvariant();
    }
}
