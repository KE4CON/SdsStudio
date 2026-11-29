using SdsStudio.Protocol;
using SdsStudio.Services;

namespace SdsStudio.Tests.Protocol;

/// <summary>In-memory scanner: replies to commands via a script and can push data at will.</summary>
internal sealed class FakeTransport : IScannerTransport
{
    public List<string> Written { get; } = new();
    public Func<string, string?> Responder { get; set; } = _ => null;
    public string Description => "fake";
    public bool IsOpen { get; private set; }
    public event Action<string>? DataReceived;
    public event Action<Exception>? Faulted;

    public Task OpenAsync(CancellationToken ct = default) { IsOpen = true; return Task.CompletedTask; }

    public Task WriteAsync(string text, CancellationToken ct = default)
    {
        Written.Add(text);
        var reply = Responder(text.TrimEnd('\r'));
        if (reply is not null) _ = Task.Run(() => Push(reply));
        return Task.CompletedTask;
    }

    /// <summary>Delivers text in small pieces, like a serial port or several UDP datagrams would.</summary>
    public void Push(string text, int chunk = 7)
    {
        for (int i = 0; i < text.Length; i += chunk) DataReceived?.Invoke(text.Substring(i, Math.Min(chunk, text.Length - i)));
    }

    public void RaiseFault(Exception ex) => Faulted?.Invoke(ex);
    public ValueTask DisposeAsync() { IsOpen = false; return ValueTask.CompletedTask; }
}

internal static class Samples
{
    // From the GSI example in the Remote Command Specification (scan mode), CR line endings as on the wire.
    public const string GsiXml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r" +
        "<ScannerInfo Mode=\"Trunk Scan Hold\" V_Screen=\"trunk_scan\">\r" +
        "<MonitorList Name=\"Full Database\" Index=\"4294967295\" ListType=\"FullDb\" Q_Key=\"None\" N_Tag=\"None\" DB_Counter=\"3\" />\r" +
        "<System Name=\"Calcasieu\" Index=\"283\" Avoid=\"Off\" SystemType=\"Conventional\" Q_Key=\"None\" N_Tag=\"None\" Hold=\"On\" />\r" +
        "<Department Name=\"Calcasieu Parish - Parish Fire &amp; Medical\" Index=\"286\" Avoid=\"Off\" Q_Key=\"None\" Hold=\"Off\" />\r" +
        "<ConvFrequency Name=\"DeQuincy Fire Department\" Index=\"290\" Avoid=\"Off\" Freq=\" 154.4150MHz\" Mod=\"NFM\" N_Tag=\"None\" Hold=\"On\" SvcType=\"Fire Dispatch\" P_Ch=\"Off\" SAS=\"All\" SAD=\"None\" LVL=\"0\" IFX=\"Off\" />\r" +
        "<AGC A_AGC=\"Off\" D_AGC=\"Off\" />\r" +
        "<DualWatch PRI=\"Off\" CC=\"Off\" WX=\"Off\" />\r" +
        "<Property VOL=\"12\" SQL=\"9\" Sig=\"3\" WiFi=\"3\" Att=\"Off\" Rec=\"Off\" KeyLock=\"Off\" P25Status=\"None\" Mute=\"Unmute\" Backlight=\"100\" Rssi=\"0.377\" />\r" +
        "<ViewDescription>\r<InfoArea1 Text=\"F0:01234-6*789\" />\r<InfoArea2 Text=\"S3:01234-6*---\" />\r</ViewDescription>\r" +
        "</ScannerInfo>\r";

    public static string Gsi(string mute = "Unmute", string channel = "DeQuincy Fire Department", string index = "290") =>
        GsiXml.Replace("Mute=\"Unmute\"", $"Mute=\"{mute}\"").Replace("DeQuincy Fire Department", channel).Replace("Index=\"290\"", $"Index=\"{index}\"");
}

