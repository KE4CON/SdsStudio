namespace SdsStudio.Services.Audio;

/// <summary>
/// The single place that picks the platform audio implementation, so every construction site
/// stays platform-correct (KE4CON Engineering Standard, STACK-DOTNET.md "every construction site": a
/// directly constructed Windows-only player is the bug this prevents). Windows → NAudio (WASAPI); Linux and Raspberry Pi → <c>aplay</c>;
/// macOS → SoX <c>play</c> (needs <c>brew install sox</c>).
/// </summary>
public static class AudioDevices
{
    public static IAudioStreamOutput CreateStreamOutput()
    {
        if (OperatingSystem.IsWindows()) return new NAudioStreamOutput();
        if (OperatingSystem.IsMacOS()) return new MacStreamOutput();
        return new LinuxStreamOutput(); // Linux / Raspberry Pi
    }
}
