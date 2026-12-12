using SdsStudio.Protocol;

namespace SdsStudio.Tests.Protocol;

internal static class Phase13Samples
{
    /// <summary>
    /// Synthetic GST reply (the spec gives the field layout but no example): DSP_FORM, 20 line pairs,
    /// MUTE,RSV,RSV,WF_MODE,FREQ,MOD,MF_POS,CF,LOWER,UPPER,RSV,FFT_SIZE.
    /// Line 2 carries a TAB, which the spec says replaces a comma in Lx_CHAR.
    /// </summary>
    public static string Gst(string wfMode = "1", string fftSize = "3", int lines = 20)
    {
        var fields = new List<string> { "GST", "1111111" };
        for (int i = 1; i <= lines; i++)
        {
            fields.Add(i switch { 1 => "WATERFALL", 2 => "Fire\tEMS", _ => "" });
            fields.Add(i == 1 ? "________" : "");
        }
        fields.AddRange(new[] { "Mute", "", "", wfMode, "154.4150", "NFM", "120", "154.4150", "153.9750", "154.8550", "", fftSize });
        return string.Join(',', fields) + "\r";
    }

    public static readonly int[] Fft = Enumerable.Range(0, WaterfallFft.DisplayedFftPoints).Select(i => i % 97).ToArray();

    /// <summary>"PWF,[DATA1],…,[DATA_n],[\r]" — note the trailing comma before CR, as in the spec.</summary>
    public static string FftLine(string code) => code + "," + string.Join(',', Fft) + ",\r";

    // AST examples from the "Analize Command" sheet, with the spec's "：" ellipsis rows removed.
    public const string CurrentActivityXml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r" +
        "<AST>\r" +
        "    <CurrentActivity LCN=\"1\" Freq=\"851.0125\" SystemID=\"0001h\" SiteID=\"0\" TgidType=\"Control Channel\" />\r" +
        "    <CurrentActivity LCN=\"2\" Freq=\"851.0375\" TGID=\"16\" UnitID=\"32\" MOD=\"Analog\" TgidType=\"TGID\" />\r" +
        "    <CurrentActivity LCN=\"3\" Freq=\"851.0625\" TGID=\"64\" UnitID=\"128\" MOD=\"Analog\" TgidType=\"TGID\" />\r" +
        "    <CurrentActivity LCN=\"32\" Freq=\"851.6125\" TGID=\"256\" UnitID=\"512\" MOD=\"Analog\" Tgidype=\"TGID\" />\r" +
        "</AST>\r";

    public const string LcnMonitorXml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r" +
        "<AST>\r" +
        "    <LcnMonitor LCN=\"1\" Freq = \"851.0125\" ReceiveStaus=\"1\" />\r" +
        "    <LcnMonitor LCN=\"2\" Freq = \"851.0250\" ReceiveStaus=\"0\" />\r" +
        "    <LcnMonitor LCN=\"32\" Freq = \"851.4000\" ReceiveStaus=\"0\" />\r" +
        "</AST>\r";

    /// <summary>Verbatim from the spec, including its unterminated LcnFinder elements.</summary>
    public const string LcnFinderXml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r" +
        "<AST>\r" +
        "    <LcnFinder Freq=\"851.0125\" AccuracyStatus=\"566666666666666666666666666666\"\r" +
        "    <LcnFinder Freq=\"851.0375\" AccuracyStatus=\"610000000000000000000000000000\"\r" +
        "    <LcnFinder Freq=\"851.0625\" AccuracyStatus=\"603000000000000000000000000000\"\r" +
        "   <LcnFinder Freq=\"851.6125\" AccuracyStatus=\"600000000000000000000000000000\"\r" +
        "   <LcnFinder Condition=\"Searching\"/>\r" +
        "</AST>\r";

    public static string Ast(string xml) => "AST,<XML>,\r" + xml;
}

public class ScannerCommandsTests
{
    [Fact]
    public void Command_codes_are_unique_three_letter_codes()
    {
        var codes = typeof(ScannerCommands).GetFields()
            .Where(f => f.IsLiteral && f.FieldType == typeof(string) && f.Name is not (nameof(ScannerCommands.Error)
                or nameof(ScannerCommands.Ok) or nameof(ScannerCommands.NotGood) or nameof(ScannerCommands.XmlMarker)
                or nameof(ScannerCommands.Terminator)))
            .Select(f => (string)f.GetRawConstantValue()!).ToList();
        Assert.Equal(30, codes.Count);                  // the spec's command list has 30 commands
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.All(codes, c => Assert.Matches("^[A-Z]{3}$", c));
    }

