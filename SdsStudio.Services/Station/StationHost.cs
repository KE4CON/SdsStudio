using System.Threading.Channels;

namespace SdsStudio.Services.Station;

/// <summary>
/// Runs several scanners at once for a headless station (Raspberry Pi) or any other host: one
/// <see cref="StationScanner"/> per configured radio, each with its own polling loop, reconnect
/// backoff, hit logger and status. Finished hits go to an in-memory recent list, the
/// <see cref="HitLogged"/> event, and every <see cref="IHitSink"/> — via a background pump, so a
/// slow or failing sink never delays polling. Nothing here throws back into callers' loops.
/// </summary>
public sealed class StationHost : IAsyncDisposable
{
    private readonly StationHostOptions _options;
    private readonly IReadOnlyList<IHitSink> _sinks;
    private readonly Dictionary<string, StationScanner> _byId;
    private readonly LinkedList<StationHit> _recent = new();
    private readonly object _recentLock = new();
    private readonly Channel<StationHit> _hitQueue = Channel.CreateUnbounded<StationHit>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _loops = new();
    private Task? _pump;
    private int _started, _stopped;
    private string? _lastBackgroundError;

    /// <param name="scanners">Validated scanner entries (ids must be unique).</param>
    /// <param name="sinks">Hit sinks that receive every scanner's hits (e.g. the SQLite activity store).</param>
    public StationHost(IEnumerable<ScannerConfig> scanners, StationHostOptions? options = null, IEnumerable<IHitSink>? sinks = null)
    {
        _options = options ?? new StationHostOptions();
        _sinks = sinks?.ToList() ?? [];
        var list = scanners.ToList();
        var problems = Validate(list);
        if (problems.Count > 0) throw new ArgumentException(string.Join(Environment.NewLine, problems), nameof(scanners));
        Scanners = list.Select(c => new StationScanner(c, _options, OnStateChanged, OnHitEnded)).ToList();
        _byId = Scanners.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>All problems with a scanner list (empty = OK). Hosts call this to refuse a bad config up front.</summary>
    public static IReadOnlyList<string> Validate(IReadOnlyCollection<ScannerConfig> scanners)
    {
        var problems = new List<string>();
        if (scanners.Count == 0) problems.Add("No scanners are configured.");
        foreach (var s in scanners) problems.AddRange(s.Validate());
        foreach (var dup in scanners.GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Key.Length > 0 && g.Count() > 1))
            problems.Add($"Scanner id '{dup.Key}' is used more than once.");
        return problems;
    }

    public IReadOnlyList<StationScanner> Scanners { get; }

    /// <summary>Raised (on a background thread) whenever any scanner's snapshot changes.</summary>
    public event Action<ScannerSnapshot>? StateChanged;
    /// <summary>Raised (on a background thread) for every finished hit, before sinks are written.</summary>
    public event Action<StationHit>? HitLogged;

    /// <summary>Most recent sink or event-handler failure, or null. (Per-scanner errors are in each snapshot.)</summary>
    public string? LastBackgroundError => _lastBackgroundError;

    public StationScanner? Find(string id) => _byId.GetValueOrDefault(id);

    public IReadOnlyList<ScannerSnapshot> Snapshots() => Scanners.Select(s => s.Snapshot).ToList();

    /// <summary>Newest first. Optionally only one scanner's.</summary>
    public IReadOnlyList<StationHit> RecentHits(int limit, string? scannerId = null)
    {
        lock (_recentLock)
            return _recent.Where(h => scannerId is null || h.ScannerId.Equals(scannerId, StringComparison.OrdinalIgnoreCase))
                .Take(Math.Max(0, limit)).ToList();
    }

    /// <summary>Starts every scanner's loop. Returns immediately; connection progress shows in snapshots.</summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1) return;
        _pump = Task.Run(PumpHitsAsync);
        foreach (var s in Scanners) _loops.Add(Task.Run(() => s.RunAsync(_stop.Token)));
    }

    public async Task<CommandResult> ExecuteAsync(string scannerId, StationCommand command, CancellationToken ct = default)
    {
        if (Find(scannerId) is not { } scanner)
            return new CommandResult(CommandOutcome.UnknownScanner, $"No scanner with id '{scannerId}'.");
        return await scanner.ExecuteAsync(command, ct);
    }

    /// <summary>Stops polling, closes every connection (ending any open hit) and flushes queued hits to sinks.</summary>
    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 1) return;
        _stop.Cancel();
        foreach (var s in Scanners)
        {
            if (s.Audio is null) continue;
            try { await s.Audio.DisposeAsync(); }
            catch (Exception ex) { _lastBackgroundError = $"Audio shutdown: {ex.Message}"; }
        }
        try { await Task.WhenAll(_loops); }
        catch (Exception ex) { _lastBackgroundError = $"Shutdown: {ex.Message}"; }
        _hitQueue.Writer.TryComplete();
        if (_pump is not null)
        {
            try { await _pump; }
            catch (Exception ex) { _lastBackgroundError = $"Shutdown: {ex.Message}"; }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _stop.Dispose();
    }

    // ---- internals --------------------------------------------------------------------------

    private void OnStateChanged(StationScanner scanner)
    {
        var handler = StateChanged;
        if (handler is null) return;
        var snapshot = scanner.Snapshot;
        foreach (var h in handler.GetInvocationList().Cast<Action<ScannerSnapshot>>())
        {
            try { h(snapshot); }
            catch (Exception ex) { _lastBackgroundError = $"StateChanged handler: {ex.Message}"; }
        }
    }

    private void OnHitEnded(StationScanner scanner, Hit hit)
    {
        var stationHit = new StationHit(scanner.Id, scanner.Config.DisplayName, hit);
        lock (_recentLock)
        {
            _recent.AddFirst(stationHit);
            while (_recent.Count > Math.Max(1, _options.RecentHitCapacity)) _recent.RemoveLast();
        }
        var handler = HitLogged;
        if (handler is not null)
            foreach (var h in handler.GetInvocationList().Cast<Action<StationHit>>())
            {
                try { h(stationHit); }
                catch (Exception ex) { _lastBackgroundError = $"HitLogged handler: {ex.Message}"; }
            }
        _hitQueue.Writer.TryWrite(stationHit);
    }

    /// <summary>
    /// Writes queued hits to the global sinks and the hit's own scanner's sinks, in order. Keeps
    /// draining after shutdown is requested so hits closed during shutdown still reach the sinks.
    /// </summary>
    private async Task PumpHitsAsync()
    {
        await foreach (var item in _hitQueue.Reader.ReadAllAsync(CancellationToken.None))
        {
            var own = Find(item.ScannerId)?.Sinks ?? [];
            foreach (var sink in _sinks.Concat(own))
            {
                using var timeout = new CancellationTokenSource(_options.SinkWriteTimeout);
                try { await Task.Run(() => sink.OnHitEnded(item.Hit), timeout.Token).WaitAsync(timeout.Token); }
                catch (Exception ex)
                {
                    var msg = $"{sink.GetType().Name}: {ex.Message}";
                    _lastBackgroundError = msg;
                    Find(item.ScannerId)?.RecordError($"Hit sink {msg}");
                }
            }
        }
    }
}
