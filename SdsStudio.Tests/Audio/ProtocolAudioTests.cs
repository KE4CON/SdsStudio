using System.Collections.Concurrent;
using System.Text;

using SdsStudio.Protocol.Audio;

namespace SdsStudio.Tests.Audio;

public class G711Tests
{
    [Theory]
    // Standard ITU-T G.711 μ-law decode values (Sun g711.c / ITU reference tables).
    [InlineData(0x00, -32124)]
    [InlineData(0x80, 32124)]
    [InlineData(0xFF, 0)]
    [InlineData(0x7F, 0)]
    [InlineData(0x7E, -8)]
    [InlineData(0xFE, 8)]
    [InlineData(0x0F, -16764)]
    [InlineData(0x70, -120)]
    [InlineData(0xF0, 120)]
    public void MuLaw_decodes_standard_table_values(int code, int expected) =>
        Assert.Equal(expected, G711.MuLawToLinear((byte)code));

    [Theory]
    // Standard ITU-T G.711 A-law decode values (even bits inverted with 0x55).
    [InlineData(0xD5, 8)]
    [InlineData(0x55, -8)]
    [InlineData(0xAA, 32256)]
    [InlineData(0x2A, -32256)]
    [InlineData(0x80, 5504)]
    [InlineData(0x00, -5504)]
    [InlineData(0xD4, 24)]
    public void ALaw_decodes_standard_table_values(int code, int expected) =>
        Assert.Equal(expected, G711.ALawToLinear((byte)code));

    [Fact]
    public void Encoders_round_trip_every_code()
    {
        for (int c = 0; c < 256; c++)
        {
            var mu = (byte)c;
            if (mu != 0x7F) Assert.Equal(mu, G711.LinearToMuLaw(G711.MuLawToLinear(mu))); // 0x7F (-0) folds to 0xFF (+0)
            Assert.Equal((byte)c, G711.LinearToALaw(G711.ALawToLinear((byte)c)));
        }
    }

    [Fact]
    public void Decode_tables_are_monotonic_per_sign()
    {
        // Positive μ-law codes 0x80..0xFF decrease in magnitude as the code increases.
        for (int c = 0x80; c < 0xFF; c++) Assert.True(G711.MuLawToLinear((byte)c) > G711.MuLawToLinear((byte)(c + 1)));
        Assert.Equal(G711.MuLawToLinear(0x80), -G711.MuLawToLinear(0x00));
    }

    [Fact]
    public void Span_decoders_match_scalar()
    {
        var codes = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        var mu = G711.DecodeMuLaw(codes);
        var a = G711.DecodeALaw(codes);
        for (int i = 0; i < 256; i++)
        {
            Assert.Equal(G711.MuLawToLinear(codes[i]), mu[i]);
            Assert.Equal(G711.ALawToLinear(codes[i]), a[i]);
        }
    }
}

public class SdpTests
{
    // Exactly the session description in Uniden's RTSP.pdf.
    private const string UnidenSdp =
        "v=0\r\no=- 0000000000 IN IP4 127.0.0.1\r\ns=scanner.au\r\nc=IN IP4 0.0.0.0\r\nt=0 0\r\n" +
        "a=sdplang:en\r\na=control:*\r\nm=audio 0 RTP/AVP 0\r\na=control:trackID=1\r\n";

    [Fact]
    public void Parses_the_Uniden_example()
    {
        var sdp = Sdp.Parse(UnidenSdp);
        Assert.Equal("scanner.au", sdp.SessionName);
        Assert.Equal("*", sdp.SessionControl);
        var m = Assert.Single(sdp.Media);
        Assert.Equal("audio", m.MediaType);
        Assert.Equal("RTP/AVP", m.Protocol);
        Assert.Equal(new[] { 0 }, m.PayloadTypes);
        Assert.Equal("trackID=1", m.Control);
        Assert.Empty(m.RtpMaps);

        var (media, map) = sdp.SelectG711Audio()!.Value;
        Assert.Same(m, media);
        Assert.Equal(new RtpMap(0, "PCMU", 8000, 1), map); // static PT 0 per RFC 3551
    }

