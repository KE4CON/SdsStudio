using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpdb;
using SdsStudio.Core.Trip;

namespace SdsStudio.Tests.Core;

/// <summary>"Create travel list…": a NEW favorites list on the card, written with the backup + app_data.cfg discipline.</summary>
public sealed class TravelListTests : IDisposable
{
    private readonly TripFixture _f = new();

    public void Dispose() => _f.Dispose();

    private TripPlan Plan() => TripPlanner.Plan(_f.Card.OpenHpdb(), new[] { TripFixture.Start, TripFixture.End },
        new TripPlanOptions(), new ZipStateIndex(_f.Zips));

    [Fact]
    public void Creates_a_new_location_controlled_list_with_only_the_parts_along_the_route()
    {
        // An existing list the travel list must not disturb.
        var existing = _f.Card.CreateList("Home");
        var homeText = File.ReadAllText(Path.Combine(_f.Card.FavoritesFolder, existing.FileName));
        File.WriteAllText(_f.Card.AppDataPath, "TargetModel\tBCDx36HP\r\n"); // CreateList deleted it; put it back

        var plan = Plan();
        var result = TravelList.Create(_f.Card, "Trip — West to East", plan.Hits.Select(h => h.ToSelection()));

        // f_list.cfg: both lists, the new one ASCII-named with LocationControl On and Monitor On.
        var entries = _f.Card.LoadIndex().Entries;
        Assert.Equal(new[] { "Home", "Trip - West to East" }, entries.Select(e => e.UserName));
        var entry = entries[1];
        Assert.Equal(result.Entry.FileName, entry.FileName);
        Assert.True(entry.LocationControl);
        Assert.True(entry.Monitor);
        Assert.False(entries[0].LocationControl);
        Assert.Equal(homeText, File.ReadAllText(Path.Combine(_f.Card.FavoritesFolder, existing.FileName)));

        // The list on the card: the four systems, only what reaches the corridor (+ unlocated departments).
        var list = _f.Card.LoadList(entry);
        Assert.Equal(new[] { "West County", "West Trunk", "Two-State Net", "East County" }, list.Systems.Select(s => s.Name));
        var west = list.Systems.First();
        Assert.Equal(new[] { "West Fire" }, west.Children.OfType<GroupNode>().Select(g => g.Name));
        var trunk = (TrunkSystem)list.Systems.ElementAt(1);
        Assert.Equal(new[] { "West North" }, trunk.Children.OfType<Site>().Select(s => s.Name));
        Assert.Equal(new[] { "West Talk" }, trunk.Children.OfType<TalkgroupGroup>().Select(g => g.Name));

        // HPDB locations travel with the copy (that's what location control scans by); ids/areas do not.
        var fire = NodeLocation.All(list).Single(l => l.Name == "West Fire");
        Assert.Equal(40.0, fire.Center!.Value.Latitude, 6);
        Assert.Equal(-89.8, fire.Center!.Value.Longitude, 6);
        Assert.Equal(2.0, fire.RangeMiles);
        var text = list.ToString();
        Assert.DoesNotContain("AreaState", text);
        Assert.DoesNotContain("CGroupId=", text);

        // Never damage the card: backup taken first, resume state removed afterwards.
        Assert.NotNull(_f.Card.LastBackupPath);
        Assert.True(Directory.Exists(_f.Card.LastBackupPath));
        Assert.False(File.Exists(_f.Card.AppDataPath));
        Assert.DoesNotContain(result.Warnings, w => w.Severity == global::SdsStudio.Core.Validation.Severity.Error);
    }

    [Fact]
    public void Backup_holds_the_lists_as_they_were_before_the_write()
    {
        var card = _f.Card;
        var before = File.ReadAllText(card.FavoritesIndexPath);
        TravelList.Create(card, "Trip", Plan().Hits.Take(1).Select(h => h.ToSelection()));
        Assert.Equal(before, File.ReadAllText(Path.Combine(card.LastBackupPath!, "f_list.cfg")));
        Assert.NotEqual(before, File.ReadAllText(card.FavoritesIndexPath));
    }

    [Theory]
    [InlineData("", "Give the travel list a name")]
    [InlineData("   ", "Give the travel list a name")]
    [InlineData("Trip\tTab", "tabs or line breaks")]
    [InlineData("Trip to Montréal", "ASCII")]
    public void Unusable_names_are_refused_before_anything_is_written(string name, string expected)
    {
        var before = File.ReadAllText(_f.Card.FavoritesIndexPath);
        var ex = Assert.Throws<ArgumentException>(() => TravelList.Create(_f.Card, name, Plan().Hits.Select(h => h.ToSelection())));
        Assert.Contains(expected, ex.Message);
        Assert.Equal(before, File.ReadAllText(_f.Card.FavoritesIndexPath));
        Assert.True(File.Exists(_f.Card.AppDataPath));
        Assert.Null(_f.Card.LastBackupPath);
    }

    [Fact]
    public void Too_long_and_empty_picks_are_refused()
    {
        Assert.Contains("the most is 64", TravelList.CheckName(new string('x', 65)));
        Assert.Null(TravelList.CheckName(new string('x', 64)));
        Assert.Throws<ArgumentException>(() => TravelList.Create(_f.Card, "Trip", Array.Empty<HpdbSelection>()));
    }

    [Fact]
    public void Default_name_and_cleaning_are_ascii()
    {
        Assert.Equal("Trip - 60098 to 53703", TravelList.DefaultName("60098", "53703"));
        Assert.Equal("Trip - A to B 'x' \"y\"", TravelList.CleanName("  Trip – A to B ‘x’ “y” "));
    }
}
