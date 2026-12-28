using System.Buffers.Binary;
using System.Collections.Concurrent;

using SdsStudio.Protocol;
using SdsStudio.Protocol.Audio;
using SdsStudio.Services;
using SdsStudio.Services.Audio;
using SdsStudio.Tests.Protocol;

namespace SdsStudio.Tests.Audio;

internal sealed class TempFolder : IDisposable
{
    public TempFolder() => Directory.CreateDirectory(Path);
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sds-audio-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(Path, true); } catch (IOException) { } }
}

internal sealed class FakeOutput : IAudioStreamOutput
{
    public ConcurrentQueue<short[]> Frames { get; } = new();
    public int? SampleRate { get; private set; }
    public string? Device { get; private set; }
    public bool Stopped { get; private set; }
    public Exception? StartFailure { get; init; }
    public void Start(int sampleRateHz, string? deviceName = null)
    {
        if (StartFailure is not null) throw StartFailure;
        SampleRate = sampleRateHz; Device = deviceName;
    }
    public void Write(short[] pcmFrame) => Frames.Enqueue(pcmFrame);
    public void Stop() => Stopped = true;
    public void Dispose() => Stop();
}

internal sealed class FakePcmSource : IPcmSource
{
    public event Action<short[], int>? PcmAvailable;
    public void Push(int count, short value, int rate = 8000) => PcmAvailable?.Invoke(Enumerable.Repeat(value, count).ToArray(), rate);
}

public class AudioDevicesTests
{
    [Fact]
    public void CreateStreamOutput_returns_the_platform_output()
    {
        using var output = AudioDevices.CreateStreamOutput();
        Assert.NotNull(output);
        if (OperatingSystem.IsWindows()) Assert.IsType<NAudioStreamOutput>(output);
        else if (OperatingSystem.IsMacOS()) Assert.IsType<MacStreamOutput>(output);
        else Assert.IsType<LinuxStreamOutput>(output);
    }

    [Fact]
    public void Write_before_start_is_a_silent_no_op()
    {
        using var linux = new LinuxStreamOutput();
        linux.Write(new short[] { 1, 2, 3 });
        linux.Stop();
        Assert.False(linux.IsRunning);
    }
}

public class WavTests
{
    [Fact]
    public void Header_and_samples_round_trip()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "t.wav");
        var samples = new short[] { 0, 1, -1, short.MaxValue, short.MinValue, 1234 };
        using (var w = new WavWriter(path, 8000))
        {
            w.Write(samples.AsSpan(0, 2));
            w.Write(samples.AsSpan(2));
            Assert.Equal(6, w.SamplesWritten);
        }

        var bytes = File.ReadAllBytes(path);
        Assert.Equal(44 + 12, bytes.Length);
        Assert.Equal("RIFF"u8.ToArray(), bytes[..4]);
        Assert.Equal(36 + 12, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4)));
        Assert.Equal("WAVEfmt "u8.ToArray(), bytes[8..16]);
        Assert.Equal(16, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(20)));    // PCM
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(22)));    // mono
        Assert.Equal(8000, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(24)));
        Assert.Equal(16000, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(28))); // byte rate
        Assert.Equal(2, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(32)));    // block align
        Assert.Equal(16, BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(34)));
        Assert.Equal("data"u8.ToArray(), bytes[36..40]);
        Assert.Equal(12, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(40)));

        var wav = WavReader.Read(path);
        Assert.Equal(8000, wav.SampleRate);
        Assert.Equal(1, wav.Channels);
        Assert.Equal(16, wav.BitsPerSample);
        Assert.Equal(samples, wav.Samples);
    }

    [Fact]
    public void Reader_rejects_non_wav()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "x.wav");
        File.WriteAllText(path, "not audio");
        Assert.Throws<InvalidDataException>(() => WavReader.Read(path));
    }
}

public class AudioDspTests
{
    [Fact]
    public void Resamples_8k_to_16k_float()
    {
        var f = AudioDsp.ResampleToFloat(new short[] { 0, 16384, 0, -16384 }, 8000, 16000);
        Assert.Equal(8, f.Length);
        Assert.Equal(0f, f[0]);
        Assert.Equal(0.25f, f[1], 4); // halfway between 0 and 0.5
        Assert.Equal(0.5f, f[2], 4);
        Assert.Equal(-0.5f, f[6], 4);
    }

