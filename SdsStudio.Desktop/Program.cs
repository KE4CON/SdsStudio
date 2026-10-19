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
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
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