    [Fact]
    public void Uses_rtpmap_and_skips_unknown_payloads()
    {
        var sdp = Sdp.Parse("v=0\ns=x\nm=video 0 RTP/AVP 96\na=rtpmap:96 H264/90000\n" +
                            "m=audio 5004 RTP/AVP 97 8\na=rtpmap:97 opus/48000/2\na=rtpmap:8 PCMA/8000\na=control:track2\n");
        Assert.Equal(2, sdp.Media.Count);
        Assert.Equal(new RtpMap(97, "opus", 48000, 2), sdp.Media[1].RtpMaps[97]);
        var (media, map) = sdp.SelectG711Audio()!.Value;
        Assert.Equal("track2", media.Control);
        Assert.Equal(5004, media.Port);
        Assert.Equal("PCMA", map.EncodingName);
    }

    [Fact]
    public void Returns_null_without_g711() =>
        Assert.Null(Sdp.Parse("v=0\nm=audio 0 RTP/AVP 97\na=rtpmap:97 opus/48000/2\n").SelectG711Audio());
}

public class RtpPacketTests
{
    [Fact]
    public void Round_trips()
    {
        var p = new RtpPacket(true, 0, 65535, 0xDEADBEEF, 0x01020304, new byte[] { 1, 2, 3 });
        Assert.True(RtpPacket.TryParse(p.ToBytes(), out var q));
        Assert.Equal(p.Marker, q!.Marker);
        Assert.Equal(p.SequenceNumber, q.SequenceNumber);
        Assert.Equal(p.Timestamp, q.Timestamp);
        Assert.Equal(p.Ssrc, q.Ssrc);
        Assert.Equal(new byte[] { 1, 2, 3 }, q.Payload.ToArray());
    }

    [Fact]
    public void Skips_csrc_extension_and_padding()
    {
        var bytes = new List<byte> { 0x80 | 0x20 | 0x10 | 0x01, 0x08, 0, 7, 0, 0, 0, 9, 0, 0, 0, 1 };
        bytes.AddRange(new byte[] { 9, 9, 9, 9 });             // one CSRC
        bytes.AddRange(new byte[] { 0xBE, 0xDE, 0, 1, 5, 5, 5, 5 }); // extension: 1 word
        bytes.AddRange(new byte[] { 0xAA, 0xBB });              // payload
        bytes.AddRange(new byte[] { 0, 0, 3 });                 // 3 bytes padding
        Assert.True(RtpPacket.TryParse(bytes.ToArray(), out var p));
        Assert.Equal(8, p!.PayloadType);
        Assert.Equal(7, p.SequenceNumber);
        Assert.Equal(new byte[] { 0xAA, 0xBB }, p.Payload.ToArray());
    }

    [Theory]
    [InlineData(new byte[] { 0x80, 0, 0 })]                                  // too short
    [InlineData(new byte[] { 0x40, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0 })]       // version 1
    [InlineData(new byte[] { 0xCE, 0xFA, 0xED, 0xFE })]                     // firewall punch datagram
    public void Rejects_non_rtp(byte[] data) => Assert.False(RtpPacket.TryParse(data, out _));
}

public class RtpDepacketizerTests
{
    private static RtpPacket P(int seq, uint ssrc = 1, int len = 320) =>
        new(false, 0, (ushort)seq, (uint)(seq * len), ssrc, new byte[len]);

    private static List<RtpFrame> Feed(RtpDepacketizer d, params int[] seqs) => seqs.SelectMany(s => d.Push(P(s))).ToList();

    [Fact]
    public void Delivers_in_order_packets_immediately()
    {
        var d = new RtpDepacketizer();
        var frames = Feed(d, 10, 11, 12);
        Assert.Equal(new ushort[] { 10, 11, 12 }, frames.Select(f => f.SequenceNumber));
        Assert.All(frames, f => Assert.False(f.IsConcealment));
    }

    [Fact]
    public void Reorders_within_the_window()
    {
        var d = new RtpDepacketizer(reorderWindow: 4);
        var frames = Feed(d, 1, 3, 4, 2, 5);
        Assert.Equal(new ushort[] { 1, 2, 3, 4, 5 }, frames.Select(f => f.SequenceNumber));
        Assert.Equal(0, d.Statistics.Lost);
        Assert.Equal(2, d.Statistics.Reordered);
    }

    [Fact]
    public void Conceals_loss_when_the_window_overflows()
    {
        var d = new RtpDepacketizer(reorderWindow: 2);
        var frames = Feed(d, 1, 4, 5, 6); // 2 and 3 never arrive
        Assert.Equal(new ushort[] { 1, 2, 3, 4, 5, 6 }, frames.Select(f => f.SequenceNumber));
        Assert.True(frames[1].IsConcealment && frames[2].IsConcealment);
        Assert.Equal(320, frames[1].SampleCount);
        Assert.Equal(2, d.Statistics.Lost);
        // The missing packet arriving late is dropped, not replayed out of order.
        Assert.Empty(d.Push(P(2)));
        Assert.Equal(1, d.Statistics.Late);
    }

