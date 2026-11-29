using SdsStudio.Core;
using SdsStudio.Core.Backups;
using SdsStudio.Core.Csv;
using SdsStudio.Core.Diff;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpdb;
using SdsStudio.Core.Import;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Sync;
using SdsStudio.Core.Trip;
using SdsStudio.Core.Validation;
using SdsStudio.Protocol;
using SdsStudio.Services;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Live;
using SdsStudio.Services.Settings;
using SdsStudio.Services.Station;
using SdsStudio.Services.Updates;

return await Cli.RunAsync(args);

static partial class Cli
{
    const string Usage = $"""
        sds — SDS100 / SDS200 programming and control
        {AppInfo.Copyright}. Free software under the GNU GPL v3, with NO WARRANTY: sds --version

        SD card / favorites lists
          sds lists     <card>                         List favorites lists on a card (or a copy of it)
          sds show      <file.hpd>                     Print a favorites list as a tree
          sds validate  <card | file.hpd>              Check lists before they go to the scanner
          sds diff      <before.hpd> <after.hpd>       What changed between two lists
          sds export    <file.hpd> <out.csv>           Channels and talkgroups to CSV
          sds import    <in.csv> <file.hpd>            Add CSV rows to a list (backs up first)
          sds new-list  <card> "<name>"                Create an empty favorites list
          sds profile   <card>                         Show and check the scanner's own settings (profile.cfg)
          sds sync      <source-card> <target-card> [--delete-extra] [--dry-run]
                        [--with-searches] [--with-tone-outs] [--with-close-call]
                                                       Copy one card's favorites lists to the other radio's card
                                                       (target backed up first; its own profile.cfg is kept)
          sds backups   <card>                         List SDS Studio's backups of a card, newest first
          sds restore   <card> <backup-name> [--list f_000001.hpd]
                                                       Put a backup (or one list from it) back on the card
                                                       (the card is backed up first, so it can be undone)
          sds card-info <card> [--warn-days 30]        Model, ESN, firmware, database date and age, table versions, list counts
          sds db        <card> --state IL [--county McHenry] [--statewide]
          sds db        <card> --near 42.31,-88.45 --radius 20 [--state IL]
          sds db        <card> --zip 60098 [--radius 20]   (the scanner's own ZIP table on the card)
          sds db        <card> --name "Starcom" [--state IL]
                                                       Search the card's HomePatrol database (read-only)
          sds trip      <card> --stops 60098,53703 [--width 10] [--gpx file.gpx]
                                                       Systems along a route, in the order you'll reach them
                                                       (stops: ZIP codes or lat,lon; --width: miles either side)
          sds db-changes <card> <f_xxxxxx.hpd> [--state IL] [--all-sites]
                                                       What changed in the database since the list was made

        Import / export
          sds import-chirp  <in.csv> <file.hpd> [--system "{ChirpCsvImporter.DefaultSystemName}"] [--dept "Repeaters"]
          sds import-ics205 <in.csv> <file.hpd> [--system "{Ics205.DefaultSystemName}"]
          sds export-ics205 <file.hpd> <out.csv | out.html> [--incident "Name"]
          sds export-ics214 --from 2026-10-18 [--to 2026-10-19] --incident "Name" <out.html | out.csv | out.pdf>
                            [--system "Name"] [--search "text"] [--name "Unit"] [--position "Radio Operator"]
                            [--agency "Agency"] [--prepared-by "Name"] [--collapse 5] [--no-transcripts] [--db activity.db]
                                                       ICS 214 Activity Log from the activity database
          sds import-repeaterbook <file.hpd> --state IL (--county McHenry | --city Woodstock | --zip 60098 --card <card> [--radius 25])
                            [--band 2m,70cm] [--mode fm,dmr,p25,nxdn] [--include-off-air] [--system "Ham Repeaters"]
                            [--group county|band|one] [--access-tone] [--token-from-settings]
                                                       Ham repeaters from RepeaterBook.com (your own token: --token-from-settings
                                                       or the SDSSTUDIO_REPEATERBOOK_TOKEN environment variable, else you are asked)

        Live control (serial: --serial /dev/ttyACM0 | COM3; network SDS200: --udp 192.168.1.50 [--udp-port 50536])
          sds ports                                    List serial ports
          sds status   <conn>                          Model, firmware and what it's doing now
          sds monitor  <conn> [--log hits.csv]         Live display; every hit saved to the activity database,
                                                       alerts/Home Assistant per your saved settings (Ctrl+C to stop)
          sds key      <conn> <Key> [press|long|hold|release]
                                                       Press a key, e.g. Avoid, KnobPush, D5
          sds hold     <conn> <SYS|DEPT|CFREQ|TGID> <index>
          sds scan     <conn>                          Release any hold and resume scanning
          sds release  <conn> [channel|department|system]
                                                       Release the hold at that level (department if left out)
          sds raw      <conn> "<command>"              Send any command, e.g. "GLT,FL"

        Activity and app
          sds report   [--days 7]                      Busiest channels and busiest hours from the activity database
          sds import-card-activity <card>              Bring the radio's own activity logs and recordings into the activity database
          sds check-update                             Is a newer SDS Studio release available?
          sds --version                                Version, copyright and license
        """;

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help") { Console.WriteLine(Usage); return 0; }
        if (args[0] is "--version" or "-V" or "version") { Console.WriteLine(AppInfo.FullNotice()); return 0; }
        try
        {
            return args[0] switch
            {
                "lists" => Lists(Arg(args, 1)),
                "show" => Show(Arg(args, 1)),
                "validate" => Validate(Arg(args, 1)),
                "diff" => DiffCmd(Arg(args, 1), Arg(args, 2)),
                "export" => Export(Arg(args, 1), Arg(args, 2)),
                "import" => Import(Arg(args, 1), Arg(args, 2)),
                "new-list" => NewList(Arg(args, 1), Arg(args, 2)),
                "profile" => Profile(Arg(args, 1)),
                "sync" => Sync(args),
                "backups" => Backups(Arg(args, 1)),
                "restore" => Restore(Positional(args, 0), Positional(args, 1), Option(args, "--list")),
                "card-info" => CardCommands.CardInfoCommand(Arg(args, 1), Option(args, "--warn-days")),
                "import-card-activity" => await CardCommands.ImportCardActivityAsync(Arg(args, 1)),
                "db" => Database(args),
                "trip" => Trip(args),
                "import-chirp" => ImportChirp(Arg(args, 1), Arg(args, 2), Option(args, "--system") ?? ChirpCsvImporter.DefaultSystemName, Option(args, "--dept")),
                "import-ics205" => ImportIcs205(Arg(args, 1), Arg(args, 2), Option(args, "--system") ?? Ics205.DefaultSystemName),
                "import-repeaterbook" => await ImportRepeaterBook(args),
                "export-ics205" => ExportIcs205(Arg(args, 1), Arg(args, 2), Option(args, "--incident") ?? ""),
                "export-ics214" => await ExportIcs214(args),
                "db-changes" => DbChanges(args),
                "report" => await Report(int.TryParse(Option(args, "--days"), out var d) ? d : 7),
                "check-update" => await CheckUpdate(),
                "ports" => Ports(),
                "status" => await WithScanner(args, Status),
                "monitor" => await Monitor(args),
                "key" => await WithScanner(args, c => Key(c, Positional(args, 0), Positional(args, 1, "press"))),
                "hold" => await WithScanner(args, async c => { await c.HoldAsync(Positional(args, 0).ToUpperInvariant(), Positional(args, 1)); return 0; }),
                "scan" => await WithScanner(args, c => Station(c, new StationCommand { Action = StationActions.Scan })),
                "release" => await WithScanner(args, c => Station(c, new StationCommand { Action = StationActions.Release, Level = Positional(args, 0, StationLevels.Department) })),
                "raw" => await WithScanner(args, c => Raw(c, Positional(args, 0))),
                _ => Fail($"Unknown command '{args[0]}'.\n\n{Usage}"),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException
                                       or ScannerCommandException or ArgumentException or FormatException or InvalidOperationException
                                       or InvalidDataException)
        {
            return Fail(ex.Message);
        }
    }

