using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;
using SdsStudio.Desktop.ViewModels;
using SdsStudio.Tests.Core;

namespace SdsStudio.Tests.Desktop;

public class MapViewModelTests
{
    private static (MapViewModel Vm, FavoritesList List) Loaded()
    {
        var list = FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));
        var vm = new MapViewModel();
        vm.Load(list);
        return (vm, list);
    }

    private static List<List<string>> Snapshot(FavoritesList list) =>
        list.ToHpdFile().Records.Select(r => r.Fields.ToList()).ToList();

    /// <summary>(record index, field index) of every cell that differs.</summary>
    private static List<(int Record, int Field)> Diff(List<List<string>> a, List<List<string>> b)
    {
        Assert.Equal(a.Count, b.Count);
        var d = new List<(int, int)>();
        for (var r = 0; r < a.Count; r++)
        {
            Assert.Equal(a[r].Count, b[r].Count);
            for (var f = 0; f < a[r].Count; f++) if (a[r][f] != b[r][f]) d.Add((r, f));
        }
        return d;
    }

    private static int RecordIndex(FavoritesList list, HpdNode node) =>
        list.ToHpdFile().Records.FindIndex(r => ReferenceEquals(r, node.Record));

    [Fact]
    public void Loads_all_sites_and_departments_and_features_for_located_ones()
    {
        var (vm, _) = Loaded();
        Assert.Equal(4, vm.Items.Count);
        Assert.Equal(new[] { "Fire", "Ham", "Sample Site 1" }, vm.Features.Select(f => f.Label));

        var fire = vm.Features.Single(f => f.Label == "Fire");
        Assert.Equal(15.0, fire.RadiusMiles);
        Assert.Equal(MapViewModel.ConventionalDepartmentColor, fire.ColorArgb);
        Assert.Equal(MapViewModel.SiteColor, vm.Features.Single(f => f.Label == "Sample Site 1").ColorArgb);
        var ham = vm.Features.Single(f => f.Label == "Ham");
        Assert.Null(ham.Center);
        Assert.Single(ham.Rectangles);
    }

    [Fact]
    public void Pick_mode_click_sets_exactly_latitude_and_longitude_and_raises_changed_once()
    {
        var (vm, list) = Loaded();
        var law = vm.Items.Single(i => i.Name == "Law");
        var changed = 0;
        vm.Changed += (_, _) => changed++;
        var before = Snapshot(list);

        vm.SelectedItem = law;
        vm.TogglePickCommand.Execute(null);
        Assert.True(vm.IsPicking);
        vm.OnMapClicked(new GeoPoint(42.2411, -88.3162), hit: null);

        Assert.False(vm.IsPicking);
        Assert.Equal(1, changed);
        var rec = RecordIndex(list, law.Location.Node);
        Assert.Equal(new[] { (rec, 4), (rec, 5) }, Diff(before, Snapshot(list)));
        Assert.Equal("42.241100", law.Location.Node.Record.Get(4));
        Assert.Equal("-88.316200", law.Location.Node.Record.Get(5));
        Assert.True(law.HasLocation);
        Assert.Contains(vm.Features, f => f.Label == "Law");
    }

    [Fact]
    public void Click_without_pick_mode_only_selects()
    {
        var (vm, list) = Loaded();
        var changed = 0;
        vm.Changed += (_, _) => changed++;
        var before = Snapshot(list);
        var fireFeature = vm.Features.Single(f => f.Label == "Fire");

        vm.OnMapClicked(new GeoPoint(42.315, -88.448), new MapHit(fireFeature, MapHitPart.Marker));

        Assert.Equal("Fire", vm.SelectedItem?.Name);
        Assert.Same(vm.SelectedItem, vm.SelectedKey);
        Assert.Equal(0, changed);
        Assert.Empty(Diff(before, Snapshot(list)));
    }

    [Fact]
    public void Radius_drag_updates_range_live_and_raises_changed_only_on_release()
    {
        var (vm, list) = Loaded();
        var site = vm.Items.Single(i => i.Name == "Sample Site 1");
        vm.SelectedItem = site;
        var changed = 0;
        vm.Changed += (_, _) => changed++;
        var before = Snapshot(list);

        vm.OnRadiusDragged(site, 22.0, completed: false);
        vm.OnRadiusDragged(site, 24.46, completed: false);
        Assert.Equal(0, changed);
        Assert.Equal(24.5, vm.Features.Single(f => f.Label == "Sample Site 1").RadiusMiles);
        vm.OnRadiusDragged(site, 25.04, completed: true);

        Assert.Equal(1, changed);
        Assert.Equal("25.0", vm.RangeText);
        var rec = RecordIndex(list, site.Location.Node);
        Assert.Equal(new[] { (rec, 6) }, Diff(before, Snapshot(list)));
        Assert.Equal("25.0", site.Location.Node.Record.Get(6));
    }

    [Fact]
    public void Typed_range_changes_only_range_and_rejects_garbage()
    {
        var (vm, list) = Loaded();
        var fire = vm.Items.Single(i => i.Name == "Fire");
        vm.SelectedItem = fire;
        Assert.Equal("15.0", vm.RangeText);
        var before = Snapshot(list);
        var changed = 0;
        vm.Changed += (_, _) => changed++;

        vm.RangeText = "lots";
        vm.ApplyRangeCommand.Execute(null);
        Assert.Equal(0, changed);
        Assert.Empty(Diff(before, Snapshot(list)));

        vm.RangeText = "7.25";
        vm.ApplyRangeCommand.Execute(null);
        Assert.Equal(1, changed);
        var rec = RecordIndex(list, fire.Location.Node);
        Assert.Equal(new[] { (rec, 6) }, Diff(before, Snapshot(list)));
        Assert.Equal("7.3", fire.Location.Node.Record.Get(6)); // spec: one decimal place
    }

    [Fact]
    public void Pick_mode_needs_a_selection()
    {
        var (vm, _) = Loaded();
        vm.TogglePickCommand.Execute(null);
        Assert.False(vm.IsPicking);
    }

    [Fact]
    public void Fit_all_requests_a_box_covering_every_feature()
    {
        var (vm, _) = Loaded();
        GeoRect? box = null;
        vm.FitRequested += (_, b) => box = b;
        vm.FitAllCommand.Execute(null);
        Assert.NotNull(box);
        // Site 1 is 20 mi around 42.3,-88.4 → ~0.29° north; Ham's rectangle reaches 42.5.
        Assert.True(box!.Value.North >= 42.5 && box.Value.South <= 42.1);
        Assert.True(box.Value.West <= -88.7 && box.Value.East >= -88.2);
    }
}
