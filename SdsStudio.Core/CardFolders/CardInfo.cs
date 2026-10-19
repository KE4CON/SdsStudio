using System.Globalization;
using System.Text.RegularExpressions;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Hpdb;
using SdsStudio.Core.Settings;

namespace SdsStudio.Core.CardFolders;

/// <summary>
/// What a card says about the radio and its data: scanner.inf (model, ESN, firmware, table
/// versions), hpdb.cfg's DateModified (the database's age), the ZIP / City table files in
/// firmware/, and how many favorites lists there are. Read-only; never throws for bad content —
/// unreadable parts are listed in <see cref="Problems"/>.
/// </summary>
public sealed partial record CardInfo
{
    public const string ScannerKeyword = "Scanner";
    public const string ZipTablePrefix = "ZipTable_";
    public const string CityTablePrefix = "CityTable_";
    public const string TableExtension = ".dat";

    /// <summary>"V1_00_00" in a table file name → "1.00.00".</summary>
    [GeneratedRegex(@"_V(?<v>\d+(?:_\d+)*)\.dat$", RegexOptions.IgnoreCase)]
    private static partial Regex TableVersionPattern();

    public string DataRoot { get; init; } = "";
    public bool HasScannerInfo { get; init; }
    /// <summary>scanner.inf Model, as written (e.g. "SDS200").</summary>
    public string ModelName { get; init; } = "";
    public ScannerModel Model { get; init; }
    public string Esn { get; init; } = "";
    /// <summary>scanner.inf F_Ver, trimmed (a real SDS200 card writes "1.26.01 " with a trailing space).</summary>
    public string Firmware { get; init; } = "";
    public string RegistryVersion { get; init; } = "";
    /// <summary>scanner.inf Zip_Ver.</summary>
    public string ZipTableVersion { get; init; } = "";
    /// <summary>scanner.inf City_Ver.</summary>
    public string CityTableVersion { get; init; } = "";
    public string WifiVersion { get; init; } = "";
    public string SubCpuVersion { get; init; } = "";
    /// <summary>The ZIP table file in firmware/, and the version in its name.</summary>
    public string? ZipTableFile { get; init; }
    public string ZipTableFileVersion { get; init; } = "";
    public string? CityTableFile { get; init; }
    public string CityTableFileVersion { get; init; } = "";

    public bool HasHpdb { get; init; }
    /// <summary>hpdb.cfg DateModified, as written ("10/04/2026 08:00:00").</summary>
    public string? HpdbDateText { get; init; }
    public DateTime? HpdbDate { get; init; }

    public int FavoritesListCount { get; init; }
    public int SystemCount { get; init; }
    public int ChannelCount { get; init; }
    public int TalkgroupCount { get; init; }

    public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();

    /// <summary>Whole days between the database date and <paramref name="now"/> (0 when newer); null without a date.</summary>
    public int? HpdbAgeDays(DateTime now) => HpdbDate is { } d ? Math.Max(0, (int)(now.Date - d.Date).TotalDays) : null;

    /// <summary>True when the database date is more than <paramref name="thresholdDays"/> old.</summary>
    public bool IsHpdbStale(DateTime now, int thresholdDays) => HpdbAgeDays(now) is { } age && age > thresholdDays;

    /// <summary>"ZIP 1.00.00" etc.; prefers scanner.inf's version and falls back to the file name.</summary>
    public string ZipVersionDisplay => ZipTableVersion.Length > 0 ? ZipTableVersion : ZipTableFileVersion;
    public string CityVersionDisplay => CityTableVersion.Length > 0 ? CityTableVersion : CityTableFileVersion;