    // ---- SD card -----------------------------------------------------------------------------

    static int Lists(string path)
    {
        var card = SdCard.Open(path);
        if (card.ReadScannerInfo() is { } inf) Console.WriteLine($"{inf.Model}  firmware {inf.Firmware}");
        Console.WriteLine($"Data folder: {card.DataRoot}\n");
        foreach (var e in card.LoadIndex().Entries)
        {
            var file = Path.Combine(card.FavoritesFolder, e.FileName);
            var summary = File.Exists(file) ? Summarize(FavoritesList.Load(file)) : "(file missing)";
            Console.WriteLine($"  {(e.Monitor ? "●" : "○")} QK {e.QuickKey,-3} {e.UserName,-32} {e.FileName}  {summary}");
        }
        return 0;
    }

    static string Summarize(FavoritesList l) =>
        $"{l.Systems.Count()} systems, {l.AllChannels().Count()} channels, {l.AllTalkgroups().Count()} talkgroups";

    static int Show(string file)
    {
        var list = FavoritesList.Load(file);
        foreach (var sys in list.Systems)
        {
            Console.WriteLine($"{sys.Name}  [{sys.SystemType}]  QK {sys.QuickKey}{(sys.Avoid ? "  AVOIDED" : "")}");
            if (sys is TrunkSystem ts)
                foreach (var site in ts.Sites)
                    Console.WriteLine($"  site {site.Name}: {string.Join(" ", site.Frequencies.Select(f => Frequency.FormatMHz(f.FrequencyHz)))}");
            foreach (var group in sys.Children.OfType<GroupNode>())
            {
                Console.WriteLine($"  {group.Name}  QK {group.QuickKey}{(group.Avoid ? "  AVOIDED" : "")}");
                foreach (var ch in group.Children.OfType<ChannelNode>())
                {
                    var what = ch is ConventionalChannel c ? $"{c.FrequencyMHz,9} {c.Modulation,-4} {c.AudioOption,-12}"
                             : ch is Talkgroup t ? $"{"TGID " + t.Tgid,-27}" : "";
                    Console.WriteLine($"    {what} {ch.Name,-32} {ch.ServiceType}{(ch.Avoid ? "  AVOIDED" : "")}");
                }
            }
        }
        return 0;
    }

