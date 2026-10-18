using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SdsStudio.Services.Alerts;

/// <summary>A rule that fired for a hit.</summary>
public sealed record AlertEvent(AlertRule Rule, Hit Hit, AlertTrigger Trigger, DateTime At)
{
    /// <summary>Short one-line title, e.g. "Fire Dispatch — Woodstock FD".</summary>
    public string Title => string.IsNullOrWhiteSpace(Rule.Name) ? Hit.Channel : $"{Rule.Name} — {Hit.Channel}";

    /// <summary>Plain-text body for push notifications.</summary>
    public string Body
    {
        get
        {
            var parts = new List<string>();
            var path = string.Join(" / ", new[] { Hit.System, Hit.Department, Hit.Channel }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (path.Length > 0) parts.Add(path);
            var detail = new List<string>();
            if (!string.IsNullOrWhiteSpace(Hit.Frequency)) detail.Add(Hit.Frequency.Trim());
            if (!string.IsNullOrWhiteSpace(Hit.Tgid)) detail.Add($"TGID {Hit.Tgid}");
            if (Hit.UnitId is { } u) detail.Add($"UID {u}");
            if (!string.IsNullOrWhiteSpace(Hit.ServiceType)) detail.Add(Hit.ServiceType);
            if (detail.Count > 0) parts.Add(string.Join(" · ", detail));
            var when = Hit.Start.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
            parts.Add(Trigger == AlertTrigger.HitEnd ? $"{when} ({(int)Hit.Duration.TotalSeconds} s)" : when);
            if (!string.IsNullOrWhiteSpace(Hit.ScannerName)) parts.Add(Hit.ScannerName);
            return string.Join("\n", parts);
        }
    }
}

/// <summary>
/// A best-effort alert destination (ntfy, MQTT, ...). <see cref="SendAsync"/> must not throw: it catches,
/// records <see cref="LastError"/>, and returns false.
/// </summary>
public interface IAlertSink
{
    /// <summary>Name rules use in <see cref="AlertRule.Sinks"/> ("ntfy", "mqtt").</summary>
    string Name { get; }
    string? LastError { get; }
    DateTime? LastErrorAt { get; }
    Task<bool> SendAsync(AlertEvent alert, CancellationToken ct = default);
}

/// <summary>
/// Checks hits against <see cref="AlertRule"/>s and hands matches to the alert sinks. Register it as an
/// <see cref="IHitSink"/> on HitLogger (after the ActivityStore). As a HitLogger sink its
/// <see cref="OnHitStarted"/>/<see cref="OnHitEnded"/> run SYNCHRONOUSLY on the scanner polling loop
/// (LiveSession does this so rules can fire at hit start), so they only match rules (cheap, in memory)
/// and raise <see cref="Alerted"/>; every network send is started with Task.Run and never awaited
/// there. Nothing here throws back to the caller. Cooldowns use the hit's own timestamps, so behavior
/// is deterministic.
/// </summary>
public sealed class AlertEngine : IHitSink
{
    private readonly object _gate = new();
    private readonly Dictionary<string, DateTime> _lastFired = new();
    private readonly ConcurrentDictionary<Task, byte> _pending = new();
    private IReadOnlyList<AlertRule> _rules = Array.Empty<AlertRule>();

    public AlertEngine(IEnumerable<IAlertSink>? sinks = null) => Sinks = sinks?.ToList() ?? new List<IAlertSink>();

    public List<IAlertSink> Sinks { get; }

    /// <summary>
    /// Raised (on the caller's thread — the polling loop when registered on HitLogger) for every rule
    /// that fires, before delivery. Handlers must be quick (e.g. post to the UI thread); exceptions are caught.
    /// </summary>
    public event Action<AlertEvent>? Alerted;

    /// <summary>Raised when a sink reports a failure or a handler throws.</summary>
    public event Action<string, string>? DeliveryFailed;

    public string? LastError { get; private set; }

    public IReadOnlyList<AlertRule> Rules
    {
        get { lock (_gate) return _rules; }
        set { lock (_gate) { _rules = value.ToList(); _lastFired.Clear(); } }
    }

