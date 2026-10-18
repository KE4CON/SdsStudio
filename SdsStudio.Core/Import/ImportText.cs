using System.Globalization;
using System.Text;

namespace SdsStudio.Core.Import;

/// <summary>Text helpers shared by the importers.</summary>
public static class ImportText
{
    /// <summary>
    /// Makes a name the scanner can display: accents folded to plain letters (Ø → O is not a
    /// decomposition, so a few such letters are spelled out; anything else becomes '?'),
    /// control characters removed, whitespace collapsed,
    /// cut to <see cref="Validation.Validator.MaxNameLength"/> characters.
    /// Spec: Name Tag is "ASCII character strings"; the validator allows 0x20-0x7E.
    /// </summary>
    public static string CleanName(string? raw, string fallback = "")
    {
        var s = (raw ?? "").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(s.Length);
        bool space = false;
        foreach (var ch in s)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(ch) || char.IsControl(ch)) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(ch switch
            {
                >= ' ' and <= '~' => ch.ToString(),
                'Ø' => "O", 'ø' => "o", 'Æ' => "AE", 'æ' => "ae", 'ß' => "ss", 'Ł' => "L", 'ł' => "l",
                '‘' or '’' => "'", '“' or '”' => "\"", '–' or '—' => "-",
                _ => "?",
            });
        }
        var name = sb.ToString().Trim();
        if (name.Length == 0) name = fallback;
        return name.Length > Validation.Validator.MaxNameLength ? name[..Validation.Validator.MaxNameLength].TrimEnd() : name;
    }

    /// <summary>Header key for loose matching: lower case, letters and digits only ("RX Freq N or W" → "rxfreqnorw").</summary>
    public static string HeaderKey(string header) =>
        new string(header.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>Decimal degrees as the spec's "up to the sixth decimal point" form.</summary>
    public static string Degrees(decimal v) => v.ToString("0.000000", CultureInfo.InvariantCulture);

    /// <summary>Range in miles, "up to the 1 decimal point figure" (spec, Site/Group Range).</summary>
    public static string Miles(decimal v) => Math.Round(v, 1).ToString("0.0", CultureInfo.InvariantCulture);
}