public class ResponseFramerTests
{
    [Fact]
    public void Splits_plain_lines()
    {
        var f = new ResponseFramer();
        var r = f.Feed("MDL,SDS200\rVER,Version 1.23.04\r");
        Assert.Equal(new[] { "MDL", "VER" }, r.Select(x => x.Command));
        Assert.Equal("SDS200", r[0].Field(0));
    }

    [Fact]
    public void Waits_for_rest_of_line()
    {
        var f = new ResponseFramer();
        Assert.Empty(f.Feed("MDL,SD"));
        Assert.Equal("SDS100", Assert.Single(f.Feed("S100\r")).Field(0));
    }

    [Fact]
    public void Reassembles_xml_split_across_many_chunks()
    {
        var f = new ResponseFramer();
        var wire = "GSI,<XML>,\r" + Samples.GsiXml + "KEY,OK\r";
        var all = new List<ScannerResponse>();
        for (int i = 0; i < wire.Length; i += 5) all.AddRange(f.Feed(wire.Substring(i, Math.Min(5, wire.Length - i))));

        Assert.Equal(2, all.Count);
        Assert.Equal("GSI", all[0].Command);
        Assert.StartsWith("<?xml", all[0].Xml);
        Assert.EndsWith("</ScannerInfo>", all[0].Xml);
        Assert.Equal("KEY", all[1].Command);
        Assert.True(all[1].IsOk);
        Assert.Equal(0, f.BufferedLength);
    }

    // Regression: an XML reply whose root never closed (or a line with no CR) grew the buffer forever.
    [Fact]
    public void Never_closing_xml_reply_is_capped_reset_and_reported()
    {
        var f = new ResponseFramer(maxBufferedChars: 4096);
        var dropped = new List<int>();
        f.Overflowed += dropped.Add;

        Assert.Empty(f.Feed("GSI,<XML>,\r<?xml version=\"1.0\"?>\r<ScannerInfo Mode=\"Scan\">\r"));
        for (int i = 0; i < 100 && dropped.Count == 0; i++)
            Assert.Empty(f.Feed(new string('x', 100) + "\r"));   // the closing tag never comes

        var size = Assert.Single(dropped);
        Assert.True(size > 4096, $"dropped {size}");
        Assert.Equal(1, f.OverflowCount);
        Assert.Equal(0, f.BufferedLength);
        Assert.True(Assert.Single(f.Feed("MDL,SDS200\r")).Field(0) == "SDS200"); // framing recovers
    }

    [Fact]
    public void A_large_chunk_of_complete_replies_is_not_dropped()
    {
        var f = new ResponseFramer(maxBufferedChars: 64);
        var r = f.Feed("MDL,SDS200\r" + "GSI,<XML>,\r<A>" + new string('y', 200) + "</A>\r");
        Assert.Equal(new[] { "MDL", "GSI" }, r.Select(x => x.Command)); // a big chunk of complete replies is fine
        Assert.Equal(0, f.OverflowCount);
    }

    [Theory]
    [InlineData("ERR\r", true)]
    [InlineData("JPM,NG\r", true)]
    [InlineData("KEY,OK\r", false)]
    public void Detects_errors(string line, bool isError) =>
        Assert.Equal(isError, new ResponseFramer().Feed(line).Single().IsError);
}

public class ScannerInfoTests
{
    [Fact]
    public void Parses_spec_example()
    {
        var info = ScannerInfo.Parse(Samples.GsiXml);
        Assert.Equal("Trunk Scan Hold", info.Mode);
        Assert.Equal("Calcasieu", info.System!.Name);
        Assert.True(info.System.Hold);
        Assert.Equal("Calcasieu Parish - Parish Fire & Medical", info.Department!.Name);
        Assert.Equal("ConvFrequency", info.Channel!.Element);
        Assert.Equal("DeQuincy Fire Department", info.ChannelLabel);
        Assert.Equal("154.4150MHz", info.Frequency);
        Assert.Equal("Fire Dispatch", info.ServiceType);
        Assert.Equal(12, info.Volume);
        Assert.Equal(3, info.Signal);
        Assert.Equal(0.377, info.Rssi);
        Assert.True(info.IsReceiving);
        Assert.Equal(new[] { "F0:01234-6*789", "S3:01234-6*---" }, info.DisplayLines);
    }

