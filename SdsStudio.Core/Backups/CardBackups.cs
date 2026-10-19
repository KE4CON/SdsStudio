using System.Globalization;
using System.Text.RegularExpressions;
using SdsStudio.Core.Diff;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;

namespace SdsStudio.Core.Backups;

/// <summary>What a backup holds.</summary>
public enum BackupKind
{
    /// <summary>A copy of the whole favorites_lists folder (f_list.cfg and every list file).</summary>
    FavoritesLists,
    /// <summary>A copy of profile.cfg (the scanner's own settings).</summary>
    Profile,
    /// <summary>A copy of discvery.cfg (Discovery sessions).</summary>
    Discovery,
}

/// <summary>One file inside a backup.</summary>
public sealed record BackupFile(string Name, long Bytes);

/// <summary>A favorites list recorded in a backup's f_list.cfg.</summary>
public sealed record BackupListInfo(string Name, string FileName, bool FileInBackup);

/// <summary>
/// One backup in SdsStudio_backups/ beside BCDx36HP. The real layout (see <see cref="SdCard"/>):
///   SdsStudio_backups/favorites_lists_yyyyMMdd_HHmmss[_n]/  f_list.cfg, f_000001.hpd, ...
///   SdsStudio_backups/profile_yyyyMMdd_HHmmss[_n].cfg
///   SdsStudio_backups/discvery_yyyyMMdd_HHmmss[_n].cfg
/// </summary>
public sealed record CardBackup(string Name, string Path, BackupKind Kind, DateTime Taken, int Sequence,
    IReadOnlyList<BackupFile> Files, IReadOnlyList<BackupListInfo> Lists)
{
    public long TotalBytes => Files.Sum(f => f.Bytes);

    /// <summary>"Favorites lists", "Scanner settings (profile.cfg)" or "Discovery sessions (discvery.cfg)".</summary>
    public string KindText => Kind switch
    {
        BackupKind.FavoritesLists => "Favorites lists",
        BackupKind.Profile => "Scanner settings (profile.cfg)",
        _ => "Discovery sessions (discvery.cfg)",
    };

    /// <summary>e.g. "3 favorites lists, 4 files, 12.3 KB" or "1 file, 4.1 KB".</summary>
    public string ContentsText =>
        (Kind == BackupKind.FavoritesLists ? $"{Lists.Count} favorites {(Lists.Count == 1 ? "list" : "lists")}, " : "")
        + $"{Files.Count} {(Files.Count == 1 ? "file" : "files")}, {FormatSize(TotalBytes)}";

    public static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB",
        _ => (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB",
    };
}

/// <summary>How one favorites list in a backup compares with the card now.</summary>
public enum BackupListState
{
    /// <summary>Same file content on the card now.</summary>
    Same,
    /// <summary>On both, different content. Restoring puts the backup's version back.</summary>
    Changed,
    /// <summary>In the backup but not on the card now (deleted since). Restoring brings it back.</summary>
    OnlyInBackup,
    /// <summary>On the card now but not in the backup (made since). Restoring the whole backup removes it.</summary>
    OnlyOnCard,
}

/// <summary>
/// One list's comparison. <see cref="Changes"/> runs FROM the card now TO the backup — i.e. it is
/// exactly what restoring would do ("+" = restoring adds it back, "-" = restoring removes it).
/// </summary>
public sealed record BackupListDiff(string FileName, string Name, BackupListState State, IReadOnlyList<ListChange> Changes, string Note)
{
    public int Added => Changes.Count(c => c.Kind == ChangeKind.Added);
    public int Removed => Changes.Count(c => c.Kind == ChangeKind.Removed);
    public int ChangedCount => Changes.Count(c => c.Kind == ChangeKind.Changed);

    public string StateText => State switch
    {
        BackupListState.Same => "Same",
        BackupListState.Changed => "Changed",
        BackupListState.OnlyInBackup => "Only in backup",
        _ => "Only on card",
    };

    /// <summary>e.g. "2 added, 1 removed, 3 changed (if restored)".</summary>
    public string ChangeText => State switch
    {
        BackupListState.Same => "No differences.",
        BackupListState.OnlyInBackup => "Deleted from the card since this backup; restoring brings it back.",
        BackupListState.OnlyOnCard => "Made after this backup; restoring the whole backup removes it (it goes into the safety backup first).",
        _ => Changes.Count == 0 ? Note
            : $"Restoring would: {Added} added, {Removed} removed, {ChangedCount} changed." + (Note.Length > 0 ? " " + Note : ""),
    };
}

