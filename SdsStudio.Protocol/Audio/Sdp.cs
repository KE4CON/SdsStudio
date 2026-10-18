using System.Globalization;

namespace SdsStudio.Protocol.Audio;

/// <summary>An <c>a=rtpmap:&lt;pt&gt; &lt;encoding&gt;/&lt;clock&gt;[/&lt;channels&gt;]</c> entry (RFC 4566 §6).</summary>
public sealed record RtpMap(int PayloadType, string EncodingName, int ClockRate, int Channels);

/// <summary>One <c>m=</c> section of a session description.</summary>
public sealed record SdpMedia(
    string MediaType, int Port, string Protocol, IReadOnlyList<int> PayloadTypes,
    string? Control, IReadOnlyDictionary<int, RtpMap> RtpMaps)
{
    /// <summary>
    /// The rtpmap for a payload type, falling back to the RFC 3551 static assignments
    /// (PT 0 = PCMU/8000, PT 8 = PCMA/8000) when the SDP has no a=rtpmap line — which is the
    /// case for the SDS200: Uniden's RTSP.pdf shows only <c>m=audio 0 RTP/AVP 0</c>.
    /// </summary>
    public RtpMap? ResolveRtpMap(int payloadType) =>
        RtpMaps.TryGetValue(payloadType, out var map) ? map : Sdp.StaticRtpMap(payloadType);
}

/// <summary>A parsed SDP document (only the parts an audio client needs).</summary>
public sealed record SdpDescription(string? SessionName, string? SessionControl, IReadOnlyList<SdpMedia> Media)
{
    /// <summary>
    /// First audio section carrying a payload type this client can decode (PCMU or PCMA),
    /// together with its resolved rtpmap; null when there is none.
    /// </summary>
    public (SdpMedia Media, RtpMap Map)? SelectG711Audio()
    {
        foreach (var m in Media)
        {
            if (!m.MediaType.Equals("audio", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var pt in m.PayloadTypes)
            {
                var map = m.ResolveRtpMap(pt);
                if (map is not null && Sdp.IsG711(map)) return (m, map);
            }
        }
        return null;
    }
}

/// <summary>Minimal SDP (RFC 4566) parser — tolerant of CRLF/LF, unknown lines and odd spacing.</summary>
public static class Sdp
{
    public const string EncodingPcmu = "PCMU";
    public const string EncodingPcma = "PCMA";

    public static RtpMap? StaticRtpMap(int payloadType) => payloadType switch
    {
        G711.PayloadTypePcmu => new RtpMap(G711.PayloadTypePcmu, EncodingPcmu, G711.SampleRate, 1),
        G711.PayloadTypePcma => new RtpMap(G711.PayloadTypePcma, EncodingPcma, G711.SampleRate, 1),
        _ => null,
    };

    public static bool IsG711(RtpMap map) =>
        map.EncodingName.Equals(EncodingPcmu, StringComparison.OrdinalIgnoreCase) ||
        map.EncodingName.Equals(EncodingPcma, StringComparison.OrdinalIgnoreCase);

    public static SdpDescription Parse(string text)
    {
        string? sessionName = null, sessionControl = null;
        var media = new List<SdpMedia>();
        // Builder state for the current m= section.
        string? mType = null, mProto = null, mControl = null;
        int mPort = 0;
        List<int> mPts = new();
        Dictionary<int, RtpMap> mMaps = new();

        void FlushMedia()
        {
            if (mType is null) return;
            media.Add(new SdpMedia(mType, mPort, mProto ?? "", mPts, mControl, mMaps));
            mType = null; mProto = null; mControl = null; mPort = 0;
            mPts = new(); mMaps = new();
        }

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length < 2 || line[1] != '=') continue;
            var value = line[2..].Trim();
            switch (line[0])
            {
                case 's' when mType is null:
                    sessionName = value;
                    break;
                case 'm':
                    FlushMedia();
                    var f = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (f.Length < 3) break;
                    mType = f[0];
                    mPort = int.TryParse(f[1].Split('/')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : 0;
                    mProto = f[2];
                    foreach (var pt in f.Skip(3))
                        if (int.TryParse(pt, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) mPts.Add(n);
                    break;
                case 'a':
                    var (name, attr) = SplitAttribute(value);
                    if (name.Equals("control", StringComparison.OrdinalIgnoreCase))
                    {
                        if (mType is null) sessionControl = attr; else mControl = attr;
                    }
                    else if (name.Equals("rtpmap", StringComparison.OrdinalIgnoreCase) && mType is not null
                             && TryParseRtpMap(attr, out var map))
                    {
                        mMaps[map.PayloadType] = map;
                    }
                    break;
            }
        }
        FlushMedia();
        return new SdpDescription(sessionName, sessionControl, media);
    }

    private static (string Name, string Value) SplitAttribute(string a)
    {
        int colon = a.IndexOf(':');
        return colon < 0 ? (a, "") : (a[..colon].Trim(), a[(colon + 1)..].Trim());
    }

    private static bool TryParseRtpMap(string value, out RtpMap map)
    {
        map = null!;
        var parts = value.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pt)) return false;
        var enc = parts[1].Split('/');
        if (enc.Length < 2 || !int.TryParse(enc[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var clock)) return false;
        int channels = enc.Length > 2 && int.TryParse(enc[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c : 1;
        map = new RtpMap(pt, enc[0].Trim(), clock, channels);
        return true;
    }
}
