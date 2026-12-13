using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.Updates;
using SdsStudio.Services.Settings;

namespace SdsStudio.Desktop.Preview;

/// <summary>
/// DEVELOPER-ONLY screenshot mode for the guides (KE4CON Engineering Standard 1.3.2, "Screenshots"):
///   SdsStudio --screenshot &lt;out.png&gt; --settings-folder &lt;empty temp folder&gt; [--tab &lt;header&gt;] [--subtab &lt;header&gt;]
///     [--section &lt;title&gt;] [--select-row &lt;n&gt;] [--click &lt;button text&gt;] [--example-activity] [--scroll-end] [--fake-update &lt;version&gt;] [--size WxH] [--scale N] [card-path]
/// Runs the real main window on a throw-away settings folder (never the user's), with the update check
/// and online map tiles off, waits until the window has drawn, renders it at the scale chosen by --scale (default 1), saves the PNG and exits. Driven by docs/screenshots/capture.py and
/// docs/internal/screenshots/shotlist.json — not shown in any user-facing help.
/// </summary>
public sealed class ScreenshotMode
{
    public const string Switch = "--screenshot";
    public const string SettingsSwitch = "--settings-folder";
    public const string SizeSwitch = "--size";
    public const string ScaleSwitch = "--scale";
    public const string SubTabSwitch = "--subtab";
    public const string ScrollEndSwitch = "--scroll-end";
    public const string FakeUpdateSwitch = "--fake-update";
    public const string SectionSwitch = "--section";
    public const string ExampleActivitySwitch = "--example-activity";
    public const string ClickSwitch = "--click";
    public const string SelectRowSwitch = "--select-row";

    /// <summary>Longest wait for the window to settle before the picture is taken anyway.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(3);

    public required string OutputPath { get; init; }
    public required string SettingsFolder { get; init; }
    public PixelSize? Size { get; init; }

    /// <summary>Picture pixels per window pixel. SDS Studio's guides crop and blank areas by pixel
    /// position measured at 1, so the shot list asks for 1 (standard 1.3.2 allows keeping a project's scale).</summary>
    public double Scale { get; init; } = 1;

    /// <summary>A tab inside the open tab to select (by its header), e.g. "Quick Keys" or "Phone alerts (ntfy)".</summary>
    public string? SubTab { get; init; }

    /// <summary>Scroll the open tab's scroll area to the bottom (for the lower half of a long page).</summary>
    public bool ScrollEnd { get; init; }

    /// <summary>Show the "new version available" bar as if this version had been released (no network).</summary>
    public string? FakeUpdate { get; init; }

    /// <summary>An entry to select in the open page's section list, by its title — e.g. Scanner Settings'
    /// "Fire tone-out". Matches the first visible list whose items have a <c>Title</c> equal to it.</summary>
    public string? Section { get; init; }

    /// <summary>Fill the throw-away activity database with made-up hits first (<see cref="ExampleActivity"/>).</summary>
    public bool ExampleActivity { get; init; }

    /// <summary>A visible button to click once the page is open, by its text, e.g. "Export names to favorites list…".</summary>
    public string? Click { get; init; }

    /// <summary>Row (counting from 0) to select in the longest visible list, e.g. one hit on the Hits tab.</summary>
    public int? SelectRow { get; init; }

    /// <summary>The screenshot options when <see cref="Switch"/> is present; null for a normal start.</summary>
    public static ScreenshotMode? FromArgs(IReadOnlyList<string> args)
    {
        string? Arg(string name)
        {
            int i = args.ToList().IndexOf(name);
            return i >= 0 && i + 1 < args.Count ? args[i + 1] : null;
        }
        if (Arg(Switch) is not { } output) return null;
        string folder = Arg(SettingsSwitch)
            ?? throw new ArgumentException($"{Switch} needs {SettingsSwitch} <folder> so the user's settings are never touched.");
        PixelSize? size = null;
        if (Arg(SizeSwitch) is { } wh && wh.Split('x') is [var w, var h]
            && int.TryParse(w, out int width) && int.TryParse(h, out int height))
            size = new PixelSize(width, height);
        double scale = double.TryParse(Arg(ScaleSwitch), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var sc) && sc > 0 ? sc : 1;
        return new ScreenshotMode
        {
            OutputPath = Path.GetFullPath(output), SettingsFolder = folder, Size = size, Scale = scale,
            SubTab = Arg(SubTabSwitch), ScrollEnd = args.Contains(ScrollEndSwitch), FakeUpdate = Arg(FakeUpdateSwitch),
            Section = Arg(SectionSwitch), ExampleActivity = args.Contains(ExampleActivitySwitch), Click = Arg(ClickSwitch),
            SelectRow = int.TryParse(Arg(SelectRowSwitch), out var row) && row >= 0 ? row : null,
        };
    }

