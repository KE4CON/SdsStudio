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
///     [--section &lt;title&gt;] [--select-row &lt;n[,n…]&gt;] [--expand] [--close-popup] [--click &lt;button or menu text&gt;] [--set Name=Value …] [--run CommandName] [--example-activity] [--scroll-end] [--fake-update &lt;version&gt;] [--size WxH] [--scale N] [card-path]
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
    public const string SetSwitch = "--set";
    public const string RunSwitch = "--run";
    public const string ExpandSwitch = "--expand";
    public const string ClosePopupSwitch = "--close-popup";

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

    /// <summary>Rows (counting from 0) to select in the longest visible list of the window being pictured,
    /// e.g. "0" (one hit on the Hits tab) or "2,4" (two rows of a list that allows several).</summary>
    public IReadOnlyList<int> SelectRows { get; init; } = Array.Empty<int>();

    /// <summary>Close the pop-up window after <see cref="Run"/>, so the picture shows the main window with
    /// the result (e.g. the Program tab after "Apply all safe changes").</summary>
    public bool ClosePopup { get; init; }

    /// <summary>Open every visible fold-out section (Expander) of the window being pictured.</summary>
    public bool Expand { get; init; }

    /// <summary>Example values for the open pop-up window's fields, as view-model property = value
    /// (each from one <c>--set Name=Value</c>), e.g. IncidentName=Fox River Flood. Applied once the window is open.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Sets { get; init; } = Array.Empty<KeyValuePair<string, string>>();

    /// <summary>A command on the open window's view-model to run after <see cref="Sets"/>, by its property
    /// name, e.g. ImportCommand (the Import button, for an "after an import" picture).</summary>
    public string? Run { get; init; }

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
            SelectRows = (Arg(SelectRowSwitch) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(r => int.TryParse(r, out var row) && row >= 0 ? row : throw new ArgumentException($"{SelectRowSwitch} takes row numbers such as 0 or 2,4."))
                .ToList(),
            Expand = args.Contains(ExpandSwitch), ClosePopup = args.Contains(ClosePopupSwitch),
            Sets = args.Select((a, i) => (a, i)).Where(x => x.a == SetSwitch && x.i + 1 < args.Count)
                .Select(x => args[x.i + 1].Split('=', 2)).Where(kv => kv.Length == 2)
                .Select(kv => new KeyValuePair<string, string>(kv[0], kv[1])).ToList(),
            Run = Arg(RunSwitch),
        };
    }

    /// <summary>Arguments this mode consumes (with their values), so the card path is found among the rest.</summary>
    public static readonly string[] SwitchesWithValues = { Switch, SettingsSwitch, SizeSwitch, ScaleSwitch, SubTabSwitch, FakeUpdateSwitch, SectionSwitch,
        ClickSwitch, SelectRowSwitch, SetSwitch, RunSwitch };
    // (--expand, --close-popup, --example-activity and --scroll-end take no value.)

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
            // A click may have opened a pop-up window: give it time to open, fill in its example values,
            // then let it draw before the picture.
            DispatcherTimer.RunOnce(() =>
            {
                try { Finish(Target(window, desktop)); }
                catch (Exception ex) { Console.Error.WriteLine($"Screenshot scene setup failed: {ex.Message}"); }
                DispatcherTimer.RunOnce(() =>
                {
                    if (ClosePopup && Target(window, desktop) is { } popup && popup != window) popup.Close();
                    DispatcherTimer.RunOnce(() => Save(Target(window, desktop), desktop), ClosePopup ? SettleTime : TimeSpan.FromMilliseconds(1));
                }, SettleTime);
            }, Sets.Count > 0 || Run is not null || SelectRows.Count > 0 || Expand ? SettleTime : TimeSpan.FromMilliseconds(1));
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
        if (Click is { } text) ClickNamed(window, text);
        if (ScrollEnd)
        {
            var scroller = window.GetVisualDescendants().OfType<ScrollViewer>()
                .Where(v => v.IsEffectivelyVisible).OrderByDescending(v => v.Extent.Height).FirstOrDefault();
            scroller?.ScrollToEnd();
        }
    }

    /// <summary>Clicks the visible button, or the choice in a visible button's drop-down menu, with this text.</summary>
    private static void ClickNamed(Window window, string text)
    {
        var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
        // A choice in a button's drop-down menu (e.g. Export ▾ → ICS 205 …) is clicked without opening the menu.
        if (buttons.Select(b => b.Flyout).OfType<MenuFlyout>().SelectMany(f => f.Items.OfType<MenuItem>())
                .FirstOrDefault(m => string.Equals(m.Header as string, text, StringComparison.OrdinalIgnoreCase)) is { } item)
        {
            if (item.Command is { } itemCommand) itemCommand.Execute(item.CommandParameter);
            else item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            return;
        }
        var button = buttons.FirstOrDefault(b => string.Equals(b.Content as string, text, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"No visible button or menu choice named '{text}'.");
        // Run the button's command as a click would (raising Click alone does not run a bound command).
        if (button.Command is { } command) command.Execute(button.CommandParameter);
        else button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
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

    /// <summary>The window the picture is of: the newest open pop-up window, else the main window.</summary>
    private static Window Target(Window main, IClassicDesktopStyleApplicationLifetime desktop) =>
        desktop.Windows.LastOrDefault(w => w != main && w.IsVisible) ?? main;

    /// <summary>The steps done on the window being pictured (the pop-up, if one opened): rows, fold-outs,
    /// example values and a command.</summary>
    private void Finish(Window window)
    {
        if (SelectRows.Count > 0)
        {
            var list = window.GetVisualDescendants().OfType<ListBox>().Where(l => l.IsEffectivelyVisible)
                .OrderByDescending(l => l.ItemCount).FirstOrDefault()
                ?? throw new InvalidOperationException("No visible list to select a row in.");
            if (SelectRows.Max() >= list.ItemCount) throw new InvalidOperationException($"The list has only {list.ItemCount} rows.");
            if (SelectRows.Count == 1) list.SelectedIndex = SelectRows[0];
            else foreach (var index in SelectRows) list.Selection.Select(index);
            list.ScrollIntoView(SelectRows[0]);
        }
        if (Expand)
            foreach (var expander in window.GetVisualDescendants().OfType<Expander>().Where(e => e.IsEffectivelyVisible))
                expander.IsExpanded = true;
        ApplySets(window);
    }

    /// <summary>Sets each <see cref="Sets"/> value on the window's view-model (text, number or true/false),
    /// then runs <see cref="Run"/>.</summary>
    private void ApplySets(Window window)
    {
        foreach (var (name, text) in Sets)
        {
            var vm = window.DataContext ?? throw new InvalidOperationException("The window has no view-model.");
            var property = vm.GetType().GetProperty(name)
                ?? throw new InvalidOperationException($"{vm.GetType().Name} has no property '{name}'.");
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            property.SetValue(vm, type == typeof(string) ? text
                : Convert.ChangeType(text, type, System.Globalization.CultureInfo.InvariantCulture));
        }
        if (Run is { } commandName)
        {
            var vm = window.DataContext ?? throw new InvalidOperationException("The window has no view-model.");
            if (vm.GetType().GetProperty(commandName)?.GetValue(vm) is not System.Windows.Input.ICommand command)
                throw new InvalidOperationException($"{vm.GetType().Name} has no command '{commandName}'.");
            command.Execute(null);
        }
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
