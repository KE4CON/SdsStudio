using SdsStudio.Core.Editing;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;

namespace SdsStudio.Tests.Core;

public class EditingQuickKeyTests
{
    private static FavoritesList Sample() => EditingCloneClipboardTests.Sample();

    [Fact]
    public void System_plan_shows_keys_from_the_list()
    {
        var list = Sample();
        var plan = QuickKeyPlanner.ForSystems(list);
        Assert.Equal(QuickKeyScope.System, plan.Scope);
        Assert.Equal(100, plan.Slots.Count);
        Assert.Equal("Sample County", Assert.Single(plan.UsersOf(1)).Name);
        Assert.Equal("Sample P25", Assert.Single(plan.UsersOf(2)).Name);
        Assert.False(plan.HasConflicts);
        Assert.Equal(0, plan.NextFreeKey);
        Assert.Equal(3, plan.NextFree(1));
        Assert.All(plan.Slots, s => Assert.Null(s.Enabled)); // no f_list entry given
    }

    [Fact]
    public void System_plan_reads_enabled_status_from_the_f_list_entry()
    {
        var list = Sample();
        var entry = FavoritesIndex.Load(HpdFileTests.Fixture("f_list.cfg")).Entries.Single();
        Assert.True(QuickKeyPlanner.SetSystemKeyEnabled(entry, 2, false).Success);
        var plan = QuickKeyPlanner.ForSystems(list, entry);
        Assert.Equal("Systems in My Local", plan.ScopeName);
        Assert.True(plan.Slots[1].Enabled);
        Assert.False(plan.Slots[2].Enabled);
        Assert.Equal("Off", entry.Record.Get(16 + 2));      // S-Qkey_02
        Assert.Equal(116, entry.Record.Fields.Count);       // no columns added
    }

    [Fact]
    public void Conflicts_are_reported_within_a_scope()
    {
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        trunk.QuickKey = "1"; // same as the conventional system
        var plan = QuickKeyPlanner.ForSystems(list);
        var conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(1, conflict.Key);
        Assert.Equal(2, conflict.Users.Count);
        Assert.Contains("'Sample County'", conflict.Message);
        Assert.True(plan.Slots[1].IsConflict);
    }

    [Fact]
    public void Department_plan_covers_groups_and_sites_with_dqk_status()
    {
        var list = Sample();
        var conv = list.ConventionalSystems.Single();
        var plan = QuickKeyPlanner.ForDepartments(conv);
        Assert.Equal("Ham", Assert.Single(plan.UsersOf(1)).Name);
        Assert.Equal("Fire", Assert.Single(plan.Unassigned).Name);
        Assert.All(plan.Slots, s => Assert.Null(s.Enabled)); // conventional sample has no DQKs_Status

        var trunk = list.TrunkSystems.Single();
        var tplan = QuickKeyPlanner.ForDepartments(trunk);
        Assert.Equal(2, tplan.Unassigned.Count); // site + T-Group, both Off
        Assert.Contains(tplan.Unassigned, u => u.Item is Site);
        Assert.All(tplan.Slots, s => Assert.True(s.Enabled));
    }

    [Fact]
    public void Same_key_in_different_systems_is_not_a_conflict()
    {
        var list = Sample();
        QuickKeyPlanner.Assign(list.TrunkSystems.Single().Groups.Single(), 1); // Ham in the conventional system also has 1
        Assert.False(QuickKeyPlanner.ForDepartments(list.TrunkSystems.Single()).HasConflicts);
        Assert.False(QuickKeyPlanner.ForDepartments(list.ConventionalSystems.Single()).HasConflicts);
    }

    [Fact]
    public void Site_and_department_on_the_same_key_conflict()
    {
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        QuickKeyPlanner.Assign(trunk.Sites.Single(), 4);
        QuickKeyPlanner.Assign(trunk.Groups.Single(), 4);
        Assert.Equal(4, Assert.Single(QuickKeyPlanner.ForDepartments(trunk).Conflicts).Key);
    }

