using SdsStudio.Core;
using SdsStudio.Core.Backups;
using SdsStudio.Core.Hpd;
using SdsStudio.Core.Settings;

namespace SdsStudio.Tests.Core;

/// <summary>The backup browser: list, compare with the card now, restore whole or one list.</summary>
public sealed class CardBackupsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sds_backups_" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    private SdCard Card() => CardSyncTests.MakeCard(_root, "card", ScannerModel.SDS200,
        ("My Local", CardSyncTests.Sample()),
        ("Fire", CardSyncTests.Simple("County Fire", ("Dispatch", 154_415_000))));

    private static string ListPath(SdCard c, string file) => Path.Combine(c.FavoritesFolder, file);

    /// <summary>Saves an edit through the normal path, which writes a backup of the lists before it.</summary>
    private static string SaveFireWithTac(SdCard card)
    {
        var s = SdCard.Open(card.DataRoot);
        var e = s.LoadIndex().Entries.Single(x => x.UserName == "Fire");
        var l = s.LoadList(e);
        l.AllChannels().First().Group.AddChannel("Tac 2", 154_280_000, "NFM");
        s.SaveList(e, l);
        return s.LastBackupPath!;
    }

    [Fact]
    public void Lists_backups_newest_first_with_files_size_and_lists()
    {
        var card = Card();
        Assert.Empty(CardBackups.List(card));
        var first = SaveFireWithTac(card);
        var second = SaveFireWithTac(card);
        var s = SdCard.Open(card.DataRoot);
        var p = s.LoadProfile()!; p.Global!.Volume = "5"; s.SaveProfile(p); // also writes a favorites backup + profile backup
        Directory.CreateDirectory(Path.Combine(card.BackupRoot, "not a backup"));
        File.WriteAllText(Path.Combine(card.BackupRoot, "notes.txt"), "x");

        var all = CardBackups.List(card);

        Assert.Equal(4, all.Count); // 3 favorites + 1 profile; unrelated items ignored
        Assert.Equal(3, all.Count(b => b.Kind == BackupKind.FavoritesLists));
        var profile = Assert.Single(all, b => b.Kind == BackupKind.Profile);
        Assert.Equal("Scanner settings (profile.cfg)", profile.KindText);
        Assert.True(all.Zip(all.Skip(1)).All(x => (x.First.Taken, x.First.Sequence).CompareTo((x.Second.Taken, x.Second.Sequence)) >= 0));
        var oldest = all.Last(b => b.Kind == BackupKind.FavoritesLists);
        Assert.Equal(Path.GetFileName(first), oldest.Name);
        Assert.Equal(new[] { "f_000001.hpd", "f_000002.hpd", "f_list.cfg" }, oldest.Files.Select(f => f.Name));
        Assert.Equal(oldest.Files.Sum(f => new FileInfo(Path.Combine(first, f.Name)).Length), oldest.TotalBytes);
        Assert.Equal(new[] { "My Local", "Fire" }, oldest.Lists.Select(l => l.Name));
        Assert.StartsWith("2 favorites lists, 3 files, ", oldest.ContentsText);
        Assert.NotNull(CardBackups.Find(card, Path.GetFileName(second)));
        Assert.Null(CardBackups.Find(card, "favorites_lists_19990101_000000"));
    }

    [Fact]
    public void Compare_shows_changed_same_deleted_and_new_lists()
    {
        var card = Card();
        var backup = SaveFireWithTac(card); // backup = before "Tac 2"
        var s = SdCard.Open(card.DataRoot);
        s.CreateList("Made later");
        var idx = s.LoadIndex();
        File.Delete(ListPath(card, "f_000001.hpd"));
        idx.Remove("f_000001.hpd");
        s.SaveIndex(idx);

        var diff = CardBackups.Compare(card, CardBackups.Find(card, Path.GetFileName(backup))!);

        Assert.False(diff.IsSameAsCard);
        Assert.True(diff.IndexDiffers);
        var local = Assert.Single(diff.Lists, l => l.FileName == "f_000001.hpd");
        Assert.Equal(BackupListState.OnlyInBackup, local.State);
        var fire = Assert.Single(diff.Lists, l => l.FileName == "f_000002.hpd");
        Assert.Equal(BackupListState.Changed, fire.State);
        Assert.Equal(1, fire.Removed); // restoring removes "Tac 2" again
        Assert.Contains("Tac 2", fire.Changes.Single().Path);
        Assert.Equal("Restoring would: 0 added, 1 removed, 0 changed.", fire.ChangeText);
        var later = Assert.Single(diff.Lists, l => l.Name == "Made later");
        Assert.Equal(BackupListState.OnlyOnCard, later.State);
        Assert.Contains("1 list changed since", diff.Summary);
        Assert.Contains("1 deleted since", diff.Summary);
        Assert.Contains("1 made since", diff.Summary);
    }

    [Fact]
    public void A_backup_identical_to_the_card_compares_as_same()
    {
        var card = Card();
        var b = CardBackups.Find(card, Path.GetFileName(SdCard.Open(card.DataRoot).TakeBackup()!))!;
        var diff = CardBackups.Compare(card, b);
        Assert.True(diff.IsSameAsCard);
        Assert.All(diff.Lists, l => Assert.Equal(BackupListState.Same, l.State));
        Assert.Equal("This backup is the same as the card now — restoring it would change nothing.", diff.Summary);
    }

    [Fact]
    public void Restore_takes_a_fresh_backup_first_puts_files_back_and_deletes_app_data()
    {
        var card = Card();
        var backupPath = SaveFireWithTac(card);
        var newer = SdCard.Open(card.DataRoot).CreateList("Made later").FileName;
        var nowFire = File.ReadAllBytes(ListPath(card, "f_000002.hpd"));
        var nowIndex = File.ReadAllBytes(card.FavoritesIndexPath);
        File.WriteAllText(card.AppDataPath, "resume");

        var r = CardBackups.Restore(card, CardBackups.Find(card, Path.GetFileName(backupPath))!);

        Assert.NotNull(r.SafetyBackupPath);
        Assert.NotEqual(backupPath, r.SafetyBackupPath);
        Assert.Equal(nowFire, File.ReadAllBytes(Path.Combine(r.SafetyBackupPath!, "f_000002.hpd"))); // the card as it was
        Assert.Equal(nowIndex, File.ReadAllBytes(Path.Combine(r.SafetyBackupPath!, "f_list.cfg")));
        foreach (var f in Directory.GetFiles(backupPath))
            Assert.Equal(File.ReadAllBytes(f), File.ReadAllBytes(ListPath(card, Path.GetFileName(f))));
        Assert.False(File.Exists(ListPath(card, newer)));
        Assert.Equal(new[] { newer }, r.FilesRemoved);
        Assert.False(File.Exists(card.AppDataPath));
        Assert.Contains("can be undone", r.Summary);
    }

    [Fact]
    public void A_restore_can_itself_be_undone_round_trip()
    {
        var card = Card();
        var backupPath = SaveFireWithTac(card);
        SdCard.Open(card.DataRoot).CreateList("Made later");
        var before = Directory.GetFiles(card.FavoritesFolder).ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes);

        var r = CardBackups.Restore(card, CardBackups.Find(card, Path.GetFileName(backupPath))!);
        Assert.False(CardBackups.Compare(card, CardBackups.Find(card, Path.GetFileName(r.SafetyBackupPath!))!).IsSameAsCard);
        var undo = CardBackups.Restore(card, CardBackups.Find(card, Path.GetFileName(r.SafetyBackupPath!))!);

        var after = Directory.GetFiles(card.FavoritesFolder).ToDictionary(f => Path.GetFileName(f), File.ReadAllBytes);
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));
        foreach (var (name, bytes) in before) Assert.Equal(bytes, after[name]);
        Assert.NotNull(undo.SafetyBackupPath);
        Assert.Equal(4, Directory.GetDirectories(card.BackupRoot).Length); // save, new list, restore, undo — each kept
    }

    [Fact]
    public void Restore_just_one_list_leaves_the_rest_and_keeps_its_f_list_line()
    {
        var card = Card();
        var backupPath = SaveFireWithTac(card);
        // Since the backup: change "My Local" too, and give Fire a new quick key on the card.
        var s = SdCard.Open(card.DataRoot);
        var idx = s.LoadIndex();
        idx.Entries.Single(e => e.UserName == "Fire").QuickKey = "6";
        s.SaveIndex(idx);
        var local = s.LoadList(idx.Entries[0]);
        local.AddConventionalSystem("Extra");
        s.SaveList(idx.Entries[0], local);
        var localNow = File.ReadAllBytes(ListPath(card, "f_000001.hpd"));
        File.WriteAllText(card.AppDataPath, "resume");

        var r = CardBackups.RestoreList(card, CardBackups.Find(card, Path.GetFileName(backupPath))!, "f_000002.hpd");

        Assert.Equal(File.ReadAllBytes(Path.Combine(backupPath, "f_000002.hpd")), File.ReadAllBytes(ListPath(card, "f_000002.hpd")));
        Assert.Equal(localNow, File.ReadAllBytes(ListPath(card, "f_000001.hpd")));      // other list untouched
        Assert.Equal("6", card.LoadIndex().Entries.Single(e => e.UserName == "Fire").QuickKey); // f_list line kept
        Assert.Equal(new[] { "f_000002.hpd" }, r.FilesWritten);
        Assert.NotNull(r.SafetyBackupPath);
        Assert.False(File.Exists(card.AppDataPath));
    }

    [Fact]
    public void Restoring_a_deleted_list_brings_its_f_list_line_back()
    {
        var card = Card();
        var backup = CardBackups.Find(card, Path.GetFileName(SdCard.Open(card.DataRoot).TakeBackup()!))!;
        var s = SdCard.Open(card.DataRoot);
        var idx = s.LoadIndex();
        var original = idx.Entries.Single(e => e.FileName == "f_000001.hpd").Record.ToLine();
        idx.Remove("f_000001.hpd");
        s.SaveIndex(idx);
        File.Delete(ListPath(card, "f_000001.hpd"));

        var r = CardBackups.RestoreList(card, backup, "f_000001.hpd");

        Assert.Contains("f_list.cfg", r.FilesWritten);
        var back = card.LoadIndex().Entries.Single(e => e.FileName == "f_000001.hpd");
        Assert.Equal(original, back.Record.ToLine());
        Assert.True(File.Exists(ListPath(card, "f_000001.hpd")));
    }

    [Fact]
    public void Restore_list_rejects_bad_names()
    {
        var card = Card();
        var backup = CardBackups.Find(card, Path.GetFileName(SdCard.Open(card.DataRoot).TakeBackup()!))!;
        Assert.Throws<ArgumentException>(() => CardBackups.RestoreList(card, backup, "../profile.cfg"));
        Assert.Throws<ArgumentException>(() => CardBackups.RestoreList(card, backup, "f_list.cfg"));
        Assert.Throws<FileNotFoundException>(() => CardBackups.RestoreList(card, backup, "f_000099.hpd"));
    }

    [Fact]
    public void Profile_backup_compares_and_restores_with_its_own_backup_first()
    {
        var card = Card();
        var original = File.ReadAllBytes(card.ProfilePath);
        var s = SdCard.Open(card.DataRoot);
        var p = s.LoadProfile()!; p.Global!.Volume = "5"; s.SaveProfile(p);
        var changed = File.ReadAllBytes(card.ProfilePath);
        var backup = Assert.Single(CardBackups.List(card), b => b.Kind == BackupKind.Profile);
        Assert.Equal(original, File.ReadAllBytes(backup.Path));

        var diff = CardBackups.Compare(card, backup);
        Assert.Equal(2, diff.SettingsLinesDiffering); // one GlobalSetting line each way
        Assert.Equal("2 lines differ from the card now.", diff.Summary);

        File.WriteAllText(card.AppDataPath, "resume");
        var r = CardBackups.Restore(card, backup);
        Assert.Equal(original, File.ReadAllBytes(card.ProfilePath));
        Assert.Equal(changed, File.ReadAllBytes(r.SafetyBackupPath!));
        Assert.False(File.Exists(card.AppDataPath));
        Assert.Equal(new[] { ProfileConfig.FileName }, r.FilesWritten);
    }

    [Fact]
    public void Backups_never_go_inside_favorites_lists()
    {
        var card = Card();
        SaveFireWithTac(card);
        CardBackups.Restore(card, CardBackups.List(card)[0]);
        Assert.All(Directory.GetFiles(card.FavoritesFolder), f => Assert.Matches(@"^(f_list\.cfg|f_\d{6}\.hpd)$", Path.GetFileName(f)));
        Assert.Equal(Path.GetDirectoryName(card.DataRoot), Path.GetDirectoryName(card.BackupRoot));
        Assert.True(HpdFile.Load(card.FavoritesIndexPath).Records.Count > 0);
    }
}
