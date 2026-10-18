using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Protocol;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>
/// The rows a <see cref="Controls.WaterfallControl"/> draws: the newest FFT lines, newest first.
/// Thread-safe — rows are added from the UI thread, read by the renderer.
/// </summary>
public sealed class WaterfallBuffer
{
    public const int DefaultCapacity = 300;
    private readonly object _lock = new();
    private readonly LinkedList<int[]> _rows = new();

    public WaterfallBuffer(int capacity = DefaultCapacity) => Capacity = capacity;

    public int Capacity { get; }
    /// <summary>Raised after every change (the control redraws).</summary>
    public event Action? Changed;

    public int Count { get { lock (_lock) return _rows.Count; } }

    public void Add(IReadOnlyList<int> values)
    {
        lock (_lock)
        {
            _rows.AddFirst(values.ToArray());
            while (_rows.Count > Capacity) _rows.RemoveLast();
        }
        Changed?.Invoke();
    }

    public void Clear()
    {
        lock (_lock) _rows.Clear();
        Changed?.Invoke();
    }

    /// <summary>A copy of the rows, newest first.</summary>
    public IReadOnlyList<int[]> Snapshot() { lock (_lock) return _rows.ToList(); }
}

/// <summary>
/// Waterfall panel: switch the scanner to its waterfall screen (JPM WF_MODE), start/stop the FFT
/// push (PWF), and draw it. Band-edge labels come from GST; the spec gives no units for them, so they
/// are shown as the scanner sends them, and as MHz only when they parse as a sensible number.
/// </summary>
public partial class LiveWaterfallViewModel : ViewModelBase
{
    private readonly LiveViewModel _owner;

    internal LiveWaterfallViewModel(LiveViewModel owner) => _owner = owner;

    public WaterfallBuffer Buffer { get; } = new();

    [ObservableProperty] public partial bool IsPushing { get; set; }
    [ObservableProperty] public partial string LowerLabel { get; set; } = "";
    [ObservableProperty] public partial string CenterLabel { get; set; } = "";
    [ObservableProperty] public partial string UpperLabel { get; set; } = "";
    [ObservableProperty] public partial string StatusText { get; set; } = "Press \"Enter waterfall mode\", then \"Start waterfall\".";
    [ObservableProperty] public partial int LinesReceived { get; set; }

    internal void Attach(ScannerClient client) => client.WaterfallFftPushed += OnFft;
    internal void Detach(ScannerClient client)
    {
        client.WaterfallFftPushed -= OnFft;
        if (IsPushing) _owner.Post(() => { IsPushing = false; StatusText = "Connection lost — the waterfall stopped."; });
    }

    private void OnFft(WaterfallFft fft) => _owner.Post(() =>
    {
        Buffer.Add(fft.Values);
        LinesReceived++;
    });

    private ScannerClient? RequireClient()
    {
        if (_owner.Client is { } c) return c;
        StatusText = "Connect to the scanner first.";
        return null;
    }

    [RelayCommand]
    private async Task EnterWaterfall()
    {
        if (RequireClient() is not { } c) return;
        try
        {
            await c.EnterWaterfallModeAsync();
            StatusText = "The scanner is on its waterfall screen.";
            await RefreshStatusCore(c);
        }
        catch (Exception ex) { StatusText = $"Couldn't switch to waterfall mode: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task RefreshStatus()
    {
        if (RequireClient() is not { } c) return;
        try { await RefreshStatusCore(c); }
        catch (Exception ex) { StatusText = $"Couldn't read the waterfall status: {ex.Message}"; }
    }

    private async Task RefreshStatusCore(ScannerClient c)
    {
        var s = await c.GetWaterfallStatusAsync();
        ApplyStatus(s);
    }

    internal void ApplyStatus(WaterfallStatus s)
    {
        LowerLabel = FrequencyLabel(s.LowerFrequency);
        CenterLabel = FrequencyLabel(s.CenterFrequency);
        UpperLabel = FrequencyLabel(s.UpperFrequency);
        StatusText = s.Mode switch
        {
            WaterfallScannerMode.Waterfall => "Waterfall mode." + (s.MarkFrequency.Length > 0 ? $" Marker at {FrequencyLabel(s.MarkFrequency)} {s.Modulation}".TrimEnd() : ""),
            WaterfallScannerMode.Normal => "The scanner is NOT in waterfall mode — press \"Enter waterfall mode\".",
            WaterfallScannerMode.MenuOrDirectEntry => "The scanner is in a menu or direct entry — finish that on the scanner first.",
            _ => "Waterfall status read (mode not recognized).",
        };
    }

    /// <summary>
    /// GST band edges are raw text (units not in the spec). A plain number in the scanner's tuning range
    /// is shown as MHz; anything else is shown as sent; blank stays blank.
    /// </summary>
    internal static string FrequencyLabel(string raw)
    {
        var t = raw.Trim();
        if (t.Length == 0) return "";
        var number = t.EndsWith("MHz", StringComparison.OrdinalIgnoreCase) ? t[..^3].Trim() : t;
        if (decimal.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0)
        {
            // MHz as sent (e.g. "154.4150"); larger integers are most likely Hz or 100 Hz units — show raw.
            if (v < 2000m) return $"{v:0.0000} MHz";
        }
        return t;
    }

    [RelayCommand]
    private async Task TogglePush()
    {
        if (RequireClient() is not { } c) { IsPushing = false; return; }
        try
        {
            if (IsPushing)
            {
                await c.StopWaterfallPushAsync(timeout: TimeSpan.FromSeconds(2));
                IsPushing = false;
                StatusText = "Waterfall stopped.";
            }
            else
            {
                IsPushing = true;
                var gotData = await c.StartWaterfallPushAsync(timeout: TimeSpan.FromSeconds(3));
                StatusText = gotData ? "Waterfall running." : "Started, but no waterfall data yet — is the scanner on its waterfall screen?";
            }
        }
        catch (Exception ex)
        {
            IsPushing = false;
            StatusText = $"The scanner refused: {ex.Message}";
        }
        OnPropertyChanged(nameof(IsPushing));
    }

    [RelayCommand] private void Clear() { Buffer.Clear(); LinesReceived = 0; }

    internal async Task StopIfRunningAsync()
    {
        if (!IsPushing || _owner.Client is not { } c) { IsPushing = false; return; }
        try { await c.StopWaterfallPushAsync(timeout: TimeSpan.FromSeconds(1)); StatusText = "Waterfall stopped."; }
        catch (Exception ex) { StatusText = $"Waterfall stop wasn't confirmed ({ex.Message}); disconnecting anyway."; }
        IsPushing = false;
    }
}
