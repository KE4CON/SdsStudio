using System.Threading.Channels;

using SdsStudio.Protocol.Audio;

namespace SdsStudio.Services.Audio;

/// <summary>Anything that produces live 16-bit mono PCM (the scanner player, or a fake in tests).</summary>
public interface IPcmSource
{
    /// <summary>(samples, sample rate). Raised on a background thread.</summary>
    event Action<short[], int>? PcmAvailable;
}

public enum AudioPlayerState { Stopped, Connecting, Playing, Reconnecting }

/// <summary>A status snapshot for the UI/status bar.</summary>
public sealed record AudioPlayerStatus(AudioPlayerState State, string Message, string? LastError, string? OutputError);

public sealed class ScannerAudioPlayerOptions
{
    /// <summary>The scanner to connect to directly. Give this or <see cref="StreamFactory"/>.</summary>
    public RtspAudioStreamOptions? Stream { get; init; }
    /// <summary>Makes a fresh connection for every attempt when the sound doesn't come straight from the scanner.</summary>
    public Func<IScannerAudioStream>? StreamFactory { get; init; }
    /// <summary>Output device (see <see cref="IAudioStreamOutput.Start"/>); null = default.</summary>
    public string? OutputDevice { get; init; }
    /// <summary>False = receive/record only (e.g. a headless Pi with no speaker).</summary>
    public bool EnableOutput { get; init; } = true;
    public TimeSpan InitialReconnectDelay { get; init; } = TimeSpan.FromSeconds(2);
    public TimeSpan MaxReconnectDelay { get; init; } = TimeSpan.FromSeconds(60);
    /// <summary>Frames buffered for the speaker before the oldest are dropped (~40 ms each).</summary>
    public int OutputQueueFrames { get; init; } = 50;
}

/// <summary>
/// SDS200 network audio → speaker. Owns the RTSP stream, reconnects with exponential backoff, and
/// hands raw PCM to subscribers (<see cref="PcmAvailable"/>, e.g. <see cref="HitRecorder"/>) before
/// volume/mute are applied. NEVER throws to its caller: every failure is caught and reported via
/// <see cref="StatusChanged"/>. Speaker output runs on its own queue so a slow or blocked player
/// process can never stall network receive or recording.
/// </summary>
public sealed class ScannerAudioPlayer : IPcmSource, IAsyncDisposable
{
    public const double MaxVolume = 2.0;

    private readonly ScannerAudioPlayerOptions _options;
    private readonly Func<IAudioStreamOutput> _outputFactory;
    private readonly Func<IScannerAudioStream> _streamFactory;
    private readonly object _lock = new();
    private CancellationTokenSource? _cts;
    private Task? _run;
    private Task? _outputTask;
    private Channel<short[]>? _outputQueue;
    private IAudioStreamOutput? _output;
    private IScannerAudioStream? _stream;
    private double _volume = 1.0;
    private volatile bool _muted;
    private AudioPlayerStatus _status = new(AudioPlayerState.Stopped, "Stopped", null, null);

    /// <param name="outputFactory">Defaults to <see cref="AudioDevices.CreateStreamOutput"/> — the only
    /// production construction path. Tests pass a fake.</param>
    public ScannerAudioPlayer(ScannerAudioPlayerOptions options, Func<IAudioStreamOutput>? outputFactory = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _streamFactory = options.StreamFactory
            ?? (options.Stream is { } direct ? () => new RtspAudioStream(direct)
                : throw new ArgumentException("Give a scanner address (Stream) or a StreamFactory.", nameof(options)));
        _outputFactory = outputFactory ?? AudioDevices.CreateStreamOutput;
    }

    public event Action<short[], int>? PcmAvailable;
    public event Action<AudioPlayerStatus>? StatusChanged;

    public AudioPlayerStatus Status { get { lock (_lock) return _status; } }
    public bool IsRunning { get { lock (_lock) return _run is { IsCompleted: false }; } }
    public RtpStatistics? Statistics { get { lock (_lock) return _stream?.Statistics; } }

    /// <summary>0.0 – <see cref="MaxVolume"/>; applies to the speaker only (recordings stay raw).</summary>
    public double Volume
    {
        get => Volatile.Read(ref _volume);
        set => Volatile.Write(ref _volume, Math.Clamp(double.IsNaN(value) ? 1.0 : value, 0.0, MaxVolume));
    }

    public bool IsMuted { get => _muted; set => _muted = value; }