    [Fact]
    public void Build_and_code_of()
    {
        Assert.Equal("MDL", ScannerCommands.Build(ScannerCommands.Model));
        Assert.Equal("HLD,DEPT,286,", ScannerCommands.Build(ScannerCommands.Hold, "DEPT", "286", ""));
        Assert.Equal("AST", ScannerCommands.CodeOf("ast,CURRENT_ACTIVITY,1"));
    }
}

public class WaterfallParsingTests
{
    [Fact]
    public void Gst_fields_parse()
    {
        var r = new ResponseFramer().Feed(Phase13Samples.Gst()).Single();
        var s = WaterfallStatus.Parse(r);
        Assert.Equal("1111111", s.DisplayForm);
        Assert.Equal(WaterfallStatus.SpecDisplayLineCount, s.Lines.Count);
        Assert.Equal(new DisplayLine("WATERFALL", "________"), s.Lines[0]);
        Assert.Equal("Fire,EMS", s.Lines[1].Text);               // TAB in Lx_CHAR stands for a comma
        Assert.Equal("", s.Lines[19].Text);
        Assert.Equal("Mute", s.Mute);
        Assert.Equal(WaterfallScannerMode.Waterfall, s.Mode);
        Assert.True(s.IsWaterfallMode);
        Assert.Equal("154.4150", s.MarkFrequency);
        Assert.Equal("NFM", s.Modulation);
        Assert.Equal("120", s.MarkerPosition);
        Assert.Equal("154.4150", s.CenterFrequency);
        Assert.Equal("153.9750", s.LowerFrequency);
        Assert.Equal("154.8550", s.UpperFrequency);
        Assert.Equal(FftAreaSize.Percent100, s.FftSize);
    }

    [Theory]
    [InlineData("0", "0", WaterfallScannerMode.Normal, FftAreaSize.Percent25)]
    [InlineData("2", "1", WaterfallScannerMode.MenuOrDirectEntry, FftAreaSize.Percent50)]
    [InlineData("7", "9", WaterfallScannerMode.Unknown, FftAreaSize.Unknown)]
    public void Gst_enums(string wf, string fft, WaterfallScannerMode mode, FftAreaSize size)
    {
        var s = WaterfallStatus.Parse(ScannerResponse.ParseLine(Phase13Samples.Gst(wf, fft).TrimEnd('\r')));
        Assert.Equal(mode, s.Mode);
        Assert.Equal(size, s.FftSize);
    }

    [Fact]
    public void Gst_line_count_comes_from_the_reply()
    {
        var s = WaterfallStatus.Parse(ScannerResponse.ParseLine(Phase13Samples.Gst(lines: 8).TrimEnd('\r')));
        Assert.Equal(8, s.Lines.Count);
        Assert.Equal(FftAreaSize.Percent100, s.FftSize);
    }

    [Fact]
    public void Gst_malformed_throws()
    {
        Assert.Throws<FormatException>(() => WaterfallStatus.Parse(ScannerResponse.ParseLine("GST,1,a,b")));
        Assert.Throws<FormatException>(() => WaterfallStatus.Parse(ScannerResponse.ParseLine("GSI,1")));
    }

    [Fact]
    public void Fft_line_drops_trailing_comma()
    {
        var fft = WaterfallFft.Parse(new ResponseFramer().Feed(Phase13Samples.FftLine("PWF")).Single());
        Assert.Equal(Phase13Samples.Fft, fft.Values);
        Assert.Equal(WaterfallFft.DisplayedFftPoints, fft.Values.Count);
    }

    [Fact]
    public void Fft_non_integer_throws() =>
        Assert.Throws<FormatException>(() => WaterfallFft.Parse(ScannerResponse.ParseLine("PWF,1,x,3,")));

    [Fact]
    public void Framer_handles_long_fft_lines_in_tiny_chunks()
    {
        var f = new ResponseFramer();
        var wire = Phase13Samples.FftLine("PWF") + "KEY,OK\r" + Phase13Samples.FftLine("PWF");
        var all = new List<ScannerResponse>();
        for (int i = 0; i < wire.Length; i += 3) all.AddRange(f.Feed(wire.Substring(i, Math.Min(3, wire.Length - i))));
        Assert.Equal(new[] { "PWF", "KEY", "PWF" }, all.Select(r => r.Command));
        Assert.Equal(241, all[0].Fields.Count);      // 240 values + empty field from the trailing comma
        Assert.Equal(0, f.BufferedLength);
    }
}

