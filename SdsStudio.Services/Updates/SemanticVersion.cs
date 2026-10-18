namespace SdsStudio.Services.Updates;

/// <summary>
/// A Semantic Versioning 2.0.0 version (semver.org): MAJOR.MINOR.PATCH, an optional pre-release
/// (<c>-beta.2</c>, <c>-rc.1</c>) and optional build metadata (<c>+abc123</c>, ignored for ordering).
/// A leading <c>v</c> (as in the git tag <c>v1.2.3</c>) is accepted.
/// </summary>
/// <remarks>
/// Precedence follows semver.org §11: a pre-release sorts BEFORE its release
/// (<c>1.0.0-beta &lt; 1.0.0-rc.1 &lt; 1.0.0</c>); pre-release identifiers compare numerically when
/// both are numbers (<c>beta.2 &lt; beta.10</c>), otherwise ordinally, and a numeric identifier
/// sorts before a textual one.
/// </remarks>
public sealed record SemanticVersion(int Major, int Minor, int Patch, IReadOnlyList<string> PreRelease)
    : IComparable<SemanticVersion>
{
    public bool IsPreRelease => PreRelease.Count > 0;

    public static bool TryParse(string? text, out SemanticVersion version)
    {
        version = new SemanticVersion(0, 0, 0, Array.Empty<string>());
        if (string.IsNullOrWhiteSpace(text)) return false;

        var s = text.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];

        var plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];

        string[] pre = Array.Empty<string>();
        var dash = s.IndexOf('-');
        if (dash >= 0)
        {
            pre = s[(dash + 1)..].Split('.');
            if (pre.Any(p => p.Length == 0)) return false;
            s = s[..dash];
        }

        var core = s.Split('.');
        // Accept "1.2" as "1.2.0" for robustness; reject anything else that is not 2–3 numbers.
        if (core.Length is < 2 or > 3) return false;
        if (!int.TryParse(core[0], out var major) || major < 0) return false;
        if (!int.TryParse(core[1], out var minor) || minor < 0) return false;
        var patch = 0;
        if (core.Length == 3 && (!int.TryParse(core[2], out patch) || patch < 0)) return false;

        version = new SemanticVersion(major, minor, patch, pre);
        return true;
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null) return 1;
        var c = Major.CompareTo(other.Major);
        if (c != 0) return c;
        c = Minor.CompareTo(other.Minor);
        if (c != 0) return c;
        c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;

        // A release outranks any pre-release of the same MAJOR.MINOR.PATCH.
        if (!IsPreRelease && other.IsPreRelease) return 1;
        if (IsPreRelease && !other.IsPreRelease) return -1;

        for (var i = 0; i < Math.Min(PreRelease.Count, other.PreRelease.Count); i++)
        {
            c = CompareIdentifier(PreRelease[i], other.PreRelease[i]);
            if (c != 0) return c;
        }
        return PreRelease.Count.CompareTo(other.PreRelease.Count);
    }

    private static int CompareIdentifier(string a, string b)
    {
        var aNum = long.TryParse(a, out var an);
        var bNum = long.TryParse(b, out var bn);
        if (aNum && bNum) return an.CompareTo(bn);
        if (aNum) return -1;
        if (bNum) return 1;
        return string.CompareOrdinal(a.ToLowerInvariant(), b.ToLowerInvariant());
    }

    public static bool operator >(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) > 0;
    public static bool operator <(SemanticVersion a, SemanticVersion b) => a.CompareTo(b) < 0;

    public override string ToString() =>
        $"{Major}.{Minor}.{Patch}" + (IsPreRelease ? "-" + string.Join('.', PreRelease) : "");

    // Records compare collections by reference; compare the identifiers by value instead.
    public bool Equals(SemanticVersion? other) => other is not null && CompareTo(other) == 0;

    public override int GetHashCode() =>
        HashCode.Combine(Major, Minor, Patch, string.Join('.', PreRelease).ToLowerInvariant());
}
