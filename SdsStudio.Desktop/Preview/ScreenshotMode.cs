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
///     [--section &lt;title&gt;] [--select-row &lt;n[,n…]&gt;] [--expand] [--close-popup] [--tree &lt;name,name…&gt;] [--open-menu &lt;button text&gt;] [--click &lt;button or menu text&gt;] [--set Name=Value …] [--set-after Name=Value …] [--step &lt;step&gt; …] [--online-map] [--run CommandName] [--then-click &lt;button text&gt;] [--repeaterbook-results &lt;export.json&gt;] [--radioreference-replies &lt;folder&gt;] [--example-activity] [--scroll-end] [--fake-update &lt;version&gt;] [--size WxH] [--scale N] [card-path]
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
    public const string SetAfterSwitch = "--set-after";
    public const string StepSwitch = "--step";
    public const string OnlineMapSwitch = "--online-map";
    public const string RunSwitch = "--run";
    public const string ExpandSwitch = "--expand";
    public const string ClosePopupSwitch = "--close-popup";
    public const string TreeSwitch = "--tree";
    public const string OpenMenuSwitch = "--open-menu";
    public const string ThenClickSwitch = "--then-click";
    public const string RepeaterBookResultsSwitch = "--repeaterbook-results";
    public const string RadioReferenceRepliesSwitch = "--radioreference-replies";

    /// <summary>Longest wait for the window to settle before the picture is taken anyway.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan MapTileTime = TimeSpan.FromSeconds(12);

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

    /// <summary>Items to select in the open page's tree, by name, e.g. "Sample County,Sample P25" (the
    /// Program tab's systems and departments). An item matches by its Label, Name or Title, or when its
    /// Label starts with the name and two spaces (as in "Sample P25  [P25Standard]").</summary>
    public IReadOnlyList<string> TreeItems { get; init; } = Array.Empty<string>();

    /// <summary>A button to click after <see cref="Run"/>, in the newest pop-up (a question the command asked,
    /// e.g. "Restore"); the picture is then of whatever window is newest.</summary>
    public string? ThenClick { get; init; }

    /// <summary>A saved RepeaterBook export (test data, e.g. SdsStudio.Tests/Fixtures/RepeaterBook/export_mchenry.json)
    /// shown as search results in the Import from RepeaterBook window — no call to RepeaterBook is made.</summary>
    public string? RepeaterBookResults { get; init; }

    /// <summary>A folder of saved RadioReference replies (the test fixtures): the open Import from
    /// RadioReference window talks to <see cref="RadioReferenceReplay"/> instead of RadioReference.</summary>
    public string? RadioReferenceReplies { get; init; }

    /// <summary>A button whose drop-down menu to show open, by its text, e.g. "Import ▾".</summary>
    public string? OpenMenu { get; init; }

    /// <summary>Close the pop-up window after <see cref="Run"/>, so the picture shows the main window with
    /// the result (e.g. the Program tab after "Apply all safe changes").</summary>
    public bool ClosePopup { get; init; }

    /// <summary>Open every visible fold-out section (Expander) of the window being pictured.</summary>
    public bool Expand { get; init; }

    /// <summary>Example values for the open pop-up window's fields, as view-model property = value
    /// (each from one <c>--set Name=Value</c>), e.g. IncidentName=Fox River Flood. Applied once the window is open.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Sets { get; init; } = Array.Empty<KeyValuePair<string, string>>();

    /// <summary>Like <see cref="Sets"/>, but applied after <see cref="Run"/> has finished (e.g. picking rows a
    /// look-up filled in), from <c>--set-after Name=Value</c>.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> SetsAfter { get; init; } = Array.Empty<KeyValuePair<string, string>>();

    /// <summary>Steps done in order on the main window's view-model once the page is open (each from one
    /// <c>--step</c>): "Path=Value" sets a value, "PathCommand" runs a command (waiting for it to finish),
    /// "Path.Method(arg)" calls a method with one text or latitude,longitude argument — e.g.
    /// Map.Trip.NewStopText=10001,10002 then Map.Trip.AddStopCommand then Map.Trip.FindCommand.</summary>
    public IReadOnlyList<string> Steps { get; init; } = Array.Empty<string>();

    /// <summary>Leave the map's online tiles on (OpenStreetMap), so a map picture shows streets when the
    /// computer can reach the tile server; without it, or offline, the map shows its grid only. The tiles
    /// are fetched into the throw-away cache folder, following the OSM tile usage policy as always.</summary>
    public bool OnlineMap { get; init; }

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
            OpenMenu = Arg(OpenMenuSwitch), ThenClick = Arg(ThenClickSwitch), RepeaterBookResults = Arg(RepeaterBookResultsSwitch),
            RadioReferenceReplies = Arg(RadioReferenceRepliesSwitch),
            TreeItems = (Arg(TreeSwitch) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Sets = Pairs(args, SetSwitch),
            SetsAfter = Pairs(args, SetAfterSwitch),
            Steps = args.Select((a, i) => (a, i)).Where(x => x.a == StepSwitch && x.i + 1 < args.Count).Select(x => args[x.i + 1]).ToList(),
            OnlineMap = args.Contains(OnlineMapSwitch),
            Run = Arg(RunSwitch),
        };
    }

    /// <summary>Every "Name=Value" given after <paramref name="sw"/>.</summary>
    private static List<KeyValuePair<string, string>> Pairs(IReadOnlyList<string> args, string sw) =>
        args.Select((a, i) => (a, i)).Where(x => x.a == sw && x.i + 1 < args.Count)
            .Select(x => args[x.i + 1].Split('=', 2)).Where(kv => kv.Length == 2)
            .Select(kv => new KeyValuePair<string, string>(kv[0], kv[1])).ToList();

    /// <summary>Arguments this mode consumes (with their values), so the card path is found among the rest.</summary>
    public static readonly string[] SwitchesWithValues = { Switch, SettingsSwitch, SizeSwitch, ScaleSwitch, SubTabSwitch, FakeUpdateSwitch, SectionSwitch,
        ClickSwitch, SelectRowSwitch, SetSwitch, SetAfterSwitch, StepSwitch, RunSwitch, TreeSwitch, OpenMenuSwitch, ThenClickSwitch, RepeaterBookResultsSwitch,
        RadioReferenceRepliesSwitch };
    // (--expand, --close-popup, --example-activity, --online-map and --scroll-end take no value.)

    /// <summary>A settings store in the throw-away folder, with network-touching features off.</summary>
    public SettingsStore CreateSettings()
    {
        Directory.CreateDirectory(SettingsFolder);
        var store = new SettingsStore(SettingsFolder);
        store.Update(s => s with
        {
            Updates = s.Updates with { Enabled = false },
            Map = s.Map with { OnlineEnabled = OnlineMap },
        });
        if (ExampleActivity) Preview.ExampleActivity.Fill(store.Load(), DateTime.Now);
        return store;
    }

    /// <summary>Sizes the window, then saves the picture once it has drawn and exits.</summary>
    public void Attach(Window window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (Size is { } size) { window.Width = size.Width; window.Height = size.Height; }
        // Pop-ups are drawn inside the window in screenshot mode (Program.cs), so a tooltip under the resting
        // mouse pointer would land in the picture: no tooltips.
        ToolTip.SetServiceEnabled(window, false);
        window.Opened += (_, _) => DispatcherTimer.RunOnce(async () =>
        {
            try { Arrange(window); await RunStepsAsync(window); }
            catch (Exception ex) { Console.Error.WriteLine($"Screenshot scene setup failed: {ex.Message}"); }
            // A click may have opened a pop-up window: give it time to open, fill in its example values,
            // then let it draw before the picture.
            DispatcherTimer.RunOnce(() =>
            {
                try { Finish(Target(window, desktop)); }
                catch (Exception ex) { Console.Error.WriteLine($"Screenshot scene setup failed: {ex.Message}"); }
                DispatcherTimer.RunOnce(() =>
                {
                    try
                    {
                        // A question window the command opened (e.g. "Restore just this list?"): answer it.
                        SetValues(Target(window, desktop), SetsAfter);
                        if (ThenClick is { } answer) ClickNamed(Target(window, desktop), answer);
                        // Fold-outs are opened last, so ones that appear after --run (e.g. a preview's
                        // "Show the changes") are opened too.
                        if (Expand)
                            foreach (var expander in Target(window, desktop).GetVisualDescendants().OfType<Expander>().Where(e => e.IsEffectivelyVisible))
                                expander.IsExpanded = true;
                        if (ClosePopup && Target(window, desktop) is { } popup && popup != window) popup.Close();
                    }
                    catch (Exception ex) { Console.Error.WriteLine($"Screenshot scene setup failed: {ex.Message}"); }
                    // Online map tiles take a few seconds to arrive.
                    DispatcherTimer.RunOnce(() => Save(Target(window, desktop), desktop),
                        OnlineMap ? MapTileTime
                        : ClosePopup || ThenClick is not null || Expand || SetsAfter.Count > 0 ? SettleTime : TimeSpan.FromMilliseconds(1));
                }, SettleTime);
            }, Sets.Count > 0 || Run is not null || SelectRows.Count > 0 ? SettleTime : TimeSpan.FromMilliseconds(1));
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
        if (TreeItems.Count > 0) SelectTreeItems(window, TreeItems);
        if (Click is { } text) ClickNamed(window, text);
        if (OpenMenu is { } menu)
        {
            var button = window.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.IsEffectivelyVisible && b.Flyout is not null && string.Equals(b.Content as string, menu, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"No visible drop-down button named '{menu}'.");
            button.Flyout!.ShowAt(button);
        }
        if (ScrollEnd)
        {
            var scroller = window.GetVisualDescendants().OfType<ScrollViewer>()
                .Where(v => v.IsEffectivelyVisible).OrderByDescending(v => v.Extent.Height).FirstOrDefault();
            scroller?.ScrollToEnd();
        }
    }

    /// <summary>Selects the named items in the first visible tree that has them all.</summary>
    private static void SelectTreeItems(Window window, IReadOnlyList<string> names)
    {
        static IEnumerable<object> Flatten(IEnumerable<object> items) => items.SelectMany(i =>
            new[] { i }.Concat(Flatten((i.GetType().GetProperty("Children")?.GetValue(i) as System.Collections.IEnumerable)?.Cast<object>()
                                       ?? Enumerable.Empty<object>())));
        bool Matches(object item, string name) => TextOf(item).Any(t =>
            string.Equals(t, name, StringComparison.OrdinalIgnoreCase) || t.StartsWith(name + "  ", StringComparison.OrdinalIgnoreCase));
        foreach (var tree in window.GetVisualDescendants().OfType<TreeView>().Where(t => t.IsEffectivelyVisible))
        {
            var all = Flatten(tree.ItemsSource?.Cast<object>() ?? Enumerable.Empty<object>()).ToList();
            var picked = names.Select(n => all.FirstOrDefault(i => Matches(i, n))).ToList();
            if (picked.Any(p => p is null)) continue;
            tree.SelectedItems.Clear();
            foreach (var item in picked) tree.SelectedItems.Add(item!);
            return;
        }
        throw new InvalidOperationException($"No visible tree has all of: {string.Join(", ", names)}.");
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

    /// <summary>Runs <see cref="Steps"/> in order on the main window's view-model.</summary>
    private async Task RunStepsAsync(Window window)
    {
        var root = window.DataContext ?? throw new InvalidOperationException("The window has no view-model.");
        foreach (var step in Steps)
        {
            if (step.EndsWith(')') && step.IndexOf('(') is var open and > 0)
            {
                // Path.Method(arg): the method's one parameter is text or a latitude,longitude point.
                var target = step[..open];
                var dot = target.LastIndexOf('.');
                var owner = dot < 0 ? root : Resolve(root, target[..dot]) is var (o, p) ? p.GetValue(o)! : root;
                var name = dot < 0 ? target : target[(dot + 1)..];
                var arg = step[(open + 1)..^1];
                var method = owner.GetType().GetMethods().FirstOrDefault(m => m.Name == name && m.GetParameters().Length == 1)
                             ?? throw new InvalidOperationException($"{owner.GetType().Name} has no method '{name}' with one parameter.");
                var type = method.GetParameters()[0].ParameterType;
                object value = type == typeof(string) ? arg
                    : type == typeof(SdsStudio.Core.Geo.GeoPoint) && arg.Split(',') is [var lat, var lon]
                        ? new SdsStudio.Core.Geo.GeoPoint(double.Parse(lat, System.Globalization.CultureInfo.InvariantCulture), double.Parse(lon, System.Globalization.CultureInfo.InvariantCulture))
                        : throw new InvalidOperationException($"'{step}': can't pass '{arg}' as {type.Name}.");
                if (method.Invoke(owner, new[] { value }) is Task task) await task;
            }
            else if (step.IndexOf('=') is var eq and > 0)
                SetValues(window, new[] { new KeyValuePair<string, string>(step[..eq], step[(eq + 1)..]) });
            else
            {
                var (owner, property) = Resolve(root, step);
                switch (property.GetValue(owner))
                {
                    case CommunityToolkit.Mvvm.Input.IAsyncRelayCommand async: await async.ExecuteAsync(null); break;
                    case System.Windows.Input.ICommand command: command.Execute(null); break;
                    default: throw new InvalidOperationException($"'{step}' is not a command.");
                }
            }
        }
    }

    /// <summary>The window the picture is of: the newest open pop-up window, else the main window.</summary>
    private static Window Target(Window main, IClassicDesktopStyleApplicationLifetime desktop) =>
        desktop.Windows.LastOrDefault(w => w != main && w.IsVisible) ?? main;

    /// <summary>The steps done on the window being pictured (the pop-up, if one opened): rows, example
    /// values and a command. (Fold-outs are opened a moment later, see <see cref="Attach"/>.)</summary>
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
        if (RepeaterBookResults is { } export) ShowRepeaterBookResults(window, export);
        if (RadioReferenceReplies is { } replies)
        {
            // The window was opened with the real web service; give it one that replays the saved replies.
            if (window.DataContext is not ImportRadioReferenceViewModel)
                throw new InvalidOperationException("The Import from RadioReference window is not open.");
            var app = (window.Owner?.DataContext as MainViewModel)?.App
                      ?? throw new InvalidOperationException("The main window's services were not found.");
            window.DataContext = new ImportRadioReferenceViewModel(app, new RadioReferenceReplay(replies));
        }
        ApplySets(window);
    }

    /// <summary>Puts a saved export into the open Import from RepeaterBook window as if it were a search's
    /// reply (the same as Preview/RepeaterBookPreview.cs). Nothing is sent to RepeaterBook.</summary>
    private static void ShowRepeaterBookResults(Window window, string path)
    {
        if (window.DataContext is not ImportRepeaterBookViewModel vm)
            throw new InvalidOperationException("The Import from RepeaterBook window is not open.");
        var export = SdsStudio.Core.Import.RepeaterBook.RepeaterBookJson.Parse(File.ReadAllText(path), out var error, out _)
                     ?? throw new InvalidDataException(error);
        vm.Token = "rbuapp_example";
        vm.SelectedState = SdsStudio.Core.Import.RepeaterBook.RbStates.Find("IL");
        vm.County = "McHenry";
        vm.ShowResults(export, "Illinois, McHenry County");
    }

    /// <summary>Sets each <see cref="Sets"/> value on the window's view-model (text, number or true/false),
    /// then runs <see cref="Run"/>.</summary>
    private void ApplySets(Window window) { SetValues(window, Sets); RunCommand(window); }

    private static void SetValues(Window window, IReadOnlyList<KeyValuePair<string, string>> values)
    {
        if (values.Count == 0) return;
        var root = window.DataContext ?? throw new InvalidOperationException("The window has no view-model.");
        foreach (var (path, text) in values)
        {
            var (owner, property) = Resolve(root, path);
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            object? value = type == typeof(string) ? text
                : type.IsPrimitive || type == typeof(decimal) || type.IsEnum
                    ? (type.IsEnum ? Enum.Parse(type, text, ignoreCase: true) : Convert.ChangeType(text, type, System.Globalization.CultureInfo.InvariantCulture))
                    : Choice(owner, type, text);
            property.SetValue(owner, value);
        }
    }

    private void RunCommand(Window window)
    {
        var root = window.DataContext ?? throw new InvalidOperationException("The window has no view-model.");
        if (Run is { } commandPath)
        {
            var (owner, property) = Resolve(root, commandPath);
            if (property.GetValue(owner) is not System.Windows.Input.ICommand command)
                throw new InvalidOperationException($"'{commandPath}' is not a command.");
            command.Execute(null);
        }
    }

    /// <summary>Follows a dotted path such as Program.BulkEdit.Value to its last object and property.</summary>
    private static (object Owner, System.Reflection.PropertyInfo Property) Resolve(object root, string path)
    {
        var owner = root;
        var parts = path.Split('.');
        for (var i = 0; ; i++)
        {
            // "Systems[SARA Network]" = the item of the Systems list known on screen as "SARA Network".
            var part = parts[i];
            string? key = null;
            if (part.EndsWith(']') && part.IndexOf('[') is var open and > 0)
                (part, key) = (part[..open], part[(open + 1)..^1]);
            var property = owner.GetType().GetProperty(part)
                ?? throw new InvalidOperationException($"{owner.GetType().Name} has no property '{part}'.");
            if (i == parts.Length - 1 && key is null) return (owner, property);
            owner = property.GetValue(owner) ?? throw new InvalidOperationException($"'{part}' is empty.");
            if (key is not null)
                owner = (owner as System.Collections.IEnumerable)?.Cast<object?>()
                            .FirstOrDefault(item => item is not null && TextOf(item).Contains(key, StringComparer.OrdinalIgnoreCase))
                        ?? throw new InvalidOperationException($"'{part}' has no item called '{key}'.");
            if (i == parts.Length - 1) throw new InvalidOperationException($"'{path}' names a list item, not a property.");
        }
    }

    /// <summary>For a property that holds one of a list's items (e.g. a drop-down's choice), the item in one of
    /// the owner's lists whose text (Label, Name, Title or ToString) equals <paramref name="text"/>.</summary>
    private static object Choice(object owner, Type type, string text) =>
        owner.GetType().GetProperties()
            .Where(p => p.GetIndexParameters().Length == 0 && p.PropertyType != typeof(string)
                        && typeof(System.Collections.IEnumerable).IsAssignableFrom(p.PropertyType))
            .SelectMany(p => (p.GetValue(owner) as System.Collections.IEnumerable)?.Cast<object?>() ?? Enumerable.Empty<object?>())
            .FirstOrDefault(item => item is not null && type.IsInstanceOfType(item) && TextOf(item).Contains(text, StringComparer.OrdinalIgnoreCase))
        ?? throw new InvalidOperationException($"No {type.Name} called '{text}' in {owner.GetType().Name}'s lists.");

    /// <summary>The texts an item is known by on screen.</summary>
    private static IEnumerable<string> TextOf(object item) =>
        new[] { "Label", "Name", "Title" }.Select(n => item.GetType().GetProperty(n)?.GetValue(item) as string)
            .Append(item.ToString()).OfType<string>();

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