    /// <summary>Starts streaming in the background (no-op if already running). Never throws.</summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_run is { IsCompleted: false }) return;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            _run = Task.Run(() => RunAsync(ct));
        }
    }

    /// <summary>Stops streaming (sends TEARDOWN) and closes the speaker. Never throws.</summary>
    public async Task StopAsync()
    {
        Task? run;
        lock (_lock) { run = _run; _cts?.Cancel(); }
        if (run is not null)
        {
            try { await run.ConfigureAwait(false); }
            catch (Exception ex) { SetStatus(AudioPlayerState.Stopped, "Stopped", ex.Message); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _cts?.Dispose();
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var delay = _options.InitialReconnectDelay;
        bool everConnected = false;
        string? lastError = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var stream = _streamFactory();
                SetStatus(everConnected || lastError is not null ? AudioPlayerState.Reconnecting : AudioPlayerState.Connecting,
                    $"Connecting to {stream.Url}", lastError);
                stream.FrameReceived += OnFrame;
                lock (_lock) _stream = stream;
                try
                {
                    await stream.StartAsync(ct).ConfigureAwait(false);
                    everConnected = true;
                    delay = _options.InitialReconnectDelay;
                    EnsureOutput(stream.SampleRate);
                    SetStatus(AudioPlayerState.Playing, $"Playing {stream.Url} ({stream.FormatDescription})", null);
                    await stream.Completion.WaitAsync(ct).ConfigureAwait(false);
                    lastError = "The audio stream ended.";
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    lastError = ex.Message;
                }
                finally
                {
                    stream.FrameReceived -= OnFrame;
                    try { await stream.StopAsync(CancellationToken.None).ConfigureAwait(false); }
                    catch (Exception ex) { lastError ??= ex.Message; }
                    await stream.DisposeAsync().ConfigureAwait(false);
                    lock (_lock) if (ReferenceEquals(_stream, stream)) _stream = null;
                }

                if (ct.IsCancellationRequested) break;
                SetStatus(AudioPlayerState.Reconnecting, $"Audio lost; retrying in {delay.TotalSeconds:0} s", lastError);
                try { await Task.Delay(delay, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, _options.MaxReconnectDelay.Ticks));
            }
        }
        catch (Exception ex)
        {
            lastError = ex.Message; // defensive: nothing above should escape, but never fault the task
        }
        finally
        {
            await CloseOutputAsync().ConfigureAwait(false);
            SetStatus(AudioPlayerState.Stopped, "Stopped", ct.IsCancellationRequested ? null : lastError);
        }
    }

    private void OnFrame(AudioFrame frame)
    {
        try { PcmAvailable?.Invoke(frame.Samples, frame.SampleRate); }
        catch (Exception ex) { SetStatus(Status.State, Status.Message, $"Audio subscriber error: {ex.Message}"); }

        var queue = _outputQueue;
        if (queue is null || _muted) return;
        var volume = Volume;
        var samples = Math.Abs(volume - 1.0) < 0.001 ? frame.Samples : AudioDsp.ApplyGain(frame.Samples, volume);
        queue.Writer.TryWrite(samples);
    }

    private void EnsureOutput(int sampleRate)
    {
        if (!_options.EnableOutput || _outputQueue is not null) return;
        IAudioStreamOutput? output = null;
        try
        {
            output = _outputFactory();
            output.Start(sampleRate, string.IsNullOrWhiteSpace(_options.OutputDevice) ? null : _options.OutputDevice);
        }
        catch (Exception ex)
        {
            output?.Dispose();
            // Keep streaming (recording still works) but tell the user why there is no sound.
            lock (_lock) _status = _status with { OutputError = ex.Message };
            return;
        }
        var queue = Channel.CreateBounded<short[]>(new BoundedChannelOptions(Math.Max(1, _options.OutputQueueFrames))
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
        _output = output;
        _outputQueue = queue;
        _outputTask = Task.Run(async () =>
        {
            await foreach (var pcm in queue.Reader.ReadAllAsync().ConfigureAwait(false)) output.Write(pcm);
        });
    }

    private async Task CloseOutputAsync()
    {
        var queue = _outputQueue;
        _outputQueue = null;
        queue?.Writer.TryComplete();
        var output = _output;
        _output = null;
        output?.Stop(); // unblocks a writer stuck on a full pipe
        if (_outputTask is not null)
        {
            try { await _outputTask.ConfigureAwait(false); } catch (Exception) { /* output already stopped */ }
            _outputTask = null;
        }
        output?.Dispose();
    }

    private void SetStatus(AudioPlayerState state, string message, string? error)
    {
        AudioPlayerStatus status;
        lock (_lock)
        {
            status = new AudioPlayerStatus(state, message, error, state == AudioPlayerState.Stopped ? null : _status.OutputError);
            _status = status;
        }
        try { StatusChanged?.Invoke(status); }
        catch (Exception) { /* a UI handler's bug must not stop audio */ }
    }
}
