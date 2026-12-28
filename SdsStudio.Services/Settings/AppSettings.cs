using System.Text.Json;
using System.Text.Json.Serialization;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Alerts;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Maps;
using SdsStudio.Services.Updates;

namespace SdsStudio.Services.Settings;

/// <summary>How the desktop app reaches the scanner for live control.</summary>
public sealed record ConnectionSettings
{
    /// <summary>True = SDS200 over the network (UDP); false = USB serial (SDS100 or SDS200).</summary>
    public bool UseNetwork { get; init; }
    /// <summary>True = through a station server (for example a Raspberry Pi); beats <see cref="UseNetwork"/>.</summary>
    public bool UseStation { get; init; }
    /// <summary>The station's address, e.g. 192.168.1.40:8536. Its access token is in <see cref="AppSecrets"/>.</summary>
    public string StationAddress { get; init; } = "";
    /// <summary>Id of the scanner last used on that station.</summary>
    public string StationScannerId { get; init; } = "";
    /// <summary>Last serial port used, e.g. COM4 or /dev/ttyACM0.</summary>
    public string SerialPort { get; init; } = "";
    /// <summary>SDS200 IP address, e.g. 192.168.1.50.</summary>
    public string Host { get; init; } = "";
    public int UdpPort { get; init; } = Protocol.UdpScannerTransport.DefaultPort;
    /// <summary>Optional CSV copy of the hit log (the SQLite activity store is always written).</summary>
    public string HitLogCsv { get; init; } = "";
}

/// <summary>Hamlib rigctld connection for "tune my rig to this hit".</summary>
public sealed record RigLinkSettings
{
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = RigLink.RigctldClient.DefaultPort;
    public bool FollowScanner { get; init; }
}

/// <summary>Non-secret RadioReference preferences (the password and app key live in <see cref="AppSecrets"/>).</summary>
public sealed record RadioReferenceSettings
{
    public string Username { get; init; } = "";
    public bool IncludeEncrypted { get; init; }
}

/// <summary>Non-secret RepeaterBook preferences: the last search. The user's app token lives in <see cref="AppSecrets"/>.</summary>
public sealed record RepeaterBookSettings
{
    /// <summary>Two-letter state code of the last search, e.g. "IL".</summary>
    public string State { get; init; } = "";
    public string County { get; init; } = "";
}

/// <summary>
/// Everything the desktop app remembers between runs. Lives in settings.json in the OS app-data
/// folder (never in the repository). Secrets are NOT here — see <see cref="AppSecrets"/>.
/// Windows that own a section change it through <see cref="SettingsStore.Update"/>, which loads the
/// current file, applies the change, and saves — so one window can never reset another window's
/// settings (KE4CON Engineering Standard, STACK-DOTNET.md: settings windows load, then modify).
/// </summary>
public sealed record AppSettings
{
    public int Version { get; init; } = 1;
    public string LastCardPath { get; init; } = "";
    public ConnectionSettings Connection { get; init; } = new();
    public ActivitySettings Activity { get; init; } = new();
    public AudioSettings Audio { get; init; } = new();
    public NtfyOptions Ntfy { get; init; } = new();
    public bool NtfyEnabled { get; init; }
    public MqttOptions Mqtt { get; init; } = new();
    public bool MqttEnabled { get; init; }
    public TileServerOptions Map { get; init; } = new();
    public UpdateCheckOptions Updates { get; init; } = new();
    public RigLinkSettings RigLink { get; init; } = new();
    public RadioReferenceSettings RadioReference { get; init; } = new();
    public CardCheckSettings CardCheck { get; init; } = new();
    public RepeaterBookSettings RepeaterBook { get; init; } = new();
}