    [Fact]
    public void Drops_duplicates()
    {
        var d = new RtpDepacketizer();
        var frames = Feed(d, 1, 3, 3, 2, 2);
        Assert.Equal(new ushort[] { 1, 2, 3 }, frames.Select(f => f.SequenceNumber));
        Assert.Equal(1, d.Statistics.Duplicates);
        Assert.Equal(1, d.Statistics.Late); // second "2" arrives after it was played
    }

    [Fact]
    public void Handles_sequence_wraparound()
    {
        var d = new RtpDepacketizer();
        var frames = Feed(d, 65534, 0, 65535, 1);
        Assert.Equal(new ushort[] { 65534, 65535, 0, 1 }, frames.Select(f => f.SequenceNumber));
    }

    [Fact]
    public void Resyncs_on_a_large_jump_or_new_ssrc()
    {
        var d = new RtpDepacketizer();
        Feed(d, 1, 2);
        Assert.Single(d.Push(P(30000)));
        Assert.Single(d.Push(P(5, ssrc: 2)));
        Assert.Equal(2, d.Statistics.Resyncs);
        Assert.Equal(0, d.Statistics.Lost);
    }

    [Fact]
    public void Flush_releases_held_packets()
    {
        var d = new RtpDepacketizer(reorderWindow: 8);
        Feed(d, 1, 3, 4);
        var frames = d.Flush();
        Assert.Equal(new ushort[] { 2, 3, 4 }, frames.Select(f => f.SequenceNumber));
        Assert.True(frames[0].IsConcealment);
    }

    [Fact]
    public void Computes_interarrival_jitter()
    {
        var d = new RtpDepacketizer();
        // Perfectly paced → zero jitter; then one packet 80 samples late.
        for (int i = 0; i < 5; i++) d.Push(P(i), arrivalTimeInClockUnits: i * 320);
        Assert.Equal(0, d.Statistics.JitterSamples);
        d.Push(P(5), arrivalTimeInClockUnits: 5 * 320 + 80);
        Assert.Equal(80 / 16.0, d.Statistics.JitterSamples, 6);
    }
}

public class RtspParsingTests
{
    [Fact]
    public void Parses_responses_split_across_reads_with_body()
    {
        var parser = new RtspStreamParser();
        var wire = "RTSP/1.0 200 OK\r\nCseq: 3\r\nContent-Type: application/sdp\r\nContent-Length: 5\r\n\r\nhello" +
                   "RTSP/1.0 454 Session Not Found\r\nCSeq: 4\r\n\r\n";
        var items = new List<RtspItem>();
        foreach (var chunk in wire.Chunk(7)) items.AddRange(parser.Feed(Encoding.ASCII.GetBytes(chunk)));
        Assert.Equal(2, items.Count);
        var r = Assert.IsType<RtspResponse>(items[0]);
        Assert.Equal(200, r.StatusCode);
        Assert.Equal(3, r.CSeq); // "Cseq" spelling from Uniden's trace, matched case-insensitively
        Assert.Equal("hello", r.BodyText);
        var r2 = Assert.IsType<RtspResponse>(items[1]);
        Assert.Equal(454, r2.StatusCode);
        Assert.False(r2.IsSuccess);
    }

    [Fact]
    public void Separates_interleaved_frames_from_responses_and_skips_garbage()
    {
        var parser = new RtspStreamParser();
        var bytes = new List<byte>();
        bytes.AddRange(new byte[] { 0x00, 0x13 }); // garbage
        bytes.AddRange(new byte[] { (byte)'$', 0, 0, 3, 7, 8, 9 });
        bytes.AddRange(Encoding.ASCII.GetBytes("RTSP/1.0 200 OK\r\nCSeq: 9\r\n\r\n"));
        bytes.AddRange(new byte[] { (byte)'$', 1, 0, 1, 42 });
        var items = new List<RtspItem>();
        foreach (var b in bytes) items.AddRange(parser.Feed(new[] { b })); // byte-at-a-time worst case
        Assert.Equal(3, items.Count);
        Assert.Equal(new byte[] { 7, 8, 9 }, Assert.IsType<RtspInterleavedFrame>(items[0]).Data);
        Assert.Equal(9, Assert.IsType<RtspResponse>(items[1]).CSeq);
        Assert.Equal(1, Assert.IsType<RtspInterleavedFrame>(items[2]).Channel);
    }