    [Fact]
    public void Assign_writes_only_the_quick_key_column()
    {
        var list = Sample();
        var before = list.ToString();
        var group = list.ConventionalSystems.Single().Groups.First();
        var r = QuickKeyPlanner.Assign(group, 42);
        Assert.True(r.Success);
        Assert.Equal("42", group.Record.Get(8));
        Assert.Equal(before.Replace("Fire\tOff\t42.315000\t-88.448000\t15.0\tCircle\tOff\tGlobal", "Fire\tOff\t42.315000\t-88.448000\t15.0\tCircle\t42\tGlobal"), list.ToString());

        Assert.True(QuickKeyPlanner.Assign(group, null).Success);
        Assert.Equal(before, list.ToString());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100)]
    public void Assign_rejects_keys_outside_0_99(int key)
    {
        var list = Sample();
        var r = QuickKeyPlanner.Assign(list.Systems.First(), key);
        Assert.False(r.Success);
        Assert.Equal("1", list.Systems.First().QuickKey);
    }

    [Fact]
    public void Assign_rejects_items_without_quick_keys()
    {
        Assert.False(QuickKeyPlanner.Assign(Sample().AllChannels().First().Channel, 1).Success);
    }

    [Fact]
    public void Assign_next_free_and_full_grid()
    {
        var list = FavoritesList.CreateNew();
        for (var i = 0; i < 100; i++) list.AddConventionalSystem($"S{i}").QuickKey = i.ToString();
        var plan = QuickKeyPlanner.ForSystems(list);
        Assert.Null(plan.NextFreeKey);
        var extra = list.AddConventionalSystem("Extra");
        Assert.False(QuickKeyPlanner.AssignNextFree(plan, extra).Success);

        list.Systems.First().QuickKey = "Off";
        var plan2 = QuickKeyPlanner.ForSystems(list);
        Assert.True(QuickKeyPlanner.AssignNextFree(plan2, extra).Success);
        Assert.Equal("0", extra.QuickKey);
    }

    [Fact]
    public void Invalid_key_values_are_listed_separately()
    {
        var list = Sample();
        list.Systems.First().QuickKey = "150";
        list.TrunkSystems.Single().QuickKey = "abc";
        var plan = QuickKeyPlanner.ForSystems(list);
        Assert.Equal(2, plan.Invalid.Count);
        Assert.All(plan.Slots, s => Assert.True(s.IsFree));
    }

    [Fact]
    public void Favorites_list_plan_uses_f_list_and_profile_quick_keys()
    {
        var index = FavoritesIndex.Load(HpdFileTests.Fixture("f_list.cfg"));
        var second = index.Add("Second", "f_000002.hpd");
        second.QuickKey = "1";
        var plan = QuickKeyPlanner.ForFavoritesLists(index);
        Assert.Equal(QuickKeyScope.FavoritesList, plan.Scope);
        Assert.Equal(1, Assert.Single(plan.Conflicts).Key);
        Assert.All(plan.Slots, s => Assert.Null(s.Enabled));

        var profile = ProfileConfig.Parse("TargetModel\tBCDx36HP\r\nQuickKeys\t" + string.Join('\t', Enumerable.Repeat("On", 100)) + "\r\n");
        Assert.True(QuickKeyPlanner.SetListKeyEnabled(profile, 1, false).Success);
        var withStatus = QuickKeyPlanner.ForFavoritesLists(index, profile);
        Assert.True(withStatus.Slots[0].Enabled);
        Assert.False(withStatus.Slots[1].Enabled);
        Assert.Equal("Off", profile.File.Find("QuickKeys")!.Get(1)); // F-Qkey_01, no MyId column

        Assert.True(QuickKeyPlanner.Assign(second, 2).Success);
        Assert.False(QuickKeyPlanner.ForFavoritesLists(index).HasConflicts);
    }

    [Fact]
    public void Department_status_is_set_in_place_and_never_invented()
    {
        var list = Sample();
        var trunk = list.TrunkSystems.Single();
        Assert.True(QuickKeyPlanner.SetDepartmentKeyEnabled(trunk, 0, false).Success);
        var dqk = trunk.RawChildren.Single(r => r.Keyword == "DQKs_Status");
        Assert.Equal("Off", dqk.Get(1));   // D-Qkey_00 follows MyId
        Assert.Equal(101, dqk.Fields.Count);
        Assert.False(QuickKeyPlanner.ForDepartments(trunk).Slots[0].Enabled);

        var conv = list.ConventionalSystems.Single();
        var before = list.ToString();
        Assert.False(QuickKeyPlanner.SetDepartmentKeyEnabled(conv, 0, true).Success);
        Assert.Equal(before, list.ToString());
        Assert.False(QuickKeyPlanner.SetDepartmentKeyEnabled(trunk, 100, true).Success);
    }

    [Fact]
    public void Profile_without_quick_keys_line_cannot_set_status()
    {
        var profile = ProfileConfig.Parse("TargetModel\tBCDx36HP\r\n");
        Assert.False(QuickKeyPlanner.SetListKeyEnabled(profile, 0, true).Success);
        Assert.Equal("TargetModel\tBCDx36HP\r\n", profile.ToString());
    }

    [Fact]
    public void GetKey_reads_each_item_kind()
    {
        var list = Sample();
        Assert.Equal("1", QuickKeyPlanner.GetKey(list.Systems.First()));
        Assert.Equal("Off", QuickKeyPlanner.GetKey(list.TrunkSystems.Single().Sites.Single()));
        Assert.Null(QuickKeyPlanner.GetKey(new HpdRecord("X")));
    }
}
