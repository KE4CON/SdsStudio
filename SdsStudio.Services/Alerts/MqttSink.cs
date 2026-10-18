using System.Threading.Channels;

using MQTTnet;
using MQTTnet.Protocol;

using SdsStudio.Protocol;

namespace SdsStudio.Services.Alerts;

/// <summary>The few broker operations <see cref="MqttSink"/> needs, so tests can use a fake.</summary>
public interface IMqttPublisher : IAsyncDisposable
{
    bool IsConnected { get; }
    /// <summary>Connects with a last-will of <paramref name="will"/> (published by the broker if we drop off).</summary>
    Task ConnectAsync(MqttMessage will, CancellationToken ct);
    Task PublishAsync(MqttMessage message, CancellationToken ct);
    Task DisconnectAsync(CancellationToken ct);
}

/// <summary><see cref="IMqttPublisher"/> on MQTTnet 5 (MqttClientFactory / MqttClientOptionsBuilder).</summary>
public sealed class MqttNetPublisher : IMqttPublisher
{
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    private readonly MqttOptions _options;
    private readonly IMqttClient _client;

    public MqttNetPublisher(MqttOptions options)
    {
        _options = options;
        _client = new MqttClientFactory().CreateMqttClient();
    }

    public bool IsConnected => _client.IsConnected;

