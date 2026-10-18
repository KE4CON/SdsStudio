using System.Runtime.Versioning;

using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SdsStudio.Services.Audio;

/// <summary>
/// Windows output: NAudio <see cref="BufferedWaveProvider"/> fed by <see cref="Write"/>, played by
/// WASAPI shared mode. NAudio 3.x's WASAPI player adapts bit depth and channels but never the sample
/// rate, so the 8 kHz scanner audio is resampled (managed WDL resampler) to the default device's mix
/// rate. Over-full buffers discard the oldest audio (latency over backlog).
/// Unverified on Windows hardware (developed on Linux).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class NAudioStreamOutput : IAudioStreamOutput
{
    public static readonly TimeSpan BufferDuration = TimeSpan.FromSeconds(2);
    public const int LatencyMilliseconds = 100;

    private readonly object _lock = new();
    private WasapiPlayer? _player;
    private BufferedWaveProvider? _buffer;

    public void Start(int sampleRateHz, string? deviceName = null)
    {
        // deviceName routing (MMDevice by friendly name) is a future refinement; default endpoint for now.
        Stop();
        try
        {
            var buffer = new BufferedWaveProvider(new WaveFormat(sampleRateHz, 16, 1), BufferDuration)
            {
                DiscardOnBufferOverflow = true,
            };
            int mixRate;
            using (var enumerator = new MMDeviceEnumerator())
            using (var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
            using (var client = device.CreateAudioClient())
                mixRate = client.MixFormat.SampleRate;

            ISampleProvider samples = buffer.ToSampleProvider();
            if (mixRate != sampleRateHz) samples = new WdlResamplingSampleProvider(samples, mixRate);

            var player = new WasapiPlayerBuilder().WithSharedMode().WithLatency(LatencyMilliseconds).Build();
            player.Init(samples.ToWaveProvider());
            player.Play();
            lock (_lock) { _buffer = buffer; _player = player; }
        }
        catch (Exception ex)
        {
            Stop();
            throw new InvalidOperationException($"Could not open the Windows audio device: {ex.Message}", ex);
        }
    }

    public void Write(short[] pcmFrame)
    {
        BufferedWaveProvider? buffer;
        lock (_lock) buffer = _buffer;
        if (buffer is null || pcmFrame.Length == 0) return;
        buffer.AddSamples(PcmBytes.FromSamples(pcmFrame));
    }

    public void Stop()
    {
        WasapiPlayer? player;
        lock (_lock) { player = _player; _player = null; _buffer = null; }
        if (player is null) return;
        try { player.Stop(); } catch (Exception) { /* device already gone; disposing below */ }
        player.Dispose();
    }

    public void Dispose() => Stop();
}
