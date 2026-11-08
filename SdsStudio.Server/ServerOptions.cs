using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

using SdsStudio.Services.Station;

namespace SdsStudio.Server;

/// <summary>
/// The station config file (JSON). Keep it OUTSIDE the source tree (the packages and
/// scripts/sdsstudio-setup.sh use /etc/sdsstudio/server.json, mode 600) — it may hold the access
/// token. Examples: build/linux/server.example.json (as the setup writes it) and
/// samples/server.example.json (every option, with comments).
/// </summary>
public sealed record StationConfigFile
{
    public int? Port { get; init; }
    public string? Bind { get; init; }
    public bool? Https { get; init; }
    public string? Token { get; init; }
    /// <summary>SQLite activity database (the hit backup-of-record). Default: the OS app-data folder.</summary>
    public string? ActivityDb { get; init; }
    public List<ScannerConfig> Scanners { get; init; } = new();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, // typos ("udpport") are reported, not ignored
    };

    public static StationConfigFile Load(string path)
    {
        var text = File.ReadAllText(path);
        return JsonSerializer.Deserialize<StationConfigFile>(text, JsonOptions)
               ?? throw new FormatException($"{path} is empty.");
    }
}

/// <summary>Effective server settings: command line beats environment beats config file beats defaults.</summary>
public sealed record ServerOptions
{
    public const int DefaultPort = 8536;
    public const string DefaultBind = "0.0.0.0";
    /// <summary>Environment variable for the token — lets systemd pass it via EnvironmentFile= so it never shows in `ps`.</summary>
    public const string TokenEnvironmentVariable = "SDSSTUDIO_TOKEN";
    /// <summary>Shorter tokens are accepted but warned about.</summary>
    public const int RecommendedMinimumTokenLength = 16;

    public int Port { get; init; } = DefaultPort;
    public string Bind { get; init; } = DefaultBind;
    public bool Https { get; init; }
    public string Token { get; init; } = "";
    public string? ConfigPath { get; init; }
    public string? ActivityDb { get; init; }
    public IReadOnlyList<ScannerConfig> Scanners { get; init; } = [];

    public const string Usage = """
        sdsstudio-server — SDS Studio station server (several scanners + phone/tablet web remote)

        Usage:
          sdsstudio-server --config <server.json> [options]
          sdsstudio-server --generate-token
          sdsstudio-server --version

        Options:
          --config <file>     Station config (scanners, and optionally port/bind/https/token).
          --port <n>          Web port (default 8536).
          --bind <address>    Address to listen on (default 0.0.0.0 = every network interface;
                              127.0.0.1 = this computer only).
          --token <text>      Access token the phone must present. Also read from the
                              SDSSTUDIO_TOKEN environment variable or the config file.
                              REQUIRED — the server will not start without one.
          --https             Serve HTTPS with a self-signed certificate made at startup
                              (the browser warns once; accept it).
          --generate-token    Print a new random token and exit.
          --version           Version, copyright and license (GNU GPL v3), then exit.
          --help              This text.

        Keep the station on your home network or a VPN. Never forward its port to the internet.
        """;

    /// <summary>
    /// Builds options from args/env/config. Returns null with <paramref name="error"/> set when the
    /// settings are unusable — including an empty token, which is always refused.
    /// </summary>
    public static ServerOptions? Parse(string[] args, Func<string, string?> env, out string error)
    {
        error = "";
        try
        {
            string? Opt(string name)
            {
                var i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (i < 0) return null;
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException($"{name} needs a value.");
                return args[i + 1];
            }
            bool Flag(string name) => args.Any(a => a.Equals(name, StringComparison.OrdinalIgnoreCase));

            var known = new[] { "--config", "--port", "--bind", "--token", "--https", "--help", "--generate-token" };
            for (var i = 0; i < args.Length; i++)
            {
                if (!known.Contains(args[i], StringComparer.OrdinalIgnoreCase)) throw new ArgumentException($"Unknown option '{args[i]}'.");
                if (args[i] is not ("--https" or "--help" or "--generate-token")) i++;
            }

            var configPath = Opt("--config");
            var file = configPath is null ? new StationConfigFile() : StationConfigFile.Load(configPath);

            var portText = Opt("--port");
            int port = file.Port ?? DefaultPort;
            if (portText is not null && !int.TryParse(portText, out port)) throw new ArgumentException($"--port '{portText}' isn't a number.");
            if (port is < 1 or > 65535) throw new ArgumentException($"Port {port} is out of range (1-65535).");

            var bind = Opt("--bind") ?? file.Bind ?? DefaultBind;
            if (bind != "localhost" && !IPAddress.TryParse(bind, out _)) throw new ArgumentException($"--bind '{bind}' isn't an IP address (e.g. 0.0.0.0 or 192.168.1.20).");

            var token = (Opt("--token") ?? env(TokenEnvironmentVariable) ?? file.Token ?? "").Trim();
            if (token.Length == 0)
                throw new ArgumentException(
                    $"No access token. Refusing to start an open web remote.\n" +
                    $"Make one with 'sdsstudio-server --generate-token', then pass it with --token, " +
                    $"the {TokenEnvironmentVariable} environment variable, or \"token\" in the config file.");

            var problems = StationHost.Validate(file.Scanners);
            if (problems.Count > 0)
                throw new ArgumentException((configPath is null ? "No --config file given.\n" : $"Problems in {configPath}:\n") + string.Join("\n", problems.Select(p => "  " + p)));

            return new ServerOptions
            {
                Port = port, Bind = bind, Https = Flag("--https") || file.Https == true, Token = token,
                ConfigPath = configPath, Scanners = file.Scanners, ActivityDb = file.ActivityDb,
            };
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or JsonException or IOException or UnauthorizedAccessException)
        {
            error = ex is JsonException ? $"Couldn't read the config file: {ex.Message}" : ex.Message;
            return null;
        }
    }

    /// <summary>32 random bytes, URL-safe base64 (43 characters).</summary>
    public static string GenerateToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
