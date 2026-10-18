using SdsStudio.Core.Favorites;
using SdsStudio.Core.Import;
using SdsStudio.Core.Validation;

namespace SdsStudio.Tests.Core;

public class ChirpCsvImporterTests
{
    // Header exactly as CHIRP's Memory.CSV_FORMAT (chirp_common.py) writes it.
    private const string Header =
        "Location,Name,Frequency,Duplex,Offset,Tone,rToneFreq,cToneFreq,DtcsCode,DtcsPolarity,RxDtcsCode,CrossMode,Mode,TStep,Skip,Power,Comment,URCALL,RPT1CALL,RPT2CALL,DVCODE\r\n";

    private static string Row(int loc, string name, string freq, string tone, string rtone, string ctone, string dtcs,
        string pol, string rxdtcs, string cross, string mode, string skip = "", string comment = "") =>
        $"{loc},{name},{freq},+,0.600000,{tone},{rtone},{ctone},{dtcs},{pol},{rxdtcs},{cross},{mode},5.00,{skip},50W,{comment},,,,\r\n";

    private static (FavoritesList List, ChannelGroup Dept, ImportReport Report) Run(string csv, ChirpImportOptions? o = null)
    {
        var list = FavoritesList.CreateNew();
        var report = ChirpCsvImporter.Import(list, "CHIRP", "Repeaters", csv, o);
        var dept = list.ConventionalSystems.Single().Groups.Single();
        return (list, dept, report);
    }

    [Fact]
    public void Maps_tone_modes_to_receive_squelch()
    {
        var csv = Header
            + Row(0, "OPEN", "146.940000", "", "88.5", "88.5", "023", "NN", "023", "Tone->Tone", "FM")
            + Row(1, "ENCONLY", "147.000000", "Tone", "103.5", "88.5", "023", "NN", "023", "Tone->Tone", "FM")
            + Row(2, "TSQL", "147.060000", "TSQL", "88.5", "131.8", "023", "NN", "023", "Tone->Tone", "NFM")
            + Row(3, "DCS", "443.100000", "DTCS", "88.5", "88.5", "125", "NN", "023", "Tone->Tone", "FM")
            + Row(4, "XTT", "444.200000", "Cross", "100.0", "123.0", "023", "NN", "023", "Tone->Tone", "FM")
            + Row(5, "XTD", "444.300000", "Cross", "100.0", "88.5", "023", "NN", "754", "Tone->DTCS", "FM")
            + Row(6, "XDN", "444.400000", "Cross", "88.5", "88.5", "411", "NN", "023", "DTCS->", "FM")
            + Row(7, "REV", "444.500000", "TSQL-R", "88.5", "88.5", "023", "NN", "023", "Tone->Tone", "FM");
        var (_, dept, report) = Run(csv);
        var a = dept.Channels.ToDictionary(c => c.Name, c => c.AudioOption);
        Assert.Equal("", a["OPEN"]);
        Assert.Equal("", a["ENCONLY"]);          // encode-only tone: repeater output usually untoned
        Assert.Equal("Tone=C131.8", a["TSQL"]);  // TSQL uses cToneFreq
        Assert.Equal("Tone=D125", a["DCS"]);
        Assert.Equal("Tone=C123.0", a["XTT"]);   // Tone->Tone receives on cToneFreq
        Assert.Equal("Tone=D754", a["XTD"]);     // ->DTCS receives on RxDtcsCode
        Assert.Equal("", a["XDN"]);              // DTCS-> : carrier squelch on receive
        Assert.Equal("", a["REV"]);
        Assert.Contains(report.Warnings, w => w.Message.Contains("TSQL-R"));
        Assert.Equal(8, report.Added);
    }

    [Fact]
    public void Encode_tone_can_be_treated_as_squelch_on_request()
    {
        var csv = Header + Row(1, "ENC", "147.000000", "Tone", "103.5", "88.5", "023", "NN", "023", "", "FM");
        var (_, dept, _) = Run(csv, new ChirpImportOptions { TreatEncodeToneAsSquelch = true });
        Assert.Equal("Tone=C103.5", dept.Channels.Single().AudioOption);
    }

