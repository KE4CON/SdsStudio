using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Live;
using SdsStudio.Services.Station;

namespace SdsStudio.Desktop.ViewModels;

/// <summary>Date ranges offered by the Activity tab (the order of the "Show" box).</summary>
public enum ActivityRange { Today, Last7Days, Last30Days, Custom }

/// <summary>
/// Activity history (Phase 10): searchable hit list with details and recording playback, reports
/// (busiest channels, by hour, by day of week, per system), and unit names with export to a
/// favorites list. Everything reads the live session's <see cref="ActivityStore"/> — the local
/// SQLite hit log — and refreshes itself (debounced) whenever a new hit is logged.
/// </summary>
public partial class ActivityViewModel : ViewModelBase
{
    public const string AllSystems = "All systems";
    public const int PageSize = 100;
    /// <summary>How many channels/talkgroups the "Busiest" chart shows.</summary>
    public const int TopCount = 15;
    /// <summary>Several hits arriving close together cause one refresh, this long after the last.</summary>
    public static readonly TimeSpan RefreshDebounce = TimeSpan.FromSeconds(2);
    /// <summary>Typing in the search box refreshes this long after the last key.</summary>
    public static readonly TimeSpan SearchDebounce = TimeSpan.FromMilliseconds(400);

    private readonly AppServices _app;
    private readonly Action<Action>? _post;
    private readonly Func<DateTime> _now;
    private readonly ActivityRecordingPlayer _player;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private LiveSession? _subscribed;
    private CancellationTokenSource? _debounce;
    private bool _suspendAutoRefresh;

    /// <summary>The app's constructor: refreshes on the UI thread and loads the first view.</summary>
    public ActivityViewModel(AppServices app)
        : this(app, a => Dispatcher.UIThread.Post(a), () => DateTime.Now)
    {
        _ = RefreshAsync();
    }

    /// <summary>
    /// Test constructor. <paramref name="post"/> null = no automatic refreshing (call
    /// <see cref="RefreshAsync"/> yourself); <paramref name="now"/> fixes "today".
    /// </summary>
    public ActivityViewModel(AppServices app, Action<Action>? post, Func<DateTime>? now = null, ActivityRecordingPlayer? player = null)
    {
        _app = app;
        _post = post;
        _now = now ?? (() => DateTime.Now);
        _player = player ?? new ActivityRecordingPlayer();
        Subscribe();
        _app.PropertyChanged += OnAppPropertyChanged;
        _app.ListEdited += sender => { if (sender != this) LoadExportTargets(); };
        LoadExportTargets();
        UpdateDatabaseInfo();
    }

    private ActivityStore Store => _app.Live.Activity;

    // ------------------------------------------------------------------ filters

    /// <summary>0 Today, 1 Last 7 days, 2 Last 30 days, 3 Custom (the "Show" box).</summary>
    [ObservableProperty] public partial int SelectedRangeIndex { get; set; } = (int)ActivityRange.Last7Days;
    [ObservableProperty] public partial DateTime? CustomFrom { get; set; }
    [ObservableProperty] public partial DateTime? CustomTo { get; set; }
    [ObservableProperty] public partial string SelectedSystem { get; set; } = AllSystems;
    [ObservableProperty] public partial string SearchText { get; set; } = "";
    public ObservableCollection<string> Systems { get; } = new() { AllSystems };

    public ActivityRange Range => (ActivityRange)Math.Clamp(SelectedRangeIndex, 0, 3);
    public bool IsCustomRange => Range == ActivityRange.Custom;