    static int Validate(string path)
    {
        var targets = new List<(string Label, FavoritesList List)>();
        if (File.Exists(path)) targets.Add((Path.GetFileName(path), FavoritesList.Load(path)));
        else
        {
            var card = SdCard.Open(path);
            foreach (var e in card.LoadIndex().Entries)
            {
                if (File.Exists(Path.Combine(card.FavoritesFolder, e.FileName))) targets.Add((e.UserName, card.LoadList(e)));
                else Console.WriteLine($"Error   {e.UserName}: listed in f_list.cfg but {e.FileName} is missing.");
            }
        }

        int errors = 0, warnings = 0;
        foreach (var (label, list) in targets)
        {
            var issues = Validator.Validate(list);
            errors += issues.Count(i => i.Severity == Severity.Error);
            warnings += issues.Count(i => i.Severity == Severity.Warning);
            Console.WriteLine($"== {label}: {(issues.Count == 0 ? "OK" : $"{issues.Count} issue(s)")}");
            foreach (var i in issues.OrderByDescending(i => i.Severity)) Console.WriteLine($"   {i}");
        }
        Console.WriteLine($"\n{errors} error(s), {warnings} warning(s).");
        return errors > 0 ? 1 : 0;
    }

    static int DiffCmd(string before, string after)
    {
        var changes = ListDiff.Compare(FavoritesList.Load(before), FavoritesList.Load(after));
        foreach (var c in changes) Console.WriteLine(c);
        Console.WriteLine(changes.Count == 0 ? "No differences." : $"\n{changes.Count} change(s).");
        return 0;
    }

    static int Export(string hpd, string csv)
    {
        var list = FavoritesList.Load(hpd);
        File.WriteAllText(csv, ChannelCsv.Export(list));
        Console.WriteLine($"Wrote {list.AllChannels().Count()} channels and {list.AllTalkgroups().Count()} talkgroups to {csv}");
        return 0;
    }

    static int Import(string csv, string hpd)
    {
        var list = File.Exists(hpd) ? FavoritesList.Load(hpd) : FavoritesList.CreateNew();
        var result = ChannelCsv.Import(list, File.ReadAllText(csv));
        foreach (var e in result.Errors) Console.WriteLine($"  {e}");
        var backup = SaveWithBackup(hpd, list);
        Console.WriteLine($"Added {result.Added} row(s) to {hpd}.{(backup is null ? "" : $" Previous version: {backup}")}");
        var issues = Validator.Validate(list);
        int errs = issues.Count(i => i.Severity == Severity.Error), warns = issues.Count(i => i.Severity == Severity.Warning);
        if (errs + warns > 0) Console.WriteLine($"Validation: {errs} error(s), {warns} warning(s) — run 'sds validate {hpd}'.");
        return 0;
    }