    [Fact]
    public void Gain_clips_instead_of_wrapping() =>
        Assert.Equal(new short[] { 200, short.MaxValue, short.MinValue }, AudioDsp.ApplyGain(new short[] { 100, 30000, -30000 }, 2.0));
}

[Collection(SerialIoCollection.Name)]
public class HitRecorderTests
{
    private static readonly DateTime T0 = new(2026, 10, 18, 14, 22, 33);

    private static ScannerInfo Info(string mute = "Unmute", string channel = "DeQuincy Fire Department", string index = "290") =>
        ScannerInfo.Parse(Samples.Gsi(mute, channel, index));

    private static (HitLogger Logger, FakePcmSource Source, HitRecorder Recorder, ConcurrentQueue<HitRecording> Saved) Make(
        string folder, TimeSpan? preRoll = null, TimeSpan? postRoll = null, Func<DateTime>? clock = null)
    {
        var logger = new HitLogger();
        var source = new FakePcmSource();
        var recorder = new HitRecorder(logger, source, new HitRecorderOptions
        {
            RecordingsFolder = folder,
            PreRoll = preRoll ?? TimeSpan.FromMilliseconds(100),   // 800 samples
            PostRoll = postRoll ?? TimeSpan.FromMilliseconds(50),  // 400 samples
            PostRollGrace = TimeSpan.FromSeconds(30),
            MaxAge = null,
            MaxTotalBytes = 0,
            Clock = clock ?? (() => T0),
        });
        var saved = new ConcurrentQueue<HitRecording>();
        recorder.RecordingSaved += saved.Enqueue;
        return (logger, source, recorder, saved);
    }

    [Fact]
    public void Writes_one_wav_per_hit_with_pre_and_post_roll()
    {
        using var dir = new TempFolder();
        var (logger, source, recorder, saved) = Make(dir.Path);
        using (recorder)
        {
            source.Push(2000, 1);                             // idle audio; only the last 800 are pre-roll
            logger.Observe(Info(), T0);                       // hit starts
            Assert.True(recorder.IsRecording);
            source.Push(1600, 2);                             // the transmission
            logger.Observe(Info("Mute"), T0.AddSeconds(2));   // hit ends → post-roll
            Assert.Empty(saved);
            source.Push(1000, 3);                             // 400 of these are post-roll
            var rec = Assert.Single(saved);

            Assert.Equal(Path.Combine(dir.Path, "2026-10-18", "20261018-142233_DeQuincy_Fire_Department.wav"), rec.Path);
            Assert.Equal("DeQuincy Fire Department", rec.Hit.Channel);
            Assert.Equal(T0, rec.Start);
            var wav = WavReader.Read(rec.Path);
            Assert.Equal(800 + 1600 + 400, wav.Samples.Length);
            Assert.All(wav.Samples.Take(800), s => Assert.Equal(1, s));
            Assert.All(wav.Samples.Skip(800).Take(1600), s => Assert.Equal(2, s));
            Assert.All(wav.Samples.Skip(2400), s => Assert.Equal(3, s));
            Assert.Equal(new FileInfo(rec.Path).Length, rec.Bytes);
            Assert.Equal(TimeSpan.FromSeconds(2800 / 8000.0), rec.Duration);
            Assert.False(recorder.IsRecording);
        }
    }

    [Fact]
    public void Channel_change_splits_into_two_files()
    {
        using var dir = new TempFolder();
        var (logger, source, recorder, saved) = Make(dir.Path, preRoll: TimeSpan.Zero, postRoll: TimeSpan.Zero);
        using (recorder)
        {
            logger.Observe(Info(), T0);
            source.Push(800, 5);
            logger.Observe(Info(channel: "Engine 1", index: "291"), T0.AddSeconds(3)); // A ends, B starts
            source.Push(400, 6);
            logger.Observe(Info("Mute", "Engine 1", "291"), T0.AddSeconds(5));
            Assert.Equal(2, saved.Count);
            var paths = saved.Select(s => s.Path).ToList();
            Assert.EndsWith("20261018-142233_DeQuincy_Fire_Department.wav", paths[0]);
            Assert.EndsWith("20261018-142233_Engine_1.wav", paths[1]); // same second → still unique by channel
            Assert.Equal(800, WavReader.Read(paths[0]).Samples.Length);
            Assert.Equal(400, WavReader.Read(paths[1]).Samples.Length);
        }
    }

