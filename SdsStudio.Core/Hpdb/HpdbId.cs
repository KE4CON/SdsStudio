using System.Globalization;

namespace SdsStudio.Core.Hpdb;

/// <summary>
/// An HPDB resource id as written in the MyId / ParentId columns: "xxId=xx", e.g. "CountyId=5"
/// (SDS File Specification v2.00, "Rule each parameter — MyId/ParentId").
/// The spec writes the value as "xx" and its examples are all decimal integers; a value that is not
/// a decimal integer is treated as "not an id" rather than guessed at.
/// </summary>
public readonly record struct HpdbId(string Kind, int Value)
{
    // "ID system list" (File Specification v2.00). The list also names "cats" with no id ("---").
    public const string Country = "CountryId";
    public const string State = "StateId";
    public const string County = "CountyId";
    public const string Agency = "AgencyId";
    public const string Trunk = "TrunkId";
    public const string ChannelGroup = "CGroupId";
    public const string ConventionalFrequency = "CFreqId";
    public const string Site = "SiteId";
    public const string TrunkFrequency = "TFreqId";
    public const string TalkgroupGroup = "TGroupId";
    public const string Talkgroup = "Tid";

    public static bool TryParse(string? text, out HpdbId id)
    {
        id = default;
        if (string.IsNullOrEmpty(text)) return false;
        var eq = text.IndexOf('=');
        if (eq <= 0 || eq == text.Length - 1) return false;
        var kind = text[..eq];
        // Every kind ends in "Id" except the talkgroup's, which the spec spells "Tid".
        if (!kind.EndsWith("id", StringComparison.OrdinalIgnoreCase)) return false;
        if (!int.TryParse(text.AsSpan(eq + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return false;
        id = new HpdbId(kind, value);
        return true;
    }

    public static HpdbId? ParseOrNull(string? text) => TryParse(text, out var id) ? id : null;

    /// <summary>
    /// Reads a value that the spec documents only by name (e.g. the StateId column of [AreaState]),
    /// accepting either the "StateId=17" form used everywhere else or a bare "17".
    /// The spec does not show which form those columns use.
    /// </summary>
    public static int? ValueOf(string? text, string expectedKind)
    {
        if (TryParse(text, out var id)) return id.Kind == expectedKind ? id.Value : null;
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var bare) ? bare : null;
    }

    /// <summary>True when a column holds an HPDB id ("xxId=...") — used to blank ids when copying to a favorites list.</summary>
    public static bool LooksLikeId(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        var eq = text.IndexOf('=');
        return eq > 2 && text.AsSpan(0, eq).EndsWith("id", StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Kind}={Value}");
}
