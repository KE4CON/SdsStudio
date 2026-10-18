using SdsStudio.Protocol.Audio;

namespace SdsStudio.Services.Audio;

/// <summary>
/// User-facing Phase 12 settings (meant to live inside the app's settings.json in the OS app-data
/// folder). Defaults match Uniden's RTSP.pdf; everything else is a conservative choice.
/// </summary>
public sealed record AudioSettings
{
    public const string AppFolderName = "SdsStudio";
    public const string RecordingsFolderName = "Recordings";
    public const long BytesPerMegabyte = 1024 * 1024;

    /// <summary>The SDS200's IP address, e.g. 192.168.1.50.</summary>
    public string ScannerHost { get; init; } = "";
    public int RtspPort { get; init; } = ScannerAudio.DefaultRtspPort;
    public string MediaPath { get; init; } = ScannerAudio.DefaultMediaPath;
    public RtpTransportMode Transport { get; init; } = RtpTransportMode.Udp;
    /// <summary>0 = any free port.</summary>
    public int LocalRtpPort { get; init; }
    /// <summary>Output device name (ALSA name on Linux, AUDIODEV on macOS); empty = system default.</summary>
    public string OutputDevice { get; init; } = "";
    /// <summary>0.0 – 2.0 (1.0 = as received).</summary>
    public double Volume { get; init; } = 1.0;
    public bool Muted { get; init; }

    public bool RecordingEnabled { get; init; }
    /// <summary>Empty = <see cref="DefaultRecordingsFolder"/>.</summary>
    public string RecordingsFolder { get; init; } = "";
    public double PreRollSeconds { get; init; } = 2;
    public double PostRollSeconds { get; init; } = 1;
    /// <summary>Oldest recordings are deleted once the folder exceeds this (0 = no limit).</summary>
    public long MaxRecordingsMegabytes { get; init; } = 2048;
    /// <summary>Recordings older than this are deleted (0 = keep forever).</summary>
    public int MaxRecordingAgeDays { get; init; } = 30;

    public bool TranscriptionEnabled { get; init; }
    /// <summary>Path to a Whisper ggml model the user downloaded (e.g. ggml-base.en.bin).</summary>
    public string WhisperModelPath { get; init; } = "";
    public string WhisperLanguage { get; init; } = WhisperTranscriber.DefaultLanguage;

    /// <summary>
    /// &lt;LocalApplicationData&gt;/SdsStudio/Recordings — deliberately not Documents, which may be
    /// OneDrive/iCloud-redirected (CLAUDE.md).
    /// </summary>
    public static string DefaultRecordingsFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName, RecordingsFolderName);

    public string EffectiveRecordingsFolder =>
        string.IsNullOrWhiteSpace(RecordingsFolder) ? DefaultRecordingsFolder : RecordingsFolder;

    public RtspAudioStreamOptions ToStreamOptions() => new()
    {
        Host = ScannerHost,
        Port = RtspPort,
        Path = MediaPath,
        Transport = Transport,
        LocalRtpPort = LocalRtpPort,
    };

    public HitRecorderOptions ToRecorderOptions() => new()
    {
        RecordingsFolder = EffectiveRecordingsFolder,
        PreRoll = TimeSpan.FromSeconds(Math.Max(0, PreRollSeconds)),
        PostRoll = TimeSpan.FromSeconds(Math.Max(0, PostRollSeconds)),
        MaxTotalBytes = Math.Max(0, MaxRecordingsMegabytes) * BytesPerMegabyte,
        MaxAge = MaxRecordingAgeDays > 0 ? TimeSpan.FromDays(MaxRecordingAgeDays) : null,
    };

    /// <summary>The configured transcriber: Whisper when enabled with a model path, else none.</summary>
    public ITranscriber CreateTranscriber() =>
        TranscriptionEnabled && !string.IsNullOrWhiteSpace(WhisperModelPath)
            ? new WhisperTranscriber(WhisperModelPath, WhisperLanguage)
            : NullTranscriber.Instance;
}