    /// <summary>
    /// Saves a list. If the file lives on a card, the backup goes outside favorites_lists
    /// (so the scanner never sees stray files) and app_data.cfg is cleared as the spec requires.
    /// </summary>
    static string? SaveWithBackup(string hpd, FavoritesList list)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(hpd))!;
        if (Path.GetFileName(dir).Equals("favorites_lists", StringComparison.OrdinalIgnoreCase) &&
            SdCard.TryOpen(Path.GetDirectoryName(dir)!, out var card))
        {
            var entry = card!.LoadIndex().Entries.FirstOrDefault(e => e.FileName.Equals(Path.GetFileName(hpd), StringComparison.OrdinalIgnoreCase))
                        ?? FavoritesListEntry.Create(Path.GetFileNameWithoutExtension(hpd), Path.GetFileName(hpd));
            card.SaveList(entry, list);
            return card.LastBackupPath;
        }
        string? backup = null;
        if (File.Exists(hpd)) { backup = hpd + ".bak"; File.Copy(hpd, backup, overwrite: true); }
        list.Save(hpd);
        return backup;
    }

    static int NewList(string card, string name)
    {
        var c = SdCard.Open(card);
        var e = c.CreateList(name);
        Console.WriteLine($"Created '{e.UserName}' as {e.FileName}.");
        return 0;
    }

    // ---- Card to card, backups ----------------------------------------------------------------

    static readonly string[] SyncFlags = { "--delete-extra", "--dry-run", "--with-searches", "--with-tone-outs", "--with-close-call" };

    static int Sync(string[] args)
    {
        var flags = args.Skip(1).Where(a => a.StartsWith("--")).ToList();
        if (flags.FirstOrDefault(f => !SyncFlags.Contains(f)) is { } unknown)
            throw new ArgumentException($"Unknown option '{unknown}' for sds sync.\n\n{Usage}");
        var cards = args.Skip(1).Where(a => !a.StartsWith("--")).ToList();
        if (cards.Count != 2) throw new ArgumentException($"sds sync needs a source card and a target card.\n\n{Usage}");
        var source = SdCard.Open(cards[0]);
        var target = SdCard.Open(cards[1]);
        var options = new SyncOptions
        {
            DeleteExtraLists = flags.Contains("--delete-extra"),
            CopyCustomSearches = flags.Contains("--with-searches"),
            CopyToneOuts = flags.Contains("--with-tone-outs"),
            CopyCloseCall = flags.Contains("--with-close-call"),
        };
        var dryRun = flags.Contains("--dry-run");
        var preview = CardSync.Preview(source, target, options);

        Console.WriteLine($"Source: {source.DataRoot} ({ModelText(preview.SourceModel)})");
        Console.WriteLine($"Target: {target.DataRoot} ({ModelText(preview.TargetModel)})\n");
        foreach (var l in preview.Lists)
        {
            var files = l.Action switch
            {
                SyncAction.Add => $"{l.SourceFile} → {l.TargetFile} (new)",
                SyncAction.Update or SyncAction.Unchanged => $"{l.SourceFile} → {l.TargetFile}",
                _ => l.TargetFile ?? "",
            };
            Console.WriteLine($"  {l.ActionText,-10} {l.Name,-28} {files,-34} {l.ChangeText}");
            if (l.Action == SyncAction.Update)
                foreach (var c in l.Changes.Take(20)) Console.WriteLine($"               {c}");
            if (l.Action == SyncAction.Update && l.Changes.Count > 20) Console.WriteLine($"               ... and {l.Changes.Count - 20} more");
        }
        if (preview.Settings.Count > 0)
        {
            Console.WriteLine("\n  Scanner settings (profile.cfg) — only these sections; everything else stays as the target has it:");
            foreach (var st in preview.Settings)
                Console.WriteLine($"  {st.ActionText,-10} {st.Section,-28} {st.SourceRecords} on the source, {st.TargetRecords} on the target{(st.Note.Length > 0 ? ". " + st.Note : "")}");
        }
        if (preview.Issues.Count > 0)
        {
            Console.WriteLine();
            foreach (var i in preview.Issues) Console.WriteLine($"  {i}");
        }
        Console.WriteLine($"\n{preview.Summary}");
        if (preview.IsBlocked) { Console.WriteLine("Not copied — fix the errors above first."); return 1; }
        if (dryRun) { Console.WriteLine("Dry run: nothing was written."); return 0; }

        var result = CardSync.Apply(source, target, options);
        Console.WriteLine(result.Message);
        if (result.ProfileBackupPath is { } pb) Console.WriteLine($"The target's previous profile.cfg is backed up as {pb}.");
        return result.Preview.IsBlocked ? 1 : 0;
    }

    static string ModelText(ScannerModel m) => m == ScannerModel.Unknown ? "model unknown" : m.ToString();

    static int Backups(string path)
    {
        var card = SdCard.Open(path);
        var all = CardBackups.List(card);
        Console.WriteLine($"Backups in {card.BackupRoot}\n");
        if (all.Count == 0) { Console.WriteLine("  None yet. SDS Studio makes one every time it writes to this card."); return 0; }
        foreach (var b in all)
        {
            var diff = CardBackups.Compare(card, b);
            Console.WriteLine($"  {b.Name,-40} {b.Taken:yyyy-MM-dd HH:mm:ss}  {b.KindText}: {b.ContentsText}");
            if (b.Kind == BackupKind.FavoritesLists && b.Lists.Count > 0)
                Console.WriteLine($"      Lists: {string.Join(", ", b.Lists.Select(l => $"{l.Name} ({l.FileName})"))}");
            Console.WriteLine($"      Compared with the card now: {diff.Summary}");
            foreach (var l in diff.Lists.Where(l => l.State != BackupListState.Same))
                Console.WriteLine($"        {l.StateText,-15} {l.Name} ({l.FileName}): {l.ChangeText}");
        }
        Console.WriteLine($"\nRestore one with: sds restore \"{path}\" <backup-name> [--list f_000001.hpd]");
        return 0;
    }

    static int Restore(string path, string backupName, string? listFile)
    {
        var card = SdCard.Open(path);
        var backup = CardBackups.Find(card, backupName)
                     ?? throw new ArgumentException($"No backup called '{backupName}' in {card.BackupRoot}. Run 'sds backups \"{path}\"' to see them.");
        var result = listFile is null ? CardBackups.Restore(card, backup) : CardBackups.RestoreList(card, backup, listFile);
        Console.WriteLine(result.Summary);
        return 0;
    }

    // ---- Live ---------------------------------------------------------------------------------

    static int Ports()
    {
        var ports = SerialScannerTransport.AvailablePorts();
        Console.WriteLine(ports.Length == 0 ? "No serial ports found. Is the scanner's USB mode set to Serial?" : string.Join('\n', ports));
        return 0;
    }

    static async Task<int> WithScanner(string[] args, Func<ScannerClient, Task<int>> action)
    {
        IScannerTransport transport =
            Option(args, "--serial") is { } port ? new SerialScannerTransport(port) :
            Option(args, "--udp") is { } host ? new UdpScannerTransport(host, UdpPort(args)) :
            throw new ArgumentException("Give a connection: --serial <port> or --udp <SDS200 address>.");
        await using var client = new ScannerClient(transport);
        await client.OpenAsync();
        return await action(client);
    }

    /// <summary>Runs one station command against the scanner's current status (GSI), printing the result.</summary>
    static async Task<int> Station(ScannerClient c, StationCommand command)
    {
        var info = await c.GetScannerInfoAsync();
        var result = await CommandRouter.ExecuteAsync(c, info, command, CancellationToken.None);
        if (!result.Ok) return Fail(result.Message);
        Console.WriteLine(result.Message);
        return 0;
    }

    static async Task<int> Status(ScannerClient c)
    {
        Console.WriteLine($"{await c.GetModelAsync()}  {await c.GetFirmwareAsync()}  via {c.Description}");
        var info = await c.GetScannerInfoAsync();
        Console.WriteLine($"Mode:       {info.Mode}");
        Console.WriteLine($"List:       {info.MonitorList?.Name}");
        Console.WriteLine($"System:     {info.System?.Name}");
        Console.WriteLine($"Department: {info.Department?.Name}");
        Console.WriteLine($"Channel:    {info.ChannelLabel}  {info.Frequency}  {info.ServiceType}");
        Console.WriteLine($"Volume {info.Volume}  Squelch {info.Squelch}  Signal {info.Signal}/4  {(info.IsReceiving ? "RECEIVING" : "quiet")}");
        return 0;
    }

    /// <summary>
    /// Live monitor through the same LiveSession the desktop uses: every hit lands in the SQLite
    /// activity database (the record), and saved alert / Home Assistant settings apply.
    /// </summary>
    static async Task<int> Monitor(string[] args)
    {
        var store = new SettingsStore();
        var settings = store.Load();
        var connection = new ConnectionSettings
        {
            UseNetwork = Option(args, "--udp") is not null,
            Host = Option(args, "--udp") ?? "",
            UdpPort = UdpPort(args),
            SerialPort = Option(args, "--serial") ?? "",
            HitLogCsv = Option(args, "--log") ?? "",
        };
        if (!connection.UseNetwork && connection.SerialPort.Length == 0)
            throw new ArgumentException("Give a connection: --serial <port> or --udp <SDS200 address>.");

        await using var session = new LiveSession(settings, store.LoadSecrets());
        await session.LoadAlertRulesAsync();
        session.ProblemReported += m => Console.WriteLine($"  ! {m}");
        session.Alerts.Alerted += a => Console.WriteLine($"  * Alert: {a.Title}");
        string? lastStatus = null;
        session.StateChanged += s =>
        {
            var line = $"{s.Status}{(s.LastError is { Length: > 0 } e ? " — " + e : "")}";
            if (line != lastStatus) { lastStatus = line; Console.WriteLine($"{DateTime.Now:HH:mm:ss}  [{line}]"); }
        };
        session.HitLogged += h => Console.WriteLine(
            $"{h.Hit.End:HH:mm:ss}  ■ {h.Hit.System} / {h.Hit.Department} / {h.Hit.Channel}  {h.Hit.Frequency}" +
            $"{(h.Hit.Tgid.Length > 0 ? " TG " + h.Hit.Tgid : "")}  {h.Hit.Duration.TotalSeconds:0}s");

        await session.ConnectAsync(connection);
        Console.WriteLine($"Monitoring {(connection.UseNetwork ? connection.Host : connection.SerialPort)}. " +
                          $"Hits are saved to {settings.Activity.ResolveDatabasePath()}. Ctrl+C to stop.");
        var stop = new TaskCompletionSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); };
        await stop.Task;
        await session.DisconnectAsync();
        Console.WriteLine("Stopped.");
        return 0;
    }

    // ---- scanner settings, import/export, activity, updates -------------------------------------

    static int Profile(string cardPath)
    {
        var card = SdCard.Open(cardPath);
        if (card.LoadProfile() is not { } profile)
        {
            Console.WriteLine($"No profile.cfg at {card.ProfilePath}. The scanner writes it the first time it starts with this card.");
            return 0;
        }
        var model = card.ReadScannerModel();
        Console.WriteLine($"Model: {model}   File: {card.ProfilePath}");
        if (profile.Global is { } g)
            Console.WriteLine($"Volume {g.Volume}  Squelch {g.Squelch}  Priority scan {g.PriorityScanMode}  Close Call {g.CloseCallMode}");
        if (profile.CurrentLocation is { } loc) Console.WriteLine($"Location {loc.Latitude}, {loc.Longitude}  range {loc.RangeMiles} mi");
        Console.WriteLine($"Custom search ranges: {profile.CustomSearches.Count}   Tone-out channels: {profile.ToneOuts.Count}");
        var issues = SettingsValidator.Validate(profile, model);
        foreach (var i in issues.OrderByDescending(i => i.Severity)) Console.WriteLine($"   {i}");
        Console.WriteLine($"{issues.Count(i => i.Severity == Severity.Error)} error(s), {issues.Count(i => i.Severity == Severity.Warning)} warning(s).");
        return issues.Any(i => i.Severity == Severity.Error) ? 1 : 0;
    }

    static int Database(string[] args)
    {
        var card = SdCard.Open(Arg(args, 1));
        if (!card.HasHpdb) { Console.WriteLine($"No database folder (BCDx36HP/HPDB) on {card.DataRoot}."); return 0; }
        var catalog = card.OpenHpdb();
        Console.WriteLine($"HomePatrol database dated {catalog.DateModifiedText ?? "(unknown)"} — {catalog.SelectableStates.Count()} states/provinces.");

        HpdbState? state = null;
        if (Option(args, "--state") is { } st && (state = catalog.FindState(st)) is null)
            throw new ArgumentException($"No state or province named '{st}' in this database.");
        string? near = Option(args, "--near");
        if (Option(args, "--zip") is { } zip)
        {
            var table = card.LoadZipTable() ?? throw new ArgumentException("This card has no ZIP table (BCDx36HP/firmware/ZipTable_….dat).");
            var entry = table.Find(zip) ?? throw new ArgumentException($"'{zip}' isn't in the scanner's ZIP table.");
            near = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{entry.Location.Latitude},{entry.Location.Longitude}");
            state ??= catalog.FindState(entry.StateCode);
            Console.WriteLine($"ZIP {entry.Code} ({entry.StateCode}): {near}");
        }
        var states = state is null ? catalog.SelectableStates.Select(s => s.Id).ToList() : [state.Id];

        IEnumerable<(HpdbSystem System, string Extra)> rows;
        if (near is not null)
        {
            var parts = near.Split(',');
            if (parts.Length != 2 || !double.TryParse(parts[0], System.Globalization.CultureInfo.InvariantCulture, out var lat)
                || !double.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var lon))
                throw new ArgumentException("--near needs latitude,longitude in decimal degrees, e.g. 42.31,-88.45");
            var radius = double.TryParse(Option(args, "--radius"), System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 25;
            if (state is null) throw new ArgumentException("Add --state with --near (searching every state's file is slow).");
            rows = catalog.FindNear(new GeoPoint(lat, lon), radius, states)
                .Select(m => (m.System, $"{m.DistanceMiles:0.0} mi{(m.Items.Count > 0 ? $", {m.Items.Count} matching part(s)" : "")}"));
        }
        else if (Option(args, "--name") is { } name)
        {
            if (state is null) throw new ArgumentException("Add --state with --name (searching every state's file is slow).");
            rows = catalog.SearchByName(name, states).Select(m => (m.System, ""));
        }
        else if (state is not null && Option(args, "--county") is { } countyName)
        {
            var county = catalog.CountiesIn(state.Id).FirstOrDefault(c => c.Name.Equals(countyName, StringComparison.OrdinalIgnoreCase)
                                                                     || c.Name.Equals(countyName + " County", StringComparison.OrdinalIgnoreCase))
                         ?? throw new ArgumentException($"No county '{countyName}' in {state.Name}.");
            rows = catalog.SystemsInCounty(county.Id, args.Contains("--statewide")).Select(s => (s, ""));
        }
        else if (state is not null) rows = catalog.SystemsInState(state.Id).Select(s => (s, ""));
        else throw new ArgumentException("Give --state, --near, --zip or --name. Run 'sds help' for examples.");

        var n = 0;
        foreach (var (sys, extra) in rows)
        {
            n++;
            Console.WriteLine($"  {sys.Name,-40} {sys.SystemType,-16} {sys.Departments.Count()} dept, {sys.Sites.Count()} sites  {extra}");
        }
        Console.WriteLine($"{n} system(s). Add them to a favorites list from the desktop app's Database tab.");
        return 0;
    }

    static int Trip(string[] args)
    {
        var card = SdCard.Open(Arg(args, 1));
        if (!card.HasHpdb) { Console.WriteLine($"No database folder (BCDx36HP/HPDB) on {card.DataRoot}."); return 0; }
        var stopsText = Option(args, "--stops");
        var gpxPath = Option(args, "--gpx");
        if (stopsText is null && gpxPath is null) throw new ArgumentException("Give --stops (ZIP codes or lat,lon, comma-separated) and/or --gpx <file.gpx>.");
        var width = TripPlanOptions.DefaultCorridorMiles;
        if (Option(args, "--width") is { } w &&
            (!double.TryParse(w, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out width) || width < 0))
            throw new ArgumentException($"--width '{w}' isn't a number of miles (0 or more).");

        var zips = card.LoadZipTable();
        var route = new List<GeoPoint>();
        var stopLabels = new List<string>();
        if (stopsText is not null)
            foreach (var text in TripStops.SplitList(stopsText))
            {
                var stop = TripStops.TryParse(text, zips, out var error) ?? throw new ArgumentException(error);
                route.Add(stop.Point);
                stopLabels.Add(stop.Label);
            }
        if (gpxPath is not null)
        {
            var gpx = GpxReader.Load(gpxPath);
            var path = TripRoute.Simplify(gpx.BestPath, TripRoute.GpxSimplifyMiles);
            if (path.Count == 0) throw new ArgumentException($"{gpxPath} has no track, route or waypoints.");
            route.AddRange(path);
            stopLabels.Add($"GPX {gpx.Name ?? Path.GetFileName(gpxPath)} ({path.Count} points)");
        }

        var catalog = card.OpenHpdb();
        var plan = TripPlanner.Plan(catalog, route, new TripPlanOptions { CorridorMiles = width }, zips is null ? null : new ZipStateIndex(zips));
        Console.WriteLine($"Route: {string.Join(" -> ", stopLabels)}");
        Console.WriteLine(System.FormattableString.Invariant(
            $"{plan.LengthMiles:0.0} miles, corridor {width:0.#} miles either side. Searched: {string.Join(", ", plan.SearchedStates.Select(s => s.ShortName.Length > 0 ? s.ShortName : s.Name))} + multi-state systems."));
        if (!plan.UsedZipTable) Console.WriteLine("(No ZIP table on this card, so every state's file was searched.)");
        foreach (var g in plan.Groups())
        {
            Console.WriteLine();
            Console.WriteLine(System.FormattableString.Invariant($"{g.Label} — mile {g.StartMile:0}–{g.EndMile:0}"));
            foreach (var h in g.Hits)
                Console.WriteLine(System.FormattableString.Invariant(
                    $"  mile {h.FirstMile,4:0}–{h.LastMile,-4:0}  {h.Name,-40} {h.System.SystemType,-16} {h.Items.Count} dept/site in reach"));
        }
        Console.WriteLine();
        Console.WriteLine($"{plan.Hits.Count} system(s). Make a travel list from them in the desktop app (Map tab → Trip).");
        return 0;
    }

    static int ImportChirp(string csv, string hpd, string system, string? dept)
    {
        var list = File.Exists(hpd) ? FavoritesList.Load(hpd) : FavoritesList.CreateNew();
        var report = ChirpCsvImporter.Import(list, system, dept ?? Path.GetFileNameWithoutExtension(csv), File.ReadAllText(csv));
        return FinishImport(hpd, list, report);
    }

    static int ImportIcs205(string csv, string hpd, string system)
    {
        var list = File.Exists(hpd) ? FavoritesList.Load(hpd) : FavoritesList.CreateNew();
        var report = Ics205.Import(list, system, File.ReadAllText(csv));
        return FinishImport(hpd, list, report);
    }

    static int FinishImport(string hpd, FavoritesList list, ImportReport report)
    {
        foreach (var issue in report.Issues) Console.WriteLine($"  {issue}");
        var backup = SaveWithBackup(hpd, list);
        Console.WriteLine($"{report}. Saved {hpd}.{(backup is null ? "" : $" Previous version: {backup}")}");
        return 0;
    }

    static int ExportIcs205(string hpd, string output, string incident)
    {
        var list = FavoritesList.Load(hpd);
        var text = output.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || output.EndsWith(".htm", StringComparison.OrdinalIgnoreCase)
            ? Ics205.ExportHtml(list, new Ics205Header { IncidentName = incident, DatePrepared = DateTime.Now.ToString("MM/dd/yyyy"), TimePrepared = DateTime.Now.ToString("HH:mm") })
            : Ics205.ExportCsv(list);
        File.WriteAllText(output, text);
        Console.WriteLine($"Wrote {output} ({list.AllChannels().Count()} conventional channels).");
        return 0;
    }

    static async Task<int> Report(int days)
    {
        var settings = new SettingsStore().Load();
        var path = settings.Activity.ResolveDatabasePath();
        if (!File.Exists(path)) { Console.WriteLine($"No activity database yet at {path}. Run 'sds monitor' or the desktop Live tab first."); return 0; }
        using var store = new ActivityStore(path);
        var to = DateTime.Now; var from = to.AddDays(-days);
        Console.WriteLine($"Activity, last {days} day(s) — {path}\n");
        Console.WriteLine("Busiest channels / talkgroups (by talk time):");
        foreach (var c in await store.TopChannelsAsync(from, to, ActivityOrder.Airtime, 15))
            Console.WriteLine($"  {c.Airtime,10:hh\\:mm\\:ss}  {c.Hits,6} hits  {c.System} / {c.Channel}");
        Console.WriteLine("\nBy hour of day:");
        var hours = await store.ActivityByHourAsync(from, to);
        var max = Math.Max(1, hours.Max(h => (int?)h.Hits) ?? 1);
        foreach (var h in hours.Where(h => h.Hits > 0)) Console.WriteLine($"  {h.Hour:00}:00  {new string('#', h.Hits * 40 / max),-40} {h.Hits}");
        return 0;
    }

    /// <summary>
    /// This build's version for the update check. Uses the informational version (via
    /// <see cref="UpdateChecker.GetCurrentVersion"/>) — AssemblyName.Version drops the pre-release tag,
    /// so a "1.2.0-beta.1" build would otherwise compare as 1.2.0 and miss newer pre-releases.
    /// </summary>
    internal static string CurrentVersion(System.Reflection.Assembly? assembly = null) =>
        UpdateChecker.GetCurrentVersion(assembly ?? typeof(Cli).Assembly);

    static async Task<int> CheckUpdate()
    {
        var current = CurrentVersion();
        using var http = new HttpClient();
        var info = await new UpdateChecker(http).CheckAsync(current);
        Console.WriteLine(info is null ? $"SDS Studio {current} — no newer release found (or GitHub couldn't be reached)."
                                       : $"SDS Studio {info.Version} is available: {info.Url}");
        return 0;
    }

    static async Task<int> Key(ScannerClient c, string keyName, string mode)
    {
        if (!Enum.TryParse<ScannerKey>(keyName, ignoreCase: true, out var key))
            return Fail($"Unknown key '{keyName}'. Keys: {string.Join(", ", Enum.GetNames<ScannerKey>())}");
        var m = mode.ToLowerInvariant() switch { "long" => KeyMode.LongPress, "hold" => KeyMode.Hold, "release" => KeyMode.Release, _ => KeyMode.Press };
        await c.PressKeyAsync(key, m);
        return 0;
    }

    static async Task<int> Raw(ScannerClient c, string command)
    {
        var r = await c.SendAsync(command, TimeSpan.FromSeconds(5));
        Console.WriteLine(r.Xml ?? r.Raw);
        return r.IsError ? 1 : 0;
    }

    // ---- args -------------------------------------------------------------------------------

    static int UdpPort(string[] a) =>
        Option(a, "--udp-port") is { } p ? (int.TryParse(p, out var n) && n is > 0 and < 65536 ? n : throw new ArgumentException($"--udp-port '{p}' isn't a port number."))
                                         : UdpScannerTransport.DefaultPort;

    static string Arg(string[] a, int i) => i < a.Length ? a[i] : throw new ArgumentException($"Missing argument.\n\n{Usage}");

    static string? Option(string[] a, string name)
    {
        var i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
    }

    /// <summary>Positional args after the command, skipping --option value pairs.</summary>
    static string Positional(string[] a, int n, string? fallback = null)
    {
        var rest = new List<string>();
        for (int i = 1; i < a.Length; i++)
        {
            if (a[i].StartsWith("--")) { i++; continue; }
            rest.Add(a[i]);
        }
        return n < rest.Count ? rest[n] : fallback ?? throw new ArgumentException($"Missing argument.\n\n{Usage}");
    }

    static int Fail(string message) { Console.Error.WriteLine(message); return 2; }
}
