using SdsStudio.Core;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;
using SdsStudio.Core.Sync;
using SdsStudio.Core.Validation;

namespace SdsStudio.Tests.Core;

/// <summary>Card-to-card sync (one set of favorites lists written to both radios' cards).</summary>
public sealed class CardSyncTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sds_sync_" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    /// <summary>A synthetic card: profile.cfg from the fixture with the given model, and the named lists.</summary>
    internal static SdCard MakeCard(string root, string folder, ScannerModel model, params (string Name, FavoritesList List)[] lists)
    {
        var card = SdCard.CreateEmpty(Path.Combine(root, folder));
        var profile = File.ReadAllText(HpdFileTests.Fixture("profile.cfg"), HpdFile.FileEncoding)
            .Replace("ProductName\tSDS100", "ProductName\t" + model);
        File.WriteAllText(card.ProfilePath, profile, HpdFile.FileEncoding);
        var index = card.LoadIndex();
        var n = 1;
        foreach (var (name, list) in lists)
        {
            var file = $"f_{n++:000000}.hpd";
            index.Add(name, file);
            list.Save(Path.Combine(card.FavoritesFolder, file));
        }
        index.Save(card.FavoritesIndexPath);
        File.WriteAllText(card.AppDataPath, "resume state");
        return card;
    }

    internal static FavoritesList Sample() => FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));

    internal static FavoritesList Simple(string system, params (string Name, long Hz)[] channels)
    {
        var l = FavoritesList.CreateNew();
        var g = l.AddConventionalSystem(system).AddGroup("Dept");
        foreach (var (name, hz) in channels) g.AddChannel(name, hz, "NFM");
        return l;
    }

    private SdCard Source() => MakeCard(_root, "sds100", ScannerModel.SDS100,
        ("My Local", Sample()),
        ("Hams", Simple("Ham", ("2m call", 146_520_000), ("70cm call", 446_000_000))),
        ("Fire", Simple("County Fire", ("Dispatch", 154_415_000), ("Tac 2", 154_280_000))));

    private SdCard Target() => MakeCard(_root, "sds200", ScannerModel.SDS200,
        ("My Local", Sample()),
        ("Fire", Simple("County Fire", ("Dispatch", 154_415_000))),
        ("Base only", Simple("Weather", ("NOAA", 162_550_000))));

    private static string Text(SdCard card, string file) => File.ReadAllText(Path.Combine(card.FavoritesFolder, file), HpdFile.FileEncoding);

    [Fact]
    public void Preview_lists_add_update_unchanged_and_keep_with_change_counts()
    {
        var p = CardSync.Preview(Source(), Target());

        Assert.False(p.IsBlocked);
        Assert.True(p.HasChanges);
        Assert.Equal(ScannerModel.SDS100, p.SourceModel);
        Assert.Equal(ScannerModel.SDS200, p.TargetModel);
        var local = Assert.Single(p.Lists, l => l.Name == "My Local");
        Assert.Equal(SyncAction.Unchanged, local.Action);
        var hams = Assert.Single(p.Lists, l => l.Name == "Hams");
        Assert.Equal(SyncAction.Add, hams.Action);
        Assert.Equal("f_000004.hpd", hams.TargetFile); // the target's own numbering
        var fire = Assert.Single(p.Lists, l => l.Name == "Fire");
        Assert.Equal(SyncAction.Update, fire.Action);
        Assert.Equal("f_000002.hpd", fire.TargetFile); // keeps the target's file name
        Assert.Equal(1, fire.Added);                   // "Tac 2"
        Assert.Equal(0, fire.Removed);
        Assert.Contains("1 added, 0 removed, 0 changed", fire.ChangeText);
        var extra = Assert.Single(p.Lists, l => l.Name == "Base only");
        Assert.Equal(SyncAction.Keep, extra.Action);   // delete-extra is off by default
        Assert.Contains(p.Issues, i => i.Severity == Severity.Info && i.Message.Contains("SDS100 card to an SDS200 card"));
        Assert.Equal("1 to add, 1 to update, 0 to remove, 1 unchanged, 1 kept (only on the target).", p.Summary);
    }

    [Fact]
    public void Preview_writes_nothing()
    {
        var target = Target();
        var before = Directory.GetFiles(target.FavoritesFolder).ToDictionary(f => f, File.ReadAllBytes);
        CardSync.Preview(Source(), target, new SyncOptions { DeleteExtraLists = true, CopyToneOuts = true });
        foreach (var (f, bytes) in before) Assert.Equal(bytes, File.ReadAllBytes(f));
        Assert.True(File.Exists(target.AppDataPath));
        Assert.False(Directory.Exists(target.BackupRoot));
    }

    [Fact]
    public void Apply_backs_up_the_target_first_copies_byte_for_byte_and_deletes_app_data()
    {
        var source = Source();
        var target = Target();
        var oldFire = Text(target, "f_000002.hpd");
        var oldIndex = File.ReadAllText(target.FavoritesIndexPath);

        var r = CardSync.Apply(source, target);

        Assert.True(r.Applied);
        Assert.NotNull(r.BackupPath);
        Assert.StartsWith(target.BackupRoot, r.BackupPath);
        Assert.Equal(oldFire, File.ReadAllText(Path.Combine(r.BackupPath!, "f_000002.hpd"), HpdFile.FileEncoding));
        Assert.Equal(oldIndex, File.ReadAllText(Path.Combine(r.BackupPath!, "f_list.cfg")));
        Assert.False(File.Exists(target.AppDataPath));
        Assert.True(File.Exists(source.AppDataPath)); // the source is only read
        Assert.Equal(File.ReadAllBytes(Path.Combine(source.FavoritesFolder, "f_000003.hpd")),
                     File.ReadAllBytes(Path.Combine(target.FavoritesFolder, "f_000002.hpd")));
        Assert.Equal(File.ReadAllBytes(Path.Combine(source.FavoritesFolder, "f_000002.hpd")),
                     File.ReadAllBytes(Path.Combine(target.FavoritesFolder, "f_000004.hpd")));
        var names = SdCard.Open(target.DataRoot).LoadIndex().Entries.Select(e => e.UserName).ToList();
        Assert.Equal(new[] { "My Local", "Fire", "Base only", "Hams" }, names); // target order kept, new lists appended
        Assert.Contains("f_list.cfg", r.FilesWritten);
        Assert.Empty(r.FilesRemoved);
    }

    [Fact]
    public void Delete_extra_off_keeps_target_only_lists_and_on_removes_them()
    {
        var target = Target();
        CardSync.Apply(Source(), target);
        Assert.True(File.Exists(Path.Combine(target.FavoritesFolder, "f_000003.hpd")));
        Assert.Contains(target.LoadIndex().Entries, e => e.UserName == "Base only");

        var preview = CardSync.Preview(Source(), target, new SyncOptions { DeleteExtraLists = true });
        Assert.Equal(SyncAction.Remove, Assert.Single(preview.Lists, l => l.Name == "Base only").Action);

        var r = CardSync.Apply(Source(), target, new SyncOptions { DeleteExtraLists = true });
        Assert.Equal(new[] { "f_000003.hpd" }, r.FilesRemoved);
        Assert.False(File.Exists(Path.Combine(target.FavoritesFolder, "f_000003.hpd")));
        Assert.DoesNotContain(SdCard.Open(target.DataRoot).LoadIndex().Entries, e => e.UserName == "Base only");
        Assert.True(File.Exists(Path.Combine(r.BackupPath!, "f_000003.hpd"))); // still recoverable
    }

    [Fact]
    public void F_list_quick_key_and_number_tag_sync_but_on_off_columns_stay_per_target()
    {
        var source = Source();
        var target = Target();
        var si = source.LoadIndex();
        var sFire = si.Entries.Single(e => e.UserName == "Fire");
        sFire.QuickKey = "7"; sFire.NumberTag = "3"; sFire.Monitor = false; sFire.LocationControl = true;
        sFire.Record.Set(6, "On");     // Startup key 0
        sFire.Record.Set(16, "Off");   // S-Qkey_00
        var sHams = si.Entries.Single(e => e.UserName == "Hams");
        sHams.QuickKey = "8"; sHams.Monitor = false; sHams.Record.Set(17, "Off");
        si.Save(source.FavoritesIndexPath);
        var ti = target.LoadIndex();
        ti.Entries.Single(e => e.UserName == "Fire").Record.Set(20, "Off"); // S-Qkey_04, set on the base radio
        ti.Save(target.FavoritesIndexPath);

        CardSync.Apply(source, target);

        var after = SdCard.Open(target.DataRoot).LoadIndex().Entries;
        var fire = after.Single(e => e.UserName == "Fire");
        Assert.Equal("7", fire.QuickKey);          // synced
        Assert.Equal("3", fire.NumberTag);         // synced
        Assert.True(fire.Monitor);                 // kept per target
        Assert.False(fire.LocationControl);        // kept per target
        Assert.Equal("Off", fire.Record.Get(6));   // startup key kept
        Assert.Equal("On", fire.Record.Get(16));   // S-Qkey_00 kept
        Assert.Equal("Off", fire.Record.Get(20));  // the target's own S-Qkey_04 kept
        Assert.Equal("f_000002.hpd", fire.FileName);
        var hams = after.Single(e => e.UserName == "Hams"); // new to the target: all columns from the source
        Assert.Equal("8", hams.QuickKey);
        Assert.False(hams.Monitor);
        Assert.Equal("Off", hams.Record.Get(17));
        Assert.Equal("f_000004.hpd", hams.FileName);
    }

    [Fact]
    public void A_quick_key_only_change_is_an_update_with_a_note()
    {
        var source = Source();
        var target = Target();
        CardSync.Apply(source, target);
        var si = source.LoadIndex();
        si.Entries.Single(e => e.UserName == "My Local").QuickKey = "9";
        si.Save(source.FavoritesIndexPath);

        var p = CardSync.Preview(source, target);
        var local = Assert.Single(p.Lists, l => l.Name == "My Local");
        Assert.Equal(SyncAction.Update, local.Action);
        Assert.Contains("List quick key Off → 9", local.Notes);
    }

    [Fact]
    public void Lists_match_by_name_case_insensitively_and_renames_follow_the_source()
    {
        var source = MakeCard(_root, "a", ScannerModel.SDS100, ("FIRE", Simple("County Fire", ("Dispatch", 154_415_000))));
        var target = MakeCard(_root, "b", ScannerModel.SDS200, ("Fire", Simple("County Fire", ("Dispatch", 154_415_000))));
        var p = CardSync.Preview(source, target);
        var only = Assert.Single(p.Lists);
        Assert.Equal(SyncAction.Update, only.Action);
        Assert.Contains("Renamed 'Fire' → 'FIRE'", only.Notes);
    }

    [Fact]
    public void Round_trip_sync_leaves_nothing_to_do_either_way()
    {
        var source = Source();
        var target = Target();
        var options = new SyncOptions { DeleteExtraLists = true, CopyCustomSearches = true, CopyToneOuts = true, CopyCloseCall = true };
        Assert.True(CardSync.Apply(source, target, options).Applied);

        var again = CardSync.Preview(source, target, options);
        Assert.False(again.HasChanges);
        Assert.All(again.Lists, l => Assert.Equal(SyncAction.Unchanged, l.Action));
        var back = CardSync.Preview(target, source, options);
        Assert.False(back.HasChanges);
        var second = CardSync.Apply(source, target, options);
        Assert.False(second.Applied);
        Assert.Equal("Nothing to do — the target card already matches.", second.Message);
        Assert.Null(second.BackupPath);
    }

    [Fact]
    public void Validation_errors_in_a_source_list_block_the_apply()
    {
        var bad = Simple("Bad", ("Dispatch", 154_415_000));
        bad.AllChannels().First().Channel.Modulation = "XYZ";
        var source = MakeCard(_root, "a", ScannerModel.SDS100, ("Bad list", bad));
        var target = MakeCard(_root, "b", ScannerModel.SDS200);

        var p = CardSync.Preview(source, target);
        Assert.True(p.IsBlocked);
        Assert.Contains(p.Issues, i => i.Severity == Severity.Error && i.Path.StartsWith("[Bad list]") && i.Message.Contains("XYZ"));
        var r = CardSync.Apply(source, target);
        Assert.False(r.Applied);
        Assert.Empty(target.LoadIndex().Entries);
        Assert.True(File.Exists(target.AppDataPath));
    }

    [Fact]
    public void Same_card_and_missing_source_file_are_errors()
    {
        var source = Source();
        Assert.Contains(CardSync.Preview(source, SdCard.Open(source.DataRoot)).Issues,
            i => i.Severity == Severity.Error && i.Message.Contains("same card"));

        File.Delete(Path.Combine(source.FavoritesFolder, "f_000002.hpd"));
        var p = CardSync.Preview(source, Target());
        Assert.True(p.IsBlocked);
        Assert.Contains(p.Issues, i => i.Path == "[Hams]" && i.Message.Contains("missing"));
    }

    [Fact]
    public void Profile_cfg_is_not_touched_by_default()
    {
        var target = Target();
        var before = File.ReadAllBytes(target.ProfilePath);
        var r = CardSync.Apply(Source(), target);
        Assert.True(r.Applied);
        Assert.Empty(r.Preview.Settings);
        Assert.Null(r.ProfileBackupPath);
        Assert.Equal(before, File.ReadAllBytes(target.ProfilePath));
        Assert.DoesNotContain("profile.cfg", r.FilesWritten);
    }

    [Fact]
    public void Chosen_settings_sections_copy_in_place_and_model_specific_records_stay()
    {
        var source = Source();
        var target = Target();
        // Source (SDS100): change a search range, a tone-out and Close Call.
        var sp = source.LoadProfile()!;
        sp.CustomSearches[0].Name = "Air Band Wide";
        sp.ToneOuts[1].Name = "Station 9";
        sp.CloseCall!.Record.Set(CloseCallSettings.PauseTimeColumn, "10");
        sp.Global!.Volume = "12";                 // per-radio: must NOT reach the target
        sp.Save(source.ProfilePath);
        // Target (SDS200): volume 25 and squelch 18 are fine on an SDS200, not on an SDS100.
        var tp = target.LoadProfile()!;
        tp.Global!.Volume = "25";
        tp.Global.Squelch = "18";
        tp.Save(target.ProfilePath);
        var targetBefore = File.ReadAllLines(target.ProfilePath);

        var options = new SyncOptions { CopyCustomSearches = true, CopyToneOuts = true, CopyCloseCall = true };
        var p = CardSync.Preview(source, target, options);
        Assert.False(p.IsBlocked);
        Assert.All(p.Settings, s => Assert.True(s.Changes));
        Assert.Equal(new[] { "Custom searches", "Fire tone-outs", "Close Call" }, p.Settings.Select(s => s.Section));

        var r = CardSync.Apply(source, target, options);
        Assert.NotNull(r.ProfileBackupPath);
        Assert.Equal(targetBefore, File.ReadAllLines(r.ProfileBackupPath!));
        var after = File.ReadAllLines(target.ProfilePath);
        Assert.Equal(targetBefore.Length, after.Length);
        var sourceLines = File.ReadAllLines(source.ProfilePath);
        for (int i = 0; i < after.Length; i++)
        {
            var kw = after[i].Split('\t')[0];
            if (kw is CustomSearchRange.Keyword or ToneOutChannel.Keyword or CloseCallSettings.Keyword)
                Assert.Equal(sourceLines[i], after[i]);   // copied, in the same position
            else
                Assert.Equal(targetBefore[i], after[i]);  // everything else untouched (volume 25, backlight, battery, ProductName...)
        }
        var reread = SdCard.Open(target.DataRoot).LoadProfile()!;
        Assert.Equal("25", reread.Global!.Volume);
        Assert.Equal("SDS200", reread.ProductName);
        Assert.Equal("Station 9", reread.ToneOuts[1].Name);
    }

    [Fact]
    public void Copied_settings_are_validated_against_the_target_model_and_errors_block()
    {
        var source = Source();
        var target = MakeCard(_root, "sds100b", ScannerModel.SDS100);
        // The target is an SDS100 whose own volume (20) is out of its 0-15 range. That record is
        // never copied, so it must not block; a bad copied tone-out must.
        var tp = target.LoadProfile()!;
        tp.Global!.Volume = "20";
        tp.Save(target.ProfilePath);
        Assert.Contains(SettingsValidator.Validate(tp, ScannerModel.SDS100), i => i.Severity == Severity.Error && i.Message.Contains("Volume"));

        var options = new SyncOptions { CopyToneOuts = true };
        Assert.False(CardSync.Preview(source, target, options).IsBlocked);

        var sp = source.LoadProfile()!;
        sp.ToneOuts[0].ToneA = "99999";
        sp.Save(source.ProfilePath);
        var p = CardSync.Preview(source, target, options);
        Assert.True(p.IsBlocked);
        Assert.Contains(p.Issues, i => i.Severity == Severity.Error && i.Path.StartsWith("[profile.cfg] ToneOut") && i.Message.Contains("Tone A"));
        Assert.DoesNotContain(p.Issues, i => i.Message.Contains("Volume"));
        Assert.False(CardSync.Apply(source, target, options).Applied);
    }

    [Fact]
    public void Settings_copy_needs_both_profiles()
    {
        var source = Source();
        var target = Target();
        File.Delete(target.ProfilePath);
        var p = CardSync.Preview(source, target, new SyncOptions { CopyCloseCall = true });
        Assert.True(p.IsBlocked);
        Assert.Contains(p.Issues, i => i.Message.Contains("target card has no profile.cfg"));
        Assert.False(CardSync.Preview(source, target).IsBlocked); // lists alone are fine
    }

    [Fact]
    public void A_clashing_favorites_list_quick_key_is_a_warning()
    {
        var source = Source();
        var target = Target();
        var ti = target.LoadIndex();
        ti.Entries.Single(e => e.UserName == "Base only").QuickKey = "1";
        ti.Save(target.FavoritesIndexPath);
        var si = source.LoadIndex();
        si.Entries.Single(e => e.UserName == "My Local").QuickKey = "1"; // synced to the target's "My Local" too
        si.Save(source.FavoritesIndexPath);
        var p = CardSync.Preview(source, target);
        Assert.False(p.IsBlocked);
        Assert.Contains(p.Issues, i => i.Severity == Severity.Warning && i.Message.Contains("quick key 1"));
    }

    [Fact]
    public void Two_backups_in_the_same_second_get_distinct_folders()
    {
        var card = Target();
        var a = SdCard.Open(card.DataRoot).TakeBackup();
        var b = SdCard.Open(card.DataRoot).TakeBackup();
        var c = SdCard.Open(card.DataRoot).TakeBackup();
        Assert.Equal(3, new[] { a, b, c }.Distinct().Count());
        Assert.All(new[] { a, b, c }, p => Assert.True(File.Exists(Path.Combine(p!, "f_list.cfg"))));
    }
}
