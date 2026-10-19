using SdsStudio.Core.CardFolders;
using SdsStudio.Core.Favorites;
using SdsStudio.Core.Settings;

namespace SdsStudio.Tests.Core;

/// <summary>
/// The card folders SDS Studio reads but never writes: discovery results, activity logs,
/// recordings, scanner.inf / hpdb.cfg freshness. Fixtures are synthetic, built from the File
/// Specification v2.00's own examples (no real samples exist — Jim's card has these folders empty).
/// </summary>
public class CardFoldersTests
{
    // ------------------------------------------------------------ hexadecimal time stamp names

    [Fact]
    public void Hex_timestamp_decodes_the_spec_example_with_its_lost_digit_restored()
    {
        // Spec: "4D786CA -> 2018-11-24_13-37-24". 2018-11-24 13:37:24 packs to 0x4D786CAC.
        Assert.Equal(new DateTime(2018, 11, 24, 13, 37, 24), CardTimeNames.DecodeHexTimestamp("4D786CAC"));
        Assert.Equal("4D786CAC", CardTimeNames.EncodeHexTimestamp(new DateTime(2018, 11, 24, 13, 37, 24)));
    }

    [Fact]
    public void Hex_timestamp_spec_example_read_literally_is_a_different_date()
    {
        // The 7-digit example as printed decodes (with the spec's own bit layout) to 1982 — proof the
        // example lost its last hex digit, not that the layout is wrong.
        Assert.Equal(new DateTime(1982, 6, 23, 16, 54, 20), CardTimeNames.DecodeHexTimestamp("4D786CA"));
    }

    [Theory]
    [InlineData("4d786cac")]   // lower case
    [InlineData(" 4D786CAC ")] // stray spaces
    public void Hex_timestamp_is_case_and_space_tolerant(string name) =>
        Assert.Equal(new DateTime(2018, 11, 24, 13, 37, 24), CardTimeNames.DecodeHexTimestamp(name));

    [Theory]
    [InlineData("")]
    [InlineData("NOTHEX")]
    [InlineData("123456789")]  // 9 digits: more than 32 bits
    [InlineData("00000000")]   // month 0, day 0
    [InlineData("4DFF6CAC")]   // month 15
    public void Hex_timestamp_rejects_names_that_are_not_real_times(string name) =>
        Assert.Null(CardTimeNames.DecodeHexTimestamp(name));

    [Fact]
    public void Hex_timestamp_round_trips_and_keeps_two_second_resolution()
    {
        for (var t = new DateTime(1980, 1, 1); t.Year < 2107; t = t.AddDays(397).AddMinutes(61).AddSeconds(7))
        {
            var even = t.AddSeconds(-(t.Second % 2));
            Assert.Equal(even, CardTimeNames.DecodeHexTimestamp(CardTimeNames.EncodeHexTimestamp(t)));
        }
    }

    [Fact]
    public void Recording_names_are_read_in_both_orders()
    {
        Assert.True(CardTimeNames.TryParseRecordingName("2018-11-24_13-37-24.wav", out var a));
        Assert.Equal(new DateTime(2018, 11, 24, 13, 37, 24), a);
        // Discovery folders: ss-mm-hh_DD-MM-YYYY.
        Assert.True(CardTimeNames.TryParseRecordingName("30-15-08_01-10-2026.wav", out var b));
        Assert.Equal(new DateTime(2026, 10, 1, 8, 15, 30), b);
        Assert.False(CardTimeNames.TryParseRecordingName("oddname.wav", out _));
        Assert.False(CardTimeNames.TryParseRecordingName("99-99-99_99-99-9999.wav", out _));
    }

    [Fact]
    public void Activity_log_names_give_start_and_system()
    {
        Assert.True(CardTimeNames.TryParseActivityLogName("2026-10-01_08-00-00_Sample P25.log", out var t, out var sys));
        Assert.Equal(new DateTime(2026, 10, 1, 8, 0, 0), t);
        Assert.Equal("Sample P25", sys);
        // The spec draws "SystemName .log" with a space before the extension.
        Assert.True(CardTimeNames.TryParseActivityLogName("2026-10-01_08-00-00_Metro .log", out _, out var sys2));
        Assert.Equal("Metro", sys2);
        Assert.False(CardTimeNames.TryParseActivityLogName("notes.log", out _, out _));
    }

    // ------------------------------------------------------------ tones

