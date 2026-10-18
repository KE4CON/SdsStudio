using Avalonia.Controls;
using Avalonia.Threading;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Views;

public partial class DatabaseView : UserControl
{
    /// <summary>
    /// DEV-ONLY screenshot hook (docs/internal/screenshots). When this environment variable is set,
    /// the view selects its own tab and drives the view-model through a canned demo:
    ///   "search"   — State / county search (first state, first county, statewide on), first system selected.
    ///   "added"    — a location search, picks the matches, and clicks "Add to favorites list".
    /// Never set in normal use; it only exists because Xvfb has no input tool in the build container.
    /// </summary>
    public const string DevDemoVariable = "SDSSTUDIO_DEV_DATABASE_DEMO";

    public DatabaseView()
    {
        InitializeComponent();
        if (Environment.GetEnvironmentVariable(DevDemoVariable) is { Length: > 0 } demo)
            Dispatcher.UIThread.Post(() => _ = RunDevDemoAsync(demo), DispatcherPriority.Background);
    }

    private async Task RunDevDemoAsync(string demo)
    {
        for (var i = 0; i < 100 && !(Parent is TabItem { IsSelected: true } && DataContext is DatabaseViewModel { HasCatalog: true }); i++)
        {
            if (Parent is TabItem tab) tab.IsSelected = true;
            await Task.Delay(100);
        }
        if (DataContext is not DatabaseViewModel vm) return;
        await vm.LoadTask;

        if (demo == "added")
        {
            vm.SearchMode = DatabaseSearchMode.ByLocation;
            vm.Latitude = "40.050000";
            vm.Longitude = "-90.050000";
            vm.RadiusMiles = "20";
            await vm.SearchCommand.ExecuteAsync(null);
            vm.PickMatchesCommand.Execute(null);
            vm.AddToFavoritesCommand.Execute(null);
            vm.SelectedNode = vm.Results.FirstOrDefault();
        }
        else
        {
            vm.SearchMode = DatabaseSearchMode.ByCounty;
            vm.SelectedState = vm.States.LastOrDefault();
            vm.SelectedCounty = vm.Counties.Skip(1).FirstOrDefault();
            await vm.SearchTask;
            foreach (var r in vm.Results) r.IsExpanded = true;
            var p25 = vm.Results.LastOrDefault();
            if (p25 is not null)
            {
                if (p25.Items.FirstOrDefault(i => !i.IsSite) is { } dept) { dept.IsPicked = true; vm.SelectedNode = dept; }
                if (p25.Items.FirstOrDefault(i => i.IsSite) is { } site) site.IsPicked = true;
            }
            if (vm.Results.FirstOrDefault() is { } first) first.IsPicked = true;
        }
    }
}