    [Fact]
    public void Parses_server_requests_without_confusing_them_for_garbage()
    {
        var parser = new RtspStreamParser();
        var items = new List<RtspItem>();
        foreach (var chunk in "SET_PARAMETER rtsp://x RTSP/1.0\r\nCSeq: 1\r\n\r\n".Chunk(3))
            items.AddRange(parser.Feed(Encoding.ASCII.GetBytes(chunk)));
        Assert.Equal("SET_PARAMETER", Assert.IsType<RtspServerRequest>(Assert.Single(items)).Method);
    }

    [Fact]
    public void Parses_the_Uniden_setup_transport_reply()
    {
        var t = RtspTransportInfo.Parse("RTP/AVP;unicast;client_port=50000;source=192.168.1.50;server_port=1026;ssrc=0A1B2C3D");
        Assert.False(t.IsInterleaved);
        Assert.Equal(50000, t.ClientPort);
        Assert.Equal(1026, t.ServerPort);
        Assert.Equal("192.168.1.50", t.Source);
        Assert.Equal(0x0A1B2C3Du, t.Ssrc);

        var i = RtspTransportInfo.Parse("RTP/AVP/TCP;unicast;interleaved=2-3");
        Assert.True(i.IsInterleaved);
        Assert.Equal(2, i.InterleavedRtpChannel);
        Assert.Equal(3, i.InterleavedRtcpChannel);
    }

    [Fact]
    public void Parses_session_header()
    {
        Assert.Equal(new RtspSessionHeader("593922212", 60), RtspSessionHeader.Parse("593922212;timeout=60"));
        Assert.Equal(new RtspSessionHeader("abc", null), RtspSessionHeader.Parse(" abc "));
        Assert.Null(RtspSessionHeader.Parse(""));
    }

    [Theory]
    [InlineData("192.168.1.50", 554, "rtsp://192.168.1.50/au:scanner.au")]
    [InlineData("192.168.1.50", 8554, "rtsp://192.168.1.50:8554/au:scanner.au")]
    [InlineData("fe80::1", 554, "rtsp://[fe80::1]/au:scanner.au")]
    public void Builds_presentation_url(string host, int port, string expected) =>
        Assert.Equal(expected, RtspClient.BuildUrl(host, port, ScannerAudio.DefaultMediaPath));
}

[Collection(SerialIoCollection.Name)]
public class RtspAudioStreamTests
{
    private static async Task<(RtspAudioStream Stream, ConcurrentQueue<AudioFrame> Frames)> StartAsync(FakeScannerAudioServer server, RtspAudioStreamOptions options)
    {
        var stream = new RtspAudioStream(options);
        var frames = new ConcurrentQueue<AudioFrame>();
        stream.FrameReceived += frames.Enqueue;
        await stream.StartAsync().WaitAsync(TimeSpan.FromSeconds(10));
        return (stream, frames);
    }