    [Theory]
    [InlineData("C100.0", DiscoveryToneKind.Ctcss, "Tone=C100.0")]
    [InlineData("C67.0", DiscoveryToneKind.Ctcss, "Tone=C67.0")]
    [InlineData("D023", DiscoveryToneKind.Dcs, "Tone=D023")]
    [InlineData("TONE=D006", DiscoveryToneKind.Dcs, "Tone=D006")]
    [InlineData("NFF", DiscoveryToneKind.Nac, "NAC=FF")]
    [InlineData("N0", DiscoveryToneKind.Nac, "NAC=0")]
    [InlineData("NFFF", DiscoveryToneKind.Nac, "NAC=FFF")]
    [InlineData("ColorCode1", DiscoveryToneKind.ColorCode, "ColorCode=1")]
    [InlineData("RAN63", DiscoveryToneKind.Ran, "RAN=63")]
    [InlineData("Area1", DiscoveryToneKind.Area, "Area=1")]
    [InlineData("None", DiscoveryToneKind.None, "")]
    [InlineData("", DiscoveryToneKind.None, "")]
    public void Folder_tone_parts_follow_the_sub_audio_sheet(string part, DiscoveryToneKind kind, string favorites)
    {
        var tone = DiscoveryTone.ParseFolderPart(part);
        Assert.Equal(kind, tone.Kind);
        Assert.Equal(favorites, tone.FavoritesAudioOption);
    }

    [Fact]
    public void Common_id_and_unknown_folder_tones_cannot_be_written_to_favorites()
    {
        Assert.Equal(DiscoveryToneKind.CommonId, DiscoveryTone.ParseFolderPart("CommonID1").Kind);
        Assert.Null(DiscoveryTone.ParseFolderPart("CommonID1").FavoritesAudioOption);
        Assert.Equal(DiscoveryToneKind.Unknown, DiscoveryTone.ParseFolderPart("Q123").Kind);
        Assert.Null(DiscoveryTone.ParseFolderPart("Q123").FavoritesAudioOption);
        Assert.Null(DiscoveryTone.ParseFolderPart("C99.9").FavoritesAudioOption); // not on the CTCSS list
    }

    [Theory]
    [InlineData("TONE=C100.0", "C100.0")]
    [InlineData("TONE=D023,L/O", "D023")]
    [InlineData("NAC=FF", "NFF")]
    [InlineData("Color Code=1", "CC1")] // detail.log spelling
    [InlineData("ColorCode=1", "CC1")]  // summary.log spelling
    [InlineData("RAN=5", "RAN5")]
    [InlineData("Area=0", "AREA0")]
    [InlineData("None", "")]
    public void Log_and_folder_forms_of_one_code_match(string logText, string key) =>
        Assert.Equal(key, DiscoveryTone.ParseLogOption(logText).MatchKey);

    [Fact]
    public void Tone_lockout_suffix_is_kept()
    {
        var t = DiscoveryTone.ParseLogOption("TONE=D023,L/O");
        Assert.True(t.ToneLockout);
        Assert.Equal("DCS 023 L/O", t.Display);
    }

    [Fact]
    public void Comma_split_lines_keep_the_lockout_suffix_with_its_tone() =>
        Assert.Equal(new[] { "Summary_C_Log", "154415000", "TONE=D023,L/O", "NFM" },
            CardLogLines.Split("Summary_C_Log,154415000,TONE=D023,L/O,NFM"));

    // ------------------------------------------------------------ discovery

    [Fact]
    public void Finds_every_run_folder_sorted_by_kind_session_and_run()
    {
        using var fx = new CardFolderFixture();
        var runs = DiscoveryReader.FindRuns(fx.DataRoot);
        Assert.Equal(new[] { "Session0001_Run0001", "Session0001_Run0002", "Session0002_Run0001" }, runs.Select(r => r.FolderName));
        Assert.Equal(new[] { DiscoveryKind.Conventional, DiscoveryKind.Conventional, DiscoveryKind.Trunk }, runs.Select(r => r.Kind));
        Assert.Equal("Session0001", runs[0].SessionName);
        Assert.Equal(2, runs[1].RunNumber);
    }