public class AnalyzeParsingTests
{
    [Fact]
    public void Current_activity_spec_example()
    {
        var rows = AnalyzeParser.ParseXml(Phase13Samples.CurrentActivityXml).CurrentActivity;
        Assert.Equal(4, rows.Count);
        Assert.Equal(new CurrentActivityRow(1, "851.0125", "0001h", 0, null, null, null, "Control Channel"), rows[0]);
        Assert.True(rows[0].IsControlChannel);
        Assert.Equal(new CurrentActivityRow(2, "851.0375", null, null, 16, 32, "Analog", "TGID"), rows[1]);
        Assert.Equal(512, rows[3].UnitId);
        Assert.Equal("TGID", rows[3].TgidType);                  // spec example's "Tgidype" typo accepted
    }

    [Fact]
    public void Lcn_monitor_spec_example()
    {
        var rows = AnalyzeParser.ParseXml(Phase13Samples.LcnMonitorXml).LcnMonitor;
        Assert.Equal(new[] { 1, 2, 32 }, rows.Select(r => r.Lcn!.Value));
        Assert.Equal(new[] { true, false, false }, rows.Select(r => r.Receiving));
        Assert.Equal("851.4000", rows[2].Frequency);
    }

    [Fact]
    public void Lcn_finder_spec_example_with_unterminated_elements()
    {
        var report = AnalyzeParser.ParseXml(Phase13Samples.LcnFinderXml);
        Assert.Equal(4, report.LcnFinder.Count);
        Assert.Equal("851.0375", report.LcnFinder[1].Frequency);
        Assert.Equal(30, report.LcnFinder[0].Accuracy.Count);
        Assert.Equal(new[] { 6, 1, 0 }, report.LcnFinder[1].Accuracy.Take(3));
        Assert.Equal(AnalyzeReport.ConditionSearching, report.LcnFinderCondition);
    }

    [Fact]
    public void Activity_log_line()
    {
        var r = ScannerResponse.ParseLine("AST,ACTIVITY_LOG,10/18/2026 14:05:09,0x1A2/0/1001,Talkgroup Voice Channel Grant,Tid:1001,Uid:4321,Lcn:3,Sts:Normal Talkgroup,Mod:Digital");
        var e = ActivityLogEntry.Parse(r);
        Assert.Equal(new DateTime(2026, 10, 18, 14, 5, 9), e.Time);
        Assert.Equal("0x1A2/0/1001", e.Data);
        Assert.Equal("Talkgroup Voice Channel Grant", e.Message);
        Assert.Equal(5, e.Descriptions.Count);
        Assert.Equal("4321", e.Get("uid"));
        Assert.Equal("Normal Talkgroup", e.Get("Sts"));
        Assert.Null(e.Get("Pid"));
    }

    [Fact]
    public void Band_scope_line()
    {
        var s = BandScopeSample.Parse(ScannerResponse.ParseLine("AST,BAND_SCOPE,1544150,57"));
        Assert.Equal("1544150", s.Frequency);
        Assert.Equal(57, s.RssiLevel);
    }
}

public class ScannerInfoPhase13Tests
{
    [Theory]
    [InlineData("UID 1234", 1234)]
    [InlineData("UID:77", 77)]
    [InlineData("None", null)]
    [InlineData("", null)]
    public void Parse_unit_id(string value, int? expected) => Assert.Equal(expected, ScannerInfo.ParseUnitId(value));

    [Fact]
    public void Unit_id_from_conv_frequency()
    {
        var info = ScannerInfo.Parse(Samples.GsiXml.Replace("IFX=\"Off\" />", "IFX=\"Off\" TGID=\"None\" U_Id=\"UID 4321\" />"));
        Assert.Equal(4321, info.UnitId);
        Assert.Null(ScannerInfo.Parse(Samples.GsiXml).UnitId);
    }

    [Fact]
    public void Unit_id_from_trunking_discovery_and_none()
    {
        var xml = "<ScannerInfo Mode=\"Trunking Discovery\" V_Screen=\"discovery_trunking\"><TrunkingDiscovery SystemName=\"A\" SiteName=\"B\" TGID=\"1001\" U_Id=\"UID 99\" /></ScannerInfo>";
        Assert.Equal(99, ScannerInfo.Parse(xml).UnitId);
        Assert.Null(ScannerInfo.Parse(xml.Replace("UID 99", "None")).UnitId);
    }

