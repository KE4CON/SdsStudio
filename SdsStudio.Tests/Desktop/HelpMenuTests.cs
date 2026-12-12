using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services;

namespace SdsStudio.Tests.Desktop;

/// <summary>
/// KE4CON Engineering Standard: every program has a visible Help menu or button in its main window with
/// User Manual (online), What's new and About, and the manual address is one named constant. These tests
/// keep it from being forgotten or quietly removed.
/// </summary>
public class HelpMenuTests
{
    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "SdsStudio.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(new[] { dir!.FullName }.Concat(parts).ToArray());
    }

    [Fact]
    public void Main_window_has_a_help_button_with_the_three_entries()
    {
        string xaml = File.ReadAllText(RepoFile("SdsStudio.Desktop", "Views", "MainWindow.axaml"));
        Assert.Contains("x:Name=\"HelpButton\"", xaml);
        Assert.Contains("Header=\"User Manual (online)\" Command=\"{Binding Preferences.OpenManualCommand}\"", xaml);
        Assert.Contains("Header=\"What's new\" Command=\"{Binding Preferences.OpenWhatsNewCommand}\"", xaml);
        Assert.Contains("Header=\"About SDS Studio\"", xaml);
    }

    [Fact]
    public void Manual_addresses_point_at_the_published_web_manual()
    {
        Assert.Equal("https://ke4con.github.io/SdsStudio/", AppInfo.ManualUrl);
        Assert.Equal(AppInfo.ManualUrl + "#cl-1", AppInfo.WhatsNewUrl);
    }

    [Fact]
    public async Task Help_commands_open_the_manual_and_whats_new_in_the_browser()
    {
        await using var t = TempApp.Create(s => s);
        var opened = new List<string>();
        var vm = new PreferencesViewModel(t.App, null, opened.Add);
        vm.OpenManualCommand.Execute(null);
        vm.OpenWhatsNewCommand.Execute(null);
        Assert.Equal(new[] { AppInfo.ManualUrl, AppInfo.WhatsNewUrl }, opened);
    }

    [Fact]
    public void Web_reader_changelog_anchor_is_cl_1()
    {
        // WhatsNewUrl relies on the reader giving the Change Log section the id "cl-1".
        string reader = File.ReadAllText(RepoFile("docs", "build_reader.py"));
        Assert.Contains("\"id\": \"cl-1\"", reader);
    }
}
