namespace SdsStudio.Core.CardFolders;

/// <summary>
/// Folder names under BCDx36HP that SDS Studio reads but never writes (SDS File Specification
/// v2.00, "microSD directory image"). The card is FAT, which ignores case; a copy on a Linux or
/// macOS disk may not, so lookups here ignore case too.
/// </summary>
public static class CardPaths
{
    public const string DiscoveryFolder = "discovery";
    public const string ConventionalFolder = "Conventional";
    public const string TrunkFolder = "Trunk";
    public const string SummaryLog = "summary.log";
    public const string DetailLog = "detail.log";
    public const string ActivityLogFolder = "activity_log";
    public const string ActivityLogExtension = ".log";
    public const string AudioFolder = "audio";
    public const string InnerRecFolder = "inner_rec";
    public const string UserRecFolder = "user_rec";
    public const string AlertFolder = "alert";
    public const string FirmwareFolder = "firmware";
    public const string WavExtension = ".wav";

    /// <summary>The child folder of <paramref name="parent"/> named <paramref name="name"/> (any case), or null.</summary>
    public static string? FindFolder(string? parent, string name)
    {
        if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return null;
        var exact = Path.Combine(parent, name);
        if (Directory.Exists(exact)) return exact;
        try
        {
            return Directory.EnumerateDirectories(parent)
                .FirstOrDefault(d => string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The file in <paramref name="folder"/> named <paramref name="name"/> (any case), or null.</summary>
    public static string? FindFile(string? folder, string name)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
        var exact = Path.Combine(folder, name);
        if (File.Exists(exact)) return exact;
        try
        {
            return Directory.EnumerateFiles(folder)
                .FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Files in <paramref name="folder"/> with <paramref name="extension"/> (any case), sorted by name; empty when unreadable.</summary>
    public static IReadOnlyList<string> FilesWithExtension(string? folder, string extension)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return Array.Empty<string>();
        try
        {
            return Directory.EnumerateFiles(folder)
                .Where(f => string.Equals(Path.GetExtension(f), extension, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    /// <summary>Sub-folders of <paramref name="folder"/>, sorted by name; empty when unreadable.</summary>
    public static IReadOnlyList<string> SubFolders(string? folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return Array.Empty<string>();
        try
        {
            return Directory.EnumerateDirectories(folder)
                .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }
}
