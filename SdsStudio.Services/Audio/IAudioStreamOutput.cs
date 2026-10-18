namespace SdsStudio.Services.Audio;

/// <summary>
/// Continuous audio OUTPUT for a live stream: fed 16-bit mono PCM frames as they arrive and plays
/// them back gaplessly. Same design as IcomRigControl's remote-audio output: Windows uses NAudio,
/// Linux/Raspberry Pi pipes raw PCM to <c>aplay</c>, macOS pipes it to SoX <c>play</c>.
/// Construct only through <see cref="AudioDevices.CreateStreamOutput"/> (CLAUDE.md: platform
/// services are built only via their factory).
/// </summary>
public interface IAudioStreamOutput : IDisposable
{
    /// <summary>Opens the output (16-bit mono). <paramref name="deviceName"/> picks a device
    /// (ALSA name such as <c>plughw:1,0</c> on Linux, AUDIODEV on macOS); null = system default.
    /// Throws <see cref="InvalidOperationException"/> with a plain-language message when the
    /// platform player is missing.</summary>
    void Start(int sampleRateHz, string? deviceName = null);

    /// <summary>Queues one frame for continuous play-out. Never throws.</summary>
    void Write(short[] pcmFrame);

    void Stop();
}
