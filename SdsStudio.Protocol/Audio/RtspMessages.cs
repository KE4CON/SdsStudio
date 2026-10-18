using System.Globalization;
using System.Text;

namespace SdsStudio.Protocol.Audio;

/// <summary>RTSP/1.0 (RFC 2326) method names used by the SDS200 audio server.</summary>
public static class RtspMethods
{
    public const string Options = "OPTIONS";
    public const string Describe = "DESCRIBE";
    public const string Setup = "SETUP";
    public const string Play = "PLAY";
    public const string GetParameter = "GET_PARAMETER";
    public const string Teardown = "TEARDOWN";
}

/// <summary>RTSP header names (matched case-insensitively — the SDS200 replies with "Cseq").</summary>
public static class RtspHeaders
{
    public const string CSeq = "CSeq";
    public const string Session = "Session";
    public const string Transport = "Transport";
    public const string ContentBase = "Content-Base";
    public const string ContentLocation = "Content-Location";
    public const string ContentLength = "Content-Length";
    public const string ContentType = "Content-Type";
    public const string Accept = "Accept";
    public const string UserAgent = "User-Agent";
    public const string Range = "Range";
    public const string Public = "Public";
}

/// <summary>Any item read from an RTSP control connection.</summary>
public abstract record RtspItem;

/// <summary>A parsed RTSP response (status line, headers, body).</summary>
public sealed record RtspResponse(int StatusCode, string Reason, IReadOnlyDictionary<string, string> Headers, byte[] Body) : RtspItem
{
    public bool IsSuccess => StatusCode is >= 200 and < 300;
    public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;
    public int? CSeq => int.TryParse(Header(RtspHeaders.CSeq), NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c : null;
    public string BodyText => Encoding.UTF8.GetString(Body);
}

/// <summary>A request sent BY the server (e.g. SET_PARAMETER/ANNOUNCE); the client ignores it.</summary>
public sealed record RtspServerRequest(string Method, string Uri, IReadOnlyDictionary<string, string> Headers) : RtspItem;

/// <summary>RTP/RTCP data carried inside the RTSP TCP connection: <c>$ channel length data</c> (RFC 2326 §10.12).</summary>
public sealed record RtspInterleavedFrame(int Channel, byte[] Data) : RtspItem;

/// <summary>
/// Incremental parser for the bytes arriving on an RTSP TCP connection. It separates RTSP
/// responses from interleaved binary frames so one reader loop serves both transport modes.
/// Garbage before a recognizable start is skipped one byte at a time (resynchronization).
/// </summary>
public sealed class RtspStreamParser
{
    public const byte InterleavedMarker = (byte)'$';
    public const int MaxHeaderBytes = 16 * 1024;
    public const int MaxBodyBytes = 256 * 1024;
    private static readonly byte[] RtspPrefix = "RTSP/"u8.ToArray();

    private byte[] _buffer = new byte[8192];
    private int _count;

    public IReadOnlyList<RtspItem> Feed(ReadOnlySpan<byte> data)
    {
        EnsureCapacity(_count + data.Length);
        data.CopyTo(_buffer.AsSpan(_count));
        _count += data.Length;

        var items = new List<RtspItem>();
        while (_count > 0)
        {
            var span = _buffer.AsSpan(0, _count);
            int consumed;
            if (span[0] == InterleavedMarker)
            {
                if (span.Length < 4) break;
                int len = (span[2] << 8) | span[3];
                if (span.Length < 4 + len) break;
                items.Add(new RtspInterleavedFrame(span[1], span.Slice(4, len).ToArray()));
                consumed = 4 + len;
            }
            else if (LooksLikeStartLine(span))
            {
                int headerEnd = FindHeaderEnd(span, out int terminatorLength);
                if (headerEnd < 0)
                {
                    if (span.Length > MaxHeaderBytes) { consumed = 1; goto Consume; } // runaway: resync
                    break;
                }
                var headerText = Encoding.UTF8.GetString(span[..headerEnd]);
                var lines = headerText.Replace("\r\n", "\n").Split('\n');
                var headers = ParseHeaders(lines.Skip(1));
                int bodyLength = headers.TryGetValue(RtspHeaders.ContentLength, out var cl)
                                 && int.TryParse(cl, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
                if (bodyLength < 0 || bodyLength > MaxBodyBytes) bodyLength = 0;
                int total = headerEnd + terminatorLength + bodyLength;
                if (span.Length < total) break;
                var body = span.Slice(headerEnd + terminatorLength, bodyLength).ToArray();
                items.Add(ParseStartLine(lines[0], headers, body));
                consumed = total;
            }
            else if (MightBecomeStartLine(span))
            {
                break; // could still become "RTSP/" or a request line once more bytes arrive
            }
            else
            {
                consumed = 1; // skip garbage
            }
            Consume:
            Buffer.BlockCopy(_buffer, consumed, _buffer, 0, _count - consumed);
            _count -= consumed;
        }
        return items;
    }

    private static RtspItem ParseStartLine(string line, Dictionary<string, string> headers, byte[] body)
    {
        var parts = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2 && parts[0].StartsWith("RTSP/", StringComparison.Ordinal))
        {
            int code = int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c : 0;
            return new RtspResponse(code, parts.Length > 2 ? parts[2] : "", headers, body);
        }
        return new RtspServerRequest(parts.Length > 0 ? parts[0] : "", parts.Length > 1 ? parts[1] : "", headers);
    }