    [Fact]
    public void Kerchunk_dropped_by_HitLogger_is_deleted()
    {
        using var dir = new TempFolder();
        int calls = 0;
        var (logger, source, recorder, saved) = Make(dir.Path, postRoll: TimeSpan.Zero, clock: () => T0.AddSeconds(5 * calls++));
        using (recorder)
        {
            logger.Observe(Info(), T0);
            source.Push(100, 1);
            var kerchunk = recorder.CurrentPath!;
            logger.Observe(Info("Mute"), T0.AddMilliseconds(200)); // shorter than MinimumDuration: no HitEnded
            logger.Observe(Info(), T0.AddSeconds(5));              // next hit
            Assert.False(File.Exists(kerchunk));
            Assert.Empty(saved);
            Assert.True(recorder.IsRecording);
            Assert.EndsWith("20261018-142238_DeQuincy_Fire_Department.wav", recorder.CurrentPath);
            Assert.Single(Directory.GetFiles(dir.Path, "*.wav", SearchOption.AllDirectories));
        }
    }

    [Fact]
    public async Task Post_roll_times_out_when_audio_stops()
    {
        using var dir = new TempFolder();
        var logger = new HitLogger();
        var source = new FakePcmSource();
        using var recorder = new HitRecorder(logger, source, new HitRecorderOptions
        {
            RecordingsFolder = dir.Path, PreRoll = TimeSpan.Zero, PostRoll = TimeSpan.FromMilliseconds(100),
            PostRollGrace = TimeSpan.FromMilliseconds(100), MaxAge = null, MaxTotalBytes = 0, Clock = () => T0,
        });
        var saved = new ConcurrentQueue<HitRecording>();
        recorder.RecordingSaved += saved.Enqueue;
        logger.Observe(Info(), T0);
        source.Push(800, 1);
        logger.Observe(Info("Mute"), T0.AddSeconds(1));
        await Wait.UntilAsync(() => saved.Count == 1, "post-roll timer to close the file");
    }

    [Theory]
    [InlineData("Fire/Dispatch: Main?", "Fire_Dispatch_Main")]
    [InlineData("  Engine   1  ", "Engine_1")]
    [InlineData("CON", "_CON")]
    [InlineData("", "unknown")]
    [InlineData("...", "unknown")]
    [InlineData("Sheriff \"North\" <Tac>|2*", "Sheriff_North_Tac_2")]
    [InlineData("Bomberos Área 3", "Bomberos_Área_3")]
    public void Sanitizes_channel_names(string input, string expected) =>
        Assert.Equal(expected, HitRecorder.SanitizeFileName(input));

    [Fact]
    public void Long_names_are_capped() =>
        Assert.Equal(HitRecorder.MaxChannelNameLength, HitRecorder.SanitizeFileName(new string('x', 200)).Length);

    [Fact]
    public void Retention_deletes_old_then_oldest_over_cap_with_transcripts()
    {
        using var dir = new TempFolder();
        var day = Path.Combine(dir.Path, "2026-10-01");
        Directory.CreateDirectory(day);
        string Make(string name, int kb, DateTime when, bool txt = false)
        {
            var p = Path.Combine(day, name + ".wav");
            File.WriteAllBytes(p, new byte[kb * 1024]);
            File.SetLastWriteTimeUtc(p, when);
            if (txt) File.WriteAllText(Path.ChangeExtension(p, ".txt"), "hello");
            return p;
        }
        var now = DateTime.UtcNow;
        var ancient = Make("ancient", 1, now.AddDays(-40), txt: true);
        var old1 = Make("old1", 10, now.AddHours(-5));
        var old2 = Make("old2", 10, now.AddHours(-4));
        var newest = Make("newest", 10, now.AddHours(-1));

        using var recorder = new HitRecorder(new HitLogger(), new FakePcmSource(), new HitRecorderOptions
        {
            RecordingsFolder = dir.Path, MaxAge = TimeSpan.FromDays(30), MaxTotalBytes = 25 * 1024,
        });
        Assert.Equal(2, recorder.ApplyRetention(keep: newest));
        Assert.False(File.Exists(ancient));
        Assert.False(File.Exists(Path.ChangeExtension(ancient, ".txt")));
        Assert.False(File.Exists(old1));
        Assert.True(File.Exists(old2));
        Assert.True(File.Exists(newest));
    }

