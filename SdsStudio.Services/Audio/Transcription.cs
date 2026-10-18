using System.Text;
using System.Threading.Channels;

using Whisper.net;

namespace SdsStudio.Services.Audio;

/// <summary>Turns a recorded clip into text. Implementations may be slow; callers run them off-thread.</summary>
public interface ITranscriber
{
    /// <summary>False when transcription is switched off or not configured.</summary>
    bool IsEnabled { get; }

    Task<string> TranscribeAsync(short[] pcm, int sampleRateHz, CancellationToken ct = default);
}

/// <summary>Transcription switched off.</summary>
public sealed class NullTranscriber : ITranscriber
{
    public static readonly NullTranscriber Instance = new();
    public bool IsEnabled => false;
    public Task<string> TranscribeAsync(short[] pcm, int sampleRateHz, CancellationToken ct = default) => Task.FromResult("");
}

/// <summary>
/// Local, offline speech-to-text with Whisper.net (whisper.cpp). The user supplies a ggml model file
/// (for example <c>ggml-base.en.bin</c>); this class never downloads anything. The model loads
/// lazily on first use and is reused; calls are serialized (one recognizer).
/// </summary>
public sealed class WhisperTranscriber : ITranscriber, IAsyncDisposable
{
    public const int WhisperSampleRate = 16000;
    public const string DefaultLanguage = "en";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private WhisperFactory? _factory;
    private WhisperProcessor? _processor;

    public WhisperTranscriber(string modelPath, string language = DefaultLanguage, int threads = 0)
    {
        ModelPath = modelPath ?? "";
        Language = string.IsNullOrWhiteSpace(language) ? DefaultLanguage : language;
        Threads = threads;
    }

    public string ModelPath { get; }
    public string Language { get; }
    /// <summary>0 = Whisper's default.</summary>
    public int Threads { get; }
    public bool IsEnabled => true;

    public async Task<string> TranscribeAsync(short[] pcm, int sampleRateHz, CancellationToken ct = default)
    {
        if (!File.Exists(ModelPath))
            throw new FileNotFoundException(
                $"Whisper model file not found: '{ModelPath}'. Download a ggml model (for example ggml-base.en.bin) and choose it in Settings.",
                ModelPath);
        if (pcm.Length == 0) return "";
        var samples = AudioDsp.ResampleToFloat(pcm, sampleRateHz, WhisperSampleRate);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _processor ??= CreateProcessor();
            var text = new StringBuilder();
            await foreach (var segment in _processor.ProcessAsync(samples, ct).ConfigureAwait(false))
                text.Append(segment.Text);
            return text.ToString().Trim();
        }
        finally
        {
            _gate.Release();
        }
    }

    private WhisperProcessor CreateProcessor()
    {
        _factory = WhisperFactory.FromPath(ModelPath);
        var builder = _factory.CreateBuilder().WithLanguage(Language);
        if (Threads > 0) builder = builder.WithThreads(Threads);
        return builder.Build();
    }

    public async ValueTask DisposeAsync()
    {
        if (_processor is not null) await _processor.DisposeAsync().ConfigureAwait(false);
        _factory?.Dispose();
    }
}

/// <summary>A finished transcript, saved beside its recording.</summary>
public sealed record TranscriptResult(string RecordingPath, string TranscriptPath, string Text);

/// <summary>
/// Background transcription queue: recordings are enqueued without blocking (bounded; when full
/// the OLDEST waiting job is dropped so recording never waits on a slow CPU), transcribed one at a
/// time, and written as a UTF-8 <c>.txt</c> sidecar next to the <c>.wav</c>. Never throws to callers.
/// </summary>
public sealed class TranscriptionQueue : IAsyncDisposable
{
    public const int DefaultCapacity = 32;
    public const string TranscriptExtension = ".txt";

    private readonly ITranscriber _transcriber;
    private readonly Channel<string> _queue;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _worker;
    private long _dropped;

    public TranscriptionQueue(ITranscriber transcriber, int capacity = DefaultCapacity)
    {
        _transcriber = transcriber ?? throw new ArgumentNullException(nameof(transcriber));
        _queue = Channel.CreateBounded<string>(new BoundedChannelOptions(Math.Max(1, capacity))
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        }, _ => Interlocked.Increment(ref _dropped));
        _worker = Task.Run(() => WorkAsync(_cts.Token));
    }

    public event Action<TranscriptResult>? TranscriptReady;
    /// <summary>(recording path, error message)</summary>
    public event Action<string, string>? TranscriptionFailed;

    public long Dropped => Interlocked.Read(ref _dropped);

    /// <summary>Queues a WAV recording; returns false if transcription is off or the queue is closed.</summary>
    public bool Enqueue(string wavPath) => _transcriber.IsEnabled && _queue.Writer.TryWrite(wavPath);

    public static string TranscriptPathFor(string wavPath) => Path.ChangeExtension(wavPath, TranscriptExtension);

    private async Task WorkAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var path in _queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                try
                {
                    var wav = WavReader.Read(path);
                    var text = await _transcriber.TranscribeAsync(wav.Samples, wav.SampleRate, ct).ConfigureAwait(false);
                    var txt = TranscriptPathFor(path);
                    await File.WriteAllTextAsync(txt, text + Environment.NewLine, Encoding.UTF8, ct).ConfigureAwait(false);
                    Raise(() => TranscriptReady?.Invoke(new TranscriptResult(path, txt, text)));
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    Raise(() => TranscriptionFailed?.Invoke(path, ex.Message));
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private static void Raise(Action a)
    {
        try { a(); }
        catch (Exception) { /* subscriber bug: must not stop the worker */ }
    }

    /// <summary>Stops accepting work and waits for the current job (pending jobs are abandoned).</summary>
    public async ValueTask DisposeAsync()
    {
        _queue.Writer.TryComplete();
        _cts.Cancel();
        try { await _worker.ConfigureAwait(false); } catch (OperationCanceledException) { }
        _cts.Dispose();
    }
}
