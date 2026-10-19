using System.Globalization;
using System.Text.RegularExpressions;
using SdsStudio.Core.Geo;

namespace SdsStudio.Core.Trip;

/// <summary>
/// One stop on a trip. <see cref="Input"/> is what the user typed (a ZIP / Canadian postal code, or
/// "lat,lon"); <see cref="StateCode"/> is the ZIP table's two-letter state or province for a code,
/// null for a typed or clicked position.
/// </summary>
public sealed record TripStop(string Input, GeoPoint Point, string Label, string? StateCode)
{
    public bool IsPostalCode => StateCode is not null;

    public static TripStop FromPoint(GeoPoint p) =>
        new(FormatPoint(p), p, FormatPoint(p), null);

    public static string FormatPoint(GeoPoint p) =>
        string.Create(CultureInfo.InvariantCulture, $"{p.Latitude:0.0000},{p.Longitude:0.0000}");
}

/// <summary>Turns typed stops into positions using the scanner's own ZIP table from the card.</summary>
public static partial class TripStops
{
    [GeneratedRegex(@"^\d{5}(-\d{4})?$")]
    private static partial Regex UsZip();

    // Canadian postal code: letter-digit-letter, optionally followed by digit-letter-digit.
    [GeneratedRegex(@"^[A-Za-z]\d[A-Za-z](\s?\d[A-Za-z]\d)?$")]
    private static partial Regex CanadianCode();

    public static bool LooksLikePostalCode(string text) =>
        UsZip().IsMatch(text.Trim()) || CanadianCode().IsMatch(text.Trim());

    /// <summary>
    /// Parses one stop: a US ZIP ("60098" or "60098-1234"), a Canadian postal code ("K1A 0B1" or
    /// just "K1A"), or a position in decimal degrees ("42.3148,-88.4481" or "42.3148 -88.4481").
    /// Returns null and an error message the user can act on when it can't.
    /// </summary>
    public static TripStop? TryParse(string text, ZipTable? zips, out string? error)
    {
        error = null;
        var t = text.Trim();
        if (t.Length == 0) { error = "Type a ZIP code or a latitude,longitude."; return null; }

        if (LooksLikePostalCode(t))
        {
            if (zips is null)
            {
                error = $"'{t}' looks like a ZIP code, but this card has no ZIP table (BCDx36HP/firmware/ZipTable_….dat). Type a latitude,longitude instead.";
                return null;
            }
            if (zips.Find(t) is not { } entry)
            {
                error = $"'{t}' isn't in the scanner's ZIP table. Check the code, or type a latitude,longitude.";
                return null;
            }
            return new TripStop(t, entry.Location, $"{entry.Code} ({entry.StateCode})", entry.StateCode);
        }

        var parts = t.Split(new[] { ',', ' ', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && GeoPoint.TryParse(parts[0], parts[1], out var p) && !p.IsUnset)
            return new TripStop(t, p, TripStop.FormatPoint(p), null);

        error = $"'{t}' isn't a ZIP code or a latitude,longitude in decimal degrees (for example 42.3148,-88.4481).";
        return null;
    }

    /// <summary>
    /// Splits a one-line stop list such as "60098,53703" or "60098, 42.9,-89.1, 53703". Commas (or
    /// semicolons) separate stops; two plain numbers in a row are read as one latitude,longitude stop,
    /// so a position needs no special quoting.
    /// </summary>
    public static IReadOnlyList<string> SplitList(string text)
    {
        var tokens = text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var stops = new List<string>();
        for (var i = 0; i < tokens.Length; i++)
        {
            var tok = tokens[i];
            if (!LooksLikePostalCode(tok) && IsNumber(tok) && i + 1 < tokens.Length && IsNumber(tokens[i + 1]) && !LooksLikePostalCode(tokens[i + 1]))
            {
                stops.Add($"{tok},{tokens[i + 1]}");
                i++;
            }
            else stops.Add(tok);
        }
        return stops;

        static bool IsNumber(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    }
}
