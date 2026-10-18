using SdsStudio.Core;
using SdsStudio.Core.Csv;
using SdsStudio.Core.Diff;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Validation;
using SdsStudio.Protocol;
using SdsStudio.Services;

return await Cli.RunAsync(args);

static class Cli
{
    const string Usage = """
        sds — SDS100 / SDS200 programming and control

        SD card / favorites lists
          sds lists     <card>                         List favorites lists on a card (or a copy of it)
          sds show      <file.hpd>                     Print a favorites list as a tree
          sds validate  <card | file.hpd>              Check lists before they go to the scanner
          sds diff      <before.hpd> <after.hpd>       What changed between two lists
          sds export    <file.hpd> <out.csv>           Channels and talkgroups to CSV
          sds import    <in.csv> <file.hpd>            Add CSV rows to a list (backs up first)
          sds new-list  <card> "<name>"                Create an empty favorites list

        Live control (serial: --serial /dev/ttyACM0 | COM3; network SDS200: --udp 192.168.1.50)
          sds ports                                    List serial ports
          sds status   <conn>                          Model, firmware and what it's doing now
          sds monitor  <conn> [--log hits.csv]         Live display + hit log (Ctrl+C to stop)
          sds key      <conn> <Key> [press|long|hold]  Press a key, e.g. Avoid, KnobPush, D5
          sds hold     <conn> <SYS|DEPT|CFREQ|TGID> <index>
          sds scan     <conn>                          Resume scanning
          sds raw      <conn> "<command>"              Send any command, e.g. "GLT,FL"
        """;

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help") { Console.WriteLine(Usage); return 0; }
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
                "ports" => Ports(),
                "status" => await WithScanner(args, Status),
                "monitor" => await WithScanner(args, c => Monitor(c, Option(args, "--log"))),
                "key" => await WithScanner(args, c => Key(c, Positional(args, 0), Positional(args, 1, "press"))),
                "hold" => await WithScanner(args, async c => { await c.HoldAsync(Positional(args, 0).ToUpperInvariant(), Positional(args, 1)); return 0; }),
                "scan" => await WithScanner(args, async c => { await c.ScanAsync(); return 0; }),
                "raw" => await WithScanner(args, c => Raw(c, Positional(args, 0))),
                _ => Fail($"Unknown command '{args[0]}'.\n\n{Usage}"),
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException
                                       or ScannerCommandException or ArgumentException or FormatException)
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
            Option(args, "--udp") is { } host ? new UdpScannerTransport(host) :
            throw new ArgumentException("Give a connection: --serial <port> or --udp <SDS200 address>.");
        await using var client = new ScannerClient(transport);
        await client.OpenAsync();
        return await action(client);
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

    static async Task<int> Monitor(ScannerClient c, string? logPath)
    {
        var logger = new HitLogger { CsvPath = logPath };
        logger.HitStarted += i => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  ▶ {i.System?.Name} / {i.Department?.Name} / {i.ChannelLabel}  {i.Frequency}{(i.Tgid.Length > 0 ? " TG " + i.Tgid : "")}");
        logger.HitEnded += h => Console.WriteLine($"{h.End:HH:mm:ss}  ■ {h.Channel}  {h.Duration.TotalSeconds:0}s");

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        Console.WriteLine($"Monitoring {c.Description}{(logPath is null ? "" : $", logging hits to {logPath}")}. Ctrl+C to stop.");

        // Poll GSI: works on every firmware and transport. (PSI push is available via ScannerClient.StartPushAsync.)
        while (!stop.IsCancellationRequested)
        {
            try { logger.Observe(await c.GetScannerInfoAsync(stop.Token)); }
            catch (TimeoutException) { Console.WriteLine("(no reply — retrying)"); }
            catch (OperationCanceledException) { break; }
            try { await Task.Delay(250, stop.Token); } catch (OperationCanceledException) { break; }
        }
        logger.Close();
        Console.WriteLine("Stopped.");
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
