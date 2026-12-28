using SdsStudio.Protocol;

namespace SdsStudio.Services.Station;

public enum ScannerStatus
{
    /// <summary>Not started yet.</summary>
    Idle,
    /// <summary>Opening the connection for the first time.</summary>
    Connecting,
    /// <summary>Answering GSI polls.</summary>
    Connected,
    /// <summary>Connection lost or never answered; waiting before the next attempt.</summary>
    Reconnecting,
    /// <summary>The station is shutting down / has shut down.</summary>
    Stopped,
}

/// <summary>
/// Everything a client needs to draw one scanner: connection health plus a flat copy of the last
/// GSI reply. Immutable; a new one is published on every poll (<see cref="Version"/> increases).
/// </summary>
public sealed record ScannerSnapshot
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Connection { get; init; }
    public ScannerStatus Status { get; init; }
    /// <summary>Most recent connection/poll/command error, or null when healthy.</summary>
    public string? LastError { get; init; }
    public string Model { get; init; } = "";
    public string Firmware { get; init; } = "";
    public DateTime? ConnectedSince { get; init; }
    /// <summary>The station can play this scanner's sound (an SDS200 with a known network address).</summary>
    public bool AudioAvailable { get; init; }
    public DateTime UpdatedAt { get; init; }
    public long Version { get; init; }

    // ---- from the last GSI reply (empty when not connected yet) ---------------------------
    public string Mode { get; init; } = "";
    public string FavoritesList { get; init; } = "";
    public string System { get; init; } = "";
    public string Department { get; init; } = "";
    public string Site { get; init; } = "";
    public string Channel { get; init; } = "";
    public string Frequency { get; init; } = "";
    public string Tgid { get; init; } = "";
    public string ServiceType { get; init; } = "";
    /// <summary>Signal bars 0-4.</summary>
    public int? Signal { get; init; }
    public double? Rssi { get; init; }
    public int? Volume { get; init; }
    public int? Squelch { get; init; }
    /// <summary>Audio open — a transmission is being heard right now.</summary>
    public bool Receiving { get; init; }
    public bool SystemHold { get; init; }
    public bool DepartmentHold { get; init; }
    public bool ChannelHold { get; init; }
    /// <summary>The channel's Avoid attribute as the scanner reports it ("Off", "T-Avoid", "Avoid", …).</summary>
    public string ChannelAvoid { get; init; } = "";
    public IReadOnlyList<string> DisplayLines { get; init; } = Array.Empty<string>();

    public static ScannerSnapshot Initial(ScannerConfig config) => new()
    {
        Id = config.Id, Name = config.DisplayName, Connection = config.ConnectionDescription,
        Status = ScannerStatus.Idle, UpdatedAt = DateTime.Now,
        AudioAvailable = config.EffectiveAudioHost is not null,
    };

    /// <summary>Copies the radio-facing fields out of a GSI reply.</summary>
    public ScannerSnapshot WithInfo(ScannerInfo info) => this with
    {
        Mode = info.Mode,
        FavoritesList = info.MonitorList?.Name ?? "",
        System = info.System?.Name ?? "",
        Department = info.Department?.Name ?? "",
        Site = info.Site?.Name ?? "",
        Channel = info.ChannelLabel,
        Frequency = info.Frequency,
        Tgid = info.Tgid,
        ServiceType = info.ServiceType,
        Signal = info.Signal,
        Rssi = info.Rssi,
        Volume = info.Volume,
        Squelch = info.Squelch,
        Receiving = info.IsReceiving,
        SystemHold = info.System?.Hold ?? false,
        DepartmentHold = info.Department?.Hold ?? false,
        ChannelHold = info.Channel?.Hold ?? false,
        ChannelAvoid = info.Channel?.Avoid ?? "",
        DisplayLines = info.DisplayLines,
    };

    /// <summary>Blanks the radio-facing fields (connection lost — don't show stale "RX").</summary>
    public ScannerSnapshot WithoutInfo() => this with
    {
        Mode = "", FavoritesList = "", System = "", Department = "", Site = "", Channel = "", Frequency = "",
        Tgid = "", ServiceType = "", Signal = null, Rssi = null, Volume = null, Squelch = null, Receiving = false,
        SystemHold = false, DepartmentHold = false, ChannelHold = false, ChannelAvoid = "",
        DisplayLines = Array.Empty<string>(),
    };
}
