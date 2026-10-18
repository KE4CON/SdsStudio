using SdsStudio.Core;
using SdsStudio.Core.Csv;
using SdsStudio.Core.Diff;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Validation;

namespace SdsStudio.Tests.Core;

public class ValidationTests
{
    private static FavoritesList Sample() => FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));

    [Fact]
    public void Sample_list_has_no_errors() =>
        Assert.DoesNotContain(Validator.Validate(Sample()), i => i.Severity == Severity.Error);

    [Fact]
    public void Flags_bad_values()
    {
        var list = Sample();
        var ch = list.AllChannels().First().Channel;
        ch.FrequencyHz = 600_000_000;        // outside coverage
        ch.Modulation = "WFM";               // not allowed on C-Freq
        ch.AudioOption = "Tone=C999";        // malformed
        ch.Delay = "7";                      // not a legal delay
        list.AllTalkgroups().First().Talkgroup.Tgid = "70000"; // > 65535 on P25
        list.AllChannels().Last().Channel.Name = new string('x', 65);

        var issues = Validator.Validate(list);
        Assert.Contains(issues, i => i.Severity == Severity.Warning && i.Message.Contains("outside"));
        Assert.Contains(issues, i => i.Message.Contains("Modulation"));
        Assert.Contains(issues, i => i.Message.Contains("Audio option"));
        Assert.Contains(issues, i => i.Message.Contains("Delay"));
        Assert.Contains(issues, i => i.Message.Contains("TGID '70000'"));
        Assert.Contains(issues, i => i.Message.Contains("max is 64"));
    }

    [Fact]
    public void Flags_duplicates_and_siteless_trunk()
    {
        var list = Sample();
        var g = list.ConventionalSystems.Single().Groups.First();
        g.AddChannel("Copy", 154_415_000, "NFM").AudioOption = "Tone=C100.0";
        list.AllTalkgroups().First().Group.AddTalkgroup("Dup", "1001");
        list.AddTrunkSystem("Empty", "P25Standard");

        var issues = Validator.Validate(list);
        Assert.Contains(issues, i => i.Message.StartsWith("Duplicate of"));
        Assert.Contains(issues, i => i.Message.Contains("duplicates"));
        Assert.Contains(issues, i => i.Severity == Severity.Error && i.Message.Contains("no sites"));
    }

    [Theory]
    [InlineData("P25Standard", "1", true)]
    [InlineData("P25Standard", "65535", true)]
    [InlineData("P25Standard", "0", false)]
    [InlineData("P25Standard", "i16777215", true)]
    [InlineData("MotoTrbo", "16777215", true)]
    [InlineData("Nxdn", "65536", false)]
    [InlineData("Edacs", "02-123", true)]
    [InlineData("Ltr", "1-05-123", true)]
    [InlineData("Ltr", "123", false)]
    [InlineData("Motorola", "100-12", true)]   // Type I: not checked per spec
    public void Tgid_formats(string type, string tgid, bool ok) => Assert.Equal(ok, TgidFormat.IsValid(type, tgid));

    [Theory]
    [InlineData("", true)]
    [InlineData("Tone=C100.0", true)]
    [InlineData("Tone=D023", true)]
    [InlineData("NAC=293", true)]
    [InlineData("NAC=Srch", true)]
    [InlineData("ColorCode=15", true)]
    [InlineData("ColorCode=16", false)]
    [InlineData("RAN=63", true)]
    [InlineData("Area=2", false)]
    public void Audio_options(string value, bool ok) => Assert.Equal(ok, AudioOption.IsValid(value));

    [Theory]
    [InlineData("100", "Tone=C100.0")]
    [InlineData("CTCSS 67", "Tone=C67.0")]
    [InlineData("D023", "Tone=D023")]
    [InlineData("NAC 293", "NAC=293")]
    [InlineData("", "")]
    public void Audio_option_from_friendly_input(string input, string expected) =>
        Assert.Equal(expected, AudioOption.FromUserInput(input));
}

public class CsvTests
{
    [Fact]
    public void Export_then_import_reproduces_channels()
    {
        var src = FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));
        var csv = ChannelCsv.Export(src);

        var dest = FavoritesList.CreateNew();
        dest.AddTrunkSystem("Sample P25", "P25Standard").AddSite("S").AddFrequency(851_012_500);
        var result = ChannelCsv.Import(dest, csv);

        Assert.Empty(result.Errors);
        Assert.Equal(5, result.Added);
        Assert.Equal(
            src.AllChannels().Select(x => (x.Group.Name, x.Channel.Name, x.Channel.FrequencyHz, x.Channel.AudioOption, x.Channel.FuncTagId)),
            dest.AllChannels().Select(x => (x.Group.Name, x.Channel.Name, x.Channel.FrequencyHz, x.Channel.AudioOption, x.Channel.FuncTagId)));
        Assert.Equal(src.AllTalkgroups().Select(t => t.Talkgroup.Tgid), dest.AllTalkgroups().Select(t => t.Talkgroup.Tgid));
    }

    [Fact]
    public void Import_accepts_friendly_values_and_reports_bad_rows()
    {
        var list = FavoritesList.CreateNew();
        var csv = "System,Department,Name,Frequency,Modulation,Tone,ServiceType\n" +
                  "Hams,Repeaters,W9 Repeater,146.880,fm,107.2,Ham\n" +
                  "Hams,Repeaters,Broken,abc,fm,,Ham\n" +
                  "\"Hams, Local\",Simplex,\"Calling, 2m\",146.52,FM,,13\n";
        var r = ChannelCsv.Import(list, csv);

        Assert.Equal(2, r.Added);
        Assert.Single(r.Errors);
        var ch = list.AllChannels().First().Channel;
        Assert.Equal("Tone=C107.2", ch.AudioOption);
        Assert.Equal("FM", ch.Modulation);
        Assert.Equal("13", ch.FuncTagId);
        Assert.Equal("Hams, Local", list.ConventionalSystems.Last().Name);
    }
}