    [Fact]
    public void Conventional_run_merges_summary_detail_and_folders()
    {
        using var fx = new CardFolderFixture();
        var run = DiscoveryReader.ReadRun(DiscoveryReader.FindRuns(fx.DataRoot)[0]);

        Assert.True(run.HasSummary && run.HasDetail);
        Assert.Equal("25000000", run.Settings!.Lower);
        Assert.Equal("25.0000–512.0000 MHz · AUTO", run.Settings.Describe());
        Assert.Equal(new long[] { 25_000_000, 154_415_000, 225_000_000, 462_562_500, 851_012_500 }, run.Items.Select(i => i.FrequencyHz!.Value));

        var ch225 = run.Items.Single(i => i.FrequencyHz == 225_000_000);
        Assert.Equal(DiscoveryToneKind.Ctcss, ch225.Tone.Kind);
        Assert.Equal("FM", ch225.Modulation);
        Assert.Equal(12, ch225.Hits);                    // summary.log's count wins over the 2 detail lines
        Assert.Equal(2, ch225.DetailCount);
        Assert.Equal(new DateTime(2026, 10, 1, 8, 15, 30), ch225.FirstHeard);
        Assert.Equal(new DateTime(2026, 10, 1, 9, 2, 11), ch225.LastHeard);
        Assert.Equal(2, ch225.Recordings.Count);
        Assert.Equal("225000000_FM_C100.0", ch225.FolderName);
        Assert.Equal(new[] { "detail", "folder", "summary" }, ch225.Sources);

        var nac = run.Items.Single(i => i.FrequencyHz == 851_012_500);
        Assert.Equal("Sample Fire", nac.Name);
        Assert.Equal("S", nac.Type);
        Assert.True(nac.Known);
        Assert.Single(nac.Recordings);

        // "Color Code=1" (detail) and "ColorCode=1" (summary) and folder "ColorCode1" are one channel.
        var dmr = run.Items.Single(i => i.FrequencyHz == 462_562_500);
        Assert.Equal(new[] { "detail", "folder", "summary" }, dmr.Sources);

        var dcs = run.Items.Single(i => i.FrequencyHz == 154_415_000);
        Assert.True(dcs.Tone.ToneLockout);
        Assert.True(dcs.Avoid);
        Assert.Empty(dcs.Recordings);
    }

    [Fact]
    public void Conventional_run_reports_every_line_and_folder_it_skipped()
    {
        using var fx = new CardFolderFixture();
        var run = DiscoveryReader.ReadRun(DiscoveryReader.FindRuns(fx.DataRoot)[0]);
        var skipped = run.Report.Skipped.Select(i => i.ToString()).ToList();
        Assert.Contains(skipped, s => s.Contains("summary.log") && s.Contains("\"abc\""));
        Assert.Contains(skipped, s => s.Contains("unknown line type \"Mystery_Line\""));
        Assert.Contains(skipped, s => s.Contains("notafrequency"));
        Assert.Equal(3, skipped.Count);
        Assert.Equal(5, run.Report.Added);
    }

    [Fact]
    public void A_run_with_only_channel_folders_is_still_read()
    {
        using var fx = new CardFolderFixture();
        var run = DiscoveryReader.ReadRun(DiscoveryReader.FindRuns(fx.DataRoot)[1]);
        Assert.False(run.HasSummary);
        var item = Assert.Single(run.Items);
        Assert.Equal(460_000_000, item.FrequencyHz);
        Assert.Null(item.Hits);
        Assert.Equal(new DateTime(2026, 10, 2, 12, 0, 0), item.LastHeard);
        Assert.Contains(run.Report.Issues, i => i.Message.Contains("no summary.log"));
    }

    [Fact]
    public void Trunk_run_reads_talkgroups_units_and_system()
    {
        using var fx = new CardFolderFixture();
        var run = DiscoveryReader.ReadRun(DiscoveryReader.FindRuns(fx.DataRoot)[2]);
        Assert.Equal("Sample P25", run.Settings!.SystemName);
        Assert.Equal("P25Standard", run.Settings.SystemType);
        Assert.Equal(new[] { "125", "2001", "65535" }, run.Items.Select(i => i.Tgid));

        var tg = run.Items[0];
        Assert.Equal("Fire Dispatch", tg.Name);
        Assert.Equal("DIGITAL", tg.AudioMode);
        Assert.Equal(7, tg.Hits);
        Assert.Equal(new long[] { 1_234_567 }, tg.UnitIds); // unit 0 = "not detected" is left out
        Assert.Equal("293h", tg.DigitalCode);
        Assert.Equal("A", tg.FolderSuffix);
        Assert.Equal(2, tg.Recordings.Count);
        Assert.Equal(new DateTime(2026, 10, 2, 18, 5, 40), tg.LastHeard);
        Assert.Empty(run.Report.Skipped);
    }

