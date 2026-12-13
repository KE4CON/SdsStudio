using SdsStudio.Desktop.Preview;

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
            "--subtab", "Quick Keys", "--scroll-end", "--fake-update", "1.1.0", "--section", "Fire tone-out", "/cards/x",
        })!;
        Assert.Equal(Path.GetFullPath("out.png"), m.OutputPath);
        Assert.Equal("/tmp/s", m.SettingsFolder);
        Assert.Equal(new Avalonia.PixelSize(1300, 880), m.Size);
        Assert.Equal(2, m.Scale);
        Assert.Equal("Quick Keys", m.SubTab);
        Assert.True(m.ScrollEnd);
        Assert.Equal("1.1.0", m.FakeUpdate);
        Assert.Equal("Fire tone-out", m.Section);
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
}
