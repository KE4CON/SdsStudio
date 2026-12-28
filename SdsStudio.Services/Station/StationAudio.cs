using System.Threading.Channels;

using SdsStudio.Protocol.Audio;
using SdsStudio.Services.Audio;

namespace SdsStudio.Services.Station;

/// <summary>A piece of live audio for a listener: G.711 μ-law, mono. Empty = "the status changed, look again".</summary>
public sealed record StationAudioChunk(byte[] MuLaw, int SampleRate);

/// <summary>
/// Shares ONE scanner's network audio with any number of listeners. The SDS200 reportedly serves only one
/// audio listener at a time (community reports — CLAUDE.md "Unverified on hardware"), so the station holds
/// that single connection and copies the audio to everyone who asked for it.
/// <para>
/// The connection is opened when the first listener arrives and closed shortly after the last one leaves
/// (<see cref="StationHostOptions.AudioLinger"/>), so an unused station never takes the scanner's audio away from
/// another program. The linger also avoids the rapid reconnects that reportedly lock up the scanner's audio
/// server. Each listener has its own short queue: a slow phone loses its own oldest audio and can never delay
/// the scanner or the other listeners. Nothing here throws into the audio or polling threads.
/// </para>
/// </summary>
public sealed class StationAudio : IAsyncDisposable
{
    /// <summary>Audio kept for a slow listener before its oldest is dropped (community: ~40 ms per frame, so ~2 s).</summary>
    public const int QueueChunksPerListener = 50;

    private readonly ScannerAudioPlayer _player;
    private readonly TimeSpan _linger;
    private readonly int _maxListeners;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _gate = new(1, 1);   // one start/stop decision at a time
    private readonly List<StationAudioListener> _listeners = new();
    private readonly CancellationTokenSource _disposing = new();
    private CancellationTokenSource? _lingerTimer;
    private bool _disposed;

    internal StationAudio(ScannerAudioPlayerOptions options, TimeSpan linger, int maxListeners)
    {
        _player = new ScannerAudioPlayer(options);
        _linger = linger;
        _maxListeners = maxListeners;
        _player.PcmAvailable += OnPcm;
        _player.StatusChanged += _ => Broadcast(new StationAudioChunk([], G711.SampleRate));
    }

    public AudioPlayerStatus Status => _player.Status;
    public int ListenerCount { get { lock (_lock) return _listeners.Count; } }

    /// <summary>
    /// Joins the audio; dispose the result to leave. Null when the station is stopping or already has its
    /// maximum number of listeners.
    /// </summary>
    public StationAudioListener? TryListen()
    {
        StationAudioListener listener;
        lock (_lock)
        {
            if (_disposed || _listeners.Count >= _maxListeners) return null;
            _lingerTimer?.Cancel();
            _lingerTimer = null;
            listener = new StationAudioListener(this);
            _listeners.Add(listener);
        }
        _ = SyncAsync();
        return listener;
    }

    internal void Leave(StationAudioListener listener)
    {
        CancellationToken ct;
        lock (_lock)
        {
            if (!_listeners.Remove(listener) || _listeners.Count > 0 || _disposed) return;
            _lingerTimer = new CancellationTokenSource();
            ct = _lingerTimer.Token;
        }
        _ = StopAfterLingerAsync(ct);
    }

    private async Task StopAfterLingerAsync(CancellationToken ct)
    {
        try { await Task.Delay(_linger, ct).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        await SyncAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Makes the player match "is anyone listening?". The question is asked inside the gate, so a listener
    /// arriving while the player is still stopping is served as soon as the stop has finished.
    /// </summary>
    private async Task SyncAsync()
    {
        try { await _gate.WaitAsync(_disposing.Token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { return; }
        try
        {
            bool wanted;
            lock (_lock) wanted = _listeners.Count > 0 && !_disposed;
            if (wanted) _player.Start();                              // no-op when already running
            else await _player.StopAsync().ConfigureAwait(false);     // sends TEARDOWN; never throws
        }
        finally { _gate.Release(); }
    }

    private void OnPcm(short[] samples, int sampleRate)
    {
        // Back to μ-law for the network: 8 kB/s per listener, and lossless, because the scanner sent μ-law.
        var encoded = new byte[samples.Length];
        for (var i = 0; i < samples.Length; i++) encoded[i] = G711.LinearToMuLaw(samples[i]);
        Broadcast(new StationAudioChunk(encoded, sampleRate));
    }

    private void Broadcast(StationAudioChunk chunk)
    {
        lock (_lock)
            foreach (var l in _listeners) l.Offer(chunk);
    }

    public async ValueTask DisposeAsync()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _lingerTimer?.Cancel();
            foreach (var l in _listeners) l.Complete();
            _listeners.Clear();
        }
        _disposing.Cancel();
        await _gate.WaitAsync().ConfigureAwait(false);   // let a start/stop in progress finish
        try { await _player.DisposeAsync().ConfigureAwait(false); }
        finally { _gate.Release(); }
    }
}

/// <summary>One listener's place in a <see cref="StationAudio"/>. Dispose to leave.</summary>
public sealed class StationAudioListener : IDisposable
{
    private readonly StationAudio _owner;
    private readonly Channel<StationAudioChunk> _queue = Channel.CreateBounded<StationAudioChunk>(
        new BoundedChannelOptions(StationAudio.QueueChunksPerListener) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    internal StationAudioListener(StationAudio owner) => _owner = owner;

    /// <summary>Audio in order; completes when the station stops.</summary>
    public ChannelReader<StationAudioChunk> Reader => _queue.Reader;

    internal void Offer(StationAudioChunk chunk) => _queue.Writer.TryWrite(chunk);
    internal void Complete() => _queue.Writer.TryComplete();

    public void Dispose()
    {
        _owner.Leave(this);
        Complete();
    }
}