    [Fact]
    public void Missing_or_garbage_discovery_content_never_throws()
    {
        using var fx = new CardFolderFixture();
        var run0 = Path.Combine(fx.DataRoot, "discovery", "Conventional", "Session0001_Run0001");
        File.WriteAllBytes(Path.Combine(run0, "detail.log"), new byte[] { 0, 1, 2, 0xFF, 0xFE, 10, 9, 9, 9, 13, 10 });
        File.WriteAllText(Path.Combine(run0, "summary.log"), "Summary_C_Log\n\nSummary_C_Log\t\t\t\t\n");
        File.WriteAllText(Path.Combine(run0, "readme.txt"), "hello");
        var run = DiscoveryReader.ReadRun(DiscoveryReader.FindRuns(fx.DataRoot)[0]);
        Assert.NotEmpty(run.Items); // channel folders still read
        Assert.Contains(run.Report.Issues, i => i.Message.Contains("readme.txt"));

        Directory.Delete(Path.Combine(fx.DataRoot, "discovery"), recursive: true);
        Assert.Empty(DiscoveryReader.FindRuns(fx.DataRoot));
    }

    [Fact]
    public void Discovered_channels_go_into_a_department_without_duplicates()
    {
        using var fx = new CardFolderFixture();
        var run = DiscoveryReader.ReadRun(DiscoveryReader.FindRuns(fx.DataRoot)[0]);
        var list = FavoritesList.CreateNew();
        var group = list.AddConventionalSystem("Discovery").AddGroup("Session0001");

        var report = DiscoveryFavorites.AddChannels(group, run.Items);
        Assert.Equal(5, report.Added);
        var ch = group.Channels.Single(c => c.FrequencyHz == 225_000_000);
        Assert.Equal("Tone=C100.0", ch.AudioOption);
        Assert.Equal("FM", ch.Modulation);
        Assert.Equal("Disc 225.0000", ch.Name);
        Assert.Equal("Sample Fire", group.Channels.Single(c => c.FrequencyHz == 851_012_500).Name);
        Assert.Equal("NAC=FF", group.Channels.Single(c => c.FrequencyHz == 851_012_500).AudioOption);
        Assert.Contains(report.Issues, i => i.Message.Contains("lock out"));

        var again = DiscoveryFavorites.AddChannels(group, run.Items);
        Assert.Equal(0, again.Added);
        Assert.Equal(5, again.Skipped.Count());
        Assert.Equal(5, group.Channels.Count());
    }

    [Fact]
    public void Discovered_talkgroups_go_into_a_talkgroup_department()
    {
        using var fx = new CardFolderFixture();
        var run = DiscoveryReader.ReadRun(DiscoveryReader.FindRuns(fx.DataRoot)[2]);
        var list = FavoritesList.CreateNew();
        var group = list.AddTrunkSystem("Sample P25", "P25Standard").AddGroup("Found");
        var report = DiscoveryFavorites.AddTalkgroups(group, run.Items.Take(2));
        Assert.Equal(2, report.Added);
        Assert.Equal("Fire Dispatch", group.Talkgroups.First().Name);
        Assert.Equal("DIGITAL", group.Talkgroups.First().AudioType);
        Assert.Equal("Disc TG 2001", group.Talkgroups.Last().Name);

        // Wrong kind is refused, not written.
        var conv = DiscoveryReader.ReadRun(DiscoveryReader.FindRuns(fx.DataRoot)[0]);
        Assert.Equal(0, DiscoveryFavorites.AddTalkgroups(group, conv.Items).Added);
        // The list still round-trips through its text form.
        Assert.Equal(list.ToString(), FavoritesList.Parse(list.ToString()).ToString());
    }

    // ------------------------------------------------------------ activity logs + recordings

    [Fact]
    public void Activity_log_lines_become_calls_and_the_rest_are_skipped_with_reasons()
    {
        using var fx = new CardFolderFixture();
        var files = ActivityLogReader.FindFiles(fx.DataRoot);
        Assert.Equal(3, files.Count);
        var p25 = ActivityLogReader.Read(files[0]);
        Assert.Equal("Sample P25", p25.SystemName);
        Assert.Equal(2, p25.HeaderLines);
        Assert.Equal(new[] { "125", "2001", "2001" }, p25.Entries.Select(e => e.Talkgroup));
        Assert.Equal(1_234_567, p25.Entries[0].UnitId);
        Assert.Equal("Group Voice Channel Grant", p25.Entries[0].Message);
        Assert.Equal(new DateTime(2026, 10, 1, 8, 0, 5), p25.Entries[0].Time);
        Assert.Equal(new[] { ActivityLogReader.NotACallReason, ActivityLogReader.NoTimeReason }, p25.Skipped.Select(s => s.Reason));

        var fire = ActivityLogReader.Read(files[1]); // comma-separated variant
        var call = Assert.Single(fire.Entries);
        Assert.Equal("125", call.Talkgroup);
        Assert.Equal(4021, call.UnitId);
        Assert.Equal("County_Fire", fire.SystemName);

        var odd = ActivityLogReader.Read(files[2]);
        Assert.Null(odd.Started);
        Assert.Single(odd.Entries);
    }

