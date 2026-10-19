using SdsStudio.Core.Favorites;
using SdsStudio.Core.Settings;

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
    public string ProfilePath => Path.Combine(DataRoot, ProfileConfig.FileName);
    /// <summary>"discvery.cfg" — the spec's spelling.</summary>
    public string DiscoveryPath => Path.Combine(DataRoot, DiscoveryConfig.FileName);
    public string BackupRoot => Path.Combine(Path.GetDirectoryName(DataRoot) ?? DataRoot, BackupFolderName);
    public const string BackupFolderName = "SdsStudio_backups";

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
        return rec is null ? null : (rec.Get(0).Trim(), rec.Get(2).Trim()); // F_Ver has a trailing space on a real SDS200
    }

    /// <summary>
    /// The card's model: profile.cfg ProductName first, then scanner.inf Model. Unknown for
    /// anything other than SDS100/SDS200.
    /// </summary>
    public ScannerModel ReadScannerModel()
    {
        var model = File.Exists(ProfilePath) ? LoadProfile()?.Model ?? ScannerModel.Unknown : ScannerModel.Unknown;
        return model != ScannerModel.Unknown ? model : ScannerModels.Parse(ReadScannerInfo()?.Model);
    }

    /// <summary>profile.cfg, or null if the card has none.</summary>
    public ProfileConfig? LoadProfile() => File.Exists(ProfilePath) ? ProfileConfig.Load(ProfilePath) : null;

    /// <summary>True when the card has a HomePatrol database (HPDB/hpdb.cfg).</summary>
    public bool HasHpdb => Hpdb.HpdbCatalog.Exists(HpdbFolder);

    /// <summary>The card's firmware folder (holds the scanner's ZIP and city tables).</summary>
    public string FirmwareFolder => Path.Combine(DataRoot, "firmware");

    /// <summary>The scanner's own ZIP-code table from this card, or null when the card has none.</summary>
    public Geo.ZipTable? LoadZipTable() =>
        Geo.ZipTable.FindFile(FirmwareFolder) is { } path ? Geo.ZipTable.Load(path) : null;

    /// <summary>
    /// Opens the card's HomePatrol database (reads hpdb.cfg; state files load on demand). Read-only.
    /// Throws <see cref="FileNotFoundException"/> when the card has no HPDB/hpdb.cfg.
    /// </summary>
    public Hpdb.HpdbCatalog OpenHpdb(CancellationToken cancellationToken = default) =>
        Hpdb.HpdbCatalog.Load(HpdbFolder, cancellationToken);

    /// <summary>discvery.cfg, or null if the card has none.</summary>
    public DiscoveryConfig? LoadDiscovery() => File.Exists(DiscoveryPath) ? DiscoveryConfig.Load(DiscoveryPath) : null;

    /// <summary>
    /// Writes profile.cfg with the same discipline as <see cref="SaveList"/>: favorites_lists and
    /// the current profile.cfg are backed up first, and app_data.cfg is deleted afterwards. The spec
    /// says app_data.cfg must go "when [a PC application] writes program data to scanner"; it holds
    /// resume state that points into profile.cfg (e.g. [CustomSearch] "Bank 0-9", [ToneOut]
    /// "Channel 1-32"), so a stale copy could resume into a range or channel that has changed.
    /// </summary>
    public void SaveProfile(ProfileConfig profile)
    {
        BackupOnce();
        BackupSettingsFileOnce(ProfilePath);
        profile.Save(ProfilePath);
        InvalidateResumeState();
    }

    /// <summary>Writes discvery.cfg with the same backup-first + app_data.cfg-delete discipline.</summary>
    public void SaveDiscovery(DiscoveryConfig discovery)
    {
        BackupOnce();
        BackupSettingsFileOnce(DiscoveryPath);
        discovery.Save(DiscoveryPath);
        InvalidateResumeState();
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

    /// <summary>
    /// Creates a new empty favorites list and registers it in f_list.cfg, with the same discipline
    /// as <see cref="SaveList"/>: favorites_lists (including the current f_list.cfg) is backed up
    /// first, and app_data.cfg is deleted afterwards.
    /// </summary>
    /// <param name="contents">The new list's systems; null writes an empty list.</param>
    /// <param name="locationControl">The new [F-List] line's LocationControl column (On = scan by location).</param>
    public FavoritesListEntry CreateList(string userName, FavoritesList? contents = null, bool locationControl = false)
    {
        BackupOnce(); // before CreateDirectory, so a card with no favorites_lists yet gets no empty backup
        Directory.CreateDirectory(FavoritesFolder);
        var index = LoadIndex();
        var entry = index.Add(userName, NextListFileName());
        if (locationControl) entry.LocationControl = true;
        (contents ?? FavoritesList.CreateNew()).Save(Path.Combine(FavoritesFolder, entry.FileName));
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

    /// <summary>Folder-name prefix of a favorites_lists backup: favorites_lists_yyyyMMdd_HHmmss[_n].</summary>
    public const string FavoritesBackupPrefix = "favorites_lists_";
    /// <summary>Timestamp format used in every backup name (local time, second resolution).</summary>
    public const string BackupStampFormat = "yyyyMMdd_HHmmss";

    private void BackupOnce()
    {
        if (LastBackupPath is not null) return;
        TakeBackup();
    }

    /// <summary>
    /// Always takes a NEW backup of favorites_lists (even if this session object already took one)
    /// and makes it <see cref="LastBackupPath"/>. Used before a restore or a card-to-card sync, so
    /// the operation can itself be undone. Returns null when the card has no favorites_lists yet.
    /// The folder name is unique: a second backup in the same second gets a "_2" (then "_3"...)
    /// suffix instead of overwriting the first.
    /// </summary>
    public string? TakeBackup()
    {
        if (!Directory.Exists(FavoritesFolder)) return null;
        var dest = UniquePath(Path.Combine(BackupRoot, $"{FavoritesBackupPrefix}{DateTime.Now.ToString(BackupStampFormat, System.Globalization.CultureInfo.InvariantCulture)}"), "");
        Directory.CreateDirectory(dest);
        foreach (var f in Directory.GetFiles(FavoritesFolder))
            File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), overwrite: false);
        LastBackupPath = dest;
        return dest;
    }

    /// <summary><paramref name="basePath"/> + <paramref name="extension"/>, or basePath_2, _3... if that already exists.</summary>
    private static string UniquePath(string basePath, string extension)
    {
        var candidate = basePath + extension;
        for (int n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++)
            candidate = $"{basePath}_{n}{extension}";
        return candidate;
    }

    /// <summary>True when both objects point at the same BCDx36HP folder on disk.</summary>
    public bool IsSameCardAs(SdCard other) =>
        string.Equals(Path.GetFullPath(DataRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                      Path.GetFullPath(other.DataRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                      OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private readonly Dictionary<string, string> _settingsBackups = new(StringComparer.Ordinal);

    /// <summary>Paths of the profile.cfg / discvery.cfg backups taken by this session object, keyed by file name.</summary>
    public IReadOnlyDictionary<string, string> SettingsBackupPaths => _settingsBackups;

    /// <summary>Copies a settings file (once per session object) to SdsStudio_backups/&lt;name&gt;_&lt;stamp&gt;.cfg.</summary>
    internal void BackupSettingsFileOnce(string path)
    {
        var name = Path.GetFileName(path);
        if (_settingsBackups.ContainsKey(name) || !File.Exists(path)) return;
        Directory.CreateDirectory(BackupRoot);
        var stamp = DateTime.Now.ToString(BackupStampFormat, System.Globalization.CultureInfo.InvariantCulture);
        var dest = UniquePath(Path.Combine(BackupRoot, $"{Path.GetFileNameWithoutExtension(name)}_{stamp}"), Path.GetExtension(name));
        File.Copy(path, dest, overwrite: false);
        _settingsBackups[name] = dest;
    }

    /// <summary>"PC application must delete this file, when it writes program data to scanner." — File Spec.</summary>
    internal void InvalidateResumeState()
    {
        if (File.Exists(AppDataPath)) File.Delete(AppDataPath);
    }
}
