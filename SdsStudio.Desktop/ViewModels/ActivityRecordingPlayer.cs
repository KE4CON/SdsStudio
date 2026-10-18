using System.Diagnostics;
using SdsStudio.Services.Audio;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// Plays one recorded hit (a 16-bit PCM WAV file written by HitRecorder) through the platform audio
/// output. Uses the same path as live audio — <see cref="AudioDevices.CreateStreamOutput"/> plus
/// <see cref="WavReader"/> — so no extra audio package is involved. Frames are written in real time
/// (a little ahead) because the Windows output only buffers two seconds.
/// </summary>
public sealed class ActivityRecordingPlayer : IDisposable
{
    /// <summary>Size of each frame written to the output.</summary>
    public static readonly TimeSpan FrameLength = TimeSpan.FromMilliseconds(100);
    /// <summary>How far ahead of real time frames are written (well under the 2 s Windows buffer).</summary>
    public static readonly TimeSpan Lead = TimeSpan.FromMilliseconds(600);
    /// <summary>Extra wait after the last frame so the tail of the audio is heard before the output stops.</summary>
    public static readonly TimeSpan Tail = TimeSpan.FromMilliseconds(400);

    private readonly Func<IAudioStreamOutput> _outputFactory;
    private CancellationTokenSource? _cts;

    public ActivityRecordingPlayer(Func<IAudioStreamOutput>? outputFactory = null) =>
        _outputFactory = outputFactory ?? AudioDevices.CreateStreamOutput;

    public bool IsPlaying => _cts is not null;

    /// <summary>Plays the file to the end (or until <see cref="Stop"/>). Throws for a missing/unreadable file or player.</summary>
    public async Task PlayAsync(string path, string? deviceName)
    {
        Stop();
        var wav = WavReader.Read(path);
        var mono = ToMono(wav.Samples, Math.Max(1, wav.Channels));
        var cts = new CancellationTokenSource();
        _cts = cts;
        try
        {
            await Task.Run(async () =>
            {
                using var output = _outputFactory();
                output.Start(wav.SampleRate, string.IsNullOrWhiteSpace(deviceName) ? null : deviceName);
                var frame = Math.Max(1, (int)(wav.SampleRate * FrameLength.TotalSeconds));
                var clock = Stopwatch.StartNew();
                for (var pos = 0; pos < mono.Length && !cts.IsCancellationRequested; pos += frame)
                {
                    var at = TimeSpan.FromSeconds((double)pos / wav.SampleRate);
                    var wait = at - Lead - clock.Elapsed;
                    if (wait > TimeSpan.Zero) await Task.Delay(wait, cts.Token);
                    output.Write(mono.AsSpan(pos, Math.Min(frame, mono.Length - pos)).ToArray());
                }
                var end = TimeSpan.FromSeconds((double)mono.Length / wav.SampleRate) + Tail - clock.Elapsed;
                if (end > TimeSpan.Zero) await Task.Delay(end, cts.Token);
                output.Stop();
            }, cts.Token);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { /* stopped by the user */ }
        finally
        {
            if (ReferenceEquals(_cts, cts)) _cts = null;
            cts.Dispose();
        }
    }

    public void Stop()
    {
        var cts = _cts;
        _cts = null;
        try { cts?.Cancel(); } catch (ObjectDisposedException) { /* already finished */ }
    }

    /// <summary>Averages interleaved channels into one (recordings are mono; this keeps other WAVs playable).</summary>
    public static short[] ToMono(short[] samples, int channels)
    {
        if (channels <= 1) return samples;
        var mono = new short[samples.Length / channels];
        for (var i = 0; i < mono.Length; i++)
        {
            var sum = 0;
            for (var c = 0; c < channels; c++) sum += samples[i * channels + c];
            mono[i] = (short)(sum / channels);
        }
        return mono;
    }

    public void Dispose() => Stop();
}
