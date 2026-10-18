using System.Globalization;

using SdsStudio.Protocol;

namespace SdsStudio.Services.Activity;

/// <summary>
/// Unit ID ("U_Id") handling. Per the Remote Command Specification v1.02 ("PSI, GSI Attribute"),
/// <c>U_Id</c> has the value <c>UID xxxx</c> or <c>None</c> and is listed on the ConvFrequency,
/// SrchFrequency, ConventionalDiscovery and TrunkingDiscovery elements. The spec does NOT list it on
/// the TGID element; we still read it from whatever element carries it, in case the firmware sends it
/// there (unverified on hardware).
/// </summary>
public static class UnitIdParser
{
    public const string AttributeName = "U_Id";
    public const string Prefix = "UID";
    public const string NoneValue = "None";

    /// <summary>Largest unit ID the File Specification allows (UnitIds record: 1-16777215).</summary>
    public const int MaxUnitId = 16_777_215;

    /// <summary>Parses "UID 1234" (also "UID:1234", "1234"); "None", empty, 0 or garbage → null.</summary>
    public static int? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var s = value.Trim();
        if (s.Equals(NoneValue, StringComparison.OrdinalIgnoreCase)) return null;
        if (s.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) s = s[Prefix.Length..].TrimStart(':', ' ', '\t');
        return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id is > 0 and <= MaxUnitId
            ? id : null;
    }

    /// <summary>The unit ID in a GSI/PSI snapshot: the current channel element first, then any element.</summary>
    public static int? FromInfo(ScannerInfo info)
    {
        if (Parse(info.Channel?[AttributeName]) is { } id) return id;
        foreach (var e in info.Root.Descendants())
            if (Parse((string?)e.Attribute(AttributeName)) is { } other) return other;
        return null;
    }
}
