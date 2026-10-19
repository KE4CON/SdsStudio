using SdsStudio.Core.Hpd;

namespace SdsStudio.Core.CardFolders;

/// <summary>
/// Line splitting for the scanner's .log files. The spec's Basic Rules make TAB the separator for
/// its data files and the log sections are drawn in the same "Keyword  field  field" style, so TAB
/// is assumed; a line with no TAB but with commas is split on commas instead, in case the real
/// files differ (no real sample exists yet — CLAUDE.md "Unverified on hardware").
/// </summary>
public static class CardLogLines
{
    private const string ToneLockoutToken = "L/O";

    /// <summary>Lines of a log file with their 1-based numbers (Latin-1, like every card file).</summary>
    public static IEnumerable<(int Number, string Text)> Read(string path, CancellationToken ct = default)
    {
        int n = 0;
        foreach (var line in File.ReadLines(path, HpdFile.FileEncoding))
        {
            ct.ThrowIfCancellationRequested();
            n++;
            yield return (n, line.TrimEnd('\r'));
        }
    }

    /// <summary>Splits a line on TAB, or on commas when it has no TAB.</summary>
    public static string[] Split(string line)
    {
        if (line.Contains('\t')) return line.Split('\t');
        if (!line.Contains(',')) return new[] { line };
        // A ",L/O" tone-lockout suffix (spec "Sub Audio" note) stays with the tone it follows.
        var parts = new List<string>();
        foreach (var token in line.Split(',').Select(s => s.Trim()))
        {
            if (token.Equals(ToneLockoutToken, StringComparison.OrdinalIgnoreCase) && parts.Count > 0) parts[^1] += "," + token;
            else parts.Add(token);
        }
        return parts.ToArray();
    }

    /// <summary>The standard header records every Uniden data file starts with.</summary>
    public static bool IsHeader(string keyword) =>
        keyword is "TargetModel" or "FormatVersion";
}