/// <summary>A whole backup compared with the card now.</summary>
public sealed record BackupDiff(CardBackup Backup, IReadOnlyList<BackupListDiff> Lists, bool IndexDiffers, int SettingsLinesDiffering)
{
    public bool IsSameAsCard => Backup.Kind == BackupKind.FavoritesLists
        ? !IndexDiffers && Lists.All(l => l.State == BackupListState.Same)
        : SettingsLinesDiffering == 0;

    public string Summary
    {
        get
        {
            if (IsSameAsCard) return "This backup is the same as the card now — restoring it would change nothing.";
            if (Backup.Kind != BackupKind.FavoritesLists)
                return SettingsLinesDiffering < 0
                    ? $"The card has no {System.IO.Path.GetFileName(Backup.Kind == BackupKind.Profile ? ProfileConfig.FileName : DiscoveryConfig.FileName)} now; restoring puts this one back."
                    : $"{SettingsLinesDiffering} {(SettingsLinesDiffering == 1 ? "line differs" : "lines differ")} from the card now.";
            int changed = Lists.Count(l => l.State == BackupListState.Changed),
                gone = Lists.Count(l => l.State == BackupListState.OnlyInBackup),
                newer = Lists.Count(l => l.State == BackupListState.OnlyOnCard);
            var parts = new List<string>();
            if (changed > 0) parts.Add($"{changed} {(changed == 1 ? "list" : "lists")} changed since");
            if (gone > 0) parts.Add($"{gone} deleted since");
            if (newer > 0) parts.Add($"{newer} made since");
            if (IndexDiffers) parts.Add("list names, quick keys or on/off settings in f_list.cfg differ");
            return string.Join("; ", parts) + ".";
        }
    }
}

/// <summary>What a restore did.</summary>
public sealed record RestoreResult(CardBackup Backup, string? SafetyBackupPath, IReadOnlyList<string> FilesWritten,
    IReadOnlyList<string> FilesRemoved, string? ListFileName)
{
    public string Summary =>
        (ListFileName is null ? $"Restored the backup from {Backup.Taken:g}" : $"Restored {ListFileName} from the backup of {Backup.Taken:g}")
        + $": wrote {string.Join(", ", FilesWritten)}"
        + (FilesRemoved.Count > 0 ? $"; removed {string.Join(", ", FilesRemoved)}" : "")
        + "." + (SafetyBackupPath is null ? "" : $" The card as it was just before is saved in {SafetyBackupPath}, so this restore can be undone.");
}

/// <summary>
/// The backup browser: lists the backups SDS Studio has written beside BCDx36HP, compares any of
/// them with the card now (using <see cref="ListDiff"/>), and restores a whole backup or one list.
///
/// Every restore follows the card-write discipline: a FRESH backup of the card as it is now is
/// taken first (so the restore itself can be undone from the browser), files are copied
/// byte-for-byte (lossless), and app_data.cfg is deleted afterwards as the File Specification
/// requires after a PC application writes program data.
///
/// Restores are NOT blocked by validation errors: a backup is the card's own earlier state, and
/// refusing to put it back would leave the user stuck with whatever broke it.
/// </summary>
public static partial class CardBackups
{
    [GeneratedRegex(@"^(?<prefix>favorites_lists|profile|discvery)_(?<stamp>\d{8}_\d{6})(?:_(?<n>\d+))?(?<ext>\.cfg)?$")]
    private static partial Regex NamePattern();

    /// <summary>Every backup for this card, newest first.</summary>
    public static IReadOnlyList<CardBackup> List(SdCard card)
    {
        if (!Directory.Exists(card.BackupRoot)) return Array.Empty<CardBackup>();
        var found = new List<CardBackup>();
        foreach (var dir in Directory.GetDirectories(card.BackupRoot))
            if (Describe(dir, isDirectory: true) is { } b) found.Add(b);
        foreach (var file in Directory.GetFiles(card.BackupRoot))
            if (Describe(file, isDirectory: false) is { } b) found.Add(b);
        return found.OrderByDescending(b => b.Taken).ThenByDescending(b => b.Sequence)
            .ThenBy(b => b.Kind).ToList();
    }

    /// <summary>The backup called <paramref name="name"/> (its folder or file name), or null.</summary>
    public static CardBackup? Find(SdCard card, string name) =>
        List(card).FirstOrDefault(b => string.Equals(b.Name, name.Trim().TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase));

