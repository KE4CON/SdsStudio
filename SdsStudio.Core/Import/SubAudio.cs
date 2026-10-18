using System.Globalization;

namespace SdsStudio.Core.Import;

/// <summary>
/// Builders for the C-Freq "Audio Option" column, restricted to the values listed on the
/// "Sub Audio" sheet of the Uniden SDS Series File Specification v2.00:
/// CTCSS "Tone=Cnnn.n" (50 tones), DCS "Tone=Dnnn" (the spec's code list), P25 "NAC=x" (hex,
/// 0-FFF, written without leading zeros — the sheet shows "NAC 00A" → "NAC=A"), DMR
/// "ColorCode=n" (0-15) and NXDN "RAN=n" (0-63). Each builder returns null when the value is not
/// one the scanner accepts, so importers can report it instead of writing a bad file.
/// </summary>
public static class SubAudio
{
    /// <summary>CTCSS tones on the spec's "Sub Audio" sheet (identical to the EIA 50-tone set).</summary>
    public static readonly IReadOnlyList<decimal> CtcssTones = new[]
    {
        67.0m, 69.3m, 71.9m, 74.4m, 77.0m, 79.7m, 82.5m, 85.4m, 88.5m, 91.5m, 94.8m, 97.4m, 100.0m,
        103.5m, 107.2m, 110.9m, 114.8m, 118.8m, 123.0m, 127.3m, 131.8m, 136.5m, 141.3m, 146.2m,
        151.4m, 156.7m, 159.8m, 162.2m, 165.5m, 167.9m, 171.3m, 173.8m, 177.3m, 179.9m, 183.5m,
        186.2m, 189.9m, 192.8m, 196.6m, 199.5m, 203.5m, 206.5m, 210.7m, 218.1m, 225.7m, 229.1m,
        233.6m, 241.8m, 250.3m, 254.1m,
    };

    /// <summary>DCS codes on the spec's "Sub Audio" sheet (octal, written as 3 digits).</summary>
    public static readonly IReadOnlySet<int> DcsCodes = new HashSet<int>
    {
        6, 7, 15, 17, 21, 23, 25, 26, 31, 32, 36, 43, 47, 50, 51, 53, 54, 65, 71, 72, 73, 74, 114, 115,
        116, 122, 125, 131, 132, 134, 141, 143, 145, 152, 155, 156, 162, 165, 172, 174, 205, 212, 214,
        223, 225, 226, 243, 244, 245, 246, 251, 252, 255, 261, 263, 265, 266, 271, 274, 306, 311, 315,
        325, 331, 332, 343, 346, 351, 356, 364, 365, 371, 411, 412, 413, 423, 431, 432, 445, 446, 452,
        454, 455, 462, 464, 465, 466, 503, 506, 516, 523, 526, 532, 546, 565, 606, 612, 624, 627, 631,
        632, 654, 662, 664, 703, 712, 723, 731, 732, 734, 743, 754,
    };

    public const int MaxNac = 0xFFF;
    public const int MaxColorCode = 15;
    public const int MaxRan = 63;

    /// <summary>"Tone=C100.0" for a listed CTCSS tone (±0.05 Hz tolerance), else null.</summary>
    public static string? Ctcss(decimal hz)
    {
        foreach (var t in CtcssTones)
            if (Math.Abs(t - hz) < 0.05m) return "Tone=C" + t.ToString("0.0", CultureInfo.InvariantCulture);
        return null;
    }

    /// <summary>"Tone=D023" for a listed DCS code (given as the octal digits read as decimal, e.g. 23), else null.</summary>
    public static string? Dcs(int code) =>
        DcsCodes.Contains(code) ? "Tone=D" + code.ToString("000", CultureInfo.InvariantCulture) : null;

    /// <summary>"NAC=293" from hex text ("293", "$293", "0x293", "034" → "NAC=34"), else null.</summary>
    public static string? Nac(string hex)
    {
        var h = hex.Trim().TrimStart('$');
        if (h.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) h = h[2..];
        if (h.EndsWith('h') || h.EndsWith('H')) h = h[..^1];
        if (h.Length is 0 or > 3 || !int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) || v > MaxNac)
            return null;
        return "NAC=" + v.ToString("X", CultureInfo.InvariantCulture);
    }

    public static string? ColorCode(int cc) => cc is >= 0 and <= MaxColorCode ? "ColorCode=" + cc.ToString(CultureInfo.InvariantCulture) : null;

    public static string? Ran(int ran) => ran is >= 0 and <= MaxRan ? "RAN=" + ran.ToString(CultureInfo.InvariantCulture) : null;
}
