using SdsStudio.Core.Favorites;
using SdsStudio.Core.Geo;

namespace SdsStudio.Tests.Core;

public class NodeLocationTests
{
    private static FavoritesList Sample() => FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));

    [Fact]
    public void Lists_every_site_and_department_in_file_order()
    {
        var all = NodeLocation.All(Sample()).ToList();
        Assert.Equal(new[] { "Fire", "Ham", "Sample Site 1", "Law" }, all.Select(l => l.Name));
        Assert.Equal(new[] { false, false, true, false }, all.Select(l => l.IsSite));
    }

    [Fact]
    public void Reads_center_range_and_rectangles()
    {
        var all = NodeLocation.All(Sample()).ToDictionary(l => l.Name);
        Assert.Equal(new GeoPoint(42.315, -88.448), all["Fire"].Center);
        Assert.Equal(15.0, all["Fire"].RangeMiles);
        Assert.Equal(20.0, all["Sample Site 1"].RangeMiles);

        // Ham is 0,0 (unset) but has a [Rectangle] child: 42.5,-88.7 / 42.1,-88.2.
        Assert.Null(all["Ham"].Center);
        var r = Assert.Single(all["Ham"].Rectangles);
        Assert.Equal(new GeoRect(42.5, -88.7, 42.1, -88.2), r);
        Assert.True(all["Ham"].HasLocation);

        Assert.False(all["Law"].HasLocation);
    }

    [Fact]
    public void Set_center_and_range_change_only_their_columns()
    {
        var list = Sample();
        var site = NodeLocation.All(list).Single(l => l.Name == "Sample Site 1");
        var before = site.Node.Record.Fields.ToList();

        site.SetCenter(new GeoPoint(42.1234567, -88.7654321));
        site.SetRange(12.345);

        var after = site.Node.Record.Fields;
        Assert.Equal(before.Count, after.Count);
        for (var i = 0; i < before.Count; i++)
        {
            var expected = i switch { 4 => "42.123457", 5 => "-88.765432", 6 => "12.3", _ => before[i] };
            Assert.Equal(expected, after[i]);
        }
    }

    [Fact]
    public void Department_columns_are_4_5_6()
    {
        var list = Sample();
        var law = NodeLocation.All(list).Single(l => l.Name == "Law");
        var before = law.Node.Record.Fields.ToList();
        law.SetCenter(new GeoPoint(42.5, -88.25));
        law.SetRange(3);
        var changed = Enumerable.Range(0, before.Count).Where(i => before[i] != law.Node.Record.Fields[i]).ToList();
        Assert.Equal(new[] { 4, 5, 6 }, changed);
        Assert.Equal("42.500000", law.Node.Record.Get(4));
        Assert.Equal("-88.250000", law.Node.Record.Get(5));
        Assert.Equal("3.0", law.Node.Record.Get(6));
    }

    [Fact]
    public void Unedited_list_still_round_trips_after_reading_locations()
    {
        var path = HpdFileTests.Fixture("sample_favorites.hpd");
        var original = File.ReadAllBytes(path);
        var list = FavoritesList.Load(path);
        _ = NodeLocation.All(list).Select(l => (l.Center, l.RangeMiles, l.Rectangles, l.HasLocation)).ToList();
        Assert.Equal(original, SdsStudio.Core.Hpd.HpdFile.FileEncoding.GetBytes(list.ToString()));
    }

    [Fact]
    public void Range_is_clamped_and_never_negative()
    {
        var loc = NodeLocation.All(Sample()).First();
        loc.SetRange(-5);
        Assert.Equal("0.0", loc.Node.Record.Get(6));
        loc.SetRange(5000);
        Assert.Equal("999.9", loc.Node.Record.Get(6));
    }
}