    public static CardInfo Read(SdCard card, CancellationToken ct = default)
    {
        var problems = new List<string>();
        var info = new CardInfo { DataRoot = card.DataRoot };

        // scanner.inf: Scanner  Model  ESN  F_Ver  R_Ver  Reserve  Zip_Ver  City_Ver  WiFi_Ver  SCPU_Ver  BT_Ver
        if (File.Exists(card.ScannerInfoPath))
        {
            try
            {
                if (HpdFile.Load(card.ScannerInfoPath).Find(ScannerKeyword) is { } rec)
                {
                    string F(int i) => rec.Get(i).Trim();
                    info = info with
                    {
                        HasScannerInfo = true,
                        ModelName = F(0),
                        Model = ScannerModels.Parse(F(0)),
                        Esn = F(1),
                        Firmware = F(2),
                        RegistryVersion = F(3),
                        ZipTableVersion = F(5),
                        CityTableVersion = F(6),
                        WifiVersion = F(7),
                        SubCpuVersion = F(8),
                    };
                }
                else problems.Add("scanner.inf has no Scanner line.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"Couldn't read scanner.inf: {ex.Message}");
            }
        }
        else problems.Add("This card has no scanner.inf (model, ESN and firmware are unknown).");

        // firmware/ZipTable_Vx_xx_xx.dat, CityTable_Vx_xx_xx.dat
        var firmware = CardPaths.FindFolder(card.DataRoot, CardPaths.FirmwareFolder);
        var zip = NewestTable(firmware, ZipTablePrefix);
        var city = NewestTable(firmware, CityTablePrefix);
        info = info with
        {
            ZipTableFile = zip, ZipTableFileVersion = TableVersion(zip),
            CityTableFile = city, CityTableFileVersion = TableVersion(city),
        };

        // HPDB/hpdb.cfg DateModified
        var cfg = Path.Combine(card.HpdbFolder, HpdbCatalog.ConfigFileName);
        if (File.Exists(cfg))
        {
            try
            {
                var text = ReadDateModified(cfg, ct);
                info = info with
                {
                    HasHpdb = true,
                    HpdbDateText = text,
                    HpdbDate = DateTime.TryParseExact(text, HpdbCatalog.TimeStampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null,
                };
                if (text is null) problems.Add("hpdb.cfg has no DateModified line.");
                else if (info.HpdbDate is null) problems.Add($"hpdb.cfg DateModified \"{text}\" is not in the MM/DD/YYYY hh:mm:ss form.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems.Add($"Couldn't read hpdb.cfg: {ex.Message}");
            }
        }
        else problems.Add("This card has no HomePatrol database (HPDB/hpdb.cfg).");

        // favorites lists
        try
        {
            var index = card.LoadIndex();
            int systems = 0, channels = 0, talkgroups = 0;
            foreach (var entry in index.Entries)
            {
                ct.ThrowIfCancellationRequested();
                var path = Path.Combine(card.FavoritesFolder, entry.FileName);
                if (!File.Exists(path)) { problems.Add($"Favorites list \"{entry.UserName}\" ({entry.FileName}) is missing."); continue; }
                var list = FavoritesList.Load(path);
                systems += list.Systems.Count();
                channels += list.AllChannels().Count();
                talkgroups += list.AllTalkgroups().Count();
            }
            info = info with { FavoritesListCount = index.Entries.Count, SystemCount = systems, ChannelCount = channels, TalkgroupCount = talkgroups };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problems.Add($"Couldn't read the favorites lists: {ex.Message}");
        }

        return info with { Problems = problems };
    }

    private static string? ReadDateModified(string path, CancellationToken ct)
    {
        foreach (var (_, text) in CardLogLines.Read(path, ct))
        {
            var rec = HpdRecord.Parse(text);
            if (rec.Keyword == HpdbCatalog.DateModifiedKeyword) return rec.Get(0).Trim();
        }
        return null;
    }

    private static string? NewestTable(string? folder, string prefix) =>
        CardPaths.FilesWithExtension(folder, TableExtension)
            .Where(f => Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

    private static string TableVersion(string? path)
    {
        if (path is null) return "";
        var m = TableVersionPattern().Match(Path.GetFileName(path));
        return m.Success ? m.Groups["v"].Value.Replace('_', '.') : "";
    }
}