    [Fact]
    public async Task Udp_handshake_matches_Uniden_trace_and_delivers_decoded_audio()
    {
        await using var server = new FakeScannerAudioServer { Packets = FakeScannerAudioServer.MakePackets(20, firstSeq: 65530) };
        var (stream, frames) = await StartAsync(server, server.Options());
        await using (stream)
        {
            await Wait.UntilAsync(() => frames.Count >= 20, "20 decoded audio frames over UDP");

            var requests = server.Requests.ToList();
            Assert.Equal(new[] { "OPTIONS", "DESCRIBE", "SETUP", "PLAY" }, requests.Take(4).Select(r => r.Method));
            Assert.Equal(server.BaseUrl, requests[0].Url);                 // no trailing slash
            Assert.Equal(server.BaseUrl, requests[1].Url);
            Assert.Equal("application/sdp", requests[1].Headers["Accept"]);
            Assert.Equal(server.BaseUrl + "/trackID=1", requests[2].Url);
            Assert.Matches(@"^RTP/AVP;unicast;client_port=\d+$", requests[2].Headers["Transport"]);
            Assert.Equal(server.BaseUrl + "/", requests[3].Url);           // trailing slash
            Assert.Equal(FakeScannerAudioServer.SessionId, requests[3].Headers["Session"]);
            Assert.Equal("npt=0.000-", requests[3].Headers["Range"]);
            Assert.Equal(new[] { 1, 2, 3, 4 }, requests.Take(4).Select(r => int.Parse(r.Headers["CSeq"])));

            Assert.Equal(new RtpMap(0, "PCMU", 8000, 1), stream.Format);
            Assert.Equal(TimeSpan.FromSeconds(20), stream.KeepAliveInterval); // timeout=60 ÷ 3
            var all = frames.ToList();
            Assert.All(all, f => { Assert.Equal(8000, f.SampleRate); Assert.Equal(320, f.Samples.Length); Assert.False(f.IsConcealment); });
            short expected = G711.MuLawToLinear(G711.LinearToMuLaw(1000));
            Assert.All(all.SelectMany(f => f.Samples), s => Assert.Equal(expected, s));
            Assert.Equal(20, stream.Statistics.Delivered);

            await stream.StopAsync();
            Assert.Equal(1, server.Count("TEARDOWN"));
            Assert.Equal(server.BaseUrl + "/", server.Requests.Last().Url);
            await stream.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public async Task Sends_get_parameter_keepalives()
    {
        await using var server = new FakeScannerAudioServer();
        var (stream, _) = await StartAsync(server, server.Options(keepAlive: TimeSpan.FromMilliseconds(100)));
        await using (stream)
        {
            await Wait.UntilAsync(() => server.Count("GET_PARAMETER") >= 2, "two GET_PARAMETER keepalives");
            var ka = server.Requests.First(r => r.Method == "GET_PARAMETER");
            Assert.Equal(server.BaseUrl + "/", ka.Url);
            Assert.Equal(FakeScannerAudioServer.SessionId, ka.Headers["Session"]);
        }
    }

    [Fact]
    public async Task Interleaved_mode_receives_rtp_over_the_rtsp_connection()
    {
        var packets = FakeScannerAudioServer.MakePackets(10);
        (packets[3], packets[4]) = (packets[4], packets[3]); // out of order on the wire
        await using var server = new FakeScannerAudioServer { Packets = packets };
        var (stream, frames) = await StartAsync(server, server.Options(RtpTransportMode.TcpInterleaved));
        await using (stream)
        {
            await Wait.UntilAsync(() => frames.Count >= 10, "10 frames over TCP interleaved");
            var setup = server.Requests.First(r => r.Method == "SETUP");
            Assert.Equal("RTP/AVP/TCP;unicast;interleaved=0-1", setup.Headers["Transport"]);
            Assert.True(stream.TransportInfo!.IsInterleaved);
            Assert.Equal(1, stream.Statistics.Reordered);
            Assert.Equal(0, stream.Statistics.Lost);
        }
    }

    [Fact]
    public async Task Interleaved_refused_by_scanner_fails_start_with_clear_error()
    {
        await using var server = new FakeScannerAudioServer { SupportInterleaved = false };
        var stream = new RtspAudioStream(server.Options(RtpTransportMode.TcpInterleaved));
        var ex = await Assert.ThrowsAsync<RtspException>(() => stream.StartAsync().WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(461, ex.StatusCode);
        await stream.DisposeAsync();
    }

    [Fact]
    public async Task Data_watchdog_faults_the_stream_when_rtp_stops()
    {
        await using var server = new FakeScannerAudioServer { Packets = FakeScannerAudioServer.MakePackets(2) };
        var (stream, _) = await StartAsync(server, server.Options(dataTimeout: TimeSpan.FromMilliseconds(300)));
        await using (stream)
        {
            var ex = await Assert.ThrowsAsync<RtspException>(() => stream.Completion.WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Contains("No audio packets", ex.Message);
            await Wait.UntilAsync(() => server.Count("TEARDOWN") == 1, "TEARDOWN after the watchdog fired");
        }
    }

    [Fact]
    public async Task Connection_refused_is_an_RtspException()
    {
        int port;
        await using (var s = new FakeScannerAudioServer()) port = s.Port; // closed now
        var stream = new RtspAudioStream(new RtspAudioStreamOptions { Host = "127.0.0.1", Port = port, RequestTimeout = TimeSpan.FromSeconds(5) });
        await Assert.ThrowsAsync<RtspException>(() => stream.StartAsync().WaitAsync(TimeSpan.FromSeconds(10)));
        await stream.DisposeAsync();
    }
}