    private static Dictionary<string, string> ParseHeaders(IEnumerable<string> lines)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in lines)
        {
            int colon = l.IndexOf(':');
            if (colon <= 0) continue;
            var name = l[..colon].Trim();
            var value = l[(colon + 1)..].Trim();
            headers[name] = headers.TryGetValue(name, out var prev) ? prev + ", " + value : value;
        }
        return headers;
    }

    private const int MaxMethodLength = 20;

    private static bool LooksLikeStartLine(ReadOnlySpan<byte> span)
    {
        if (span.StartsWith(RtspPrefix)) return true;
        // A server-sent request: an upper-case method token followed by a space.
        int i = MethodTokenLength(span);
        return i >= 3 && i < span.Length && span[i] == (byte)' ';
    }

    private static bool MightBecomeStartLine(ReadOnlySpan<byte> span) =>
        (span.Length < RtspPrefix.Length && RtspPrefix.AsSpan().StartsWith(span))
        || (MethodTokenLength(span) == span.Length && span.Length < MaxMethodLength);

    private static int MethodTokenLength(ReadOnlySpan<byte> span)
    {
        int i = 0;
        while (i < span.Length && i < MaxMethodLength && (span[i] is >= (byte)'A' and <= (byte)'Z' || span[i] == (byte)'_')) i++;
        return i;
    }

    private static int FindHeaderEnd(ReadOnlySpan<byte> span, out int terminatorLength)
    {
        int crlf = span.IndexOf("\r\n\r\n"u8);
        int lf = span.IndexOf("\n\n"u8);
        if (crlf >= 0 && (lf < 0 || crlf <= lf)) { terminatorLength = 4; return crlf; }
        if (lf >= 0) { terminatorLength = 2; return lf; }
        terminatorLength = 0;
        return -1;
    }

    private void EnsureCapacity(int needed)
    {
        if (needed <= _buffer.Length) return;
        Array.Resize(ref _buffer, Math.Max(needed, _buffer.Length * 2));
    }
}

/// <summary>The parsed <c>Transport</c> header of a SETUP reply.</summary>
public sealed record RtspTransportInfo(
    bool IsInterleaved, int? ClientPort, int? ServerPort, string? Source, uint? Ssrc,
    int? InterleavedRtpChannel, int? InterleavedRtcpChannel)
{
    public static RtspTransportInfo Parse(string header)
    {
        int? clientPort = null, serverPort = null, rtpCh = null, rtcpCh = null;
        string? source = null;
        uint? ssrc = null;
        bool interleaved = false;
        foreach (var field in header.Split(';'))
        {
            var f = field.Trim();
            if (f.StartsWith("RTP/AVP/TCP", StringComparison.OrdinalIgnoreCase)) interleaved = true;
            int eq = f.IndexOf('=');
            if (eq < 0) continue;
            var key = f[..eq].Trim().ToLowerInvariant();
            var val = f[(eq + 1)..].Trim();
            switch (key)
            {
                case "client_port": clientPort = FirstPort(val); break;
                case "server_port": serverPort = FirstPort(val); break;
                case "source": source = val; break;
                case "ssrc": ssrc = ParseSsrc(val); break;
                case "interleaved":
                    interleaved = true;
                    var chans = val.Split('-');
                    rtpCh = int.TryParse(chans[0], out var a) ? a : null;
                    rtcpCh = chans.Length > 1 && int.TryParse(chans[1], out var b) ? b : null;
                    break;
            }
        }
        return new RtspTransportInfo(interleaved, clientPort, serverPort, source, ssrc, rtpCh, rtcpCh);
    }

    private static int? FirstPort(string v) =>
        int.TryParse(v.Split('-')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : null;

    // Uniden's example shows 8 digits; RFC 2326 says hex. Accept hex (with or without 0x).
    private static uint? ParseSsrc(string v)
    {
        v = v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? v[2..] : v;
        return uint.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var s) ? s : null;
    }
}

/// <summary>The <c>Session</c> header: id plus optional <c>timeout=</c> seconds (RFC 2326 §12.37).</summary>
public sealed record RtspSessionHeader(string Id, int? TimeoutSeconds)
{
    public static RtspSessionHeader? Parse(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        var parts = header.Split(';');
        int? timeout = null;
        foreach (var p in parts.Skip(1))
        {
            var kv = p.Split('=', 2);
            if (kv.Length == 2 && kv[0].Trim().Equals("timeout", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(kv[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var t)) timeout = t;
        }
        var id = parts[0].Trim();
        return id.Length == 0 ? null : new RtspSessionHeader(id, timeout);
    }
}

/// <summary>An RTSP request failed (non-2xx status, timeout, or connection loss).</summary>
public sealed class RtspException : Exception
{
    public RtspException(string message, int? statusCode = null, Exception? inner = null) : base(message, inner)
        => StatusCode = statusCode;

    public int? StatusCode { get; }
}
