using System.Globalization;
using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpdb;
using SdsStudio.Core.Import;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Documents;
using SdsStudio.Services.Settings;

/// <summary><c>sds export-ics214</c> and <c>sds db-changes</c>. The work is done by Core/Services; this only reads arguments and prints.</summary>
static partial class Cli
{
    /// <summary>ICS 214 options that take a value (everything else starting with -- is a plain flag).</summary>
    static readonly string[] Ics214ValueOptions =
        { "--from", "--to", "--incident", "--system", "--search", "--name", "--position", "--agency", "--prepared-by", "--collapse", "--db" };

    /// <summary>db-changes options that take a value.</summary>
    static readonly string[] DbChangesValueOptions = { "--state" };

    /// <summary>The arguments after the command that are not options (flags and "--option value" pairs skipped).</summary>
    static List<string> Plain(string[] args, string[] valueOptions)
    {
        var rest = new List<string>();
        for (int i = 1; i < args.Length; i++)
        {
            if (valueOptions.Contains(args[i])) { i++; continue; }
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) rest.Add(args[i]);
        }
        return rest;
    }

    static async Task<int> ExportIcs214(string[] args)
    {
        var output = Plain(args, Ics214ValueOptions).LastOrDefault()
                     ?? throw new ArgumentException($"Give the output file (out.html, out.csv or out.pdf).\n\n{Usage}");
        var ext = Path.GetExtension(output).ToLowerInvariant();
        if (ext is not (".html" or ".htm" or ".csv" or ".pdf")) throw new ArgumentException("The output file must end in .html, .csv or .pdf.");

        var now = DateTime.Now;
        var (from, _) = ParseWhen(Option(args, "--from"), "--from") ?? (now.Date, true);
        DateTime to;
        if (ParseWhen(Option(args, "--to"), "--to") is { } t) to = t.DateOnly ? t.When.AddDays(1) : t.When; // a date alone includes that whole day
        else to = from.Date == now.Date ? now : from.Date.AddDays(1);
        if (to <= from) throw new ArgumentException("--to must be after --from.");
        var collapse = Option(args, "--collapse") is { } c
            ? int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out var m) ? m : throw new ArgumentException("--collapse needs a whole number of minutes, e.g. --collapse 5")
            : 0;

        var dbPath = Option(args, "--db") ?? new SettingsStore().Load().Activity.ResolveDatabasePath();
        if (!File.Exists(dbPath)) { Console.WriteLine($"No activity database at {dbPath}. Run 'sds monitor' or the desktop Live tab first."); return 1; }
        using var store = new ActivityStore(dbPath);
        var query = new HitQuery { From = from, To = to, System = Option(args, "--system"), Text = Option(args, "--search") };
        var entries = await Ics214Export.BuildEntriesAsync(store, query,
            new Ics214Options { IncludeTranscripts = !args.Contains("--no-transcripts"), CollapseMinutes = collapse });

        var position = Option(args, "--position") ?? Ics214Header.DefaultIcsPosition;
        var header = new Ics214Header
        {
            IncidentName = Option(args, "--incident") ?? "",
            Name = Option(args, "--name") ?? "",
            IcsPosition = position,
            HomeAgency = Option(args, "--agency") ?? "",
            PreparedByName = Option(args, "--prepared-by") ?? "",
            PreparedByPositionTitle = position,
            PreparedDateTime = Ics214.FormatDate(now) + " " + Ics214.FormatTime(now),
        }.WithOperationalPeriod(from, to);

        var rows = $"{entries.Count} activity row{(entries.Count == 1 ? "" : "s")} from {entries.Sum(e => e.HitCount)} hit(s)";
        if (ext == ".csv") await File.WriteAllTextAsync(output, Ics214.ExportCsv(header, entries), new System.Text.UTF8Encoding(false));
        else if (ext is ".html" or ".htm") await File.WriteAllTextAsync(output, Ics214.ExportHtml(header, entries), new System.Text.UTF8Encoding(false));
        else
        {
            var pdf = await LibreOfficePdf.ConvertHtmlTextAsync(Ics214.ExportHtml(header, entries), output);
            if (!pdf.Ok) return Fail(pdf.Error!);
        }
        Console.WriteLine($"Wrote {output} ({rows}, {from:yyyy-MM-dd HH:mm} to {to:yyyy-MM-dd HH:mm}).");
        return 0;
    }

    /// <summary>"2026-10-18" (DateOnly true) or "2026-10-18 14:00" / "2026-10-18T14:00".</summary>
    static (DateTime When, bool DateOnly)? ParseWhen(string? text, string option)
    {
        if (text is null) return null;
        if (DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return (d, true);
        foreach (var f in new[] { "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss" })
            if (DateTime.TryParseExact(text, f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) return (dt, false);
        throw new ArgumentException($"{option} '{text}' isn't a date: use 2026-10-18 or \"2026-10-18 14:00\".");
    }

    static int DbChanges(string[] args)
    {
        var plain = Plain(args, DbChangesValueOptions);
        if (plain.Count < 2) throw new ArgumentException($"Give the card and the favorites list, e.g. sds db-changes E:\\ f_000001.hpd\n\n{Usage}");
        var card = SdCard.Open(plain[0]);
        var listArg = plain[1];
        var listPath = File.Exists(listArg) ? listArg : Path.Combine(card.FavoritesFolder, listArg);
        if (!File.Exists(listPath)) throw new ArgumentException($"No favorites list '{listArg}' (looked in {card.FavoritesFolder}).");
        if (!card.HasHpdb) { Console.WriteLine($"No database folder (BCDx36HP/HPDB) on {card.DataRoot}."); return 1; }
        var catalog = card.OpenHpdb();
        IReadOnlyCollection<int>? states = null;
        if (Option(args, "--state") is { } st)
            states = new[] { (catalog.FindState(st) ?? throw new ArgumentException($"No state or province named '{st}' in this database.")).Id };

        var list = FavoritesList.Load(listPath);
        var report = new HpdbChanges(catalog).Check(list, new DbChangeOptions { StateIds = states, NewSitesNearbyOnly = !args.Contains("--all-sites") });
        Console.WriteLine($"{Path.GetFileName(listPath)} against the card's database dated {report.DatabaseDate ?? "(unknown)"}\n");
        foreach (var s in report.Systems)
        {
            Console.WriteLine($"{s.Name.Trim()}  —  {s.MatchNote}");
            if (s.Changes.Count == 0) { Console.WriteLine("    No changes.\n"); continue; }
            foreach (var c in s.Changes)
                Console.WriteLine($"    [{c.Category}{(c.CanApply ? ", can apply" : "")}] {(c.Department.Length > 0 ? c.Department + " / " : "")}{c.Item}: {c.Description}");
            Console.WriteLine();
        }
        Console.WriteLine($"Summary: {report.Summary}. {report.Applicable} can be applied from the desktop app " +
                          "(Program tab → Check against database…). This command only reads.");
        return 0;
    }
}