    [Fact]
    public void Maps_modes_and_skips_what_the_scanner_cannot_receive()
    {
        var csv = Header
            + Row(0, "NFM", "462.562500", "", "88.5", "88.5", "023", "NN", "023", "", "NFM")
            + Row(1, "AIR", "121.500000", "", "88.5", "88.5", "023", "NN", "023", "", "AM")
            + Row(2, "P25", "155.475000", "", "88.5", "88.5", "023", "NN", "023", "", "P25")
            + Row(3, "SSB", "50.125000", "", "88.5", "88.5", "023", "NN", "023", "", "USB")
            + Row(4, "DSTAR", "145.670000", "", "88.5", "88.5", "023", "NN", "023", "", "DV")
            + Row(5, "HF", "7.200000", "", "88.5", "88.5", "023", "NN", "023", "", "FM")
            + Row(6, "CELL", "880.000000", "", "88.5", "88.5", "023", "NN", "023", "", "FM");
        var (list, dept, report) = Run(csv);
        Assert.Equal(new[] { "NFM", "AIR", "P25" }, dept.Channels.Select(c => c.Name));
        Assert.Equal(new[] { "NFM", "AM", "AUTO" }, dept.Channels.Select(c => c.Modulation));
        Assert.Equal(4, report.Skipped.Count());
        Assert.Contains(report.Skipped, s => s.Line == 5 && s.Message.Contains("USB"));
        Assert.Contains(report.Skipped, s => s.Message.Contains("7.2000") && s.Message.Contains("coverage"));
        Assert.DoesNotContain(Validator.Validate(list), i => i.Severity == Severity.Error);
    }

    [Fact]
    public void Ignores_comments_skip_flag_and_uses_receive_frequency()
    {
        var csv = "# exported by CHIRP\r\n" + Header
            + Row(0, "", "146.940000", "", "88.5", "88.5", "023", "NN", "023", "", "FM", "S", "Club repeater");
        var (_, dept, _) = Run(csv);
        var ch = dept.Channels.Single();
        Assert.Equal(146_940_000, ch.FrequencyHz); // Frequency column, not Frequency+Offset
        Assert.Equal("Club repeater", ch.Name);    // falls back to the comment
        Assert.True(ch.Avoid);
        Assert.Equal("13", ch.FuncTagId);          // Ham
    }

    [Fact]
    public void Reverse_dcs_polarity_and_bad_tones_are_warned()
    {
        var csv = Header
            + Row(0, "REVDCS", "443.100000", "DTCS", "88.5", "88.5", "125", "NR", "125", "", "FM")
            + Row(1, "BADTONE", "443.200000", "TSQL", "88.5", "99.9", "023", "NN", "023", "", "FM");
        var (_, dept, report) = Run(csv);
        Assert.Equal("Tone=D125", dept.Channels.First().AudioOption);
        Assert.Equal("", dept.Channels.Last().AudioOption);
        Assert.Contains(report.Warnings, w => w.Message.Contains("REVERSE"));
        Assert.Contains(report.Warnings, w => w.Message.Contains("99.9"));
    }

    [Fact]
    public void Older_files_with_only_rToneFreq_use_it_for_tsql()
    {
        var csv = "Location,Name,Frequency,Duplex,Offset,Tone,rToneFreq,Mode\r\n0,OLD,147.120000,+,0.600000,TSQL,100.0,FM\r\n";
        var (_, dept, _) = Run(csv);
        Assert.Equal("Tone=C100.0", dept.Channels.Single().AudioOption);
    }

    [Theory]
    [InlineData("146.52", 146_520_000)]
    [InlineData("146.520000", 146_520_000)]
    [InlineData("146.52 MHz", 146_520_000)]
    [InlineData("500 kHz", 500_000)]
    [InlineData("146", 146_000_000)]
    public void Parses_chirp_frequencies(string text, long hz)
    {
        Assert.True(ChirpCsvImporter.TryParseChirpFrequency(text, out var got));
        Assert.Equal(hz, got);
    }

    [Fact]
    public void Rejects_a_file_without_a_frequency_column()
    {
        var list = FavoritesList.CreateNew();
        var report = ChirpCsvImporter.Import(list, "S", "D", "a,b,c\r\n1,2,3\r\n");
        Assert.Equal(0, report.Added);
        Assert.Single(report.Skipped);
        Assert.Empty(list.ConventionalSystems); // the system made for the import is removed again
    }