    [Fact]
    public void Card_recordings_are_found_in_all_three_folders()
    {
        using var fx = new CardFolderFixture();
        var recs = CardRecordings.Find(fx.DataRoot);
        Assert.Equal(7, recs.Count);
        var user = recs.Single(r => r.RelativePath == "audio/user_rec/4D786CAC/2018-11-24_13-37-24.wav");
        Assert.Equal(CardRecordingKind.User, user.Kind);
        Assert.Equal(new DateTime(2018, 11, 24, 13, 37, 24), user.Start);
        Assert.Equal(new DateTime(2018, 11, 24, 13, 37, 24), user.FolderTime);
        var odd = recs.Single(r => r.FileName == "oddname.wav");
        Assert.Equal(user.FolderTime, odd.Start); // falls back to the folder's time stamp
        Assert.NotNull(odd.Problem);
        var lost = recs.Single(r => r.FileName == "unnamed.wav");
        Assert.Null(lost.Start);
        Assert.Contains("NOTHEX", lost.Problem);
        Assert.Equal(CardRecordingKind.Replay, recs.Single(r => r.RelativePath.StartsWith("audio/inner_rec/")).Kind);
        Assert.Equal(2, recs.Count(r => r.Kind == CardRecordingKind.Alert));
    }

    // ------------------------------------------------------------ freshness

    [Fact]
    public void Card_info_reads_scanner_inf_hpdb_date_tables_and_lists()
    {
        using var fx = new CardFolderFixture();
        var info = CardInfo.Read(fx.Card);
        Assert.Equal("SDS200", info.ModelName);
        Assert.Equal(ScannerModel.SDS200, info.Model);
        Assert.Equal("00000-000000000-001", info.Esn);
        Assert.Equal("1.25.00", info.Firmware); // trailing space trimmed (the real card writes "1.26.01 ")
        Assert.Equal("1.00.00", info.ZipTableVersion);
        Assert.Equal("1.00.00", info.ZipTableFileVersion);
        Assert.Equal("1.00.00", info.CityVersionDisplay);
        Assert.Equal("10/01/2026 12:34:56", info.HpdbDateText);
        Assert.Equal(new DateTime(2026, 10, 1, 12, 34, 56), info.HpdbDate);
        Assert.Equal(1, info.FavoritesListCount);
        Assert.True(info.SystemCount > 0);
        Assert.Empty(info.Problems);

        Assert.Equal(17, info.HpdbAgeDays(new DateTime(2026, 10, 18, 9, 0, 0)));
        Assert.False(info.IsHpdbStale(new DateTime(2026, 10, 18), 30));
        Assert.True(info.IsHpdbStale(new DateTime(2026, 11, 15), 30));
        Assert.Equal(0, info.HpdbAgeDays(new DateTime(2026, 9, 1))); // a clock behind the database is not negative
    }

    [Fact]
    public void Card_info_survives_a_card_with_none_of_the_files()
    {
        using var fx = new CardFolderFixture();
        File.Delete(fx.PathOf("scanner.inf"));
        Directory.Delete(fx.PathOf("HPDB"), recursive: true);
        Directory.Delete(fx.PathOf("firmware"), recursive: true);
        var info = CardInfo.Read(fx.Card);
        Assert.False(info.HasScannerInfo);
        Assert.False(info.HasHpdb);
        Assert.Null(info.HpdbAgeDays(DateTime.Now));
        Assert.Equal("", info.ZipVersionDisplay);
        Assert.Equal(2, info.Problems.Count);
    }

    [Fact]
    public void Card_info_reports_an_unreadable_database_date()
    {
        using var fx = new CardFolderFixture();
        File.WriteAllText(fx.PathOf("HPDB/hpdb.cfg"), "TargetModel\tBCDx36HP\r\nDateModified\tsometime\r\n");
        var info = CardInfo.Read(fx.Card);
        Assert.Equal("sometime", info.HpdbDateText);
        Assert.Null(info.HpdbDate);
        Assert.Contains(info.Problems, p => p.Contains("sometime"));
    }
}