    private static CardBackup? Describe(string path, bool isDirectory)
    {
        var name = System.IO.Path.GetFileName(path);
        var m = NamePattern().Match(name);
        if (!m.Success) return null;
        var prefix = m.Groups["prefix"].Value;
        var isFavorites = prefix == "favorites_lists";
        if (isFavorites != isDirectory || isFavorites == m.Groups["ext"].Success) return null;
        if (!DateTime.TryParseExact(m.Groups["stamp"].Value, SdCard.BackupStampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var taken))
            return null;
        var seq = m.Groups["n"].Success && int.TryParse(m.Groups["n"].Value, out var n) ? n : 1;
        if (!isFavorites)
            return new CardBackup(name, path, prefix == "profile" ? BackupKind.Profile : BackupKind.Discovery, taken, seq,
                new[] { new BackupFile(name, new FileInfo(path).Length) }, Array.Empty<BackupListInfo>());

        var files = Directory.GetFiles(path).Select(f => new BackupFile(System.IO.Path.GetFileName(f), new FileInfo(f).Length))
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var lists = new List<BackupListInfo>();
        var indexPath = System.IO.Path.Combine(path, FavoritesIndexFileName);
        if (File.Exists(indexPath))
            foreach (var e in FavoritesIndex.Load(indexPath).Entries)
                lists.Add(new BackupListInfo(e.UserName, e.FileName, File.Exists(System.IO.Path.Combine(path, e.FileName))));
        return new CardBackup(name, path, BackupKind.FavoritesLists, taken, seq, files, lists);
    }

    private const string FavoritesIndexFileName = "f_list.cfg";

    // ------------------------------------------------------------------ compare

    /// <summary>Compares <paramref name="backup"/> with the card now.</summary>
    public static BackupDiff Compare(SdCard card, CardBackup backup)
    {
        if (backup.Kind != BackupKind.FavoritesLists)
        {
            var current = SettingsPathFor(card, backup.Kind);
            return new BackupDiff(backup, Array.Empty<BackupListDiff>(), false,
                File.Exists(current) ? CountDifferingLines(File.ReadAllText(current, HpdFile.FileEncoding), File.ReadAllText(backup.Path, HpdFile.FileEncoding)) : -1);
        }

        var backupIndexPath = System.IO.Path.Combine(backup.Path, FavoritesIndexFileName);
        var backupIndex = File.Exists(backupIndexPath) ? FavoritesIndex.Load(backupIndexPath) : FavoritesIndex.CreateNew();
        var cardIndex = card.LoadIndex();
        var cardEntries = cardIndex.Entries.ToDictionary(e => e.FileName, StringComparer.OrdinalIgnoreCase);
        var diffs = new List<BackupListDiff>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var e in backupIndex.Entries)
        {
            if (!seen.Add(e.FileName)) continue;
            var inBackup = System.IO.Path.Combine(backup.Path, e.FileName);
            var onCard = System.IO.Path.Combine(card.FavoritesFolder, e.FileName);
            if (!File.Exists(inBackup)) continue; // nothing to restore for it
            if (!cardEntries.ContainsKey(e.FileName) || !File.Exists(onCard))
            {
                diffs.Add(new(e.FileName, e.UserName, BackupListState.OnlyInBackup, Array.Empty<ListChange>(), ""));
                continue;
            }
            diffs.Add(CompareFiles(e.FileName, cardEntries[e.FileName].UserName, onCard, inBackup));
        }
        foreach (var e in cardIndex.Entries.Where(e => !seen.Contains(e.FileName)))
            diffs.Add(new(e.FileName, e.UserName, BackupListState.OnlyOnCard, Array.Empty<ListChange>(), ""));

