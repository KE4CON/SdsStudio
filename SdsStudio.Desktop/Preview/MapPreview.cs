using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using SdsStudio.Core.Favorites;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Desktop.Views;
using SdsStudio.Services.Maps;

namespace SdsStudio.Desktop.Preview;

/// <summary>
/// Developer-only standalone harness for the map view (not part of the normal UI):
///   SdsStudio.Desktop --map-preview &lt;list.hpd&gt; [--offline] [--select &lt;name&gt;] [--screenshot &lt;out.png&gt;] [--wait &lt;seconds&gt;]
/// Opens a window containing only <see cref="MapView"/> for the given favorites list. With
/// --screenshot it waits for tiles, renders the window to a PNG, and exits. Edits are never saved.
/// </summary>
public static class MapPreview
{
    public const string Switch = "--map-preview";

    public static int Run(string[] args)
    {
        AppBuilder.Configure(() => new PreviewApp(args))
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .StartWithClassicDesktopLifetime(args);
        return 0;
    }

    private static string? Arg(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private sealed class PreviewApp(string[] args) : Application
    {
        public override void Initialize() => Styles.Add(new FluentTheme());

        public override void OnFrameworkInitializationCompleted()
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var path = Arg(args, Switch) ?? throw new ArgumentException("Usage: --map-preview <list.hpd>");
                var offline = args.Contains("--offline");
                var tiles = new TileStore(new TileServerOptions { OnlineEnabled = !offline }, TileStore.DefaultCacheDirectory);
                var vm = new MapViewModel(tiles);
                vm.Load(FavoritesList.Load(path));
                vm.Changed += (_, _) => Console.WriteLine("Changed: " + vm.Status);
                if (Arg(args, "--select") is { } sel) vm.SelectedItem = vm.Items.FirstOrDefault(i => i.Name == sel);

                var view = new MapView { DataContext = vm };
                var window = new Window { Title = "SDS Studio — map preview", Width = 1100, Height = 720, Content = view, Padding = new Thickness(8) };
                desktop.MainWindow = window;

                if (Arg(args, "--screenshot") is { } shot)
                {
                    var wait = double.TryParse(Arg(args, "--wait"), out var w) ? w : 8;
                    DispatcherTimer.RunOnce(() =>
                    {
                        var size = new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height);
                        using var rtb = new RenderTargetBitmap(size);
                        rtb.Render(window);
                        rtb.Save(shot, PngBitmapEncoderOptions.Default);
                        Console.WriteLine($"Saved {shot} ({size.Width}x{size.Height}); tiles offline={tiles.IsOffline} {tiles.LastError}");
                        desktop.Shutdown();
                    }, TimeSpan.FromSeconds(wait));
                }
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
