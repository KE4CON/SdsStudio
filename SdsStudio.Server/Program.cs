using SdsStudio.Server;
using SdsStudio.Services;
using SdsStudio.Services.Station;

// SDS Studio station server — headless host for one or more SDS100/SDS200 scanners plus the
// phone/tablet web remote. Designed to run under systemd on a Raspberry Pi: no prompts, logs to
// the console (journald), stops cleanly on SIGTERM.

if (args.Any(a => a is "--help" or "-h" or "help")) { Console.WriteLine(ServerOptions.Usage); return 0; }
if (args.Any(a => a == "--generate-token")) { Console.WriteLine(ServerOptions.GenerateToken()); return 0; }
if (args.Any(a => a is "--version" or "-V")) { Console.WriteLine(AppInfo.FullNotice()); return 0; }

var options = ServerOptions.Parse(args, Environment.GetEnvironmentVariable, out var error);
if (options is null)
{
    Console.Error.WriteLine($"sdsstudio-server: {error}");
    Console.Error.WriteLine("Run 'sdsstudio-server --help' for usage.");
    return 2;
}

// GPL v3 notice once at start-up (it lands in the journal on a Pi).
Console.WriteLine($"{AppInfo.NameAndVersion()} station server. {AppInfo.Copyright}.");
Console.WriteLine("Free software under the GNU GPL v3, with ABSOLUTELY NO WARRANTY. Run with --version for details.");

// Every hit goes to the local SQLite activity store — the backup-of-record (CLAUDE.md).
var activityPath = options.ActivityDb ?? SdsStudio.Services.Activity.ActivitySettings.DefaultDatabasePath;
using var activity = new SdsStudio.Services.Activity.ActivityStore(activityPath);
Console.WriteLine($"Activity database: {activityPath}");
await using var station = new StationHost(options.Scanners, sinks: [activity]);
await using var server = StationServer.Create(options, station);
try
{
    await server.StartAsync();
}
catch (IOException ex)
{
    Console.Error.WriteLine($"sdsstudio-server: can't listen on {options.Bind}:{options.Port} — {ex.Message}");
    Console.Error.WriteLine("Is another copy already running? Pick another port with --port.");
    return 3;
}

if (options.Token.Length < ServerOptions.RecommendedMinimumTokenLength)
    Console.WriteLine($"WARNING: the access token is short. Use 'sdsstudio-server --generate-token' for a strong one.");
if (options.Bind is not ("127.0.0.1" or "localhost" or "::1"))
    Console.WriteLine("Keep this station on your home network or a VPN. Never forward its port to the internet.");

var scheme = options.Https ? "https" : "http";
var port = new Uri(server.Urls.FirstOrDefault() ?? $"{scheme}://localhost:{options.Port}").Port;
Console.WriteLine($"SDS Studio station: {station.Scanners.Count} scanner(s): " +
                  string.Join(", ", station.Scanners.Select(s => $"{s.Config.DisplayName} ({s.Config.ConnectionDescription})")));
Console.WriteLine("Open the web remote on your phone or tablet at:");
var hosts = options.Bind is "0.0.0.0" or "::"
    ? SelfSignedCertificate.LanAddresses().Select(a => a.ToString()).DefaultIfEmpty("localhost")
    : [options.Bind];
foreach (var h in hosts) Console.WriteLine($"  {scheme}://{h}:{port}/");
Console.WriteLine("The page asks for the access token the first time.");
if (options.Https) Console.WriteLine("HTTPS uses a self-signed certificate: the browser will warn once — choose to continue.");

await server.WaitForShutdownAsync();
await server.StopAsync();
return 0;
