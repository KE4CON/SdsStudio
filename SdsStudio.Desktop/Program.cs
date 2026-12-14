using Avalonia;
using System;

namespace SdsStudio.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // Developer-only standalone map harness (see Preview/MapPreview.cs).
        if (args.Contains(Preview.MapPreview.Switch)) { Preview.MapPreview.Run(args); return; }
        // Developer-only RepeaterBook window harness with fixture data (see Preview/RepeaterBookPreview.cs).
        if (args.Contains(Preview.RepeaterBookPreview.Switch)) { Preview.RepeaterBookPreview.Run(args); return; }
        var app = BuildAvaloniaApp();
        // Developer-only screenshot mode (Linux only, see Preview/ScreenshotMode.cs): draw menus and other
        // pop-ups inside the window, so a picture of the window includes an open menu.
        if (args.Contains(Preview.ScreenshotMode.Switch)) app = app.With(new X11PlatformOptions { OverlayPopups = true });
        app.StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