    partial void OnSelectedRangeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(Range));
        OnPropertyChanged(nameof(IsCustomRange));
        if (IsCustomRange && CustomFrom is null)
        {
            _suspendAutoRefresh = true;
            CustomFrom = _now().Date.AddDays(-6);
            CustomTo = _now().Date;
            _suspendAutoRefresh = false;
        }
        FiltersChanged(TimeSpan.Zero);
    }
    partial void OnCustomFromChanged(DateTime? value) { if (IsCustomRange) FiltersChanged(TimeSpan.Zero); }
    partial void OnCustomToChanged(DateTime? value) { if (IsCustomRange) FiltersChanged(TimeSpan.Zero); }
    partial void OnSelectedSystemChanged(string value) => FiltersChanged(TimeSpan.Zero);
    partial void OnSearchTextChanged(string value) => FiltersChanged(SearchDebounce);

    private void FiltersChanged(TimeSpan delay)
    {
        if (_suspendAutoRefresh) return;
        Page = 0;
        ScheduleRefresh(delay);
    }

    /// <summary>The selected range as [From, To) in local time.</summary>
    public (DateTime From, DateTime To) GetDateRange()
    {
        var today = _now().Date;
        return Range switch
        {
            ActivityRange.Today => (today, today.AddDays(1)),
            ActivityRange.Last30Days => (today.AddDays(-29), today.AddDays(1)),
            ActivityRange.Custom => CustomRange(today),
            _ => (today.AddDays(-6), today.AddDays(1)),
        };
    }

    private (DateTime, DateTime) CustomRange(DateTime today)
    {
        var from = (CustomFrom ?? today.AddDays(-6)).Date;
        var to = (CustomTo ?? today).Date;
        if (to < from) (from, to) = (to, from);
        return (from, to.AddDays(1)); // "To" day is included
    }

    private string? SystemFilter => string.IsNullOrEmpty(SelectedSystem) || SelectedSystem == AllSystems ? null : SelectedSystem;

    // ------------------------------------------------------------------ hits list

    public ObservableCollection<ActivityHitRow> Hits { get; } = new();
    [ObservableProperty] public partial int Page { get; set; }
    [ObservableProperty] public partial int PageCount { get; set; }
    [ObservableProperty] public partial int TotalCount { get; set; }
    [ObservableProperty] public partial string PageText { get; set; } = "";
    [ObservableProperty] public partial ActivityHitRow? SelectedHit { get; set; }
    [ObservableProperty] public partial bool IsPlaying { get; set; }

    public bool CanGoBack => Page > 0;
    public bool CanGoForward => Page + 1 < PageCount;
    public bool HasSelection => SelectedHit is not null;

    partial void OnPageChanged(int value) { OnPropertyChanged(nameof(CanGoBack)); OnPropertyChanged(nameof(CanGoForward)); }
    partial void OnPageCountChanged(int value) => OnPropertyChanged(nameof(CanGoForward));

    partial void OnSelectedHitChanged(ActivityHitRow? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        if (value is not null) _ = ReloadSelectedAsync(value.Id);
    }

    /// <summary>Re-reads the selected hit so a transcript or recording that arrived later is shown.</summary>
    private async Task ReloadSelectedAsync(long id)
    {
        try
        {
            if (await Store.GetAsync(id) is { } fresh && SelectedHit?.Id == id
                && (fresh.Hit.Transcript != SelectedHit.Stored.Hit.Transcript || fresh.Hit.RecordingPath != SelectedHit.Stored.Hit.RecordingPath))
            {
                var row = new ActivityHitRow(fresh);
                var i = Hits.IndexOf(SelectedHit);
                if (i >= 0) Hits[i] = row;
                SelectedHit = row;
            }
        }
        catch (Exception ex) { Status = $"Couldn't read hit details: {ex.Message}"; }
    }

    [RelayCommand]
    private async Task NextPage()
    {
        if (!CanGoForward) return;
        Page++;
        await LoadHitsAsync();
    }

    [RelayCommand]
    private async Task PreviousPage()
    {
        if (!CanGoBack) return;
        Page--;
        await LoadHitsAsync();
    }

    private HitQuery BuildQuery()
    {
        var (from, to) = GetDateRange();
        return new HitQuery
        {
            From = from, To = to, System = SystemFilter,
            Text = string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim(),
            Page = Page, PageSize = PageSize,
        };
    }

    private async Task LoadHitsAsync()
    {
        try
        {
            var page = await Store.SearchAsync(BuildQuery());
            ApplyHits(page);
        }
        catch (Exception ex) { Status = $"Couldn't read the activity database: {ex.Message}"; }
    }

    private void ApplyHits(HitPage page)
    {
        var selected = SelectedHit?.Id;
        Hits.Clear();
        foreach (var h in page.Items) Hits.Add(new ActivityHitRow(h));
        TotalCount = page.TotalCount;
        PageCount = Math.Max(1, page.PageCount);
        if (Page >= PageCount) Page = PageCount - 1;
        PageText = page.TotalCount == 0
            ? "No hits match."
            : $"Page {Page + 1} of {PageCount}  ·  {ActivityFormat.Hits(page.TotalCount)}";
        SelectedHit = Hits.FirstOrDefault(r => r.Id == selected);
    }

    // ------------------------------------------------------------------ playback

    [RelayCommand]
    private async Task Play()
    {
        if (SelectedHit is not { HasRecording: true, RecordingPath: { } path }) return;
        if (!File.Exists(path)) { Status = $"The recording file is missing: {path}"; return; }
        IsPlaying = true;
        Status = $"Playing {Path.GetFileName(path)}…";
        try
        {
            await _player.PlayAsync(path, _app.Settings.Load().Audio.OutputDevice);
            Status = "Playback finished.";
        }
        catch (Exception ex) { Status = $"Couldn't play the recording: {ex.Message}"; }
        finally { IsPlaying = _player.IsPlaying; }
    }

    [RelayCommand]
    private void StopPlayback()
    {
        _player.Stop();
        IsPlaying = false;
        Status = "Playback stopped.";
    }

    // ------------------------------------------------------------------ reports

    /// <summary>0 = by number of transmissions, 1 = by total airtime (the "Measure" box).</summary>
    [ObservableProperty] public partial int MeasureIndex { get; set; }
    public ActivityOrder Measure => MeasureIndex == 1 ? ActivityOrder.Airtime : ActivityOrder.HitCount;
    public string MeasureCaption => Measure == ActivityOrder.Airtime ? "total airtime" : "number of transmissions";
    partial void OnMeasureIndexChanged(int value)
    {
        OnPropertyChanged(nameof(Measure));
        OnPropertyChanged(nameof(MeasureCaption));
        ScheduleRefresh(TimeSpan.Zero);
    }

    public ObservableCollection<ActivityBar> TopChannels { get; } = new();
    public ObservableCollection<ActivityBar> ByHour { get; } = new();
    public ObservableCollection<ActivityBar> ByDay { get; } = new();
    public ObservableCollection<ActivitySystemRow> SystemSummaries { get; } = new();
    [ObservableProperty] public partial string ReportSummary { get; set; } = "";

    private string MeasureText(int hits, TimeSpan airtime) =>
        Measure == ActivityOrder.Airtime ? ActivityFormat.Duration(airtime) : hits.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
    private string MeasureShort(int hits, TimeSpan airtime) =>
        Measure == ActivityOrder.Airtime ? ActivityFormat.ShortDuration(airtime) : hits.ToString(System.Globalization.CultureInfo.CurrentCulture);
    private double MeasureValue(int hits, TimeSpan airtime) => Measure == ActivityOrder.Airtime ? airtime.TotalSeconds : hits;

    private async Task LoadReportsAsync()
    {
        var (from, to) = GetDateRange();
        var system = SystemFilter;
        var top = await Store.TopChannelsAsync(from, to, Measure, TopCount, system);
        var hours = await Store.ActivityByHourAsync(from, to, system);
        var days = await Store.ActivityByDayOfWeekAsync(from, to, system);
        var summaries = await Store.SystemSummariesAsync(from, to);

        TopChannels.Clear();
        var topMax = top.Count == 0 ? 0 : top.Max(c => MeasureValue(c.Hits, c.Airtime));
        foreach (var c in top)
        {
            var label = string.IsNullOrWhiteSpace(c.Channel) ? ActivityFormat.FrequencyOrTgid(c.Frequency, c.Tgid) : c.Channel;
            var detail = string.Join(" · ", new[] { c.System, c.Department, ActivityFormat.FrequencyOrTgid(c.Frequency, c.Tgid) }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
            TopChannels.Add(new ActivityBar(label, detail, MeasureValue(c.Hits, c.Airtime), topMax, MeasureText(c.Hits, c.Airtime), vertical: false));
        }

        ByHour.Clear();
        var hourMax = hours.Max(h => MeasureValue(h.Hits, h.Airtime));
        foreach (var h in hours)
            ByHour.Add(new ActivityBar(h.Hour.ToString("00"), $"{h.Hour:00}:00–{h.Hour:00}:59", MeasureValue(h.Hits, h.Airtime), hourMax,
                MeasureText(h.Hits, h.Airtime), vertical: true, MeasureShort(h.Hits, h.Airtime)));

        ByDay.Clear();
        var dayMax = days.Max(d => MeasureValue(d.Hits, d.Airtime));
        foreach (var d in days)
            ByDay.Add(new ActivityBar(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(d.Day),
                d.Day.ToString(), MeasureValue(d.Hits, d.Airtime), dayMax, MeasureText(d.Hits, d.Airtime), vertical: true, MeasureShort(d.Hits, d.Airtime)));

        SystemSummaries.Clear();
        foreach (var s in summaries) SystemSummaries.Add(new ActivitySystemRow(s));

        var total = hours.Sum(h => h.Hits);
        var air = TimeSpan.FromTicks(hours.Sum(h => h.Airtime.Ticks));
        ReportSummary = total == 0
            ? "Nothing heard in this date range."
            : $"{ActivityFormat.Hits(total)}, {ActivityFormat.Duration(air)} of airtime, {from:MMM d} – {to.AddDays(-1):MMM d}{(system is null ? "" : $", {system} only")}.";
    }

    // ------------------------------------------------------------------ unit names

    public ObservableCollection<ActivityUnitRow> Units { get; } = new();
    [ObservableProperty] public partial ActivityUnitRow? SelectedUnit { get; set; }

    [RelayCommand]
    private async Task SaveUnitName(ActivityUnitRow? row)
    {
        if (row is null) return;
        var name = UnitIdExport.CleanName(row.Name);
        try
        {
            await Store.SetUnitNameAsync(row.System, row.UnitId, name);
            row.SavedName = name;
            row.Name = name;
            Status = name.Length == 0
                ? $"Removed the name for unit {row.UnitId} on {row.System}."
                : $"Unit {row.UnitId} on {row.System} is now \"{name}\".";
            await LoadExportSourcesAsync();
        }
        catch (Exception ex) { Status = $"Couldn't save the unit name: {ex.Message}"; }
    }

    /// <summary>Systems that have at least one named unit (the "From" box of the export panel).</summary>
    public ObservableCollection<string> ExportSources { get; } = new();
    [ObservableProperty] public partial string? SelectedExportSource { get; set; }
    /// <summary>Trunked systems in the Program tab's current favorites list (the "Into" box).</summary>
    public ObservableCollection<ActivityTrunkChoice> ExportTargets { get; } = new();
    [ObservableProperty] public partial ActivityTrunkChoice? SelectedExportTarget { get; set; }
    [ObservableProperty] public partial bool IsExportOpen { get; set; }
    [ObservableProperty] public partial string ExportHint { get; set; } = "";

    public bool CanExport => SelectedExportSource is not null && SelectedExportTarget is not null;
    partial void OnSelectedExportSourceChanged(string? value)
    {
        OnPropertyChanged(nameof(CanExport));
        // Pick the trunked system with the same name, when there is one.
        if (value is not null && ExportTargets.FirstOrDefault(t => string.Equals(t.Trunk.Name, value, StringComparison.OrdinalIgnoreCase)) is { } match)
            SelectedExportTarget = match;
    }
    partial void OnSelectedExportTargetChanged(ActivityTrunkChoice? value) => OnPropertyChanged(nameof(CanExport));

    [RelayCommand]
    private async Task OpenExport()
    {
        LoadExportTargets();
        await LoadExportSourcesAsync();
        IsExportOpen = true;
    }

    [RelayCommand]
    private void CloseExport() => IsExportOpen = false;

    [RelayCommand]
    private async Task Export()
    {
        if (SelectedExportSource is not { } source || SelectedExportTarget is not { } target) return;
        if (_app.CurrentList is null) { ExportHint = "Open a favorites list on the Program tab first."; return; }
        try
        {
            var n = await UnitIdExport.ExportAsync(Store, source, target.Trunk);
            if (n > 0)
            {
                _app.NotifyListEdited(this);
                Status = $"Added or renamed {n} unit ID{(n == 1 ? "" : "s")} in \"{target.Label}\". " +
                         "Go to the Program tab and click \"Save to card\" to write them to the SD card.";
            }
            else Status = $"\"{target.Label}\" already has every named unit from {source}; nothing changed.";
            IsExportOpen = false;
        }
        catch (Exception ex) { Status = $"Export failed: {ex.Message}"; }
    }

    private void LoadExportTargets()
    {
        var keep = SelectedExportTarget?.Trunk;
        ExportTargets.Clear();
        foreach (var t in _app.CurrentList?.TrunkSystems ?? Enumerable.Empty<Core.Favorites.TrunkSystem>())
            ExportTargets.Add(new ActivityTrunkChoice(t));
        SelectedExportTarget = ExportTargets.FirstOrDefault(t => t.Trunk == keep) ?? ExportTargets.FirstOrDefault();
        ExportHint = _app.CurrentList is null
            ? "No favorites list is open. Open your SD card on the Program tab and pick a list first."
            : ExportTargets.Count == 0
                ? $"The favorites list \"{_app.CurrentEntry?.UserName}\" has no trunked systems. Unit IDs can only be added to trunked systems."
                : $"Names go into the favorites list \"{_app.CurrentEntry?.UserName}\" (open on the Program tab).";
    }

    private async Task LoadExportSourcesAsync()
    {
        try
        {
            var names = await Store.GetUnitNamesAsync();
            var keep = SelectedExportSource;
            ExportSources.Clear();
            foreach (var s in names.Select(n => n.System).Distinct()) ExportSources.Add(s);
            SelectedExportSource = ExportSources.Contains(keep ?? "") ? keep : ExportSources.FirstOrDefault();
        }
        catch (Exception ex) { Status = $"Couldn't read unit names: {ex.Message}"; }
    }

    // ------------------------------------------------------------------ refresh + database info

    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial string DatabasePath { get; set; } = "";
    [ObservableProperty] public partial string DatabaseSizeText { get; set; } = "";
    [ObservableProperty] public partial DateTime? LastRefreshed { get; set; }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        _debounce?.Cancel();
        await _refreshGate.WaitAsync();
        try
        {
            await LoadSystemsAsync();
            await LoadHitsAsync();
            await LoadReportsAsync();
            var (from, to) = GetDateRange();
            var units = await Store.UnitsHeardAsync(SystemFilter, from, to);
            var selectedUnit = SelectedUnit is { } su ? (su.System, su.UnitId) : default;
            Units.Clear();
            foreach (var u in units) Units.Add(new ActivityUnitRow(u));
            SelectedUnit = Units.FirstOrDefault(u => (u.System, u.UnitId) == selectedUnit);
            await LoadExportSourcesAsync();
            UpdateDatabaseInfo();
            LastRefreshed = _now();
        }
        catch (Exception ex) { Status = $"Couldn't read the activity database: {ex.Message}"; }
        finally { _refreshGate.Release(); }
    }

    private async Task LoadSystemsAsync()
    {
        var all = await Store.SystemSummariesAsync();
        var names = all.Select(s => s.System).Where(s => !string.IsNullOrWhiteSpace(s)).OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (names.SequenceEqual(Systems.Skip(1))) return;
        var keep = SelectedSystem;
        _suspendAutoRefresh = true;
        try
        {
            Systems.Clear();
            Systems.Add(AllSystems);
            foreach (var n in names) Systems.Add(n);
            SelectedSystem = Systems.Contains(keep) ? keep : AllSystems;
        }
        finally { _suspendAutoRefresh = false; }
    }

    private void UpdateDatabaseInfo()
    {
        try
        {
            DatabasePath = Store.DatabasePath;
            long size = 0;
            foreach (var f in new[] { DatabasePath, DatabasePath + "-wal" })
                if (File.Exists(f)) size += new FileInfo(f).Length;
            DatabaseSizeText = ActivityFormat.FileSize(size);
        }
        catch (Exception ex) { DatabaseSizeText = $"size unknown ({ex.Message})"; }
    }

    /// <summary>Debounced refresh (no-op when the test constructor was given no dispatcher).</summary>
    private void ScheduleRefresh(TimeSpan delay)
    {
        if (_post is null) return;
        _debounce?.Cancel();
        var cts = new CancellationTokenSource();
        _debounce = cts;
        _ = Task.Run(async () =>
        {
            try { if (delay > TimeSpan.Zero) await Task.Delay(delay, cts.Token); }
            catch (OperationCanceledException) { return; }
            if (!cts.IsCancellationRequested) _post(() => _ = RefreshAsync());
        });
    }

    // ------------------------------------------------------------------ live session wiring

    private void Subscribe()
    {
        if (_subscribed is not null) _subscribed.HitLogged -= OnHitLogged;
        _subscribed = _app.Live;
        _subscribed.HitLogged += OnHitLogged;
    }

    /// <summary>Raised on the polling thread: only schedules a (debounced, UI-thread) refresh.</summary>
    private void OnHitLogged(StationHit hit) => ScheduleRefresh(RefreshDebounce);

    private void OnAppPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppServices.Live): // settings reloaded: a new session (and maybe a new database)
                Subscribe();
                UpdateDatabaseInfo();
                ScheduleRefresh(TimeSpan.Zero);
                break;
            case nameof(AppServices.CurrentList):
                LoadExportTargets();
                break;
        }
    }
}
