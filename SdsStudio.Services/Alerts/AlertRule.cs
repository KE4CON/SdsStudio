using System.Globalization;
using System.Text.RegularExpressions;

namespace SdsStudio.Services.Alerts;

/// <summary>When a rule is checked.</summary>
public enum AlertTrigger
{
    /// <summary>As soon as a transmission starts (fastest; unit ID may not be known yet).</summary>
    HitStart,
    /// <summary>When the transmission ends (duration and unit ID known).</summary>
    HitEnd,
}

/// <summary>
/// One alert rule. Every match field is optional: empty means "any". Text fields accept wildcards
/// (<c>*</c> any run of characters, <c>?</c> one character) and alternatives separated by <c>|</c>,
/// case-insensitively (e.g. <c>Fire*|EMS*</c>). <see cref="Tgid"/> and <see cref="UnitId"/> also
/// accept numeric ranges (<c>1000-1099</c>). <see cref="Frequency"/> compares numerically in MHz
/// when given as a plain number (<c>154.415</c> matches the scanner's <c>154.4150MHz</c>).
/// Serialized to JSON by <see cref="AlertRuleStore"/> — it never holds secrets.
/// </summary>
public sealed record AlertRule
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; init; } = "";
    public bool Enabled { get; init; } = true;
    public AlertTrigger Trigger { get; init; } = AlertTrigger.HitStart;

    public string? System { get; init; }
    public string? Department { get; init; }
    public string? Channel { get; init; }
    public string? Tgid { get; init; }
    public string? Frequency { get; init; }
    public string? ServiceType { get; init; }
    public string? UnitId { get; init; }

    /// <summary>Only for <see cref="AlertTrigger.HitEnd"/>: ignore hits shorter than this many seconds.</summary>
    public double MinimumDurationSeconds { get; init; }

    /// <summary>After firing, the rule stays quiet for this many seconds (0 = every hit).</summary>
    public int CooldownSeconds { get; init; } = 60;

    /// <summary>Push priority 1 (min) … 5 (max/urgent), as ntfy defines it; 3 = default.</summary>
    public int Priority { get; init; } = 3;

    /// <summary>Extra ntfy tags (emoji short codes or plain words).</summary>
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    /// <summary>Names of sinks to notify (e.g. "ntfy", "mqtt"); empty = all sinks.</summary>
    public IReadOnlyList<string> Sinks { get; init; } = Array.Empty<string>();

    public TimeSpan Cooldown => TimeSpan.FromSeconds(Math.Max(0, CooldownSeconds));

    /// <summary>True when every non-empty field matches the hit (ignores Enabled, trigger and cooldown).</summary>
    public bool Matches(Hit hit) =>
        AlertPattern.MatchText(System, hit.System)
        && AlertPattern.MatchText(Department, hit.Department)
        && AlertPattern.MatchText(Channel, hit.Channel)
        && AlertPattern.MatchNumberOrText(Tgid, hit.Tgid)
        && AlertPattern.MatchFrequency(Frequency, hit.Frequency)
        && AlertPattern.MatchText(ServiceType, hit.ServiceType)
        && AlertPattern.MatchUnitId(UnitId, hit.UnitId);
}

/// <summary>Wildcard / range matching used by <see cref="AlertRule"/>. Pure functions.</summary>
public static class AlertPattern
{
    private const string MegahertzSuffix = "MHz";
    /// <summary>Two frequencies within 50 Hz are the same channel.</summary>
    private const decimal FrequencyToleranceMHz = 0.00005m;

    private static IEnumerable<string> Alternatives(string pattern) =>
        pattern.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public static bool MatchText(string? pattern, string? value)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return true;
        value = (value ?? "").Trim();
        return Alternatives(pattern).Any(p => Glob(p, value));
    }

    /// <summary>Glob match, case-insensitive, whole string.</summary>
    public static bool Glob(string pattern, string value)
    {
        if (pattern.IndexOfAny(new[] { '*', '?' }) < 0) return string.Equals(pattern, value, StringComparison.OrdinalIgnoreCase);
        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return Regex.IsMatch(value, regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    }

    /// <summary>Numeric range ("100-199") or glob, per alternative.</summary>
    public static bool MatchNumberOrText(string? pattern, string? value)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return true;
        value = (value ?? "").Trim();
        foreach (var p in Alternatives(pattern))
        {
            if (TryRange(p, out var lo, out var hi))
            {
                if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= lo && n <= hi) return true;
            }
            else if (Glob(p, value)) return true;
        }
        return false;
    }

    public static bool MatchUnitId(string? pattern, int? unitId)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return true;
        return unitId is { } id && MatchNumberOrText(pattern, id.ToString(CultureInfo.InvariantCulture));
    }

    public static bool MatchFrequency(string? pattern, string? value)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return true;
        var v = StripMHz(value);
        foreach (var p in Alternatives(pattern))
        {
            var pv = StripMHz(p);
            if (TryMHz(pv, out var want) && TryMHz(v, out var have))
            {
                if (Math.Abs(want - have) <= FrequencyToleranceMHz) return true;
            }
            else if (Glob(pv, v)) return true;
        }
        return false;
    }

    /// <summary>Parses the scanner's "xxxx.xxxxMHz" (or a plain number) to MHz.</summary>
    public static bool TryMHz(string? s, out decimal mhz) =>
        decimal.TryParse(StripMHz(s), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out mhz);

    private static string StripMHz(string? s)
    {
        var t = (s ?? "").Trim();
        return t.EndsWith(MegahertzSuffix, StringComparison.OrdinalIgnoreCase) ? t[..^MegahertzSuffix.Length].Trim() : t;
    }

    private static bool TryRange(string p, out long lo, out long hi)
    {
        lo = hi = 0;
        var dash = p.IndexOf('-');
        return dash > 0
            && long.TryParse(p[..dash].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out lo)
            && long.TryParse(p[(dash + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out hi)
            && lo <= hi;
    }
}
