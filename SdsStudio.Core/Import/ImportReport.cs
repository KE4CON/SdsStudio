namespace SdsStudio.Core.Import;

/// <summary>What happened to one input row (or one fetched record) during an import.</summary>
public enum ImportIssueKind
{
    /// <summary>The row was NOT added. The message says why.</summary>
    Skipped,
    /// <summary>The row was added, but something about it needs the user's attention.</summary>
    Warning,
    /// <summary>The row was added; the message explains a conversion choice.</summary>
    Info,
}

/// <summary>One note from an import. <paramref name="Line"/> is the 1-based source line, when there is one.</summary>
public sealed record ImportIssue(ImportIssueKind Kind, int? Line, string Message)
{
    public override string ToString() => Line is { } l ? $"{Kind} (line {l}): {Message}" : $"{Kind}: {Message}";
}

/// <summary>
/// The outcome of an import: how many channels/talkgroups were added and every skip/warning,
/// so the UI can show the user exactly what did and didn't come across. Importers never throw
/// for bad input rows — they record an issue and carry on.
/// </summary>
public sealed class ImportReport
{
    private readonly List<ImportIssue> _issues = new();

    public int Added { get; private set; }
    public IReadOnlyList<ImportIssue> Issues => _issues;
    public IEnumerable<ImportIssue> Skipped => _issues.Where(i => i.Kind == ImportIssueKind.Skipped);
    public IEnumerable<ImportIssue> Warnings => _issues.Where(i => i.Kind == ImportIssueKind.Warning);

    public void CountAdded(int n = 1) => Added += n;
    public void Skip(int? line, string message) => _issues.Add(new(ImportIssueKind.Skipped, line, message));
    public void Warn(int? line, string message) => _issues.Add(new(ImportIssueKind.Warning, line, message));
    public void Note(int? line, string message) => _issues.Add(new(ImportIssueKind.Info, line, message));

    public override string ToString() =>
        $"{Added} added, {Skipped.Count()} skipped, {Warnings.Count()} warnings";
}