    [Fact]
    public void Import_that_adds_nothing_leaves_the_list_byte_for_byte_unchanged()
    {
        var list = FavoritesList.CreateNew();
        var existing = list.AddConventionalSystem("Repeaters");
        existing.AddGroup("Kept, even though empty");
        var before = list.ToString();

        ChirpCsvImporter.Import(list, "Repeaters", "New dept", "a,b\r\n1,2\r\n");          // new department in an existing system
        Assert.Equal(before, list.ToString());
        ChirpCsvImporter.Import(list, "Repeaters", "Kept, even though empty", "a,b\r\n1,2\r\n"); // existing department: kept
        Assert.Equal(before, list.ToString());

        var added = ChirpCsvImporter.Import(list, "Repeaters", "New dept", "Location,Name,Frequency\r\n0,W9ABC,146.940000\r\n");
        Assert.Equal(1, added.Added);
        Assert.Equal(new[] { "Kept, even though empty", "New dept" }, existing.Groups.Select(g => g.Name));
    }
}

public class Ics205Tests
{
    private const string FormCsv =
        "INCIDENT RADIO COMMUNICATIONS PLAN (ICS 205),,,,,,,,,,\r\n" +
        "1. Incident Name: River Flood,,,,,,,,,,\r\n" +
        "Zone Grp.,Ch #,Function,Channel Name/Trunked Radio System Talkgroup,Assignment,RX Freq N or W,RX Tone/NAC,TX Freq N or W,TX Tone/NAC,\"Mode (A, D, or M)\",Remarks\r\n" +
        "Command,1,Command,VCALL10,Command,155.7525 N,156.7,155.7525 N,156.7,A,\r\n" +
        "Command,2,Tactical,VTAC11,Div A,151.1375N,CSQ,158.7375N,156.7,A,\r\n" +
        "Tac,3,Tactical,7TAC51,Div B,769.14375 N,$293,799.14375 N,$293,D,\r\n" +
        "Tac,4,Dispatch,County Fire,Dispatch,154.4300 W,D023,154.4300 W,D023,A,\r\n" +
        "Tac,5,Tactical,Mixed Tac,Div C,155.2200 N,156.7,155.2200 N,156.7,M,\r\n" +
        ",6,Tactical,STARCOM21 / IEMA,Div D,STARCOM21,,STARCOM21,,D,trunked\r\n" +
        ",7,Air,AIR-GND,Air Ops,123.0250,,123.0250,,A,AM\r\n" +
        "5. Special Instructions:,,,,,,,,,,\r\n";

    [Fact]
    public void Imports_form_rows_into_departments()
    {
        var list = FavoritesList.CreateNew();
        var report = Ics205.Import(list, "River Flood", FormCsv);
        var sys = list.ConventionalSystems.Single();
        Assert.Equal(new[] { "Command", "Tac", "ICS 205" }, sys.Groups.Select(g => g.Name));
        var ch = list.AllChannels().ToDictionary(x => x.Channel.Name, x => x.Channel);

        Assert.Equal(155_752_500, ch["VCALL10"].FrequencyHz);
        Assert.Equal("NFM", ch["VCALL10"].Modulation);
        Assert.Equal("Tone=C156.7", ch["VCALL10"].AudioOption);
        Assert.Equal("", ch["VTAC11"].AudioOption);
        Assert.Equal(769_143_750, ch["7TAC51"].FrequencyHz);
        Assert.Equal("NAC=293", ch["7TAC51"].AudioOption);
        Assert.Equal("FM", ch["County Fire"].Modulation);
        Assert.Equal("Tone=D023", ch["County Fire"].AudioOption);
        Assert.Equal("1", ch["County Fire"].FuncTagId);       // Dispatch → Multi-Dispatch
        Assert.Equal("6", ch["VTAC11"].FuncTagId);           // Tactical → Multi-Tac
        Assert.Equal("", ch["Mixed Tac"].AudioOption);       // M: left open
        Assert.Equal("AUTO", ch["AIR-GND"].Modulation);      // no N/W
        Assert.Equal("15", ch["AIR-GND"].FuncTagId);

        Assert.Equal(6, report.Added);
        Assert.Contains(report.Skipped, s => s.Message.Contains("STARCOM21") && s.Message.Contains("trunked"));
        Assert.DoesNotContain(Validator.Validate(list), i => i.Severity == Severity.Error);
    }