    [Fact]
    public void Reads_tgid_without_prefix()
    {
        var xml = "<ScannerInfo Mode=\"Trunk Scan\"><TGID Name=\"Sheriff\" Index=\"5\" TGID=\"TGID:1001\" SvcType=\"Law Dispatch\" /><SiteFrequency Freq=\" 851.0125MHz\" /></ScannerInfo>";
        var info = ScannerInfo.Parse(xml);
        Assert.Equal("1001", info.Tgid);
        Assert.Equal("851.0125MHz", info.Frequency);
    }

    [Fact]
    public void Parses_glt_rows()
    {
        var rows = GltParser.Parse("<?xml version=\"1.0\"?><GLT><FL Index=\"0\" Name=\"Favorites List 1\" Monitor=\"On\" Q_Key=\"1\" N_Tag=\"None\" /><FL Index=\"1\" Name=\"List 2\" Monitor=\"Off\" Q_Key=\"2\" N_Tag=\"2\" /></GLT>");
        Assert.Equal(new[] { "Favorites List 1", "List 2" }, rows.Select(r => r.Name));
        Assert.Equal("Off", rows[1]["Monitor"]);
    }
}

public class ScannerClientTests
{
    private static async Task<(ScannerClient, FakeTransport)> Connect(Func<string, string?> responder)
    {
        var t = new FakeTransport { Responder = responder };
        var c = new ScannerClient(t) { DefaultTimeout = TimeSpan.FromSeconds(5) };
        await c.OpenAsync();
        return (c, t);
    }

    [Fact]
    public async Task Model_and_firmware()
    {
        var (c, t) = await Connect(cmd => cmd switch { "MDL" => "MDL,SDS100\r", "VER" => "VER,Version 1.23.04\r", _ => null });
        Assert.Equal("SDS100", await c.GetModelAsync());
        Assert.Equal("Version 1.23.04", await c.GetFirmwareAsync());
        Assert.Equal(new[] { "MDL\r", "VER\r" }, t.Written);
    }

    [Fact]
    public async Task Gsi_returns_parsed_status()
    {
        var (c, _) = await Connect(cmd => cmd == "GSI" ? "GSI,<XML>,\r" + Samples.GsiXml : null);
        var info = await c.GetScannerInfoAsync();
        Assert.Equal("DeQuincy Fire Department", info.ChannelLabel);
    }

    [Fact]
    public async Task Commands_are_formatted_per_spec()
    {
        var (c, t) = await Connect(cmd => cmd[..3] + ",OK\r");
        await c.PressKeyAsync(ScannerKey.Avoid);
        await c.HoldAsync(Target.Department, "286");
        await c.AvoidAsync(Target.AvoidedFrequency, "4060000", "", AvoidMode.Permanent);
        await c.JumpNumberTagAsync(1, 2, 30);
        await c.QuickSearchHoldAsync(406_000_000);
        await c.SetLocationAsync(42.3147, -88.4487, 25);
        await c.SetDateTimeAsync(new DateTime(2026, 10, 18, 0, 12, 5), daylightSaving: true);

        Assert.Equal(new[]
        {
            "KEY,L,P\r", "HLD,DEPT,286,\r", "AVD,AFREQ,4060000,,1\r", "JNT,1,2,30\r", "QSH,4060000\r",
            "LCR,42.314700,-88.448700,25.0\r", "DTM,1,2026,10,18,00,12,05\r",
        }, t.Written);
    }

    [Fact]
    public async Task Rejected_command_throws()
    {
        var (c, _) = await Connect(cmd => "JPM,NG\r");
        var ex = await Assert.ThrowsAsync<ScannerCommandException>(() => c.ScanAsync());
        Assert.Contains("JPM,NG", ex.Message);
    }

    [Fact]
    public async Task Unknown_command_err_completes_request()
    {
        var (c, _) = await Connect(_ => "ERR\r");
        var r = await c.SendAsync("XYZ");
        Assert.True(r.IsError);
    }

