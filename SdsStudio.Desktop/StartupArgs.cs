namespace SdsStudio.Desktop;

/// <summary>Reads the program's own command line: <c>sdsstudio [card-path] [--live &lt;SDS200 address&gt;]</c>,
/// plus the developer-only screenshot switches (Preview/ScreenshotMode.cs) and <c>--tab &lt;header&gt;</c>.</summary>
public static class StartupArgs
{
    /// <summary>Switches followed by a value that is not the card path.</summary>
    private static readonly string[] SwitchesWithValues =
        new[] { "--live", "--tab" }.Concat(Preview.ScreenshotMode.SwitchesWithValues).ToArray();

    /// <summary>The first argument that is neither a switch nor a switch's value (any switch may be
    /// given more than once, e.g. --set), or null when there is none.</summary>
    public static string? CardPath(IReadOnlyList<string> args)
    {
        var values = args.Select((a, i) => (a, i)).Where(x => SwitchesWithValues.Contains(x.a)).Select(x => x.i + 1).ToHashSet();
        return args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && !values.Contains(i)).FirstOrDefault();
    }
}
