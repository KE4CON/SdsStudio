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
            var vm = new MainViewModel();
            var window = new MainWindow { DataContext = vm };
            desktop.MainWindow = window;

            // sdsstudio [card-path] [--live <SDS200 address>]
            var args = desktop.Args ?? System.Array.Empty<string>();
            var live = System.Array.IndexOf(args, "--live");
            var card = args.Where((a, i) => !a.StartsWith("--") && (live < 0 || i != live + 1)).FirstOrDefault();
            if (card is not null) vm.Program.LoadCard(card);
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