    [Fact]
    public void Unwritable_folder_reports_error_instead_of_throwing()
    {
        using var dir = new TempFolder();
        var blocker = Path.Combine(dir.Path, "file-not-folder");
        File.WriteAllText(blocker, "x");
        var logger = new HitLogger();
        using var recorder = new HitRecorder(logger, new FakePcmSource(), new HitRecorderOptions { RecordingsFolder = blocker, Clock = () => T0 });
        var errors = new List<string>();
        recorder.Error += errors.Add;
        logger.Observe(Info(), T0); // must not throw into the polling loop
        Assert.Single(errors);
        Assert.False(recorder.IsRecording);
    }
}

[Collection(SerialIoCollection.Name)]
public class TranscriptionTests
{
    private sealed class FakeTranscriber : ITranscriber
    {
        public bool IsEnabled => true;
        public Exception? Failure { get; init; }
        public Task<string> TranscribeAsync(short[] pcm, int sampleRateHz, CancellationToken ct = default) =>
            Failure is not null ? Task.FromException<string>(Failure) : Task.FromResult($"engine one respond {pcm.Length}@{sampleRateHz}");
    }

    [Fact]
    public async Task Queue_writes_a_txt_sidecar()
    {
        using var dir = new TempFolder();
        var wav = Path.Combine(dir.Path, "a.wav");
        WavWriter.WriteFile(wav, new short[160], 8000);
        await using var queue = new TranscriptionQueue(new FakeTranscriber());
        var results = new ConcurrentQueue<TranscriptResult>();
        queue.TranscriptReady += results.Enqueue;
        Assert.True(queue.Enqueue(wav));
        await Wait.UntilAsync(() => results.Count == 1, "transcript");
        var r = results.Single();
        Assert.Equal(Path.Combine(dir.Path, "a.txt"), r.TranscriptPath);
        Assert.Equal("engine one respond 160@8000", r.Text);
        Assert.Equal("engine one respond 160@8000", File.ReadAllText(r.TranscriptPath).Trim());
    }

    [Fact]
    public async Task Queue_reports_failures_and_keeps_going()
    {
        await using var queue = new TranscriptionQueue(new FakeTranscriber { Failure = new InvalidOperationException("boom") });
        var failures = new ConcurrentQueue<string>();
        queue.TranscriptionFailed += (_, msg) => failures.Enqueue(msg);
        queue.Enqueue("/nonexistent/one.wav");
        queue.Enqueue("/nonexistent/two.wav");
        await Wait.UntilAsync(() => failures.Count == 2, "two failure reports");
    }

    [Fact]
    public async Task Null_transcriber_queues_nothing()
    {
        await using var queue = new TranscriptionQueue(NullTranscriber.Instance);
        Assert.False(queue.Enqueue("x.wav"));
        Assert.Equal("", await NullTranscriber.Instance.TranscribeAsync(new short[10], 8000));
    }

    [Fact]
    public async Task Whisper_without_a_model_file_says_so_and_loads_nothing()
    {
        await using var whisper = new WhisperTranscriber(Path.Combine(Path.GetTempPath(), "no-such-model.bin"));
        var ex = await Assert.ThrowsAsync<FileNotFoundException>(() => whisper.TranscribeAsync(new short[8000], 8000));
        Assert.Contains("Whisper model file not found", ex.Message);
    }

    [Fact]
    public void Settings_pick_the_transcriber()
    {
        Assert.IsType<NullTranscriber>(new AudioSettings().CreateTranscriber());
        Assert.IsType<NullTranscriber>(new AudioSettings { TranscriptionEnabled = true }.CreateTranscriber());
        Assert.IsType<WhisperTranscriber>(new AudioSettings { TranscriptionEnabled = true, WhisperModelPath = "/m/ggml-base.en.bin" }.CreateTranscriber());
    }

