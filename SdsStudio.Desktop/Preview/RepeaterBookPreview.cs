using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Import.RepeaterBook;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Desktop.Views;
using SdsStudio.Services.Settings;

namespace SdsStudio.Desktop.Preview;

/// <summary>
/// Developer-only harness for screenshots of the RepeaterBook import window without a live API call:
///   SdsStudio.Desktop --repeaterbook-preview &lt;export.json&gt; [--import]
/// Opens <see cref="ImportRepeaterBookWindow"/> on a throw-away settings folder and an empty favorites
/// list, with the given (synthetic) export shown as search results. --import also runs Import so the
/// report is visible. Nothing is sent to RepeaterBook and nothing is saved.
/// </summary>
public static class RepeaterBookPreview
{
    public const string Switch = "--repeaterbook-preview";

    public static int Run(string[] args)
    {
        AppBuilder.Configure(() => new PreviewApp(args))
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .StartWithClassicDesktopLifetime(args);
        return 0;
    }

    private sealed class PreviewApp(string[] args) : Application
    {
        public override void Initialize()
        {
            Styles.Add(new FluentTheme());
            // The house styles from App.axaml, so the window looks as it does in the app.
            Styles.Add(new StyleInclude(new Uri("avares://SdsStudio/")) { Source = new Uri("avares://SdsStudio/Preview/HouseStyles.axaml") });
        }

        public override async void OnFrameworkInitializationCompleted()
        {
            base.OnFrameworkInitializationCompleted();
            if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
            var i = Array.IndexOf(args, Switch);
            var path = i >= 0 && i + 1 < args.Length ? args[i + 1] : throw new ArgumentException("Usage: --repeaterbook-preview <export.json>");
            var folder = Path.Combine(Path.GetTempPath(), "SdsStudioPreview", Guid.NewGuid().ToString("N"));
            var app = new AppServices(new SettingsStore(folder)) { CurrentList = FavoritesList.CreateNew() };
            var vm = new ImportRepeaterBookViewModel(app)
            {
                Token = "rbuapp_preview", SelectedState = RbStates.Find("IL"), County = "McHenry",
            };
            var export = RepeaterBookJson.Parse(File.ReadAllText(path), out var error, out _)
                         ?? throw new InvalidDataException(error);
            vm.ShowResults(export, "Illinois, McHenry County");
            var window = new ImportRepeaterBookWindow { DataContext = vm };
            desktop.MainWindow = window;
            window.Show();
            if (args.Contains("--import")) await vm.ImportAsync();
        }
    }
}
