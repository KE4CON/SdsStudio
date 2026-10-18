using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Tests.Core;

public class FavoritesListTests
{
    private static FavoritesList Sample() => FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));

    [Fact]
    public void Builds_hierarchy_from_line_order()
    {
        var list = Sample();
        var conv = Assert.Single(list.ConventionalSystems);
        Assert.Equal("Sample County", conv.Name);
        Assert.Equal(new[] { "Fire", "Ham" }, conv.Groups.Select(g => g.Name));
        Assert.Equal(2, conv.Groups.First().Channels.Count());

        var trunk = Assert.Single(list.TrunkSystems);
        Assert.Equal("P25Standard", trunk.SystemType);
        var site = Assert.Single(trunk.Sites);
        Assert.Equal(2, site.Frequencies.Count());
        Assert.Equal(new[] { "1001", "1002" }, trunk.Groups.Single().Talkgroups.Select(t => t.Tgid));
    }

    [Fact]
    public void Typed_properties_read_the_right_columns()
    {
        var ch = Sample().AllChannels().First().Channel;
        Assert.Equal("Fire Dispatch", ch.Name);
        Assert.Equal(154_415_000, ch.FrequencyHz);
        Assert.Equal("154.4150", ch.FrequencyMHz);
        Assert.Equal("NFM", ch.Modulation);
        Assert.Equal("Tone=C100.0", ch.AudioOption);
        Assert.Equal("Fire Dispatch", ch.ServiceType);
        Assert.Equal("2", ch.Delay);
        Assert.Equal("1", ch.NumberTag);
        Assert.False(ch.Avoid);

        var tg = Sample().AllTalkgroups().Last().Talkgroup;
        Assert.Equal("Law Tac", tg.ServiceType);
        Assert.Equal("Any", tg.TdmaSlot);
    }

    [Fact]
    public void Unknown_records_stay_in_place()
    {
        var list = Sample();
        var ham = list.ConventionalSystems.Single().Groups.Last();
        Assert.Equal("Rectangle", Assert.Single(ham.RawChildren).Keyword);
        var trunk = list.TrunkSystems.Single();
        Assert.Contains(trunk.RawChildren, r => r.Keyword == "DQKs_Status");
        Assert.Contains(trunk.Sites.Single().RawChildren, r => r.Keyword == "BandPlan_P25");
    }

    [Fact]
    public void Editing_one_field_changes_only_that_field()
    {
        var text = File.ReadAllText(HpdFileTests.Fixture("sample_favorites.hpd"), HpdFile.FileEncoding);
        var list = FavoritesList.Parse(text);
        list.AllChannels().First().Channel.Avoid = true;

        var before = text.Split("\r\n");
        var after = list.ToString().Split("\r\n");
        var changed = before.Zip(after).Where(p => p.First != p.Second).ToList();
        var (old, @new) = Assert.Single(changed);
        Assert.Equal(old.Replace("Fire Dispatch\tOff", "Fire Dispatch\tOn"), @new);
    }

    [Fact]
    public void New_items_are_written_under_their_parent()
    {
        var list = Sample();
        var fire = list.ConventionalSystems.Single().Groups.First();
        fire.AddChannel("Fire Tac 3", 154_310_000, "NFM");
        var trunk = list.TrunkSystems.Single();
        trunk.AddSite("Sample Site 2").AddFrequency(852_012_500);

        var reparsed = FavoritesList.Parse(list.ToString());
        Assert.Equal(3, reparsed.ConventionalSystems.Single().Groups.First().Channels.Count());
        Assert.Equal("Fire Tac 3", reparsed.ConventionalSystems.Single().Groups.First().Channels.Last().Name);
        Assert.Equal(new[] { "Sample Site 1", "Sample Site 2" }, reparsed.TrunkSystems.Single().Sites.Select(s => s.Name));
        Assert.Equal(2, reparsed.TrunkSystems.Single().Groups.Single().Talkgroups.Count()); // TGIDs untouched
    }

    [Fact]
    public void Remove_deletes_node_and_its_children()
    {
        var list = Sample();
        var fire = list.ConventionalSystems.Single().Groups.First();
        Assert.True(list.Remove(fire));
        Assert.DoesNotContain("Fire Dispatch", list.ToString());
        Assert.Contains("KE4CON Simplex", list.ToString());
    }

    [Fact]
    public void Built_from_scratch_list_reparses_identically()
    {
        var list = FavoritesList.CreateNew();
        var sys = list.AddConventionalSystem("Weather");
        sys.AddGroup("NOAA").AddChannel("WX1", 162_550_000, "FM");
        var p25 = list.AddTrunkSystem("Starcom", "P25Standard");
        p25.AddSite("Site").AddFrequency(851_000_000);
        p25.AddGroup("Law").AddTalkgroup("Dispatch", "100");

        var text = list.ToString();
        Assert.Equal(text, FavoritesList.Parse(text).ToString());
        Assert.StartsWith("TargetModel\tBCDx36HP\r\nFormatVersion\t1.00\r\nConventional\t", text);
    }

    [Theory]
    [InlineData("154.415", 154_415_000)]
    [InlineData("154.4150 MHz", 154_415_000)]
    [InlineData("851012500", 851_012_500)]
    public void Frequency_user_input(string input, long hz)
    {
        Assert.True(Frequency.TryParseUserInput(input, out var v));
        Assert.Equal(hz, v);
    }
}