    [Fact]
    public void Settings_defaults_follow_Uniden()
    {
        var s = new AudioSettings { ScannerHost = "192.168.1.50" };
        var o = s.ToStreamOptions();
        Assert.Equal(554, o.Port);
        Assert.Equal("/au:scanner.au", o.Path);
        Assert.Equal(RtpTransportMode.Udp, o.Transport);
        Assert.EndsWith(Path.Combine("SdsStudio", "Recordings"), s.EffectiveRecordingsFolder);
        Assert.Equal(2048L * 1024 * 1024, s.ToRecorderOptions().MaxTotalBytes);
        Assert.True(Path.IsPathFullyQualified(AudioSettings.DefaultRecordingsFolder), AudioSettings.DefaultRecordingsFolder);
    }

    // Regression: when GetFolderPath(LocalApplicationData) came back empty the default was the
    // relative path "SdsStudio/Recordings" — recordings landed wherever the process happened to run.
    [Fact]
    public void Default_recordings_folder_is_never_relative()
    {
        var tail = Path.Combine("SdsStudio", "Recordings");
        var appData = Path.Combine(Path.GetTempPath(), "roaming");

        var none = AudioSettings.ResolveDefaultRecordingsFolder(_ => "");
        Assert.True(Path.IsPathFullyQualified(none), none);
        Assert.EndsWith(tail, none);

        var fallback = AudioSettings.ResolveDefaultRecordingsFolder(f =>
            f == Environment.SpecialFolder.ApplicationData ? appData : f == Environment.SpecialFolder.LocalApplicationData ? "relative" : "");
        Assert.Equal(Path.Combine(appData, tail), fallback);
    }
}

[Collection(SerialIoCollection.Name)]
public class ScannerAudioPlayerTests
{
    private static ScannerAudioPlayerOptions Options(FakeScannerAudioServer server, TimeSpan? reconnect = null) => new()
    {
        Stream = server.Options(),
        InitialReconnectDelay = reconnect ?? TimeSpan.FromMilliseconds(100),
        MaxReconnectDelay = TimeSpan.FromMilliseconds(400),
    };

    [Fact]
    public async Task Plays_through_the_factory_output_with_volume_and_mute()
    {
        await using var server = new FakeScannerAudioServer
        {
            Packets = FakeScannerAudioServer.MakePackets(60), PacketInterval = TimeSpan.FromMilliseconds(5),
        };
        var output = new FakeOutput();
        await using var player = new ScannerAudioPlayer(Options(server), () => output) { Volume = 2.0 };
        var raw = new ConcurrentQueue<short[]>();
        player.PcmAvailable += (pcm, _) => raw.Enqueue(pcm);
        var states = new ConcurrentQueue<AudioPlayerState>();
        player.StatusChanged += s => states.Enqueue(s.State);

        player.Start();
        await Wait.UntilAsync(() => output.Frames.Count >= 5, "frames at the speaker");
        Assert.Equal(8000, output.SampleRate);
        Assert.Equal(AudioPlayerState.Playing, player.Status.State);
        short decoded = G711.MuLawToLinear(G711.LinearToMuLaw(1000));
        Assert.Equal(decoded, raw.First()[0]);                 // recorder gets raw audio
        Assert.Equal((short)(decoded * 2), output.Frames.First()[0]); // speaker gets volume

        player.IsMuted = true;
        await Wait.UntilAsync(() => raw.Count >= 60, "all frames received");
        Assert.True(output.Frames.Count < 60, "muted frames must not reach the speaker");

        await player.StopAsync();
        Assert.True(output.Stopped);
        Assert.Equal(AudioPlayerState.Stopped, player.Status.State);
        Assert.Equal(1, server.Count("TEARDOWN"));
        Assert.Contains(AudioPlayerState.Connecting, states);
    }

    [Fact]
    public async Task Reconnects_with_backoff_after_the_connection_drops()
    {
        await using var server = new FakeScannerAudioServer { Packets = FakeScannerAudioServer.MakePackets(3), CloseAfterPackets = true };
        await using var player = new ScannerAudioPlayer(Options(server), () => new FakeOutput());
        var states = new ConcurrentQueue<AudioPlayerStatus>();
        player.StatusChanged += states.Enqueue;
        player.Start();
        await Wait.UntilAsync(() => server.Count("PLAY") >= 3, "three PLAY sessions (two reconnects)");
        Assert.Contains(states, s => s.State == AudioPlayerState.Reconnecting && s.LastError is not null);
        await player.StopAsync();
        Assert.Equal(AudioPlayerState.Stopped, player.Status.State);
    }

