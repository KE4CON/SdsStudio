using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Desktop.Views;

namespace SdsStudio.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? System.Array.Empty<string>();
            // DEV-ONLY (guide pictures): --screenshot <out.png> --settings-folder <temp> — see Preview/ScreenshotMode.cs.
            var shot = Preview.ScreenshotMode.FromArgs(args);
            var services = new AppServices(shot?.CreateSettings());
            _ = services.Live.LoadAlertRulesAsync();
            var vm = new MainViewModel(services);
            var window = new MainWindow { DataContext = vm };
            desktop.MainWindow = window;
            if (shot is null)
                _ = vm.CheckForUpdatesOnStartupAsync(); // background; shows the banner only if a newer release exists
            else
                shot.Attach(window, desktop);

            // sdsstudio [card-path] [--live <SDS200 address>]
            var live = System.Array.IndexOf(args, "--live");
            var tab = System.Array.IndexOf(args, "--tab"); // DEV-ONLY, see below
            var valueIndexes = Preview.ScreenshotMode.SwitchesWithValues
                .Select(sw => System.Array.IndexOf(args, sw) + 1).Where(i => i > 0).ToHashSet();
            var card = args.Where((a, i) => !a.StartsWith("--") && (live < 0 || i != live + 1) && (tab < 0 || i != tab + 1)
                                            && !valueIndexes.Contains(i)).FirstOrDefault();
            card ??= services.Settings.Load().LastCardPath is { Length: > 0 } last && Directory.Exists(last) ? last : null;
            if (card is not null) vm.Program.LoadCard(card);
            // Cancel the first shutdown request, ask about unsaved favorites-list changes (Cancel keeps
            // the app running), finish disposing (bounded), then shut down for real.
            var shutdown = new ShutdownCoordinator(services.DisposeAsync, () => desktop.Shutdown(),
                confirmAsync: window.ConfirmExitAsync);
            desktop.ShutdownRequested += shutdown.OnShutdownRequested;
            // DEV-ONLY (screenshots): --tab <header> opens that tab, e.g. --tab Activity.
            if (tab >= 0 && tab + 1 < args.Length)
                window.Tabs.SelectedItem = window.Tabs.Items.OfType<Avalonia.Controls.TabItem>()
                    .FirstOrDefault(t => string.Equals(t.Header as string, args[tab + 1], System.StringComparison.OrdinalIgnoreCase));
            if (live >= 0 && live + 1 < args.Length)
            {
                vm.Live.UseNetwork = true;
                vm.Live.Host = args[live + 1];
                window.SelectLiveTab();
                _ = vm.Live.ConnectCommand.ExecuteAsync(null);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}