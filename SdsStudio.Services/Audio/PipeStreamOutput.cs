using System.ComponentModel;
using System.Diagnostics;

namespace SdsStudio.Services.Audio;

/// <summary>
/// Shared plumbing for the command-line players: start a process that reads raw signed 16-bit
/// little-endian mono PCM on stdin, and write frames to it. The player applies natural
/// back-pressure (a write blocks while its buffer is full), pacing the stream to real time — so
/// callers should write from their own queue, never from a network receive loop.
/// </summary>
public abstract class PipeStreamOutput : IAudioStreamOutput
{
    private readonly object _lock = new();
    private Process? _process;
    private Stream? _stdin;

    /// <summary>Executable name (resolved on PATH) or full path.</summary>
    protected abstract string FileName { get; }
    protected abstract string BuildArguments(int sampleRateHz, string? deviceName);
    protected virtual void ConfigureEnvironment(ProcessStartInfo psi, string? deviceName) { }
    /// <summary>Plain-language message shown when the player cannot be started.</summary>
    protected abstract string MissingPlayerMessage { get; }

    public bool IsRunning { get { lock (_lock) return _process is { HasExited: false }; } }

    public void Start(int sampleRateHz, string? deviceName = null)
    {
        Stop();
        var psi = new ProcessStartInfo
        {
            FileName = FileName,
            Arguments = BuildArguments(sampleRateHz, deviceName),
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        ConfigureEnvironment(psi, deviceName);
        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new InvalidOperationException(MissingPlayerMessage);
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException(MissingPlayerMessage, ex);
        }
        lock (_lock)
        {
            _process = process;
            _stdin = process.StandardInput.BaseStream;
        }
    }

    public void Write(short[] pcmFrame)
    {
        Stream? stdin;
        lock (_lock) stdin = _stdin;
        if (stdin is null || pcmFrame.Length == 0) return;
        var bytes = PcmBytes.FromSamples(pcmFrame);
        try
        {
            stdin.Write(bytes, 0, bytes.Length);
            stdin.Flush();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // The player exited or the pipe broke; Stop() cleans up and the owner sees IsRunning == false.
        }
    }

    public void Stop()
    {
        Process? process;
        Stream? stdin;
        lock (_lock)
        {
            process = _process; stdin = _stdin;
            _process = null; _stdin = null;
        }
        try { stdin?.Close(); } catch (IOException) { /* pipe already gone */ }
        try { if (process is { HasExited: false }) process.Kill(); } catch (InvalidOperationException) { /* already exited */ }
        process?.Dispose();
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }
}

/// <summary>Linux / Raspberry Pi output: raw PCM into ALSA's <c>aplay</c>.</summary>
public sealed class LinuxStreamOutput : PipeStreamOutput
{
    public const string PlayerExecutable = "aplay";
    protected override string FileName => PlayerExecutable;
    protected override string MissingPlayerMessage =>
        "Could not start 'aplay' for audio output. Install ALSA utilities (for example 'sudo apt install alsa-utils').";

    protected override string BuildArguments(int sampleRateHz, string? deviceName)
    {
        var device = string.IsNullOrWhiteSpace(deviceName) ? "" : $"-D {deviceName} ";
        return $"{device}-f S16_LE -c 1 -r {sampleRateHz} -t raw -q";
    }
}

/// <summary>macOS output: raw PCM into SoX <c>play</c>. Requires <c>brew install sox</c>.</summary>
public sealed class MacStreamOutput : PipeStreamOutput
{
    public const string PlayerExecutable = "play";
    /// <summary>
    /// Where Homebrew (Apple Silicon, then Intel) and MacPorts put programs. An app opened from Finder or the
    /// Dock gets a short PATH without these, so PATH alone finds SoX only when started from Terminal.
    /// </summary>
    private static readonly string[] UsualFolders = ["/opt/homebrew/bin", "/usr/local/bin", "/opt/local/bin"];

    protected override string FileName => FindPlayer(Environment.GetEnvironmentVariable("PATH"), UsualFolders);

    /// <summary>The player's full path: PATH first, then the usual folders; just its name when it is in neither.</summary>
    internal static string FindPlayer(string? path, IEnumerable<string> usualFolders) =>
        (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Concat(usualFolders)
            .Select(folder => Path.Combine(folder, PlayerExecutable))
            .FirstOrDefault(File.Exists) ?? PlayerExecutable;

    protected override string MissingPlayerMessage =>
        "Could not start SoX 'play' for macOS audio output. Install SoX with 'brew install sox'.";

    protected override string BuildArguments(int sampleRateHz, string? deviceName) =>
        $"-q -c 1 -r {sampleRateHz} -b 16 -e signed-integer -L -t raw -";

    protected override void ConfigureEnvironment(ProcessStartInfo psi, string? deviceName)
    {
        if (!string.IsNullOrWhiteSpace(deviceName) && deviceName != "default") psi.Environment["AUDIODEV"] = deviceName;
    }
}

/// <summary>16-bit PCM ⇄ little-endian bytes.</summary>
public static class PcmBytes
{
    public static byte[] FromSamples(ReadOnlySpan<short> samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            bytes[2 * i] = (byte)samples[i];
            bytes[2 * i + 1] = (byte)(samples[i] >> 8);
        }
        return bytes;
    }
}
