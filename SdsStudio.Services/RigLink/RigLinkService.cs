using SdsStudio.Protocol;

namespace SdsStudio.Services.RigLink;

/// <summary>
/// "Tune my rig to this": sends a scanner hit's frequency (and mode, when it maps) to a rig through
/// <see cref="IRigControl"/> (normally <see cref="RigctldClient"/>). Optionally follows the scanner:
/// each status snapshot that shows a transmission on a new frequency retunes the rig, no more often
/// than <see cref="MinFollowInterval"/>.
/// Best-effort and one-way (CLAUDE.md): nothing here throws back into the scanner polling loop.
/// </summary>
public sealed class RigLinkService
{
    private readonly IRigControl _rig;
    private readonly Func<DateTime> _clock;
    private readonly object _gate = new();
    private long? _lastFollowedHz;
    private DateTime _lastFollowAt = DateTime.MinValue;
    private int _busy;

    public RigLinkService(IRigControl rig, Func<DateTime>? clock = null)
    {
        _rig = rig;
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    /// <summary>When true, <see cref="ObserveAsync"/> retunes the rig to what the scanner is receiving.</summary>
    public bool FollowScanner { get; set; }
    /// <summary>Follow only while audio is open (a real hit), not while the scanner is just stepping through channels.</summary>
    public bool FollowOnlyWhenReceiving { get; set; } = true;
    /// <summary>Also set the rig's mode from the scanner's modulation.</summary>
    public bool SetMode { get; set; } = true;
    /// <summary>Minimum time between follow retunes (rate limit). Default 1 s.</summary>
    public TimeSpan MinFollowInterval { get; set; } = TimeSpan.FromSeconds(1);

    public RigResult? LastResult { get; private set; }
    /// <summary>Raised after each tune attempt with the frequency and the outcome.</summary>
    public event Action<long, RigResult>? Tuned;

    /// <summary>Tune to a frequency, setting the mode when the modulation maps to a Hamlib mode. Never throws.</summary>
    public async Task<RigResult> TuneAsync(long hz, string? scannerModulation = null, CancellationToken ct = default)
    {
        RigResult result;
        try
        {
            result = await _rig.TrySetFrequencyAsync(hz, ct);
            if (result.Success && SetMode && HamlibModes.FromScannerModulation(scannerModulation) is { } mode)
                result = await _rig.TrySetModeAsync(mode.Mode, mode.PassbandHz, ct);
        }
        catch (Exception ex)   // IRigControl implementations should not throw; guard anyway
        {
            result = RigResult.Fail(ex.Message);
        }
        LastResult = result;
        try { Tuned?.Invoke(hz, result); }
        catch (Exception ex) { LastResult = result with { Error = (result.Error is null ? "" : result.Error + "; ") + $"Tuned handler failed: {ex.Message}" }; }
        return result;
    }

    /// <summary>Tune to a logged hit (frequency text like "154.4150MHz").</summary>
    public Task<RigResult> TuneToHitAsync(Hit hit, string? scannerModulation = null, CancellationToken ct = default) =>
        HamlibModes.ParseScannerFrequencyHz(hit.Frequency) is { } hz
            ? TuneAsync(hz, scannerModulation, ct)
            : Task.FromResult(Fail($"Hit has no usable frequency ('{hit.Frequency}')."));

    /// <summary>Tune to what a GSI/PSI snapshot shows (frequency and the channel's "Mod").</summary>
    public Task<RigResult> TuneToScannerInfoAsync(ScannerInfo info, CancellationToken ct = default) =>
        HamlibModes.ParseScannerFrequencyHz(info.Frequency) is { } hz
            ? TuneAsync(hz, ModulationOf(info), ct)
            : Task.FromResult(Fail($"Scanner status has no usable frequency ('{info.Frequency}')."));

    /// <summary>
    /// Feed every status snapshot here. When following is on, retunes on a new frequency, rate limited.
    /// Returns the result if a tune was attempted, else null. Never throws; skips if a tune is still running.
    /// </summary>
    public async Task<RigResult?> ObserveAsync(ScannerInfo info, CancellationToken ct = default)
    {
        if (!FollowScanner) return null;
        if (FollowOnlyWhenReceiving && !info.IsReceiving) return null;
        if (HamlibModes.ParseScannerFrequencyHz(info.Frequency) is not { } hz) return null;

        lock (_gate)
        {
            var now = _clock();
            if (hz == _lastFollowedHz) return null;
            if (now - _lastFollowAt < MinFollowInterval) return null;
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return null;
            _lastFollowAt = now;
            _lastFollowedHz = hz;
        }
        try
        {
            var r = await TuneAsync(hz, ModulationOf(info), ct);
            if (!r.Success) lock (_gate) _lastFollowedHz = null;   // retry on the next snapshot
            return r;
        }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    private static string? ModulationOf(ScannerInfo info) =>
        info.Channel?["Mod"] is { Length: > 0 } m ? m : null;

    private RigResult Fail(string error)
    {
        var r = RigResult.Fail(error);
        LastResult = r;
        return r;
    }
}
