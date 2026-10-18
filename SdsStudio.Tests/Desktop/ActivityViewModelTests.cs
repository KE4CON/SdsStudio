using SdsStudio.Core.Favorites;
using SdsStudio.Desktop;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Settings;
using SdsStudio.Tests.Core;

namespace SdsStudio.Tests.Desktop;

/// <summary>Activity tab view-model against a real (temp) SQLite activity store. No UI is created.</summary>
public sealed class ActivityViewModelTests : IAsyncLifetime
{
    /// <summary>"Now" for every test: Sunday 2026-10-18 at noon.</summary>
    private static readonly DateTime Now = new(2026, 10, 18, 12, 0, 0);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "SdsStudioActivityVm-" + Guid.NewGuid().ToString("N"));
    private AppServices _app = null!;

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(_dir);
        var store = new SettingsStore(_dir);
        store.Update(s => s with { Activity = new ActivitySettings { DatabasePath = Path.Combine(_dir, "activity.db") } });
        _app = new AppServices(store);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
    }

    private ActivityViewModel Vm(ActivityRecordingPlayer? player = null) => new(_app, post: null, now: () => Now, player: player);

    private static Hit H(DateTime start, double seconds, string system, string channel, string tgid = "", string freq = "",
        int? unit = null, string? transcript = null, string? recording = null, string dept = "Dept") =>
        new(start, start.AddSeconds(seconds), "List", system, dept, channel, freq, tgid, "Law Dispatch")
        {
            UnitId = unit, Transcript = transcript, RecordingPath = recording, ScannerName = "SDS200",
        };

    private Task Insert(params Hit[] hits) => _app.Live.Activity.InsertManyAsync(hits);

    [Fact]
    public async Task Date_range_presets_filter_hits()
    {
        await Insert(
            H(Now.AddHours(-1), 5, "Sys A", "Today 1"),
            H(Now.AddHours(-2), 5, "Sys A", "Today 2"),
            H(Now.AddDays(-3), 5, "Sys A", "Three days ago"),
            H(Now.AddDays(-20), 5, "Sys A", "Twenty days ago"),
            H(Now.AddDays(-60), 5, "Sys A", "Two months ago"));
        var vm = Vm();

        vm.SelectedRangeIndex = (int)ActivityRange.Today;
        await vm.RefreshAsync();
        Assert.Equal(2, vm.TotalCount);
        Assert.Equal(new[] { "Today 1", "Today 2" }, vm.Hits.Select(h => h.Channel)); // newest first

        vm.SelectedRangeIndex = (int)ActivityRange.Last7Days;
        await vm.RefreshAsync();
        Assert.Equal(3, vm.TotalCount);

        vm.SelectedRangeIndex = (int)ActivityRange.Last30Days;
        await vm.RefreshAsync();
        Assert.Equal(4, vm.TotalCount);

        vm.SelectedRangeIndex = (int)ActivityRange.Custom; // defaults to the last 7 days
        vm.CustomFrom = Now.Date.AddDays(-61);
        vm.CustomTo = Now.Date.AddDays(-15);
        await vm.RefreshAsync();
        Assert.Equal(new[] { "Twenty days ago", "Two months ago" }, vm.Hits.Select(h => h.Channel));
        Assert.Equal((Now.Date.AddDays(-61), Now.Date.AddDays(-14)), vm.GetDateRange()); // "To" day included
    }

    [Fact]
    public async Task System_filter_and_text_search_narrow_the_list_and_systems_are_listed()
    {
        await Insert(
            H(Now.AddHours(-1), 5, "County P25", "Fire Dispatch", tgid: "1201"),
            H(Now.AddHours(-2), 5, "County P25", "Sheriff Dispatch", tgid: "2101", transcript: "Engine 3 respond to Oak Street"),
            H(Now.AddHours(-3), 5, "City", "PD Dispatch", freq: "154.4150MHz"));
        var vm = Vm();
        await vm.RefreshAsync();
        Assert.Equal(new[] { ActivityViewModel.AllSystems, "City", "County P25" }, vm.Systems);

        vm.SelectedSystem = "County P25";
        await vm.RefreshAsync();
        Assert.Equal(2, vm.TotalCount);

        vm.SearchText = "oak street"; // matches the transcript, case-insensitively
        await vm.RefreshAsync();
        Assert.Equal("Sheriff Dispatch", Assert.Single(vm.Hits).Channel);

        vm.SelectedSystem = ActivityViewModel.AllSystems;
        vm.SearchText = "154.415";
        await vm.RefreshAsync();
        var row = Assert.Single(vm.Hits);
        Assert.Equal("154.415 MHz", row.FrequencyOrTgid);
    }

    [Fact]
    public async Task Paging_moves_through_the_results()
    {
        var hits = Enumerable.Range(0, 250).Select(i => H(Now.AddMinutes(-i - 1), 3, "Sys", $"Ch {i}")).ToArray();
        await Insert(hits);
        var vm = Vm();
        await vm.RefreshAsync();

        Assert.Equal(250, vm.TotalCount);
        Assert.Equal(3, vm.PageCount);
        Assert.Equal(ActivityViewModel.PageSize, vm.Hits.Count);
        Assert.False(vm.CanGoBack);
        Assert.True(vm.CanGoForward);
        Assert.Equal("Ch 0", vm.Hits[0].Channel);
        Assert.Contains("Page 1 of 3", vm.PageText);

        await vm.NextPageCommand.ExecuteAsync(null);
        await vm.NextPageCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Page);
        Assert.Equal(50, vm.Hits.Count);
        Assert.Equal("Ch 200", vm.Hits[0].Channel);
        Assert.False(vm.CanGoForward);

        await vm.PreviousPageCommand.ExecuteAsync(null);
        Assert.Equal("Ch 100", vm.Hits[0].Channel);
    }

    [Fact]
    public async Task Rows_show_recording_mark_snippet_and_details()
    {
        var longText = new string('x', 200);
        await Insert(
            H(Now.AddMinutes(-1), 12.4, "Sys", "With rec", tgid: "1201", unit: 4501, transcript: longText, recording: "/tmp/none.wav"),
            H(Now.AddMinutes(-2), 75, "Sys", "Plain", freq: "155.4750MHz"));
        var vm = Vm();
        await vm.RefreshAsync();

        var rec = vm.Hits[0];
        Assert.Equal("♪", rec.RecordedMark);
        Assert.True(rec.HasRecording);
        Assert.Equal("TGID 1201", rec.FrequencyOrTgid);
        Assert.Equal("4501", rec.UnitText);
        Assert.Equal("12 s", rec.DurationText);
        Assert.Equal(ActivityHitRow.SnippetLength + 1, rec.Snippet.Length); // cut + "…"
        Assert.Equal(longText, rec.Transcript);

        var plain = vm.Hits[1];
        Assert.Equal("", plain.RecordedMark);
        Assert.Equal("1 min 15 s", plain.DurationText);
        Assert.Equal("155.475 MHz", plain.FrequencyText);

        Assert.False(vm.HasSelection);
        vm.SelectedHit = rec;
        Assert.True(vm.HasSelection);
    }

    [Fact]
    public async Task Reports_fill_busiest_hour_day_and_system_charts()
    {
        var sunday9 = Now.Date.AddHours(9); // 2026-10-18 is a Sunday
        await Insert(
            H(sunday9, 10, "County", "Busy", tgid: "1"),
            H(sunday9.AddMinutes(1), 10, "County", "Busy", tgid: "1"),
            H(sunday9.AddMinutes(2), 10, "County", "Busy", tgid: "1"),
            H(sunday9.AddHours(5), 100, "County", "Long talker", tgid: "2"),
            H(Now.Date.AddDays(-1).AddHours(23), 5, "City", "Night", freq: "154.4150MHz"));
        var vm = Vm();
        await vm.RefreshAsync();

        // By count: Busy (3) first, its bar is full length; others proportional.
        Assert.Equal(new[] { "Busy", "Long talker", "Night" }, vm.TopChannels.Select(b => b.Label));
        Assert.Equal(1.0, vm.TopChannels[0].Fraction);
        Assert.Equal(ActivityBar.HorizontalLength, vm.TopChannels[0].BarLength);
        Assert.Equal("3", vm.TopChannels[0].ValueText);
        Assert.Contains("TGID 1", vm.TopChannels[0].Detail);

        Assert.Equal(24, vm.ByHour.Count);
        Assert.Equal(3, vm.ByHour[9].Value);
        Assert.Equal("09", vm.ByHour[9].Label);
        Assert.Equal(1, vm.ByHour[14].Value);
        Assert.Equal(1, vm.ByHour[23].Value);
        Assert.Equal(0, vm.ByHour[3].BarLength);
        Assert.Equal("", vm.ByHour[3].ShortText); // empty hours stay quiet

        Assert.Equal(7, vm.ByDay.Count);
        Assert.Equal(4, vm.ByDay[(int)DayOfWeek.Sunday].Value);
        Assert.Equal(1, vm.ByDay[(int)DayOfWeek.Saturday].Value);
        Assert.Equal(ActivityBar.VerticalLength, vm.ByDay[(int)DayOfWeek.Sunday].BarLength);

        Assert.Equal(new[] { "County", "City" }, vm.SystemSummaries.Select(s => s.System));
        Assert.Equal("4 hits", vm.SystemSummaries[0].HitsText);
        Assert.Contains("5 hits", vm.ReportSummary);

        // By airtime: the 100-second talker wins.
        vm.MeasureIndex = 1;
        await vm.RefreshAsync();
        Assert.Equal("total airtime", vm.MeasureCaption);
        Assert.Equal("Long talker", vm.TopChannels[0].Label);
        Assert.Equal("1 min 40 s", vm.TopChannels[0].ValueText);
        Assert.Equal("2m", vm.ByHour[14].ShortText);
    }

    [Fact]
    public async Task Unit_names_are_listed_saved_and_exported_to_the_current_list()
    {
        await Insert(
            H(Now.AddMinutes(-1), 4, "Sample P25", "Fire", tgid: "1201", unit: 4501),
            H(Now.AddMinutes(-2), 4, "Sample P25", "Fire", tgid: "1201", unit: 4501),
            H(Now.AddMinutes(-3), 4, "Sample P25", "Fire", tgid: "1201", unit: 4502),
            H(Now.AddMinutes(-4), 4, "Sample P25", "Fire", tgid: "1201"));
        var list = FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));
        _app.CurrentList = list;
        var vm = Vm();
        await vm.RefreshAsync();

        Assert.Equal(new[] { 4501, 4502 }, vm.Units.Select(u => u.UnitId));
        Assert.Equal("2 hits", vm.Units[0].HitsText);

        var row = vm.Units[0];
        Assert.False(row.IsChanged);
        row.Name = "  Engine 3 ";
        Assert.True(row.IsChanged);
        await vm.SaveUnitNameCommand.ExecuteAsync(row);
        Assert.Equal("Engine 3", await _app.Live.Activity.GetUnitNameAsync("Sample P25", 4501));
        Assert.False(row.IsChanged);

        // Export: the trunked system with the same name is picked automatically.
        await vm.OpenExportCommand.ExecuteAsync(null);
        Assert.True(vm.IsExportOpen);
        Assert.Equal("Sample P25", vm.SelectedExportSource);
        Assert.Equal("Sample P25", vm.SelectedExportTarget?.Label);
        Assert.True(vm.CanExport);
        var edited = 0;
        _app.ListEdited += _ => edited++;
        await vm.ExportCommand.ExecuteAsync(null);

        var unit = Assert.Single(UnitIdExport.ReadUnitIds(list.TrunkSystems.Single()));
        Assert.Equal((4501, "Engine 3"), (unit.UnitId!.Value, unit.Name));
        Assert.True(_app.IsDirty);
        Assert.Equal(1, edited);
        Assert.False(vm.IsExportOpen);
        Assert.Contains("Save to card", vm.Status);

        // Clearing the name removes it.
        row.Name = "";
        await vm.SaveUnitNameCommand.ExecuteAsync(row);
        Assert.Null(await _app.Live.Activity.GetUnitNameAsync("Sample P25", 4501));
    }

    [Fact]
    public async Task Export_explains_when_no_list_is_open()
    {
        var vm = Vm();
        await vm.OpenExportCommand.ExecuteAsync(null);
        Assert.Empty(vm.ExportTargets);
        Assert.False(vm.CanExport);
        Assert.Contains("Program tab", vm.ExportHint);
    }

    [Fact]
    public async Task Shows_the_database_path_and_size()
    {
        await Insert(H(Now.AddMinutes(-1), 4, "Sys", "Ch"));
        var vm = Vm();
        await vm.RefreshAsync();
        Assert.Equal(Path.Combine(_dir, "activity.db"), vm.DatabasePath);
        Assert.Matches(@"\d", vm.DatabaseSizeText);
        Assert.Equal(Now, vm.LastRefreshed);
    }

    [Fact]
    public async Task Play_sends_the_recording_to_the_platform_output()
    {
        var wav = Path.Combine(_dir, "rec.wav");
        var samples = Enumerable.Range(0, 2400).Select(i => (short)(i % 100)).ToArray(); // 0.3 s at 8 kHz
        WavWriter.WriteFile(wav, samples, 8000);
        await Insert(H(Now.AddMinutes(-1), 1, "Sys", "Ch", recording: wav));
        var output = new FakeOutput();
        var vm = Vm(new ActivityRecordingPlayer(() => output));
        await vm.RefreshAsync();
        vm.SelectedHit = vm.Hits[0];

        await vm.PlayCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(8000, output.SampleRate);
        Assert.Equal(samples, output.Written);
        Assert.True(output.Stopped);
        Assert.False(vm.IsPlaying);
        Assert.Equal("Playback finished.", vm.Status);
    }

    [Fact]
    public async Task Play_reports_a_missing_recording_file()
    {
        await Insert(H(Now.AddMinutes(-1), 1, "Sys", "Ch", recording: Path.Combine(_dir, "gone.wav")));
        var vm = Vm(new ActivityRecordingPlayer(() => new FakeOutput()));
        await vm.RefreshAsync();
        vm.SelectedHit = vm.Hits[0];
        await vm.PlayCommand.ExecuteAsync(null);
        Assert.Contains("missing", vm.Status);
    }

    [Fact]
    public void ToMono_averages_channels()
    {
        Assert.Equal(new short[] { 15, -5 }, ActivityRecordingPlayer.ToMono(new short[] { 10, 20, 0, -10 }, 2));
    }

    private sealed class FakeOutput : IAudioStreamOutput
    {
        public int SampleRate;
        public readonly List<short> Written = new();
        public bool Stopped;
        public void Start(int sampleRateHz, string? deviceName = null) => SampleRate = sampleRateHz;
        public void Write(short[] pcmFrame) { lock (Written) Written.AddRange(pcmFrame); }
        public void Stop() => Stopped = true;
        public void Dispose() { }
    }
}