    [Fact]
    public void Analyze_and_waterfall_elements()
    {
        var bars = string.Join(' ', Enumerable.Range(1, 34).Select(i => $"B{i:00}=\"{i}\""));
        var xml = "<ScannerInfo Mode=\"Analyze\" V_Screen=\"analyze\">" +
                  "<SystemStatus SystemName=\"S\" SiteName=\"T\" Signal=\"80\" Quality=\"90\" Activity=\"10\" />" +
                  $"<RfPowerPlot Frequency=\" 154.4150MHz\" Modulation=\"NFM\" SampleRate=\"200ms\" Att=\"Off\" {bars} />" +
                  "<Analyze Msg1=\"m1\" Msg2=\"m2\" SystemName=\"S\" SiteName=\"T\" Att=\"Off\" />" +
                  "<WaterfallBand Lower=\" 153.9750MHz\" Center=\" 154.4150MHz\" Upper=\" 154.8550MHz\" Mod=\"NFM\" Step=\"12.5kHz\" Span=\"720kHz\" Limit=\"0\" />" +
                  "<WaterfallSettings MF=\" 154.4150MHz\" Gain=\"Auto\" /></ScannerInfo>";
        var info = ScannerInfo.Parse(xml);
        Assert.Equal("90", info.SystemStatus!["Quality"]);
        Assert.Equal(Enumerable.Range(1, 34), info.RfPowerPlotLevels);
        Assert.Equal("m1", info.Analyze!["Msg1"]);
        Assert.Equal("720kHz", info.WaterfallBand!["Span"]);
        Assert.Equal("Auto", info.WaterfallSettings!["Gain"]);
    }
}

[Collection(SerialIoCollection.Name)]
public class ScannerClientPhase13Tests
{
    private static async Task<(ScannerClient, FakeTransport)> Connect(Func<string, string?> responder)
    {
        var t = new FakeTransport { Responder = responder };
        var c = new ScannerClient(t) { DefaultTimeout = TimeSpan.FromSeconds(5) };
        await c.OpenAsync();
        return (c, t);
    }

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Constants_refactor_keeps_existing_wire_strings()
    {
        var (c, t) = await Connect(cmd => cmd.StartsWith("GLT") ? "GLT,<XML>,\r<GLT></GLT>\r" : cmd[..3] + ",OK\r");
        await c.ScanAsync();
        await c.StartPushAsync(250);
        await c.StopPushAsync();
        await c.NextAsync(Target.ConventionalFrequency, "290");
        await c.PreviousAsync(Target.System, "283", "", 2);
        await c.GetListAsync(Target.FavoritesList);
        await c.GetListAsync(Target.Department, "283");
        Assert.Equal(new[]
        {
            "JPM,SCN_MODE,4294967295\r", "PSI,250\r", "PSI,0\r", "NXT,CFREQ,290,,1\r", "PRV,SYS,283,,2\r", "GLT,FL\r", "GLT,DEPT,283\r",
        }, t.Written);
    }

    [Fact]
    public async Task Gst_request_and_parse()
    {
        var (c, t) = await Connect(cmd => cmd == "GST" ? Phase13Samples.Gst() : null);
        var s = await c.GetWaterfallStatusAsync();
        Assert.Equal(WaterfallScannerMode.Waterfall, s.Mode);
        Assert.Equal(new[] { "GST\r" }, t.Written);
    }

    [Fact]
    public async Task Enter_waterfall_mode_wire_string()
    {
        var (c, t) = await Connect(cmd => "JPM,OK\r");
        await c.EnterWaterfallModeAsync();
        Assert.Equal(new[] { "JPM,WF_MODE,0\r" }, t.Written);
    }

    [Fact]
    public async Task Gwf_request_returns_240_points()
    {
        var (c, t) = await Connect(cmd => cmd.StartsWith("GWF") ? Phase13Samples.FftLine("GWF") : null);
        var fft = await c.GetWaterfallFftAsync();
        Assert.Equal(Phase13Samples.Fft, fft.Values);
        Assert.Equal(new[] { "GWF,1,1\r" }, t.Written);
    }

