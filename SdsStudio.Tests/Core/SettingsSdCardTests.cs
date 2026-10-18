using SdsStudio.Core;
using SdsStudio.Core.Settings;

namespace SdsStudio.Tests.Core;

public sealed class SettingsSdCardTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sds_settings_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private SdCard MakeCard()
    {
        var card = SdCard.CreateEmpty(_root);
        File.Copy(HpdFileTests.Fixture("profile.cfg"), card.ProfilePath);
        File.Copy(HpdFileTests.Fixture("discvery.cfg"), card.DiscoveryPath);
        File.WriteAllText(card.AppDataPath, "resume");
        return card;
    }

    [Fact]
    public void Paths_use_spec_file_names()
    {
        var card = SdCard.CreateEmpty(_root);
        Assert.Equal(Path.Combine(card.DataRoot, "profile.cfg"), card.ProfilePath);
        Assert.Equal(Path.Combine(card.DataRoot, "discvery.cfg"), card.DiscoveryPath);
        Assert.Null(card.LoadProfile());
        Assert.Null(card.LoadDiscovery());
    }

    [Fact]
    public void SaveProfile_backs_up_first_and_deletes_app_data()
    {
        var card = MakeCard();
        var original = File.ReadAllBytes(card.ProfilePath);
        var p = card.LoadProfile()!;
        p.Global!.Volume = "4";
        card.SaveProfile(p);

        Assert.False(File.Exists(card.AppDataPath));
        Assert.NotNull(card.LastBackupPath); // favorites_lists backup, as for SaveList
        var backup = card.SettingsBackupPaths["profile.cfg"];
        Assert.StartsWith(card.BackupRoot, backup);
        Assert.Equal(original, File.ReadAllBytes(backup));
        Assert.Equal("4", card.LoadProfile()!.Global!.Volume);
    }

    [Fact]
    public void Backup_is_taken_once_per_session_so_it_keeps_the_original()
    {
        var card = MakeCard();
        var original = File.ReadAllBytes(card.ProfilePath);
        var p = card.LoadProfile()!;
        p.Global!.Volume = "4";
        card.SaveProfile(p);
        p.Global.Volume = "5";
        card.SaveProfile(p);
        Assert.Equal(original, File.ReadAllBytes(card.SettingsBackupPaths["profile.cfg"]));
    }

    [Fact]
    public void SaveDiscovery_backs_up_and_deletes_app_data()
    {
        var card = MakeCard();
        var d = card.LoadDiscovery()!;
        d.Conventional[0].Delay = "0";
        card.SaveDiscovery(d);
        Assert.False(File.Exists(card.AppDataPath));
        Assert.True(File.Exists(card.SettingsBackupPaths["discvery.cfg"]));
        Assert.Equal("0", card.LoadDiscovery()!.Conventional[0].Delay);
    }

    [Fact]
    public void Model_comes_from_profile_then_scanner_inf()
    {
        var card = MakeCard();
        Assert.Equal(ScannerModel.SDS100, card.ReadScannerModel());

        File.Delete(card.ProfilePath);
        Assert.Equal(ScannerModel.Unknown, card.ReadScannerModel());
        File.WriteAllText(card.ScannerInfoPath, "Scanner\tSDS200\t0123456789\t1.23.45\r\n");
        Assert.Equal(ScannerModel.SDS200, card.ReadScannerModel());
    }
}
