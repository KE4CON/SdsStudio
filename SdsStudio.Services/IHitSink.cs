namespace SdsStudio.Services;

/// <summary>
/// A destination for hits from <see cref="HitLogger"/>: the SQLite activity store, the alert engine,
/// MQTT, ... HitLogger only knows this interface, so it has no dependency on SQLite or networking.
/// Implementations should be quick; HitLogger catches anything they throw (see
/// <see cref="HitLogger.SinkFaulted"/>) so one failing sink never stops the others or the polling loop.
/// </summary>
public interface IHitSink
{
    /// <summary>
    /// A transmission just started. <paramref name="provisional"/> has <c>End == Start</c>; its unit ID
    /// may be missing because the scanner often reports it a moment later.
    /// </summary>
    void OnHitStarted(Hit provisional) { }

    /// <summary>A transmission ended (only hits at least <see cref="HitLogger.MinimumDuration"/> long).</summary>
    void OnHitEnded(Hit hit);
}