        var indexDiffers = !File.Exists(card.FavoritesIndexPath) || !File.Exists(backupIndexPath)
            || !File.ReadAllBytes(card.FavoritesIndexPath).AsSpan().SequenceEqual(File.ReadAllBytes(backupIndexPath));
        return new BackupDiff(backup, diffs, indexDiffers, 0);
    }

    private static BackupListDiff CompareFiles(string fileName, string name, string onCard, string inBackup)
    {
        if (File.ReadAllBytes(onCard).AsSpan().SequenceEqual(File.ReadAllBytes(inBackup)))
            return new(fileName, name, BackupListState.Same, Array.Empty<ListChange>(), "");
        var changes = ListDiff.Compare(FavoritesList.Load(onCard), FavoritesList.Load(inBackup));
        return new(fileName, name, BackupListState.Changed, changes,
            changes.Count == 0 ? "The files differ only in lines SDS Studio doesn't compare (headers, layout or unknown records)." : "");
    }

    /// <summary>Lines in one text and not the other (as multisets), counted both ways.</summary>
    private static int CountDifferingLines(string a, string b)
    {
        static Dictionary<string, int> Count(string t)
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var l in t.Replace("\r\n", "\n").Split('\n')) d[l] = d.GetValueOrDefault(l) + 1;
            return d;
        }
        var ca = Count(a); var cb = Count(b);
        return ca.Keys.Union(cb.Keys).Sum(k => Math.Abs(ca.GetValueOrDefault(k) - cb.GetValueOrDefault(k)));
    }

    private static string SettingsPathFor(SdCard card, BackupKind kind) => kind == BackupKind.Profile ? card.ProfilePath : card.DiscoveryPath;

    // ------------------------------------------------------------------ restore

    /// <summary>
    /// Restores a whole backup. For a favorites backup, favorites_lists ends up exactly as the
    /// backup has it: every file in it is copied back byte-for-byte, and list files made since
    /// (not in the backup) are removed — they are in the fresh safety backup first. For a
    /// profile.cfg / discvery.cfg backup, that one file is put back (after its own backup).
    /// </summary>
    public static RestoreResult Restore(SdCard card, CardBackup backup)
    {
        var session = SdCard.Open(card.DataRoot); // fresh session object: its backups are new ones
        var written = new List<string>();
        var removed = new List<string>();
        string? safety;

        if (backup.Kind != BackupKind.FavoritesLists)
        {
            if (!File.Exists(backup.Path)) throw new FileNotFoundException($"The backup {backup.Name} is no longer there.", backup.Path);
            var dest = SettingsPathFor(session, backup.Kind);
            session.BackupSettingsFileOnce(dest);
            safety = session.SettingsBackupPaths.TryGetValue(System.IO.Path.GetFileName(dest), out var p) ? p : null;
            File.Copy(backup.Path, dest, overwrite: true);
            written.Add(System.IO.Path.GetFileName(dest));
            session.InvalidateResumeState();
            return new RestoreResult(backup, safety, written, removed, null);
        }

        if (!Directory.Exists(backup.Path)) throw new DirectoryNotFoundException($"The backup {backup.Name} is no longer there.");
        var backupFiles = Directory.GetFiles(backup.Path).Select(System.IO.Path.GetFileName).OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (backupFiles.Count == 0) throw new InvalidOperationException($"The backup {backup.Name} is empty, so there is nothing to restore.");

        safety = session.TakeBackup();
        Directory.CreateDirectory(session.FavoritesFolder);
        foreach (var f in Directory.GetFiles(session.FavoritesFolder))
        {
            var name = System.IO.Path.GetFileName(f);
            if (backupFiles.Contains(name)) continue;
            File.Delete(f);
            removed.Add(name);
        }
        foreach (var name in backupFiles.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
        {
            File.Copy(System.IO.Path.Combine(backup.Path, name), System.IO.Path.Combine(session.FavoritesFolder, name), overwrite: true);
            written.Add(name);
        }
        session.InvalidateResumeState();
        return new RestoreResult(backup, safety, written, removed, null);
    }

    /// <summary>
    /// Restores one list file from a favorites backup. The file is copied back byte-for-byte. Its
    /// f_list.cfg line (name, quick key, on/off settings) is left as it is on the card now — unless
    /// the list was deleted from the card since, in which case the backup's own line is put back.
    /// </summary>
    public static RestoreResult RestoreList(SdCard card, CardBackup backup, string listFileName)
    {
        if (backup.Kind != BackupKind.FavoritesLists)
            throw new InvalidOperationException($"{backup.Name} is a settings backup, not a favorites-lists backup.");
        var fileName = listFileName.Trim();
        if (fileName.Length == 0 || System.IO.Path.GetFileName(fileName) != fileName
            || !fileName.EndsWith(".hpd", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"'{listFileName}' is not a favorites list file name (for example f_000001.hpd).");
        var source = System.IO.Path.Combine(backup.Path, fileName);
        if (!File.Exists(source)) throw new FileNotFoundException($"The backup {backup.Name} has no {fileName}.", source);

        var session = SdCard.Open(card.DataRoot);
        var safety = session.TakeBackup();
        Directory.CreateDirectory(session.FavoritesFolder);
        File.Copy(source, System.IO.Path.Combine(session.FavoritesFolder, fileName), overwrite: true);
        var written = new List<string> { fileName };

        var index = session.LoadIndex();
        if (!index.Entries.Any(e => string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase)))
        {
            var backupIndexPath = System.IO.Path.Combine(backup.Path, FavoritesIndexFileName);
            var fromBackup = File.Exists(backupIndexPath)
                ? FavoritesIndex.Load(backupIndexPath).Entries.FirstOrDefault(e => string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase))
                : null;
            index.File.Records.Add(fromBackup?.Record.Clone()
                                   ?? FavoritesListEntry.Create(System.IO.Path.GetFileNameWithoutExtension(fileName), fileName).Record);
            session.SaveIndex(index); // backup already taken above; also deletes app_data.cfg
            written.Add(FavoritesIndexFileName);
        }
        session.InvalidateResumeState();
        return new RestoreResult(backup, safety, written, Array.Empty<string>(), fileName);
    }
}