    [Fact]
    public async Task Pwf_start_stop_wire_strings_and_push_events()
    {
        var (c, t) = await Connect(cmd => cmd switch
        {
            "PWF,1,1" => Phase13Samples.FftLine("PWF"),
            "PWF,1,0" => "PWF,OK\r",
            _ => null,
        });
        var pushes = new List<WaterfallFft>();
        var got2 = new TaskCompletionSource();
        c.WaterfallFftPushed += f => { lock (pushes) { pushes.Add(f); if (pushes.Count == 2) got2.TrySetResult(); } };

        Assert.True(await c.StartWaterfallPushAsync());      // first data line acknowledges and is also raised
        t.Push(Phase13Samples.FftLine("PWF"), chunk: 13);
        await got2.Task.WaitAsync(Wait);
        Assert.True(await c.StopWaterfallPushAsync());
        Assert.Equal(new[] { "PWF,1,1\r", "PWF,1,0\r" }, t.Written);
        lock (pushes) Assert.Equal(2, pushes.Count);         // PWF,OK is not an FFT line
    }

    [Fact]
    public async Task Pwf_without_reply_returns_false()
    {
        var (c, _) = await Connect(_ => null);
        Assert.False(await c.StartWaterfallPushAsync(timeout: TimeSpan.FromMilliseconds(300)));
    }

    [Fact]
    public async Task Pwf_pushes_do_not_disturb_requests()
    {
        var (c, _) = await Connect(cmd =>
        {
            if (cmd != "GST") return null;
            // A burst of FFT pushes lands in front of (and inside the same chunks as) the GST reply.
            return Phase13Samples.FftLine("PWF") + Phase13Samples.FftLine("PWF") + Phase13Samples.Gst();
        });
        int pushes = 0;
        var unsolicited = new List<ScannerResponse>();
        c.WaterfallFftPushed += _ => Interlocked.Increment(ref pushes);
        c.Unsolicited += unsolicited.Add;

        var s = await c.GetWaterfallStatusAsync();
        Assert.Equal("154.4150", s.MarkFrequency);
        Assert.Equal(2, pushes);
        Assert.Empty(unsolicited);
    }

    [Fact]
    public async Task Current_activity_start_and_xml_split_across_chunks()
    {
        var (c, t) = await Connect(cmd => cmd == "AST,CURRENT_ACTIVITY,12" ? Phase13Samples.Ast(Phase13Samples.CurrentActivityXml) : null);
        var reports = new List<AnalyzeReport>();
        var two = new TaskCompletionSource();
        c.AnalyzeReportReceived += r => { lock (reports) { reports.Add(r); if (reports.Count == 2) two.TrySetResult(); } };

        Assert.True(await c.StartCurrentActivityAsync("12"));
        t.Push(Phase13Samples.Ast(Phase13Samples.CurrentActivityXml), chunk: 5);   // next 200 ms frame
        await two.Task.WaitAsync(Wait);

        Assert.Equal(new[] { "AST,CURRENT_ACTIVITY,12\r" }, t.Written);
        lock (reports) Assert.All(reports, r => Assert.Equal(4, r.CurrentActivity.Count));
    }