    [Fact]
    public async Task Unreachable_scanner_never_throws_and_reports_status()
    {
        int port;
        await using (var s = new FakeScannerAudioServer()) port = s.Port;
        var options = new ScannerAudioPlayerOptions
        {
            Stream = new RtspAudioStreamOptions { Host = "127.0.0.1", Port = port, RequestTimeout = TimeSpan.FromSeconds(5) },
            InitialReconnectDelay = TimeSpan.FromMilliseconds(50),
        };
        await using var player = new ScannerAudioPlayer(options, () => new FakeOutput());
        player.Start();
        await Wait.UntilAsync(() => player.Status is { State: AudioPlayerState.Reconnecting, LastError: not null }, "a reconnect status with an error");
        await player.StopAsync();
        Assert.Equal(AudioPlayerState.Stopped, player.Status.State);
    }

    [Fact]
    public void Mac_player_is_found_when_the_app_is_opened_from_Finder()
    {
        // Found on Jim's Mac, 2026-12-27: Finder's PATH has no Homebrew folder, so SoX was "missing".
        var root = Directory.CreateTempSubdirectory("sdsplay_").FullName;
        try
        {
            var onPath = Directory.CreateDirectory(Path.Combine(root, "path")).FullName;
            var usual = Directory.CreateDirectory(Path.Combine(root, "homebrew")).FullName;
            Assert.Equal("play", MacStreamOutput.FindPlayer(onPath, [usual]));      // nowhere: the plain "install SoX" message follows
            File.WriteAllText(Path.Combine(usual, "play"), "");
            Assert.Equal(Path.Combine(usual, "play"), MacStreamOutput.FindPlayer(onPath, [usual]));
            Assert.Equal(Path.Combine(usual, "play"), MacStreamOutput.FindPlayer(null, [usual]));
            File.WriteAllText(Path.Combine(onPath, "play"), "");
            Assert.Equal(Path.Combine(onPath, "play"), MacStreamOutput.FindPlayer(onPath, [usual]));   // PATH wins
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Missing_audio_player_keeps_streaming_for_recording()
    {
        await using var server = new FakeScannerAudioServer { Packets = FakeScannerAudioServer.MakePackets(5) };
        var output = new FakeOutput { StartFailure = new InvalidOperationException("Install SoX with 'brew install sox'.") };
        await using var player = new ScannerAudioPlayer(Options(server), () => output);
        int pcm = 0;
        player.PcmAvailable += (_, _) => Interlocked.Increment(ref pcm);
        player.Start();
        await Wait.UntilAsync(() => Volatile.Read(ref pcm) >= 5, "PCM still delivered without a speaker");
        Assert.Equal(AudioPlayerState.Playing, player.Status.State);
        Assert.Contains("brew install sox", player.Status.OutputError);
    }

    [Fact]
    public async Task Feeds_a_HitRecorder_end_to_end()
    {
        using var dir = new TempFolder();
        await using var server = new FakeScannerAudioServer
        {
            Packets = FakeScannerAudioServer.MakePackets(50), PacketInterval = TimeSpan.FromMilliseconds(5),
        };
        await using var player = new ScannerAudioPlayer(Options(server), () => new FakeOutput());
        var logger = new HitLogger();
        using var recorder = new HitRecorder(logger, player, new HitRecorderOptions
        {
            RecordingsFolder = dir.Path, PreRoll = TimeSpan.Zero, PostRoll = TimeSpan.Zero, MaxAge = null, MaxTotalBytes = 0,
        });
        var saved = new ConcurrentQueue<HitRecording>();
        recorder.RecordingSaved += saved.Enqueue;
        int frames = 0;
        player.PcmAvailable += (_, _) => Interlocked.Increment(ref frames);

        var t0 = DateTime.Now;
        logger.Observe(ScannerInfo.Parse(Samples.Gsi()), t0);
        player.Start();
        await Wait.UntilAsync(() => Volatile.Read(ref frames) >= 10, "audio flowing into the recorder");
        logger.Observe(ScannerInfo.Parse(Samples.Gsi("Mute")), t0.AddSeconds(2));
        var rec = Assert.Single(saved);
        Assert.True(WavReader.Read(rec.Path).Samples.Length >= 10 * 320);
    }
}
