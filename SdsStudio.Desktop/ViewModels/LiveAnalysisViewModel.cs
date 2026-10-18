using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Protocol;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>One choice in the site-analysis mode list.</summary>
public sealed record AnalysisModeOption(AnalyzeMode Mode, string Name, string Description)
{
    public override string ToString() => Name;
}

/// <summary>One row of the site-analysis results list (columns that don't apply are blank).</summary>
public sealed record AnalysisRow(string Lcn, string Frequency, string Tgid, string Unit, string Modulation, string Type, bool Highlight = false);

/// <summary>
/// Site analysis panel (AST / APR): Current Activity, LCN Monitor, LCN Finder, Activity Log and
/// System Status for one trunked site. The scanner must be in Scan mode first (spec: "go to Scan
/// Mode to load the hpdb data").
/// </summary>
public partial class LiveAnalysisViewModel : ViewModelBase
{
    public const int MaxLogLines = 500;
    private readonly LiveViewModel _owner;
    private AnalyzeMode? _running;

    internal LiveAnalysisViewModel(LiveViewModel owner)
    {
        _owner = owner;
        SelectedMode = Modes[0];
    }

    public IReadOnlyList<AnalysisModeOption> Modes { get; } =
    [
        new(AnalyzeMode.CurrentActivity, "Current Activity", "Every voice channel in use right now: LCN, frequency, talkgroup, unit, mode."),
        new(AnalyzeMode.LcnMonitor, "LCN Monitor", "Each logical channel number (LCN) of the site and whether it is carrying a signal."),
        new(AnalyzeMode.LcnFinder, "LCN Finder", "Works out which frequency is which LCN. Accuracy digits: 0 unknown, 1–4 confidence level, 5 found, 6 disabled."),
        new(AnalyzeMode.ActivityLog, "Activity Log", "Every control-channel message the scanner decodes, one line each."),
        new(AnalyzeMode.SystemStatus, "System Status", "The site's own status report, shown as name/value pairs."),
    ];

