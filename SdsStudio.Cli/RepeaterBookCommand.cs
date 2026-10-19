using System.Globalization;
using System.Text;
using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Import.RepeaterBook;
using SdsStudio.Services.RepeaterBook;
using SdsStudio.Services.Settings;

/// <summary>
/// <c>sds import-repeaterbook</c>: one RepeaterBook search → filter → import into a .hpd (backed up first).
/// The token is never accepted as a command-line argument (it would land in shell history and in
/// process listings): it comes from secrets.json (--token-from-settings, saved by the desktop window's
/// "Remember on this computer"), the SDSSTUDIO_REPEATERBOOK_TOKEN environment variable, or a hidden prompt.
/// </summary>
static partial class Cli
{
    public const string TokenEnvironmentVariable = "SDSSTUDIO_REPEATERBOOK_TOKEN";

    /// <summary>Test seams: a fake HTTP handler, a temp settings folder, and a fake back-off clock.</summary>
    internal static HttpMessageHandler? RepeaterBookHandler { get; set; }
    internal static string? SettingsFolder { get; set; }
    internal static RbBackoff? RepeaterBookBackoff { get; set; }

    static async Task<int> ImportRepeaterBook(string[] args)
    {
        var hpd = Arg(args, 1);
        if (hpd.StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException("Give the .hpd file first: sds import-repeaterbook <file.hpd> --state IL --county McHenry");
        if (Option(args, "--token") is not null)
            return Fail("For safety the token is never typed on the command line. Use --token-from-settings, " +
                        $"the {TokenEnvironmentVariable} environment variable, or enter it when asked.");

        var token = ReadToken(args.Contains("--token-from-settings"));
        if (token.IsEmpty)
            return Fail($"No RepeaterBook token. Make your own at {RepeaterBookClient.TokenPageUrl}, then use --token-from-settings " +
                        $"(after saving it in the desktop app) or set {TokenEnvironmentVariable}.");

        var (query, near, radius) = BuildRepeaterBookQuery(args);
        var filter = new RbFilter
        {
            Bands = (Option(args, "--band") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(b => RepeaterBookMapper.ParseBand(b) ?? throw new ArgumentException($"--band '{b}' isn't one of 10m, 6m, 2m, 1.25m, 70cm.")).ToHashSet(),
            Modes = (Option(args, "--mode") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(ParseMode).ToHashSet(),
            OnAirOnly = !args.Contains("--include-off-air"),
            Near = near,
            RadiusMiles = radius,
        };
        var options = new RbImportOptions
        {
            SystemName = Option(args, "--system") ?? RbImportOptions.DefaultSystemName,
            Grouping = (Option(args, "--group") ?? "county").ToLowerInvariant() switch
            {
                "county" => RbGrouping.ByCounty,
                "band" => RbGrouping.ByBand,
                "one" => RbGrouping.OneDepartment,
                var g => throw new ArgumentException($"--group '{g}' must be county, band or one."),
            },
            DepartmentName = Option(args, "--dept") ?? RbImportOptions.DefaultDepartmentName,
            UseAccessToneWhenNoOutputTone = !args.Contains("--no-access-tone"),
        };

        using var http = RepeaterBookHandler is { } h ? new HttpClient(h, disposeHandler: false) : new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        var client = new RepeaterBookClient(http, token, RepeaterBookClient.UserAgentFor(CurrentVersion()), RepeaterBookBackoff);
        Console.WriteLine($"Searching RepeaterBook: {query}{(near is null ? "" : $" within {radius:0.#} miles of the ZIP code")}…");
        var result = await client.SearchAsync(query);
        if (!result.Success) return Fail(result.Message);

        var plans = RepeaterBookMapper.Filter(result.Value!.Repeaters.Select(r => RepeaterBookMapper.Plan(r, options)), filter);
        Console.WriteLine($"RepeaterBook found {result.Value.Repeaters.Count} repeater(s); {plans.Count} match the filters.");
        foreach (var p in result.Value.Problems) Console.WriteLine($"  Skipped (unreadable): {p}");

        var list = File.Exists(hpd) ? FavoritesList.Load(hpd) : FavoritesList.CreateNew();
        var report = RepeaterBookMapper.Import(list, plans.Select(p => p.Repeater), options);
        Console.WriteLine(RepeaterBookAttribution.Line);
        if (report.Added == 0)
        {
            foreach (var issue in report.Issues) Console.WriteLine($"  {issue}");
            Console.WriteLine($"{report}. Nothing was added, so {hpd} was not changed.");
            return 0;
        }
        return FinishImport(hpd, list, report);
    }

    static RbMode ParseMode(string text) => text.ToLowerInvariant() switch
    {
        "fm" or "analog" => RbMode.FmAnalog,
        "dmr" => RbMode.Dmr,
        "p25" => RbMode.P25,
        "nxdn" => RbMode.Nxdn,
        "dstar" or "d-star" or "fusion" or "ysf" => throw new ArgumentException($"--mode '{text}': the SDS100/SDS200 can't decode D-STAR or System Fusion."),
        _ => throw new ArgumentException($"--mode '{text}' isn't one of fm, dmr, p25, nxdn."),
    };

    static (RbQuery Query, GeoPoint? Near, double Radius) BuildRepeaterBookQuery(string[] args)
    {
        if (Option(args, "--zip") is { } zip)
        {
            var cardPath = Option(args, "--card") ?? throw new ArgumentException("--zip needs --card <card>: the ZIP table comes from the scanner's card.");
            var table = SdCard.Open(cardPath).LoadZipTable() ?? throw new ArgumentException("This card has no ZIP table (BCDx36HP/firmware/ZipTable_….dat).");
            var entry = table.Find(zip) ?? throw new ArgumentException($"'{zip}' isn't in the scanner's ZIP table.");
            var zipState = RbStates.Find(entry.StateCode) ?? throw new ArgumentException($"ZIP {entry.Code} is in {entry.StateCode}, which RepeaterBook's U.S. search doesn't cover.");
            var radiusText = Option(args, "--radius") ?? "25";
            if (!double.TryParse(radiusText, NumberStyles.Float, CultureInfo.InvariantCulture, out var radius) || radius <= 0)
                throw new ArgumentException($"--radius '{radiusText}' isn't a distance in miles.");
            return (new RbQuery { State = zipState }, entry.Location, radius);
        }
        var stateText = Option(args, "--state") ?? throw new ArgumentException("Give --state (for example --state IL) with --county or --city, or --zip with --card.");
        var state = RbStates.Find(stateText) ?? throw new ArgumentException($"--state '{stateText}' isn't a U.S. state RepeaterBook covers.");
        var county = Option(args, "--county") ?? "";
        var city = Option(args, "--city") ?? "";
        if (county.Length == 0 && city.Length == 0) throw new ArgumentException("Give --county or --city with --state.");
        if (county.Length > 0 && city.Length > 0) throw new ArgumentException("Give --county or --city, not both.");
        return (new RbQuery { State = state, County = county, City = city }, null, 0);
    }

    static RepeaterBookToken ReadToken(bool fromSettings)
    {
        if (fromSettings)
            return new RepeaterBookToken(new SettingsStore(SettingsFolder).LoadSecrets().RepeaterBookToken);
        if (Environment.GetEnvironmentVariable(TokenEnvironmentVariable) is { Length: > 0 } env)
            return new RepeaterBookToken(env);
        if (Console.IsInputRedirected) return new RepeaterBookToken(null);
        Console.Write("RepeaterBook token (input hidden): ");
        var sb = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
            if (!char.IsControl(key.KeyChar)) sb.Append(key.KeyChar);
        }
        Console.WriteLine();
        return new RepeaterBookToken(sb.ToString());
    }
}