    /// <summary>Rules that fire for this hit now (updates cooldown state). Pure apart from cooldowns.</summary>
    public IReadOnlyList<AlertEvent> Evaluate(Hit hit, AlertTrigger trigger)
    {
        var at = trigger == AlertTrigger.HitEnd ? hit.End : hit.Start;
        var fired = new List<AlertEvent>();
        lock (_gate)
        {
            foreach (var rule in _rules)
            {
                if (!rule.Enabled || rule.Trigger != trigger) continue;
                if (trigger == AlertTrigger.HitEnd && hit.Duration.TotalSeconds < rule.MinimumDurationSeconds) continue;
                if (!rule.Matches(hit)) continue;
                if (_lastFired.TryGetValue(rule.Id, out var last) && at - last < rule.Cooldown && at >= last) continue;
                _lastFired[rule.Id] = at;
                fired.Add(new AlertEvent(rule, hit, trigger, at));
            }
        }
        return fired;
    }

    public void OnHitStarted(Hit provisional) => Handle(provisional, AlertTrigger.HitStart);
    public void OnHitEnded(Hit hit) => Handle(hit, AlertTrigger.HitEnd);

    /// <summary>Runs on the polling loop: catches everything, never blocks on I/O.</summary>
    private void Handle(Hit hit, AlertTrigger trigger)
    {
        try
        {
            var events = Evaluate(hit, trigger);
            if (events.Count == 0) return;
            var sinks = Sinks.ToArray(); // a snapshot: the public list may be edited while we run
            foreach (var e in events)
            {
                try { Alerted?.Invoke(e); }
                catch (Exception ex) { Report("Alerted handler", ex.Message); }
                foreach (var sink in sinks)
                {
                    try
                    {
                        if (e.Rule.Sinks is { Count: > 0 } wanted && !wanted.Contains(sink.Name, StringComparer.OrdinalIgnoreCase)) continue;
                        Track(DeliverAsync(sink, e));
                    }
                    catch (Exception ex) { Report("sink", ex.Message); }
                }
            }
        }
        catch (Exception ex) { Report("engine", ex.Message); }
    }

    /// <summary>
    /// Task.Run (not Task.Yield, which posts back to a SynchronizationContext if the caller has one):
    /// the send — including any synchronous part of a sink's SendAsync — never runs on the polling loop.
    /// </summary>
    private Task DeliverAsync(IAlertSink sink, AlertEvent e) => Task.Run(async () =>
    {
        string name = "sink";
        try
        {
            name = sink.Name;
            if (!await sink.SendAsync(e).ConfigureAwait(false)) Report(name, sink.LastError ?? "send failed");
        }
        catch (Exception ex) { Report(name, ex.Message); } // a sink broke its no-throw contract
    });

    private void Track(Task t)
    {
        _pending[t] = 0;
        t.ContinueWith(done => _pending.TryRemove(done, out _), TaskScheduler.Default);
    }

    private void Report(string source, string message)
    {
        LastError = $"{source}: {message}";
        try { DeliveryFailed?.Invoke(source, message); }
        catch (Exception ex) { LastError += $" (handler failed: {ex.Message})"; }
    }

    /// <summary>Waits for in-flight deliveries (shutdown, tests).</summary>
    public Task WhenIdleAsync() => Task.WhenAll(_pending.Keys.ToArray());
}

/// <summary>Loads/saves alert rules as JSON (default &lt;app-data&gt;/SdsStudio/alert-rules.json). Holds no secrets.</summary>
public static class AlertRuleStore
{
    public const string DefaultFileName = "alert-rules.json";

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create),
        Activity.ActivitySettings.AppFolderName, DefaultFileName);

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(IEnumerable<AlertRule> rules) => JsonSerializer.Serialize(rules.ToList(), JsonOptions);

    public static IReadOnlyList<AlertRule> Deserialize(string json) =>
        JsonSerializer.Deserialize<List<AlertRule>>(json, JsonOptions) ?? new List<AlertRule>();

    /// <summary>Missing file → no rules.</summary>
    public static async Task<IReadOnlyList<AlertRule>> LoadAsync(string? path = null, CancellationToken ct = default)
    {
        path ??= DefaultPath;
        if (!File.Exists(path)) return Array.Empty<AlertRule>();
        return Deserialize(await File.ReadAllTextAsync(path, ct).ConfigureAwait(false));
    }

    /// <summary>Writes to a temp file then replaces, so a crash never leaves a half-written rules file.</summary>
    public static async Task SaveAsync(IEnumerable<AlertRule> rules, string? path = null, CancellationToken ct = default)
    {
        path ??= DefaultPath;
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        await File.WriteAllTextAsync(tmp, Serialize(rules), ct).ConfigureAwait(false);
        File.Move(tmp, path, overwrite: true);
    }
}