/// <summary>
/// Passwords and tokens the user chose to remember on this computer. Stored in secrets.json in the
/// OS app-data folder with owner-only permissions on Linux/macOS — never in the repository and never
/// in settings.json (gitignored, per-user — KE4CON Engineering Standard, PRINCIPLES.md P9).
/// </summary>
public sealed record AppSecrets
{
    /// <summary>The station server's access token.</summary>
    public string? StationToken { get; init; }
    public string? MqttUsername { get; init; }
    public string? MqttPassword { get; init; }
    public string? NtfyAccessToken { get; init; }
    public string? NtfyUsername { get; init; }
    public string? NtfyPassword { get; init; }
    public string? RadioReferencePassword { get; init; }
    public string? RadioReferenceAppKey { get; init; }
    /// <summary>The user's own RepeaterBook app token ("rbuapp_…"), only when they chose to remember it.</summary>
    public string? RepeaterBookToken { get; init; }

    public override string ToString() => "AppSecrets(hidden)";
}

/// <summary>Loads and saves <see cref="AppSettings"/> and <see cref="AppSecrets"/> atomically.</summary>
public sealed class SettingsStore
{
    public const string AppFolderName = "SdsStudio";
    public const string SettingsFileName = "settings.json";
    public const string SecretsFileName = "secrets.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _lock = new();

    public SettingsStore(string? folder = null)
    {
        Folder = folder ?? DefaultFolder;
    }

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        AppFolderName);

    public string Folder { get; }
    public string SettingsPath => Path.Combine(Folder, SettingsFileName);
    public string SecretsPath => Path.Combine(Folder, SecretsFileName);

    /// <summary>Set when a file could not be read; the defaults are used instead and the bad file is kept.</summary>
    public string? LastError { get; private set; }

    public event Action<AppSettings>? Changed;

    public AppSettings Load() { lock (_lock) return Read<AppSettings>(SettingsPath) ?? new AppSettings(); }

    public AppSecrets LoadSecrets() { lock (_lock) return Read<AppSecrets>(SecretsPath) ?? new AppSecrets(); }

    /// <summary>Load-then-modify-then-save. Returns the saved settings.</summary>
    public AppSettings Update(Func<AppSettings, AppSettings> change)
    {
        AppSettings saved;
        lock (_lock)
        {
            saved = change(Read<AppSettings>(SettingsPath) ?? new AppSettings());
            Write(SettingsPath, saved, ownerOnly: false);
        }
        Changed?.Invoke(saved);
        return saved;
    }

    public AppSecrets UpdateSecrets(Func<AppSecrets, AppSecrets> change)
    {
        lock (_lock)
        {
            var saved = change(Read<AppSecrets>(SecretsPath) ?? new AppSecrets());
            Write(SecretsPath, saved, ownerOnly: true);
            return saved;
        }
    }

    private T? Read<T>(string path) where T : class
    {
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Keep the unreadable file for inspection; never crash the app over settings.
            LastError = $"Couldn't read {Path.GetFileName(path)}: {ex.Message}. Using defaults.";
            try { File.Copy(path, path + ".bad", overwrite: true); } catch (IOException) { }
            return null;
        }
    }

    private const UnixFileMode OwnerReadWrite = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    /// <summary>Test seam: called with the temp file's path after it is written, before it replaces the real file.</summary>
    internal Action<string>? TempFileWritten { get; set; }

    private void Write<T>(string path, T value, bool ownerOnly)
    {
        Directory.CreateDirectory(Folder);
        var tmp = path + ".tmp";
        var json = JsonSerializer.Serialize(value, Json);
        if (ownerOnly && !OperatingSystem.IsWindows())
        {
            // Create the file owner-only from the start: writing it with default permissions and
            // tightening afterwards leaves a window where other users can read the secrets.
            // UnixCreateMode applies only when the file is CREATED, so a stale temp file (left by a
            // crash, possibly with wider permissions) is removed first and CreateNew is used.
            File.Delete(tmp);
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                UnixCreateMode = OwnerReadWrite,
            };
            using (var stream = new FileStream(tmp, options))
            using (var writer = new StreamWriter(stream))
                writer.Write(json);
            File.SetUnixFileMode(tmp, OwnerReadWrite); // no-op normally; the umask can only narrow it
        }
        else
        {
            File.WriteAllText(tmp, json);
        }
        TempFileWritten?.Invoke(tmp);
        File.Move(tmp, path, overwrite: true);
    }
}