    [Fact]
    public void Accepts_header_variants_and_separate_width_columns()
    {
        var csv = "Zone/Group,Ch#,Function,Channel Name,Assignment,RX Frequency,N/W,RX NAC,TX Frequency,N/W,TX NAC,Mode,Notes\r\n" +
                  "Ops,1,Tac,P25 TAC,Ops,155.3400,N,F7E,155.3400,N,F7E,D,\r\n";
        var list = FavoritesList.CreateNew();
        var report = Ics205.Import(list, "Event", csv);
        var c = list.AllChannels().Single().Channel;
        Assert.Equal("NFM", c.Modulation);
        Assert.Equal("NAC=F7E", c.AudioOption);
        Assert.Equal(1, report.Added);
    }

    [Theory]
    [InlineData("156.7 PL", 'A', "Tone=C156.7")]
    [InlineData("CTCSS 100", 'A', "Tone=C100.0")]
    [InlineData("023 DPL", 'A', "Tone=D023")]
    [InlineData("NAC 034", 'D', "NAC=34")]
    [InlineData("293", 'D', "NAC=293")]
    [InlineData("CC 1", 'D', "ColorCode=1")]
    [InlineData("RAN 5", 'D', "RAN=5")]
    [InlineData("", 'A', "")]
    public void Parses_tone_and_nac_cells(string text, char mode, string expected) =>
        Assert.Equal(expected, Ics205.ParseToneNac(text, mode).AudioOption);

    [Fact]
    public void Unsupported_tone_is_reported_and_left_open()
    {
        var r = Ics205.ParseToneNac("99.9", 'A');
        Assert.Null(r.AudioOption);
        Assert.NotNull(r.Problem);
    }

    [Fact]
    public void Csv_export_round_trips_through_import()
    {
        var list = FavoritesList.CreateNew();
        Ics205.Import(list, "River Flood", FormCsv);
        var csv = Ics205.ExportCsv(list);
        Assert.StartsWith("Zone/Grp,Ch #,Function,Channel Name/Trunked Radio System Talkgroup,Assignment,RX Freq N or W,", csv);
        Assert.Contains("769.14375 N", csv);
        Assert.Contains("NAC 293", csv);

        var back = FavoritesList.CreateNew();
        var report = Ics205.Import(back, "Copy", csv);
        Assert.Equal(6, report.Added);
        var a = list.AllChannels().Select(x => (x.Group.Name, x.Channel.Name, x.Channel.FrequencyHz, x.Channel.Modulation, x.Channel.AudioOption));
        var b = back.AllChannels().Select(x => (x.Group.Name, x.Channel.Name, x.Channel.FrequencyHz, x.Channel.Modulation, x.Channel.AudioOption));
        Assert.Equal(a, b);
    }

    [Fact]
    public void Html_export_is_self_contained_and_escaped()
    {
        var list = FavoritesList.CreateNew();
        var g = ImportTargets.GetOrCreateDepartment(list, "Sys", "Ops <1>");
        g.AddChannel("A&B", 155_340_000, "NFM").AudioOption = "Tone=C100.0";
        var html = Ics205.ExportHtml(list, new Ics205Header { IncidentName = "Flood \"2026\"", SpecialInstructions = "Line 1\nLine 2" });
        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("INCIDENT RADIO COMMUNICATIONS PLAN (ICS 205)", html);
        Assert.Contains("Ops &lt;1&gt;", html);
        Assert.Contains("A&amp;B", html);
        Assert.Contains("155.3400 N", html);
        Assert.Contains("Flood &quot;2026&quot;", html);
        Assert.Contains("Line 1<br>Line 2", html);
        Assert.DoesNotContain("http", html);  // no external assets
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<link", html);
    }

    [Fact]
    public void Cleans_names_for_the_scanner()
    {
        Assert.Equal("CR MERCY ER O", ImportText.CleanName("CR MERCY ER Ø"));
        Assert.Equal("Cafe Tac", ImportText.CleanName("Café\tTac"));
        Assert.Equal(64, ImportText.CleanName(new string('x', 80)).Length);
        Assert.Equal("fallback", ImportText.CleanName("   ", "fallback"));
    }
}
