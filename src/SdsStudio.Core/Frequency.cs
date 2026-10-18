using System.Globalization;

namespace SdsStudio.Core;

/// <summary>Frequency helpers. Files store frequency as integer Hz (851.0125 MHz = 851012500).</summary>
public static class Frequency
{
    public static string FormatMHz(long hz) =>
        (hz / 1_000_000m).ToString("0.0000", CultureInfo.InvariantCulture);

    public static bool TryParseHz(string? text, out long hz)
    {
        hz = 0;
        return !string.IsNullOrWhiteSpace(text) &&
               long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hz) && hz > 0;
    }

    /// <summary>Accepts "154.415", "154.4150 MHz", or raw Hz "154415000".</summary>
    public static bool TryParseUserInput(string? text, out long hz)
    {
        hz = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim().Replace("MHz", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (!decimal.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v <= 0) return false;
        hz = v < 10_000m ? (long)Math.Round(v * 1_000_000m) : (long)v; // < 10 GHz expressed in MHz
        return true;
    }

    /// <summary>
    /// SDS100/SDS200 receive coverage (MHz), from Uniden's published specifications.
    /// Used for validation warnings only; never blocks saving.
    /// </summary>
    public static readonly (long Low, long High)[] SdsCoverageHz =
    {
        (25_000_000, 512_000_000),
        (758_000_000, 824_000_000),
        (849_000_000, 869_000_000),
        (894_000_000, 960_000_000),
        (1_240_000_000, 1_300_000_000),
    };

    public static bool InSdsCoverage(long hz) => SdsCoverageHz.Any(b => hz >= b.Low && hz <= b.High);
}
