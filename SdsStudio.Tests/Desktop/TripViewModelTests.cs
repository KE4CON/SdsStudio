using SdsStudio.Core.Geo;
using SdsStudio.Desktop;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Services.Settings;
using SdsStudio.Tests.Core;

namespace SdsStudio.Tests.Desktop;

/// <summary>The Map tab's Trip panel, driven against the synthetic <see cref="TripFixture"/> card.</summary>
public sealed class TripViewModelTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "SdsStudioTripVm_" + Guid.NewGuid().ToString("N"));
    private readonly TripFixture _f = new();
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
        _f.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort temp cleanup */ }
    }

    private TripViewModel WithCard()
    {
        _app.Card = _f.Card;
        return new TripViewModel(_app);
    }

    private static async Task Find(TripViewModel vm)
    {
        await vm.FindCommand.ExecuteAsync(null).WaitAsync(Timeout);
        Assert.True(vm.Plan is not null, $"no plan: {vm.Status}");
    }

    [Fact]
    public async Task Typed_zip_stops_find_systems_grouped_by_state_with_mile_ranges()
    {
        var vm = WithCard();
        vm.NewStopText = "10001, 20002";
        vm.AddStopCommand.Execute(null);
        Assert.Equal(new[] { "10001 (WL)", "20002 (EL)" }, vm.Stops.Select(s => s.Label));
        Assert.Equal(new[] { 1, 2 }, vm.Stops.Select(s => s.Number));
        Assert.Equal("", vm.NewStopText);
        Assert.Single(vm.Routes);
        Assert.Equal(10, vm.Routes[0].CorridorMiles);

        await Find(vm);

        var headings = vm.Rows.OfType<TripGroupRow>().Select(g => g.Title).ToArray();
        Assert.Equal(new[] { "Westland", "Eastland" }, headings);
        Assert.IsType<TripGroupRow>(vm.Rows[0]);
        var names = vm.ResultRows.Select(r => r.Name).ToArray();
        Assert.Equal(new[] { "West County", "West Trunk", "Two-State Net", "East County" }, names);
        Assert.Equal("mile 0–22", vm.ResultRows.First().MilesText); // West Fire ≈ mile 10.6, reach 12 → last 2-mile sample at 22
        Assert.StartsWith("mile 0–", ((TripGroupRow)vm.Rows[0]).MilesText);
        Assert.Contains("4 systems within 10 mi", vm.ResultsInfo);
        Assert.Contains("WL → EL", vm.ResultsInfo);
        Assert.True(vm.HasResults);
    }

    [Fact]
    public async Task Selecting_a_result_draws_its_parts_in_reach()
    {
        var vm = WithCard();
        vm.NewStopText = "10001,20002";
        vm.AddStopCommand.Execute(null);
        await Find(vm);
        vm.SelectedRow = vm.ResultRows.Single(r => r.Name == "West County");
        Assert.Equal(new[] { "West Fire" }, vm.Features.Select(f => f.Label));
        Assert.Equal(2, vm.Features[0].RadiusMiles);
        vm.SelectedRow = vm.Rows[0]; // a heading
        Assert.Empty(vm.Features);
    }

    [Fact]
    public async Task Changing_the_route_clears_old_results_and_corridor_redraws()
    {
        var vm = WithCard();
        vm.NewStopText = "10001,20002";
        vm.AddStopCommand.Execute(null);
        await Find(vm);
        vm.CorridorText = "15";
        Assert.Equal(15, vm.Routes[0].CorridorMiles);
        vm.RemoveStopCommand.Execute(vm.Stops[1]);
        Assert.Null(vm.Plan);
        Assert.Empty(vm.Rows);
        await vm.FindCommand.ExecuteAsync(null).WaitAsync(Timeout);
        Assert.Equal(TripViewModel.NeedStopsMessage, vm.Status);
    }

    [Fact]
    public async Task Create_travel_list_writes_a_new_list_and_the_program_tab_shows_it()
    {
        var program = new ProgramViewModel(_app);
        program.LoadCard(_f.Root);
        Assert.Empty(program.Lists);
        var vm = new TripViewModel(_app);
        vm.NewStopText = "10001,20002";
        vm.AddStopCommand.Execute(null);
        await Find(vm);

        await vm.CreateTravelListCommand.ExecuteAsync(null).WaitAsync(Timeout);
        Assert.Equal(TripViewModel.NothingPickedMessage, vm.Status);

        string? offered = null;
        vm.AskListName = name => { offered = name; return Task.FromResult<string?>("Trip — West to East"); };
        vm.ResultRows.First(r => r.Name == "West Trunk").IsPicked = true;
        vm.ResultRows.First(r => r.Name == "East County").IsPicked = true;
        Assert.Equal("Picked: 2 systems", vm.PickedInfo);
        await vm.CreateTravelListCommand.ExecuteAsync(null).WaitAsync(Timeout);

        Assert.Equal("Trip - 10001 to 20002", offered);
        Assert.Contains("Created \"Trip - West to East\"", vm.Status);
        Assert.Contains("location control on", vm.Status);
        Assert.Contains("GPS", vm.Status);
        var entry = Assert.Single(program.Lists);
        Assert.Equal("Trip - West to East", entry.UserName);
        Assert.True(entry.LocationControl);
        Assert.Equal(new[] { "West Trunk", "East County" }, _f.Card.LoadList(entry).Systems.Select(s => s.Name));
        Assert.False(File.Exists(_f.Card.AppDataPath));
    }

    [Fact]
    public async Task Cancelling_the_name_prompt_writes_nothing()
    {
        var vm = WithCard();
        vm.NewStopText = "10001,20002";
        vm.AddStopCommand.Execute(null);
        await Find(vm);
        vm.PickAllCommand.Execute(null);
        vm.AskListName = _ => Task.FromResult<string?>(null);
        await vm.CreateTravelListCommand.ExecuteAsync(null).WaitAsync(Timeout);
        Assert.Equal("Travel list not created.", vm.Status);
        Assert.Empty(_f.Card.LoadIndex().Entries);
        Assert.True(File.Exists(_f.Card.AppDataPath));
    }

    [Fact]
    public void Bad_stops_and_no_card_are_explained()
    {
        var vm = new TripViewModel(_app);
        _ = vm.FindCommand.ExecuteAsync(null);
        Assert.Equal(TripViewModel.NoCardMessage, vm.Status);
        _app.Card = _f.Card;
        vm.NewStopText = "99999";
        vm.AddStopCommand.Execute(null);
        Assert.Contains("isn't in the scanner's ZIP table", vm.Status);
        Assert.Empty(vm.Stops);
        Assert.Equal("99999", vm.NewStopText); // kept so it can be corrected
    }

    [Fact]
    public void Gpx_import_adds_a_track_entry()
    {
        var vm = WithCard();
        var path = Path.Combine(_dir, "route.gpx");
        File.WriteAllText(path, "<gpx xmlns='http://www.topografix.com/GPX/1/1'><trk><name>Test drive</name><trkseg>" +
                                "<trkpt lat='40' lon='-90'/><trkpt lat='40' lon='-89'/><trkpt lat='40' lon='-88'/></trkseg></trk></gpx>");
        vm.ImportGpx(path);
        var stop = Assert.Single(vm.Stops);
        Assert.Equal("GPX: Test drive", stop.Label);
        Assert.True(stop.IsTrack);
        Assert.Equal(3, vm.RoutePoints.Count);

        File.WriteAllText(path, "<kml/>");
        vm.ImportGpx(path);
        Assert.Contains("Not a GPX file", vm.Status);
        Assert.Single(vm.Stops);
    }

    [Fact]
    public void Map_clicks_add_stops_only_in_trip_drawing_mode()
    {
        var map = new MapViewModel(null, WithCard());
        var trip = map.Trip!;
        map.OnMapClicked(new GeoPoint(40, -90), null);          // Sites panel: nothing happens to the trip
        Assert.Empty(trip.Stops);

        map.SidePanelIndex = MapViewModel.TripPanel;
        Assert.True(map.IsTripMode);
        map.OnMapClicked(new GeoPoint(40, -90), null);          // not drawing yet
        Assert.Empty(trip.Stops);
        trip.ToggleDrawingCommand.Execute(null);
        Assert.True(map.IsMapPicking);
        map.OnMapClicked(new GeoPoint(40, -90), null);
        map.OnMapClicked(new GeoPoint(40, -88), null);
        Assert.Equal(2, trip.Stops.Count);
        Assert.Equal("40.0000,-90.0000", trip.Stops[0].Label);
        Assert.Same(trip.Routes, map.Routes);                   // the map draws the trip's route

        map.SidePanelIndex = MapViewModel.SitesPanel;
        Assert.False(trip.IsDrawing);
        Assert.False(map.IsMapPicking);
        Assert.Empty(map.Routes);
    }
}