    public async Task ConnectAsync(MqttMessage will, CancellationToken ct)
    {
        var b = new MqttClientOptionsBuilder()
            .WithTcpServer(_options.Host, _options.Port)
            .WithClientId(string.IsNullOrWhiteSpace(_options.ClientId) ? $"sdsstudio-{MqttPayloads.SafeId(_options.ScannerId)}" : _options.ClientId)
            .WithCleanSession()
            .WithTimeout(ConnectTimeout)
            .WithWillTopic(will.Topic)
            .WithWillPayload(will.Payload)
            .WithWillRetain(will.Retain)
            .WithWillQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce);
        if (!string.IsNullOrEmpty(_options.Username)) b = b.WithCredentials(_options.Username, _options.Password);
        if (_options.UseTls) b = b.WithTlsOptions(t => t.UseTls());
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ConnectTimeout);
        await _client.ConnectAsync(b.Build(), timeout.Token).ConfigureAwait(false);
    }

    public async Task PublishAsync(MqttMessage message, CancellationToken ct)
    {
        var msg = new MqttApplicationMessageBuilder()
            .WithTopic(message.Topic)
            .WithPayload(message.Payload)
            .WithRetainFlag(message.Retain)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .Build();
        var result = await _client.PublishAsync(msg, ct).ConfigureAwait(false);
        if (!result.IsSuccess) throw new InvalidOperationException($"MQTT publish to {message.Topic} failed: {result.ReasonCode} {result.ReasonString}");
    }

    public async Task DisconnectAsync(CancellationToken ct)
    {
        if (_client.IsConnected) await _client.DisconnectAsync(new MqttClientDisconnectOptionsBuilder().Build(), ct).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Publishes scanner state (retained), a per-hit event and alerts to MQTT, plus Home Assistant discovery
/// configs so HA creates the sensors by itself. Everything goes through a bounded queue drained by one
/// background task: callers (the polling loop) only enqueue, never wait on the network, and never see an
/// exception. If the broker is down, messages are dropped (oldest first) and the sink reconnects with
/// back-off; state is retained, so the broker catches up on the next state change.
/// </summary>
public sealed class MqttSink : IHitSink, IAlertSink, IAsyncDisposable
{
    public const string SinkName = "mqtt";
    public const int QueueCapacity = 1000;
    public static readonly TimeSpan MinBackoff = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);

    private readonly IMqttPublisher _publisher;
    private readonly Channel<MqttMessage> _queue;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _stateGate = new();
    private ScannerState? _lastState;
    private Task? _loop;
    private TimeSpan _backoff = MinBackoff;
    private DateTime _retryAfter = DateTime.MinValue;
    private bool _droppedWhileOffline;

    public MqttSink(MqttOptions options, IMqttPublisher? publisher = null, string? softwareVersion = null)
    {
        Options = options;
        SoftwareVersion = softwareVersion;
        _publisher = publisher ?? new MqttNetPublisher(options);
        _queue = Channel.CreateBounded<MqttMessage>(new BoundedChannelOptions(QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });
    }

    public MqttOptions Options { get; }
    public string? SoftwareVersion { get; }
    public string Name => SinkName;
    public string? LastError { get; private set; }
    public DateTime? LastErrorAt { get; private set; }
    public bool IsConnected => _publisher.IsConnected;
    public long Published => Interlocked.Read(ref _published);
    private long _published;

    /// <summary>Starts the background publisher (idempotent).</summary>
    public void Start()
    {
        lock (_stateGate) _loop ??= Task.Run(() => RunAsync(_stop.Token));
    }

    // ---------------------------------------------------------------- inputs (never throw, never block)

    /// <summary>Feed every GSI/PSI snapshot; state is only published when it changes.</summary>
    public void OnStatus(ScannerInfo info)
    {
        try { PublishState(ScannerState.From(info)); }
        catch (Exception ex) { Fail(ex.Message); }
    }

    public void OnHitStarted(Hit provisional) => PublishState(ScannerState.From(provisional, receiving: true));

    public void OnHitEnded(Hit hit)
    {
        Enqueue(MqttPayloads.HitEvent(Options, hit));
        PublishState(ScannerState.From(hit, receiving: false));
    }

    public Task<bool> SendAsync(AlertEvent alert, CancellationToken ct = default) =>
        Task.FromResult(Enqueue(MqttPayloads.AlertEvent(Options, alert)));

    public void PublishState(ScannerState state)
    {
        lock (_stateGate)
        {
            if (state == _lastState) return;
            _lastState = state;
        }
        Enqueue(MqttPayloads.State(Options, state));
    }

    private bool Enqueue(MqttMessage m)
    {
        if (_queue.Writer.TryWrite(m)) return true;
        Fail("MQTT queue closed");
        return false;
    }

    // ---------------------------------------------------------------- background loop

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var message in _queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                if (!await EnsureConnectedAsync(ct).ConfigureAwait(false))
                {
                    _droppedWhileOffline = true; // dropped; the latest state is re-sent after reconnecting
                    continue;
                }
                try
                {
                    await _publisher.PublishAsync(message, ct).ConfigureAwait(false);
                    Interlocked.Increment(ref _published);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex) { Fail($"publish {message.Topic}: {ex.Message}"); }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { Fail($"MQTT loop stopped: {ex.Message}"); }
    }

    private async Task<bool> EnsureConnectedAsync(CancellationToken ct)
    {
        if (_publisher.IsConnected) return true;
        if (DateTime.UtcNow < _retryAfter) return false;
        try
        {
            await _publisher.ConnectAsync(MqttPayloads.Availability(Options, online: false), ct).ConfigureAwait(false);
            if (Options.PublishDiscovery)
                foreach (var d in MqttPayloads.Discovery(Options, SoftwareVersion))
                    await _publisher.PublishAsync(d, ct).ConfigureAwait(false);
            await _publisher.PublishAsync(MqttPayloads.Availability(Options, online: true), ct).ConfigureAwait(false);
            if (_droppedWhileOffline)
            {
                ScannerState? state;
                lock (_stateGate) state = _lastState;
                if (state is not null) await _publisher.PublishAsync(MqttPayloads.State(Options, state), ct).ConfigureAwait(false);
                _droppedWhileOffline = false;
            }
            _backoff = MinBackoff;
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Fail($"connect to {Options}: {ex.Message}"); // Options.ToString never includes credentials
            _retryAfter = DateTime.UtcNow + _backoff;
            _backoff = TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, _backoff.Ticks * 2));
            return false;
        }
    }

    private void Fail(string message)
    {
        LastError = message;
        LastErrorAt = DateTime.Now;
    }

    /// <summary>Publishes "offline", disconnects and stops the loop. Never throws.</summary>
    public async ValueTask DisposeAsync()
    {
        _queue.Writer.TryComplete();
        try
        {
            if (_loop is not null)
                await _loop.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (Exception ex) { Fail(ex.Message); }
        _stop.Cancel();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            if (_publisher.IsConnected)
            {
                await _publisher.PublishAsync(MqttPayloads.Availability(Options, online: false), cts.Token).ConfigureAwait(false);
                await _publisher.DisconnectAsync(cts.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) { Fail(ex.Message); }
        try { await _publisher.DisposeAsync().ConfigureAwait(false); }
        catch (Exception ex) { Fail(ex.Message); }
        _stop.Dispose();
    }
}