    public ObservableCollection<AnalysisRow> Rows { get; } = new();
    public ObservableCollection<string> LogLines { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowsLog), nameof(ShowsRows), nameof(ModeDescription), nameof(CanPause))]
    public partial AnalysisModeOption SelectedMode { get; set; }
    [ObservableProperty] public partial string SiteIndex { get; set; } = "";
    [ObservableProperty] public partial bool IsRunning { get; set; }
    [ObservableProperty] public partial bool IsPaused { get; set; }
    [ObservableProperty] public partial string StatusText { get; set; } = "Pick a mode and a site, then press Start.";
    [ObservableProperty] public partial string Header { get; set; } = "";

    public bool ShowsLog => SelectedMode.Mode == AnalyzeMode.ActivityLog;
    public bool ShowsRows => !ShowsLog;
    public string ModeDescription => SelectedMode.Description;
    /// <summary>APR (pause) is not listed for LCN Finder in the spec.</summary>
    public bool CanPause => AnalyzeParser.PausableModes.Contains(SelectedMode.Mode);

    internal void Attach(ScannerClient client)
    {
        client.AnalyzeReportReceived += OnReport;
        client.ActivityLogReceived += OnLogLine;
    }

    internal void Detach(ScannerClient client)
    {
        client.AnalyzeReportReceived -= OnReport;
        client.ActivityLogReceived -= OnLogLine;
        _owner.Post(() => { if (IsRunning) { IsRunning = false; IsPaused = false; StatusText = "Connection lost — analysis stopped."; } });
    }

    [RelayCommand]
    private void UseCurrentSite()
    {
        if (_owner.LastInfo?.Site is { Index.Length: > 0 } site)
        {
            SiteIndex = site.Index;
            StatusText = $"Site \"{site.Name}\" (index {site.Index}).";
        }
        else StatusText = "The scanner isn't showing a trunked site right now — scan until it stops on one, or type the site index.";
    }

    [RelayCommand]
    private async Task Start()
    {
        if (_owner.Client is not { } c) { StatusText = "Connect to the scanner first."; return; }
        var site = SiteIndex.Trim();
        if (site.Length == 0) { StatusText = "Type a site index (or press \"Use current site\")."; return; }
        var mode = SelectedMode.Mode;
        Rows.Clear();
        LogLines.Clear();
        Header = "";
        _running = mode;
        IsRunning = true;
        IsPaused = false;
        StatusText = $"Starting {SelectedMode.Name}…";
        try
        {
            var timeout = TimeSpan.FromSeconds(3);
            bool? first = mode switch
            {
                AnalyzeMode.CurrentActivity => await c.StartCurrentActivityAsync(site, timeout),
                AnalyzeMode.LcnMonitor => await c.StartLcnMonitorAsync(site, timeout),
                AnalyzeMode.LcnFinder => await c.StartLcnFinderAsync(site, timeout),
                AnalyzeMode.ActivityLog => await c.StartActivityLogAsync(site, timeout),
                AnalyzeMode.SystemStatus => await StartSystemStatus(c, site),
                _ => null,
            };
            StatusText = first switch
            {
                true => $"{SelectedMode.Name} running. Press Resume scan (left) to stop.",
                false when mode == AnalyzeMode.ActivityLog => "Activity Log started — lines appear as the site sends messages (a quiet site sends nothing).",
                false => $"Started, but nothing has arrived yet. Is the scanner in Scan mode and is site {site} right?",
                null => "That mode isn't available here.",
            };
        }
        catch (Exception ex)
        {
            IsRunning = false;
            _running = null;
            StatusText = $"The scanner refused ({ex.Message}). It must be in Scan mode with that site in a favorites list.";
        }
    }

    private static async Task<bool?> StartSystemStatus(ScannerClient c, string site)
    {
        await c.StartSystemStatusAsync(site);
        return true;
    }

    [RelayCommand]
    private async Task TogglePause()
    {
        if (_owner.Client is not { } c || _running is not { } mode) { StatusText = "Nothing is running."; OnPropertyChanged(nameof(IsPaused)); return; }
        if (!AnalyzeParser.PausableModes.Contains(mode)) { StatusText = "The scanner can't pause this mode."; OnPropertyChanged(nameof(IsPaused)); return; }
        try
        {
            await c.ToggleAnalyzePauseAsync(mode);
            IsPaused = !IsPaused;
            StatusText = IsPaused ? "Paused." : "Running.";
        }
        catch (Exception ex) { StatusText = $"Couldn't pause/resume: {ex.Message}"; }
        OnPropertyChanged(nameof(IsPaused));
    }

    private void OnReport(AnalyzeReport r) => _owner.Post(() => ApplyReport(r));

    internal void ApplyReport(AnalyzeReport r)
    {
        var rows = new List<AnalysisRow>();
        if (r.CurrentActivity.Count > 0)
        {
            Header = "Current Activity";
            rows.AddRange(r.CurrentActivity.Select(a => new AnalysisRow(
                a.Lcn?.ToString() ?? "", a.Frequency, a.Tgid?.ToString() ?? (a.SystemId is { } sid ? $"Sys {sid}" : ""),
                a.UnitId?.ToString() ?? "", a.Modulation ?? "", a.TgidType ?? "", a.IsControlChannel)));
        }
        if (r.LcnMonitor.Count > 0)
        {
            Header = "LCN Monitor";
            rows.AddRange(r.LcnMonitor.Select(m => new AnalysisRow(
                m.Lcn?.ToString() ?? "", m.Frequency, "", "", "", m.Receiving ? "Signal" : "Quiet", m.Receiving)));
        }
        if (r.LcnFinder.Count > 0 || r.LcnFinderCondition is not null)
        {
            Header = r.LcnFinderCondition is { } cond ? $"LCN Finder — {cond}" : "LCN Finder";
            // The spec doesn't say what each of the 30 accuracy digits refers to, so no LCN is guessed here.
            rows.AddRange(r.LcnFinder.Select(f => new AnalysisRow(
                "", f.Frequency, "", "", "", f.AccuracyStatus, f.Accuracy.Contains(5))));
        }
        if (rows.Count == 0 && r.CurrentActivity.Count == 0 && r.LcnMonitor.Count == 0 && r.LcnFinder.Count == 0 && r.LcnFinderCondition is null)
            return; // an empty frame: keep the last rows on screen
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
    }

    private void OnLogLine(ActivityLogEntry e) => _owner.Post(() => AddLogLine(e));

    internal void AddLogLine(ActivityLogEntry e)
    {
        var time = e.Time?.ToString("HH:mm:ss") ?? e.TimeText;
        var line = $"{time}  {e.Message}  {string.Join("  ", e.Descriptions)}".TrimEnd();
        LogLines.Insert(0, line);
        while (LogLines.Count > MaxLogLines) LogLines.RemoveAt(LogLines.Count - 1);
    }

    /// <summary>System Status results arrive in the GSI SystemStatus element, not on the AST line.</summary>
    internal void OnInfo(ScannerInfo info)
    {
        if (_running != AnalyzeMode.SystemStatus || info.SystemStatus is not { } st) return;
        Header = "System Status";
        Rows.Clear();
        foreach (var (k, v) in st.Attributes) Rows.Add(new AnalysisRow("", "", "", "", "", $"{k}: {v.Trim()}"));
    }

    [RelayCommand] private void ClearResults() { Rows.Clear(); LogLines.Clear(); Header = ""; }
}