public class DiffTests
{
    [Fact]
    public void Reports_added_removed_and_changed()
    {
        var a = FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));
        var b = FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));
        var fire = b.ConventionalSystems.Single().Groups.First();
        fire.Channels.First().AudioOption = "Tone=C103.5";
        b.Remove(fire.Channels.Last());
        fire.AddChannel("New Channel", 154_100_000);

        var changes = ListDiff.Compare(a, b);
        Assert.Contains(changes, c => c.Kind == ChangeKind.Changed && c.Detail.Contains("Tone: 'Tone=C100.0' → 'Tone=C103.5'"));
        Assert.Contains(changes, c => c.Kind == ChangeKind.Removed && c.Path.EndsWith("Fire Tac 2"));
        Assert.Contains(changes, c => c.Kind == ChangeKind.Added && c.Path.EndsWith("New Channel"));
        Assert.Equal(3, changes.Count);
    }

    [Fact]
    public void Identical_lists_have_no_changes()
    {
        var a = FavoritesList.Load(HpdFileTests.Fixture("sample_favorites.hpd"));
        Assert.Empty(ListDiff.Compare(a, a));
    }
}

public class SdCardTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sdstest_" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    [Fact]
    public void Create_list_save_and_reload()
    {
        var card = SdCard.CreateEmpty(_root);
        File.WriteAllText(card.AppDataPath, "resume state");

        var entry = card.CreateList("EMMCOM Incident");
        Assert.Equal("f_000001.hpd", entry.FileName);
        Assert.False(File.Exists(card.AppDataPath)); // spec: delete app_data.cfg after writing

        var reopened = SdCard.Open(_root);           // card root works...
        Assert.Equal(card.DataRoot, SdCard.Open(card.DataRoot).DataRoot); // ...and so does BCDx36HP
        var e = Assert.Single(reopened.LoadIndex().Entries);
        Assert.Equal("EMMCOM Incident", e.UserName);
        Assert.True(e.Monitor);

        var list = reopened.LoadList(e);
        list.AddConventionalSystem("Interop").AddGroup("Nat'l").AddChannel("VCALL10", 155_752_500, "NFM");
        reopened.SaveList(e, list);
        Assert.NotNull(reopened.LastBackupPath);
        Assert.Single(reopened.LoadList(e).AllChannels());
        Assert.Equal("f_000002.hpd", reopened.NextListFileName());
    }

    // Regression: CreateList wrote f_list.cfg without first backing up favorites_lists.
    [Fact]
    public void CreateList_backs_up_f_list_before_writing_and_deletes_app_data()
    {
        var card = SdCard.CreateEmpty(_root);
        card.CreateList("First");
        var before = File.ReadAllText(card.FavoritesIndexPath);
        File.WriteAllText(card.AppDataPath, "resume state");

        var fresh = SdCard.Open(_root);   // new session object: no backup taken yet
        fresh.CreateList("Second");

        Assert.NotNull(fresh.LastBackupPath);
        Assert.StartsWith(fresh.BackupRoot, fresh.LastBackupPath);
        Assert.False(fresh.LastBackupPath!.StartsWith(fresh.FavoritesFolder)); // never inside favorites_lists
        Assert.Equal(before, File.ReadAllText(Path.Combine(fresh.LastBackupPath, "f_list.cfg")));
        Assert.True(File.Exists(Path.Combine(fresh.LastBackupPath, "f_000001.hpd")));
        Assert.NotEqual(before, File.ReadAllText(fresh.FavoritesIndexPath));
        Assert.False(File.Exists(fresh.AppDataPath));
    }

    [Fact]
    public void Reads_f_list_cfg_fixture()
    {
        var idx = FavoritesIndex.Load(HpdFileTests.Fixture("f_list.cfg"));
        var e = Assert.Single(idx.Entries);
        Assert.Equal("My Local", e.UserName);
        Assert.Equal("f_000001.hpd", e.FileName);
        Assert.Equal("1", e.QuickKey);
    }
}
