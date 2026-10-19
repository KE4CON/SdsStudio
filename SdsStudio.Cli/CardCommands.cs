using System.Globalization;
using SdsStudio.Core;
using SdsStudio.Core.CardFolders;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Settings;

/// <summary>
/// `sds card-info` and `sds import-card-activity`. All file reading is in Core (CardInfo) and
/// Services (CardActivityImporter); this class only prints.
/// </summary>
static class CardCommands
{
    public const string SentinelTip =
        "Update it with Uniden Sentinel's database update, then write it to the card. (SDS Studio can't download it: Uniden's update service is not documented.)";

    public static int CardInfoCommand(string cardPath, string? warnDaysOption)
    {
        var card = SdCard.Open(cardPath);
        var info = CardInfo.Read(card);
        var warnDays = int.TryParse(warnDaysOption, NumberStyles.Integer, CultureInfo.InvariantCulture, out var w) && w >= 0
            ? w : new SettingsStore().Load().CardCheck.DatabaseWarningDays;
        var now = DateTime.Now;

        Console.WriteLine($"Card:        {card.DataRoot}");
        Console.WriteLine($"Model:       {Or(info.ModelName)}{(info.HasScannerInfo && info.Model == SdsStudio.Core.Settings.ScannerModel.Unknown ? "  (not an SDS100/SDS200)" : "")}");
        Console.WriteLine($"ESN:         {Or(info.Esn)}");
        Console.WriteLine($"Firmware:    {Or(info.Firmware)}");
        if (info.HpdbDateText is { } dbText)
        {
            var age = info.HpdbAgeDays(now);
            var ageText = age is { } a ? $"{a} day{(a == 1 ? "" : "s")} old" : "age unknown";
            Console.WriteLine($"Database:    {dbText}  ({ageText})");
            if (warnDays > 0 && info.IsHpdbStale(now, warnDays))
                Console.WriteLine($"             OLDER THAN {warnDays} DAYS. {SentinelTip}");
        }
        else Console.WriteLine("Database:    none on this card");
        Console.WriteLine($"ZIP table:   {Table(info.ZipVersionDisplay, info.ZipTableFile)}");
        Console.WriteLine($"City table:  {Table(info.CityVersionDisplay, info.CityTableFile)}");
        Console.WriteLine($"Favorites:   {info.FavoritesListCount} list{(info.FavoritesListCount == 1 ? "" : "s")} " +
                          $"({info.SystemCount} systems, {info.ChannelCount} channels, {info.TalkgroupCount} talkgroups)");
        foreach (var p in info.Problems) Console.WriteLine($"Note:        {p}");
        return 0;
    }

    public static async Task<int> ImportCardActivityAsync(string cardPath)
    {
        var card = SdCard.Open(cardPath);
        var settings = new SettingsStore().Load();
        var dbPath = settings.Activity.ResolveDatabasePath();
        using var store = new ActivityStore(dbPath);
        var importer = new CardActivityImporter(store, settings.Audio.EffectiveRecordingsFolder);
        var result = await importer.ImportAsync(card, new Progress<string>(m => Console.Error.WriteLine(m)));

        Console.WriteLine($"Radio: {result.ScannerName}{(result.Esn.Length > 0 ? $"  ESN {result.Esn}" : "")}");
        Console.WriteLine(result.Summary);
        foreach (var s in result.Skipped) Console.WriteLine($"  Skipped  {s}");
        foreach (var n in result.Notes) Console.WriteLine($"  Note     {n}");
        Console.WriteLine($"Activity database: {dbPath}");
        if (result.RecordingsImported > 0) Console.WriteLine($"Recordings copied to: {result.RecordingsFolder}");
        return 0;
    }

    private static string Or(string s) => s.Length > 0 ? s : "(unknown)";

    private static string Table(string version, string? file) =>
        file is null && version.Length == 0 ? "none on this card"
        : $"{Or(version)}{(file is null ? "" : $"  ({Path.GetFileName(file)})")}";
}