    [Fact]
    public async Task Lcn_monitor_and_finder_wire_strings()
    {
        var (c, t) = await Connect(cmd => cmd.StartsWith("AST,LCN_MONITOR") ? Phase13Samples.Ast(Phase13Samples.LcnMonitorXml)
            : cmd.StartsWith("AST,LCN_FINDER") ? Phase13Samples.Ast(Phase13Samples.LcnFinderXml) : null);
        var got = new List<AnalyzeReport>();
        c.AnalyzeReportReceived += r => { lock (got) got.Add(r); };
        Assert.True(await c.StartLcnMonitorAsync("3"));
        Assert.True(await c.StartLcnFinderAsync("3"));
        Assert.Equal(new[] { "AST,LCN_MONITOR,3\r", "AST,LCN_FINDER,3\r" }, t.Written);
        // Push events are raised on the transport's thread and can land just after the start call
        // returns (seen on the macOS CI runner) — poll with a generous timeout (CLAUDE.md test rule).
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline) { lock (got) if (got.Count >= 2) break; await Task.Delay(20); }
        lock (got)
        {
            Assert.True(got.Count >= 2, $"Expected 2 analyze reports within 10 s, got {got.Count}.");
            // The two pushes come from different threads, so don't assume their order.
            Assert.Contains(got, r => r.LcnMonitor.Count == 3);
            Assert.Contains(got, r => r.LcnFinder.Count == 4);
        }
    }

    [Fact]
    public async Task Activity_log_and_band_scope_lines_raise_events()
    {
        var (c, t) = await Connect(cmd => cmd.StartsWith("AST,ACTIVITY_LOG")
            ? "AST,ACTIVITY_LOG,10/18/2026 14:05:09,0x1A2/0/1001,Site ID,Site:5\r" : null);
        var log = new TaskCompletionSource<ActivityLogEntry>();
        var scope = new TaskCompletionSource<BandScopeSample>();
        c.ActivityLogReceived += e => log.TrySetResult(e);
        c.BandScopeReceived += s => scope.TrySetResult(s);

        Assert.True(await c.StartActivityLogAsync("7"));
        Assert.Equal("5", (await log.Task.WaitAsync(Wait)).Get("Site"));
        t.Push("AST,BAND_SCOPE,1544150,42\r");
        Assert.Equal(42, (await scope.Task.WaitAsync(Wait)).RssiLevel);
        Assert.Equal(new[] { "AST,ACTIVITY_LOG,7\r" }, t.Written);
    }

    [Fact]
    public async Task Ast_pushes_do_not_disturb_requests()
    {
        var (c, t) = await Connect(cmd => cmd == "MDL"
            ? Phase13Samples.Ast(Phase13Samples.LcnMonitorXml) + "AST,ACTIVITY_LOG,10/18/2026 14:05:09,x,Control\r" + "MDL,SDS200\r"
            : null);
        var reports = 0; var logs = 0;
        var unsolicited = new List<ScannerResponse>();
        c.AnalyzeReportReceived += _ => Interlocked.Increment(ref reports);
        c.ActivityLogReceived += _ => Interlocked.Increment(ref logs);
        c.Unsolicited += unsolicited.Add;

        Assert.Equal("SDS200", await c.GetModelAsync());
        Assert.Equal(1, reports);
        Assert.Equal(1, logs);
        Assert.Empty(unsolicited);
    }

    [Fact]
    public async Task System_status_rf_power_plot_band_scope_and_apr_wire_strings()
    {
        var (c, t) = await Connect(cmd => cmd.StartsWith("AST,BAND_SCOPE") ? "AST,BAND_SCOPE,1544150,10\r" : cmd[..3] + ",OK\r");
        await c.StartSystemStatusAsync("12");
        await c.StartRfPowerPlotAsync(154_415_000, "NFM", 200);
        Assert.True(await c.StartBandScopeAsync(154_415_000, 1000, 1250 * 2, "Auto"));
        await c.ToggleAnalyzePauseAsync(AnalyzeMode.LcnMonitor);
        await c.ToggleAnalyzePauseAsync(AnalyzeMode.CurrentActivity);
        Assert.Equal(new[]
        {
            "AST,SYSTEM_STATUS,12\r", "AST,RF_POWER_PLOT,1544150,NFM,200\r", "AST,BAND_SCOPE,1544150,1000,2500,Auto\r",
            "APR,LCN_MONITOR\r", "APR,CURRENT_ACTIVITY\r",
        }, t.Written);
    }

    [Fact]
    public async Task Analyze_argument_validation()
    {
        var (c, t) = await Connect(cmd => cmd[..3] + ",OK\r");
        await Assert.ThrowsAsync<ArgumentException>(() => c.ToggleAnalyzePauseAsync(AnalyzeMode.LcnFinder));
        await Assert.ThrowsAsync<ArgumentException>(() => c.ToggleAnalyzePauseAsync(AnalyzeMode.BandScope));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => c.StartRfPowerPlotAsync(154_415_000, "USB", 200));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => c.StartRfPowerPlotAsync(154_415_000, "NFM", 300));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => c.StartRfPowerPlotAsync(10_000_000, "NFM", 200));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => c.StartBandScopeAsync(154_415_000, 123, 500, "AM"));
        Assert.Empty(t.Written);
    }

    [Fact]
    public async Task Ast_ng_throws()
    {
        var (c, _) = await Connect(_ => "AST,NG\r");
        await Assert.ThrowsAsync<ScannerCommandException>(() => c.StartActivityLogAsync("1"));
        await Assert.ThrowsAsync<ScannerCommandException>(() => c.StartSystemStatusAsync("1"));
    }

    [Fact]
    public async Task Bad_push_is_reported_via_faulted_not_thrown()
    {
        var (c, t) = await Connect(cmd => cmd == "MDL" ? "MDL,SDS100\r" : null);
        var fault = new TaskCompletionSource<Exception>();
        c.Faulted += ex => fault.TrySetResult(ex);
        t.Push("PWF,1,zz,3,\r");
        Assert.IsType<FormatException>(await fault.Task.WaitAsync(Wait));
        Assert.Equal("SDS100", await c.GetModelAsync());
    }
}