    /// <summary>Arguments this mode consumes (with their values), so the card path is found among the rest.</summary>
    public static readonly string[] SwitchesWithValues = { Switch, SettingsSwitch, SizeSwitch, ScaleSwitch, SubTabSwitch, FakeUpdateSwitch, SectionSwitch,
        ClickSwitch, SelectRowSwitch };

    /// <summary>A settings store in the throw-away folder, with network-touching features off.</summary>
    public SettingsStore CreateSettings()
    {
        Directory.CreateDirectory(SettingsFolder);
        var store = new SettingsStore(SettingsFolder);
        store.Update(s => s with
        {
            Updates = s.Updates with { Enabled = false },
            Map = s.Map with { OnlineEnabled = false },
        });
        if (ExampleActivity) Preview.ExampleActivity.Fill(store.Load(), DateTime.Now);
        return store;
    }

    /// <summary>Sizes the window, then saves the picture once it has drawn and exits.</summary>
    public void Attach(Window window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (Size is { } size) { window.Width = size.Width; window.Height = size.Height; }
        window.Opened += (_, _) => DispatcherTimer.RunOnce(() =>
        {
            try { Arrange(window); }
            catch (Exception ex) { Console.Error.WriteLine($"Screenshot scene setup failed: {ex.Message}"); }
            DispatcherTimer.RunOnce(() => Save(window, desktop), SettleTime);
        }, SettleTime);
    }

    /// <summary>Puts the window into the state the picture needs (sub-tab, scroll position, update bar).</summary>
    private void Arrange(Window window)
    {
        if (FakeUpdate is { } version && window.DataContext is MainViewModel vm)
        {
            vm.Updates.Available = new UpdateInfo(version,
                new Uri($"https://github.com/KE4CON/SdsStudio/releases/tag/v{version}"), "");
            vm.Updates.IsVisible = true;
        }
        if (SubTab is { } header)
        {
            var tab = window.GetVisualDescendants().OfType<TabItem>()
                .FirstOrDefault(t => t.IsEffectivelyVisible && string.Equals(t.Header as string, header, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"No visible tab named '{header}'.");
            tab.IsSelected = true;
        }
        if (Section is { } title) SelectSection(window, title);
        if (SelectRow is { } index)
        {
            var list = window.GetVisualDescendants().OfType<ListBox>().Where(l => l.IsEffectivelyVisible)
                .OrderByDescending(l => l.ItemCount).FirstOrDefault()
                ?? throw new InvalidOperationException("No visible list to select a row in.");
            if (index >= list.ItemCount) throw new InvalidOperationException($"The list has only {list.ItemCount} rows.");
            list.SelectedIndex = index;
            list.ScrollIntoView(index);
        }
        if (Click is { } text)
        {
            var button = window.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, text, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"No visible button named '{text}'.");
            // Run the button's command as a click would (raising Click alone does not run a bound command).
            if (button.Command is { } command) command.Execute(button.CommandParameter);
            else button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }
        if (ScrollEnd)
        {
            var scroller = window.GetVisualDescendants().OfType<ScrollViewer>()
                .Where(v => v.IsEffectivelyVisible).OrderByDescending(v => v.Extent.Height).FirstOrDefault();
            scroller?.ScrollToEnd();
        }
    }

    /// <summary>Selects the list entry whose <c>Title</c> property equals <paramref name="title"/>.</summary>
    private static void SelectSection(Window window, string title)
    {
        foreach (var list in window.GetVisualDescendants().OfType<ListBox>().Where(l => l.IsEffectivelyVisible))
        {
            var match = list.Items.Cast<object?>().FirstOrDefault(item =>
                item?.GetType().GetProperty("Title")?.GetValue(item) is string t
                && string.Equals(t, title, StringComparison.OrdinalIgnoreCase));
            if (match is null) continue;
            list.SelectedItem = match;
            return;
        }
        throw new InvalidOperationException($"No visible section named '{title}'.");
    }

    private void Save(Window window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        try
        {
            var pixels = new PixelSize((int)Math.Round(window.Bounds.Width * Scale), (int)Math.Round(window.Bounds.Height * Scale));
            using var rtb = new RenderTargetBitmap(pixels, new Vector(96 * Scale, 96 * Scale));
            rtb.Render(window);
            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath)!);
            rtb.Save(OutputPath, PngBitmapEncoderOptions.Default);
            Console.WriteLine($"Saved {OutputPath} ({pixels.Width}x{pixels.Height})");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Screenshot failed: {ex.Message}");
            Environment.ExitCode = 1;
        }
        finally { desktop.Shutdown(); }
    }
}