    [Fact]
    public async Task Helper_processor_port_is_recognized_not_timed_out()
    {
        // Exact replies captured from Jim's SDS200 on its BACK USB port (2026-11-08): a bare model,
        // repeated four times, with no "MDL," prefix.
        var (c, _) = await Connect(cmd => cmd == "MDL" ? string.Concat(Enumerable.Repeat("SDS100-SUB\r", 4)) : null);
        var ex = await Assert.ThrowsAsync<HelperProcessorPortException>(() => c.GetModelAsync());
        Assert.Equal("SDS100-SUB", ex.Reply);
        Assert.Contains("FRONT USB port", ex.Message);
    }

    [Fact]
    public async Task No_reply_times_out()
    {
        var (c, _) = await Connect(_ => null);
        c.DefaultTimeout = TimeSpan.FromMilliseconds(300);
        await Assert.ThrowsAsync<TimeoutException>(() => c.GetModelAsync());
    }

    [Fact]
    public async Task Psi_pushes_raise_events_and_dont_disturb_requests()
    {
        var (c, t) = await Connect(cmd => cmd == "MDL" ? "MDL,SDS200\r" : null);
        var pushed = new TaskCompletionSource<ScannerInfo>();
        c.ScannerInfoPushed += i => pushed.TrySetResult(i);

        t.Push("PSI,<XML>,\r" + Samples.GsiXml, chunk: 11);
        var info = await pushed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal("Calcasieu", info.System!.Name);
        Assert.Equal("SDS200", await c.GetModelAsync());
    }

    [Fact]
    public void Key_codes_match_spec_table()
    {
        Assert.Equal("M", ScannerClient.KeyCode(ScannerKey.Menu));
        Assert.Equal("^", ScannerClient.KeyCode(ScannerKey.KnobPush));
        Assert.Equal("Y", ScannerClient.KeyCode(ScannerKey.Replay));
        Assert.Equal("R", ScannerClient.KeyCode(ScannerKey.Range));
        Assert.All(Enum.GetValues<ScannerKey>(), k => Assert.NotEmpty(ScannerClient.KeyCode(k)));
    }
}

public class HitLoggerTests
{
    [Fact]
    public void Records_one_hit_per_transmission()
    {
        var path = Path.Combine(Path.GetTempPath(), $"hits_{Guid.NewGuid():N}.csv");
        try
        {
            var log = new HitLogger { CsvPath = path };
            var hits = new List<Hit>();
            log.HitEnded += hits.Add;
            var t0 = new DateTime(2026, 10, 18, 12, 0, 0);

            log.Observe(ScannerInfo.Parse(Samples.Gsi("Mute")), t0);
            log.Observe(ScannerInfo.Parse(Samples.Gsi()), t0.AddSeconds(1));                        // A starts
            log.Observe(ScannerInfo.Parse(Samples.Gsi()), t0.AddSeconds(3));                        // A continues
            log.Observe(ScannerInfo.Parse(Samples.Gsi(channel: "Engine 1", index: "291")), t0.AddSeconds(5)); // A ends, B starts
            log.Observe(ScannerInfo.Parse(Samples.Gsi("Mute", "Engine 1", "291")), t0.AddSeconds(5.2));      // B too short
            log.Observe(ScannerInfo.Parse(Samples.Gsi()), t0.AddSeconds(10));
            log.Close(t0.AddSeconds(12));

            Assert.Equal(new[] { "DeQuincy Fire Department", "DeQuincy Fire Department" }, hits.Select(h => h.Channel));
            Assert.Equal(TimeSpan.FromSeconds(4), hits[0].Duration);
            var lines = File.ReadAllLines(path);
            Assert.Equal(Hit.CsvHeader, lines[0]);
            Assert.Equal(3, lines.Length);
            Assert.Contains(",Calcasieu Parish - Parish Fire & Medical,", lines[1]);
        }
        finally { File.Delete(path); }
    }
}
