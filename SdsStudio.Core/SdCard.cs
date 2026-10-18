using SdsStudio.Core.Favorites;

namespace SdsStudio.Core;

/// <summary>
/// The scanner's microSD card (or a copy of it on disk). Point it at the card root, or at the
/// BCDx36HP folder itself.
///
/// Layout (SDS File Specification):
///   BCDx36HP/scanner.inf, profile.cfg, app_data.cfg
///   BCDx36HP/favorites_lists/f_list.cfg, f_000001.hpd, ...
///   BCDx36HP/HPDB/hpdb.cfg, s_000001.hpd, ...
/// </summary>
public sealed class SdCard
{
    public const string DataFolderName = "BCDx36HP";

    private SdCard(string dataRoot) => DataRoot = dataRoot;

    public string DataRoot { get; }
    public string FavoritesFolder => Path.Combine(DataRoot, "favorites_lists");
    public string FavoritesIndexPath => Path.Combine(FavoritesFolder, "f_list.cfg");
    public string AppDataPath => Path.Combine(DataRoot, "app_data.cfg");
    public string ScannerInfoPath => Path.Combine(DataRoot, "scanner.inf");
    public string HpdbFolder => Path.Combine(DataRoot, "HPDB");

    public static bool TryOpen(string path, out SdCard? card)
    {
        card = null;
        if (!Directory.Exists(path)) return false;
        var candidates = new[] { path, Path.Combine(path, DataFolderName) };
        var root = candidates.FirstOrDefault(p =>
            Directory.Exists(Path.Combine(p, "favorites_lists")) || File.Exists(Path.Combine(p, "scanner.inf")));
        if (root is null) return false;
        card = new SdCard(root);
        return true;
    }

    public static SdCard Open(string path) =>
        TryOpen(path, out var c) ? c! : throw new DirectoryNotFoundException(
            $"No {DataFolderName} data found at '{path}'. Point at the SD card root or its {DataFolderName} folder.");

    /// <summary>Creates an empty card layout (useful for building a card image offline).</summary>
    public static SdCard CreateEmpty(string cardRoot)
    {
        var root = Path.Combine(cardRoot, DataFolderName);
        Directory.CreateDirectory(Path.Combine(root, "favorites_lists"));
        var card = new SdCard(root);
        FavoritesIndex.CreateNew().Save(card.FavoritesIndexPath);
        return card;
    }

    /// <summary>Model and firmware from scanner.inf ("Scanner Model ESN F_Ver ...").</summary>
    public (string Model, string Firmware)? ReadScannerInfo()
    {
        if (!File.Exists(ScannerInfoPath)) return null;
        var rec = Hpd.HpdFile.Load(ScannerInfoPath).Find("Scanner");
        return rec is null ? null : (rec.Get(0), rec.Get(2));
    }

    public FavoritesIndex LoadIndex() =>
        File.Exists(FavoritesIndexPath) ? FavoritesIndex.Load(FavoritesIndexPath) : FavoritesIndex.CreateNew();

    public FavoritesList LoadList(FavoritesListEntry entry) => FavoritesList.Load(Path.Combine(FavoritesFolder, entry.FileName));

    public string NextListFileName()
    {
        var used = Directory.Exists(FavoritesFolder)
            ? Directory.GetFiles(FavoritesFolder, "*.hpd").Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string?>();
        for (int n = 1; n <= 999_999; n++)
        {
            var name = $"f_{n:000000}.hpd";
            if (!used.Contains(name) && !used.Contains($"favorites_{n:000000}.hpd")) return name;
        }
        throw new InvalidOperationException("No free favorites list file names.");
    }

    /// <summary>Creates a new empty favorites list and registers it in f_list.cfg.</summary>
    public FavoritesListEntry CreateList(string userName)
    {
        Directory.CreateDirectory(FavoritesFolder);
        var index = LoadIndex();
        var entry = index.Add(userName, NextListFileName());
        FavoritesList.CreateNew().Save(Path.Combine(FavoritesFolder, entry.FileName));
        index.Save(FavoritesIndexPath);
        InvalidateResumeState();
        return entry;
    }

    /// <summary>
    /// Writes a list back. Takes a backup of favorites_lists first (once per session object)
    /// and removes app_data.cfg, which the spec requires after a PC app writes program data.
    /// </summary>
    public void SaveList(FavoritesListEntry entry, FavoritesList list)
    {
        BackupOnce();
        list.Save(Path.Combine(FavoritesFolder, entry.FileName));
        InvalidateResumeState();
    }

    public void SaveIndex(FavoritesIndex index)
    {
        BackupOnce();
        index.Save(FavoritesIndexPath);
        InvalidateResumeState();
    }

    public string? LastBackupPath { get; private set; }

    private void BackupOnce()
    {
        if (LastBackupPath is not null || !Directory.Exists(FavoritesFolder)) return;
        var dest = Path.Combine(Path.GetDirectoryName(DataRoot) ?? DataRoot, "SdsStudio_backups",
            $"favorites_lists_{DateTime.Now:yyyyMMdd_HHmmss}");
        Directory.CreateDirectory(dest);
        foreach (var f in Directory.GetFiles(FavoritesFolder))
            File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), overwrite: true);
        LastBackupPath = dest;
    }

    /// <summary>"PC application must delete this file, when it writes program data to scanner." — File Spec.</summary>
    private void InvalidateResumeState()
    {
        if (File.Exists(AppDataPath)) File.Delete(AppDataPath);
    }
}
