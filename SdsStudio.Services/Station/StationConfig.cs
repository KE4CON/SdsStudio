using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

using SdsStudio.Protocol;
using SdsStudio.Protocol.Audio;
using SdsStudio.Services.Audio;

namespace SdsStudio.Services.Station;

/// <summary>
/// One scanner the station looks after. Exactly one connection is given: <see cref="Serial"/>
/// (SDS100 or SDS200 over USB, e.g. /dev/ttyACM0) or <see cref="Udp"/> (SDS200 over the network). The desktop
/// app has a third: <see cref="Station"/> (a scanner that another computer's station server looks after).
/// </summary>
public sealed partial record ScannerConfig
{
    /// <summary>GSI polls per second ≈ 4 — matches the ~4 Hz state push of the web remote.</summary>
    public const int DefaultPollIntervalMs = 250;
    public const int MinimumPollIntervalMs = 100;
    public const int DefaultBaudRate = 115200;

    /// <summary>Short, URL-safe identifier used in the web API (e.g. "sds200").</summary>
    public string Id { get; init; } = "";
    /// <summary>Friendly name shown on the web page (e.g. "Shack SDS200"). Defaults to the id.</summary>
    public string Name { get; init; } = "";
    /// <summary>Serial port name: /dev/ttyACM0 (Linux/Pi), /dev/cu.usbmodem… (macOS), COM3 (Windows).</summary>
    public string? Serial { get; init; }
    public int BaudRate { get; init; } = DefaultBaudRate;
    /// <summary>SDS200 network address (LAN or VPN only — the scanner protocol has no authentication).</summary>
    public string? Udp { get; init; }
    public int UdpPort { get; init; } = UdpScannerTransport.DefaultPort;
    /// <summary>A scanner on a station server. Set by the desktop app only — never part of a settings file.</summary>
    [JsonIgnore] public StationLink? Station { get; init; }
    public int PollIntervalMs { get; init; } = DefaultPollIntervalMs;
    /// <summary>Optional CSV file this scanner's hits are appended to.</summary>
    public string? HitsCsv { get; init; }

    /// <summary>
    /// Let people listen through the station (SDS200 only — the SDS100 has no network port). The scanner's audio
    /// connection is opened only while someone is listening. False = never offer it.
    /// </summary>
    public bool Audio { get; init; } = true;
    /// <summary>
    /// The SDS200's network address for audio. Not needed with <see cref="Udp"/> (the same address is used); give
    /// it for an SDS200 that is controlled over USB but is ALSO plugged into the network.
    /// </summary>
    public string? AudioHost { get; init; }
    public int AudioPort { get; init; } = ScannerAudio.DefaultRtspPort;

    /// <summary>Where this scanner's network audio is, or null when the station can't offer any.</summary>
    internal string? EffectiveAudioHost =>
        !Audio ? null :
        !string.IsNullOrWhiteSpace(AudioHost) ? AudioHost.Trim() :
        !string.IsNullOrWhiteSpace(Udp) ? Udp.Trim() : null;

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Id : Name.Trim();

    public string ConnectionDescription =>
        Station is not null ? $"station {Station.BaseUri.Authority}" :
        !string.IsNullOrWhiteSpace(Serial) ? $"Serial {Serial}" :
        !string.IsNullOrWhiteSpace(Udp) ? $"UDP {Udp}:{UdpPort}" : "(no connection)";

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_-]{0,31}$")]
    private static partial Regex IdPattern();

    /// <summary>Problems that make this entry unusable (empty list = OK).</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        var label = string.IsNullOrWhiteSpace(Id) ? "(scanner with no id)" : $"Scanner '{Id}'";
        if (!IdPattern().IsMatch(Id ?? ""))
            errors.Add($"{label}: id must be 1-32 letters, digits, '-' or '_' (it appears in web addresses).");
        var hasSerial = !string.IsNullOrWhiteSpace(Serial);
        var hasUdp = !string.IsNullOrWhiteSpace(Udp);
        if (Station is not null ? hasSerial || hasUdp : hasSerial == hasUdp) errors.Add($"{label}: give exactly one connection — \"serial\" or \"udp\".");
        if (UdpPort is < 1 or > 65535) errors.Add($"{label}: udpPort must be 1-65535.");
        if (AudioPort is < 1 or > 65535) errors.Add($"{label}: audioPort must be 1-65535.");
        if (BaudRate <= 0) errors.Add($"{label}: baudRate must be positive.");
        if (PollIntervalMs < MinimumPollIntervalMs) errors.Add($"{label}: pollIntervalMs must be at least {MinimumPollIntervalMs}.");
        return errors;
    }

    /// <summary>The real transport for this entry (tests substitute a fake via <see cref="StationHostOptions.TransportFactory"/>).</summary>
    public IScannerTransport CreateTransport() =>
        Station is not null ? new StationScannerTransport(Station) :
        !string.IsNullOrWhiteSpace(Serial) ? new SerialScannerTransport(Serial!, BaudRate) :
        !string.IsNullOrWhiteSpace(Udp) ? new UdpScannerTransport(Udp!, UdpPort) :
        throw new InvalidOperationException($"Scanner '{Id}' has no connection configured.");
}

/// <summary>Tuning knobs for <see cref="StationHost"/>. Defaults suit a Raspberry Pi station.</summary>
public sealed record StationHostOptions
{
    /// <summary>First wait before reconnecting; doubles on each failed attempt up to <see cref="ReconnectMaxDelay"/>.</summary>
    public TimeSpan ReconnectInitialDelay { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan ReconnectMaxDelay { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>Consecutive failed GSI polls before the connection is torn down and reopened.</summary>
    public int FailuresBeforeReconnect { get; init; } = 3;
    /// <summary>How long a scanner may take to answer a plain command (KEY, HLD, …).</summary>
    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromSeconds(2);
    /// <summary>How many recent hits (all scanners) are kept in memory for the web page / API.</summary>
    public int RecentHitCapacity { get; init; } = 500;
    /// <summary>Hits shorter than this are dropped (squelch kerchunks). Same default as <see cref="HitLogger"/>.</summary>
    public TimeSpan MinimumHitDuration { get; init; } = TimeSpan.FromMilliseconds(500);
    /// <summary>A sink that hasn't finished writing a hit in this time is abandoned for that hit.</summary>
    public TimeSpan SinkWriteTimeout { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>
    /// How long the scanner's audio connection stays open after the last listener leaves. Our own choice: long
    /// enough for a phone that reloads the page, short enough to free the scanner for another program.
    /// </summary>
    public TimeSpan AudioLinger { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>Listeners per scanner. Our own limit — it keeps a runaway client from filling a Raspberry Pi's memory.</summary>
    public int MaxAudioListeners { get; init; } = 20;
    /// <summary>Computers that may use one scanner through the station at once. Our own limit.</summary>
    public int MaxRelays { get; init; } = 8;
    /// <summary>Audio stream options for a scanner's address. Null = the SDS200 defaults (tests use a fake server).</summary>
    public Func<ScannerConfig, ScannerAudioPlayerOptions>? AudioOptionsFactory { get; init; }
    /// <summary>Builds the transport for a scanner. Null = <see cref="ScannerConfig.CreateTransport"/>.</summary>
    public Func<ScannerConfig, IScannerTransport>? TransportFactory { get; init; }
}
