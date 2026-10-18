using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Desktop;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.Settings;
using SdsStudio.Tests.Core;

namespace SdsStudio.Tests.Desktop;

/// <summary>
/// Database tab view-model, driven against the fixture HPDB (Fixtures/Hpdb) copied into a temp card's
/// BCDx36HP/HPDB folder. Fixture: Testland (StateId 1: Alpha County conventional, Testland State
/// Police statewide, Testland Regional P25 in Alpha+Beta counties) and Samplestate (StateId 2: Gamma
/// County conventional, Gamma Metro Motorola).
/// </summary>
public sealed class DatabaseViewModelTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "SdsStudioDbVm_" + Guid.NewGuid().ToString("N"));
    private AppServices _app = null!; // Assigned in InitializeAsync before every test (xUnit lifetime).

    public Task InitializeAsync()
    {
        Directory.CreateDirectory(_dir);
        var store = new SettingsStore(Path.Combine(_dir, "settings"));
        store.Update(s => s with { Activity = s.Activity with { DatabasePath = Path.Combine(_dir, "activity.db") } });
        _app = new AppServices(store);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort temp cleanup */ }
    }

    private SdCard MakeCard(string name, bool withHpdb = true)
    {
        var card = SdCard.CreateEmpty(Path.Combine(_dir, name));
        File.Copy(HpdFileTests.Fixture("profile.cfg"), card.ProfilePath);
        if (withHpdb)
        {
            Directory.CreateDirectory(card.HpdbFolder);
            foreach (var f in Directory.GetFiles(HpdFileTests.Fixture("Hpdb")))
                File.Copy(f, Path.Combine(card.HpdbFolder, Path.GetFileName(f)));
        }
        return card;
    }

    private static async Task Done(Task t) => await t.WaitAsync(Timeout);

    private async Task<DatabaseViewModel> Loaded()
    {
        var vm = new DatabaseViewModel(_app);
        _app.Card = MakeCard("card");
        await Done(vm.LoadTask);
        Assert.True(vm.HasCatalog, $"catalog did not load: {vm.Status}");
        return vm;
    }

    private static DatabaseChoice State(DatabaseViewModel vm, string shortName) =>
        vm.States.Single(s => s.Label.EndsWith($"({shortName})", StringComparison.Ordinal));

    private static async Task SearchCounty(DatabaseViewModel vm, string state, string county, bool statewide)
    {
        vm.SearchMode = DatabaseSearchMode.ByCounty;
        vm.SelectedState = State(vm, state);
        vm.IncludeStatewide = statewide;
        vm.SelectedCounty = vm.Counties.Single(c => c.Label == county);
        await Done(vm.SearchCommand.ExecuteAsync(null));
    }

    private static string[] Names(DatabaseViewModel vm) => vm.Results.Select(r => r.Name).ToArray();

    [Fact]
    public async Task Catalog_loads_in_background_when_the_card_changes_and_shows_its_date()
    {
        var vm = new DatabaseViewModel(_app);
        Assert.False(vm.HasCatalog);
        Assert.Equal(DatabaseViewModel.NoCardMessage, vm.Status);

        _app.Card = MakeCard("card");
        await Done(vm.LoadTask);

        Assert.True(vm.HasCatalog);
        Assert.False(vm.IsBusy);
        Assert.False(vm.ShowNoDatabase);
        Assert.Contains("October 1, 2026", vm.DatabaseInfo);
        Assert.Contains("2 states", vm.DatabaseInfo);
        Assert.Equal(new[] { "Samplestate (SS)", "Testland (TL)" }, vm.States.Select(s => s.Label));
        Assert.Equal(DatabaseViewModel.AllStatesLabel, vm.StateFilters[0].Label);
        // Location defaults come from the card's profile.cfg [CurrentLocation] (42.3148, -88.4481, 10.5 mi).
        Assert.Equal("42.314800", vm.Latitude);
        Assert.Equal("-88.448100", vm.Longitude);
        Assert.Equal("10.5", vm.RadiusMiles);
    }

    [Fact]
    public async Task Card_without_hpdb_explains_and_clears_a_previous_catalog()
    {
        var vm = await Loaded();
        await SearchCounty(vm, "TL", "Alpha County", statewide: true);
        Assert.NotEmpty(vm.Results);

        _app.Card = MakeCard("bare", withHpdb: false);
        await Done(vm.LoadTask);

        Assert.False(vm.HasCatalog);
        Assert.True(vm.ShowNoDatabase);
        Assert.Equal(DatabaseViewModel.NoDatabaseMessage, vm.Status);
        Assert.Empty(vm.Results);
        Assert.Empty(vm.States);
    }

    [Fact]
    public async Task County_search_honors_the_statewide_toggle_and_whole_state()
    {
        var vm = await Loaded();

        await SearchCounty(vm, "TL", "Alpha County", statewide: true);
        Assert.Equal(new[] { "Alpha County", "Testland State Police", "Testland Regional P25" }, Names(vm));

        await SearchCounty(vm, "TL", "Alpha County", statewide: false);
        Assert.Equal(new[] { "Alpha County", "Testland Regional P25" }, Names(vm));

        await SearchCounty(vm, "TL", "Beta County", statewide: false);
        Assert.Equal(new[] { "Testland Regional P25" }, Names(vm));

        vm.SelectedState = State(vm, "SS");
        Assert.Null(vm.SelectedCounty?.Id); // "Whole state" is offered first
        Assert.NotNull(vm.SelectedCounty);
        await Done(vm.SearchCommand.ExecuteAsync(null));
        Assert.Equal(new[] { "Gamma County", "Gamma Metro" }, Names(vm));
        Assert.All(vm.Results, r => Assert.False(r.HasDistance));
    }

    [Fact]
    public async Task Picking_a_county_runs_the_search_automatically()
    {
        var vm = await Loaded();
        vm.SearchMode = DatabaseSearchMode.ByCounty;
        vm.SelectedState = State(vm, "SS");
        vm.SelectedCounty = vm.Counties.Single(c => c.Label == "Gamma County");
        await Done(vm.SearchTask);
        Assert.Equal(new[] { "Gamma County", "Gamma Metro" }, Names(vm));
    }

    [Fact]
    public async Task Location_search_returns_nearby_systems_nearest_first_with_counts_and_distance()
    {
        var vm = await Loaded();
        vm.SearchMode = DatabaseSearchMode.ByLocation;
        vm.Latitude = "40.05";
        vm.Longitude = "-90.05";
        vm.RadiusMiles = "20";
        vm.LocationStateFilter = vm.StateFilters[0]; // all states
        await Done(vm.SearchCommand.ExecuteAsync(null));

        Assert.Equal(new[] { "Testland Regional P25", "Alpha County", "Testland State Police" }, Names(vm));
        var p25 = vm.Results[0];
        Assert.Equal("0.0 mi", p25.DistanceText);
        Assert.Equal("Trunked (P25Standard)", p25.TypeText);
        Assert.Equal((2, 3, 2), (p25.DepartmentCount, p25.ChannelCount, p25.SiteCount));
        Assert.Equal("2 departments · 3 talkgroups · 2 sites", p25.CountsText);
        Assert.Equal(new[] { "North Site", "Regional Law", "Regional Fire" }, p25.Items.Where(i => i.IsMatch).Select(i => i.Name));
        // District 9 (42,-88) is far away; only District 1 matched.
        Assert.Equal(new[] { "District 1" }, vm.Results[2].Items.Where(i => i.IsMatch).Select(i => i.Name));

        vm.LocationStateFilter = vm.StateFilters.Single(s => s.Label == "Samplestate (SS)");
        await Done(vm.SearchCommand.ExecuteAsync(null));
        Assert.Empty(vm.Results);
        Assert.StartsWith("No systems", vm.ResultsInfo);
    }

    [Fact]
    public async Task Location_search_rejects_bad_input_with_a_message()
    {
        var vm = await Loaded();
        vm.SearchMode = DatabaseSearchMode.ByLocation;
        vm.Latitude = "north";
        await Done(vm.SearchCommand.ExecuteAsync(null));
        Assert.Contains("latitude", vm.Status);
        Assert.Empty(vm.Results);
    }

    [Fact]
    public async Task Name_search_finds_systems_and_matching_departments()
    {
        var vm = await Loaded();
        vm.SearchMode = DatabaseSearchMode.ByName;
        vm.NameStateFilter = vm.StateFilters[0];

        vm.SearchText = "sheriff";
        await Done(vm.SearchCommand.ExecuteAsync(null));
        var gamma = Assert.Single(vm.Results);
        Assert.Equal("Gamma County", gamma.Name);
        Assert.Equal(new[] { "Gamma Sheriff" }, gamma.Items.Where(i => i.IsMatch).Select(i => i.Name));

        vm.SearchText = "metro";
        await Done(vm.SearchCommand.ExecuteAsync(null));
        Assert.Equal(new[] { "Gamma Metro" }, Names(vm));

        vm.SearchText = "Regional";
        vm.NameStateFilter = vm.StateFilters.Single(s => s.Label == "Samplestate (SS)");
        await Done(vm.SearchCommand.ExecuteAsync(null));
        Assert.Empty(vm.Results);
    }

    [Fact]
    public async Task Whole_system_and_part_picks_are_exclusive()
    {
        var vm = await Loaded();
        await SearchCounty(vm, "TL", "Alpha County", statewide: false);
        var alpha = vm.Results[0];

        alpha.Items[0].IsPicked = true;
        alpha.IsPicked = true;
        Assert.All(alpha.Items, i => Assert.False(i.IsPicked));

        alpha.Items[1].IsPicked = true;
        Assert.False(alpha.IsPicked);
        Assert.Contains("1 department/site", vm.PickedInfo);
    }

    [Fact]
    public async Task Details_show_channels_for_systems_departments_and_sites()
    {
        var vm = await Loaded();
        await SearchCounty(vm, "TL", "Alpha County", statewide: false);

        vm.SelectedNode = vm.Results[0];
        Assert.Equal(4, vm.DetailRows.Count);
        Assert.Equal(("154.4150", "Fire Dispatch", "Alpha Fire"), (vm.DetailRows[0].Identifier, vm.DetailRows[0].Name, vm.DetailRows[0].Department));

        var p25 = vm.Results[1];
        vm.SelectedNode = p25.Items.Single(i => i.Name == "Regional Law");
        Assert.Equal(new[] { "1001", "1002" }, vm.DetailRows.Select(r => r.Identifier));
        Assert.Equal("Law Dispatch", vm.DetailRows[0].ServiceType);

        vm.SelectedNode = p25.Items.Single(i => i.Name == "North Site");
        Assert.Equal(2, vm.DetailRows.Count);
    }

    [Fact]
    public async Task Add_to_favorites_copies_picks_into_the_current_list_and_raises_ListEdited()
    {
        var vm = await Loaded();
        var list = FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));
        _app.CurrentList = list;
        var before = list.Systems.Count();
        object? editedBy = null;
        _app.ListEdited += s => editedBy = s;

        await SearchCounty(vm, "TL", "Alpha County", statewide: true);
        vm.Results.Single(r => r.Name == "Alpha County").IsPicked = true;
        var p25 = vm.Results.Single(r => r.Name == "Testland Regional P25");
        p25.Items.Single(i => i.Name == "Regional Law").IsPicked = true;

        vm.AddToFavoritesCommand.Execute(null);

        Assert.Same(vm, editedBy);
        Assert.True(_app.IsDirty);
        var systems = list.Systems.ToList();
        Assert.Equal(before + 2, systems.Count);
        var alpha = Assert.IsType<ConventionalSystem>(systems[^2]);
        Assert.Equal("Alpha County", alpha.Name);
        Assert.Equal(3, alpha.Groups.Count());
        Assert.Equal("", alpha.MyId); // favorites lists carry no HPDB ids
        var trunk = Assert.IsType<TrunkSystem>(systems[^1]);
        Assert.Equal(new[] { "Regional Law" }, trunk.Groups.Select(g => g.Name));
        Assert.Equal(2, trunk.Sites.Count()); // a trunked copy with no site picked takes all sites
        Assert.Equal(new[] { "Added: Alpha County", "Added: Testland Regional P25" }, vm.CopyReport);
        Assert.Empty(vm.PickedSelections()); // picks are cleared after a copy
    }

    [Fact]
    public async Task Merge_option_adds_to_a_same_name_system_and_reports_skips()
    {
        var vm = await Loaded();
        var list = new FavoritesList();
        _app.CurrentList = list;
        await SearchCounty(vm, "TL", "Beta County", statewide: false);
        var p25 = vm.Results.Single();

        p25.Items.Single(i => i.Name == "Regional Law").IsPicked = true;
        vm.AddToFavoritesCommand.Execute(null);

        vm.MergeIntoExisting = true;
        p25.Items.Single(i => i.Name == "Regional Law").IsPicked = true;
        p25.Items.Single(i => i.Name == "Regional Fire").IsPicked = true;
        vm.AddToFavoritesCommand.Execute(null);

        var trunk = Assert.Single(list.Systems.OfType<TrunkSystem>());
        Assert.Equal(new[] { "Regional Law", "Regional Fire" }, trunk.Groups.Select(g => g.Name));
        Assert.Contains("Merged into existing: Testland Regional P25", vm.CopyReport);
        Assert.Contains(vm.CopyReport, l => l.StartsWith("Skipped:", StringComparison.Ordinal) && l.Contains("Regional Law"));
    }

    [Fact]
    public async Task Add_without_an_open_list_or_without_picks_explains_and_changes_nothing()
    {
        var vm = await Loaded();
        var raised = 0;
        _app.ListEdited += _ => raised++;
        await SearchCounty(vm, "TL", "Alpha County", statewide: false);
        vm.Results[0].IsPicked = true;

        Assert.False(vm.HasList);
        vm.AddToFavoritesCommand.Execute(null);
        Assert.Equal(DatabaseViewModel.NoListMessage, vm.Status);
        Assert.Equal(DatabaseViewModel.NoListMessage, vm.ListInfo);

        var list = new FavoritesList();
        _app.CurrentList = list;
        Assert.True(vm.HasList);
        vm.ClearPicksCommand.Execute(null);
        vm.AddToFavoritesCommand.Execute(null);
        Assert.Equal(DatabaseViewModel.NothingPickedMessage, vm.Status);

        Assert.Equal(0, raised);
        Assert.Empty(list.Items);
        Assert.False(_app.IsDirty);
    }

    [Fact]
    public async Task Pick_matches_picks_whole_systems_or_only_the_matching_parts()
    {
        var vm = await Loaded();
        vm.SearchMode = DatabaseSearchMode.ByName;
        vm.NameStateFilter = vm.StateFilters[0];
        vm.SearchText = "Gamma";
        await Done(vm.SearchCommand.ExecuteAsync(null));
        Assert.Equal(new[] { "Gamma County", "Gamma Metro" }, Names(vm));

        vm.SearchText = "Regional Law";
        await Done(vm.SearchCommand.ExecuteAsync(null));
        vm.PickMatchesCommand.Execute(null);
        var sel = Assert.Single(vm.PickedSelections());
        Assert.Equal(new[] { "Regional Law" }, (sel.Items ?? []).Select(n => n.Name));
    }

    [Fact]
    public async Task Zip_code_fills_location_and_state_from_the_cards_zip_table()
    {
        var vm = new DatabaseViewModel(_app);
        var card = MakeCard("zipcard");
        Directory.CreateDirectory(card.FirmwareFolder);
        File.WriteAllBytes(Path.Combine(card.FirmwareFolder, "ZipTable_V1_00_00.dat"),
            SdsStudio.Tests.Core.ZipTableFixture.Build(SdsStudio.Tests.Core.ZipTableFixture.Sample));
        _app.Card = card;
        await Done(vm.LoadTask);

        vm.ZipCode = "22222";
        vm.UseZipCodeCommand.Execute(null);
        Assert.Equal("41.500000", vm.Latitude);
        Assert.Equal("-88.250000", vm.Longitude);
        Assert.Equal("Samplestate (SS)", vm.LocationStateFilter?.Label);
        Assert.Contains("ZIP 22222", vm.LocationSource);

        vm.ZipCode = "99999";
        vm.UseZipCodeCommand.Execute(null);
        Assert.Contains("isn't in the scanner's ZIP table", vm.Status);
        Assert.Equal("41.500000", vm.Latitude); // unchanged on a miss
    }

    [Fact]
    public async Task Zip_code_without_a_table_on_the_card_explains()
    {
        var vm = await Loaded();
        vm.ZipCode = "60098";
        vm.UseZipCodeCommand.Execute(null);
        Assert.Contains("no ZIP table", vm.Status);
    }
}
