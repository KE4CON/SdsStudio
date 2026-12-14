using SdsStudio.Desktop.Preview;
using SdsStudio.Services.Activity;
using SdsStudio.Services.Audio;
using SdsStudio.Services.Settings;

namespace SdsStudio.Tests.Desktop;

/// <summary>The developer-only screenshot switches used by docs/screenshots/capture.py (standard 1.3.2).</summary>
public class ScreenshotModeTests
{
    [Fact]
    public void Normal_start_is_not_screenshot_mode()
        => Assert.Null(ScreenshotMode.FromArgs(new[] { "/cards/sds200" }));

    [Fact]
    public void Screenshot_mode_refuses_to_run_without_a_throwaway_settings_folder()
        => Assert.Throws<ArgumentException>(() => ScreenshotMode.FromArgs(new[] { "--screenshot", "out.png" }));

    [Fact]
    public void Reads_every_switch()
    {
        var m = ScreenshotMode.FromArgs(new[]
        {
            "--screenshot", "out.png", "--settings-folder", "/tmp/s", "--size", "1300x880", "--scale", "2",
            "--subtab", "Quick Keys", "--scroll-end", "--fake-update", "1.1.0", "--section", "Fire tone-out",
            "--select-row", "2,4", "--expand", "--close-popup", "--tree", "Sample County, Sample P25", "--open-menu", "Import ▾", "--then-click", "Restore", "--repeaterbook-results", "rb.json", "--radioreference-replies", "rr", "--click", "Export names to favorites list…", "--example-activity",
            "--set", "IncidentName=Fox River Flood", "--set", "Note=a=b", "--set-after", "Systems[SARA Network].IsSelected=true", "--step", "Map.Trip.NewStopText=10001,10002", "--step", "Map.Trip.AddStopCommand", "--online-map", "--run", "ImportCommand", "/cards/x",
        })!;
        Assert.Equal(Path.GetFullPath("out.png"), m.OutputPath);
        Assert.Equal("/tmp/s", m.SettingsFolder);
        Assert.Equal(new Avalonia.PixelSize(1300, 880), m.Size);
        Assert.Equal(2, m.Scale);
        Assert.Equal("Quick Keys", m.SubTab);
        Assert.True(m.ScrollEnd);
        Assert.Equal("1.1.0", m.FakeUpdate);
        Assert.Equal("Fire tone-out", m.Section);
        Assert.Equal(new[] { 2, 4 }, m.SelectRows);
        Assert.True(m.Expand);
        Assert.True(m.ClosePopup);
        Assert.Equal(new[] { "Sample County", "Sample P25" }, m.TreeItems);
        Assert.Equal("Import ▾", m.OpenMenu);
        Assert.Equal("Restore", m.ThenClick);
        Assert.Equal("rb.json", m.RepeaterBookResults);
        Assert.Equal("rr", m.RadioReferenceReplies);
        Assert.Equal("Export names to favorites list…", m.Click);
        Assert.True(m.ExampleActivity);
        Assert.Equal(new[] { new KeyValuePair<string, string>("IncidentName", "Fox River Flood"), new KeyValuePair<string, string>("Note", "a=b") }, m.Sets);
        Assert.Equal("ImportCommand", m.Run);
        Assert.Equal(new[] { "Map.Trip.NewStopText=10001,10002", "Map.Trip.AddStopCommand" }, m.Steps);
        Assert.True(m.OnlineMap);
        Assert.Equal(new[] { new KeyValuePair<string, string>("Systems[SARA Network].IsSelected", "true") }, m.SetsAfter);
    }

    [Fact]
    public void Throwaway_settings_have_the_update_check_and_online_map_tiles_off()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sds-shot-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var m = ScreenshotMode.FromArgs(new[] { "--screenshot", "o.png", "--settings-folder", dir })!;
            var s = m.CreateSettings().Load();
            Assert.False(s.Updates.Enabled);
            Assert.False(s.Map.OnlineEnabled);
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void Example_activity_is_the_same_220_hits_every_time_all_inside_the_last_7_days()
    {
        var now = new DateTime(2026, 12, 13, 10, 30, 0);
        var hits = ExampleActivity.Build(now, "/rec");
        Assert.Equal(ExampleActivity.HitCount, hits.Count);
        Assert.All(hits, h => Assert.InRange(h.Start, now.AddDays(-7), now));
        Assert.Equal(hits, ExampleActivity.Build(now, "/rec"));
        var recorded = Assert.Single(hits, h => h.RecordingPath is not null);
        Assert.NotNull(recorded.Transcript);
        Assert.StartsWith("/rec", recorded.RecordingPath);
    }

    [Fact]
    public async Task Example_activity_fills_a_new_database_and_refuses_an_existing_one()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sds-example-" + Guid.NewGuid().ToString("N"));
        try
        {
            var settings = new AppSettings
            {
                Activity = new ActivitySettings { DatabasePath = Path.Combine(dir, "activity.db") },
                Audio = new AudioSettings { RecordingsFolder = Path.Combine(dir, "rec") },
            };
            ExampleActivity.Fill(settings, DateTime.Now);
            using (var store = new ActivityStore(settings.Activity))
                Assert.Equal(ExampleActivity.HitCount, (await store.SearchAsync(new HitQuery { PageSize = 500 })).TotalCount);
            Assert.Single(Directory.GetFiles(Path.Combine(dir, "rec"), "*.wav"));
            Assert.Throws<InvalidOperationException>(() => ExampleActivity.Fill(settings, DateTime.Now));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
