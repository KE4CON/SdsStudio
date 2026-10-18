namespace SdsStudio.Protocol.Audio;

/// <summary>
/// ITU-T G.711 μ-law and A-law codecs (16-bit linear PCM ⇄ 8-bit companded).
/// The SDS200 streams G.711 μ-law (Uniden "RTSP.pdf": "Media Format G.711 u-law"); A-law is
/// included because it is the other static G.711 payload type (RTP PT 8) and costs nothing.
/// The decode tables are built once from the reference algorithm in ITU-T G.711 / the public-domain
/// Sun Microsystems g711.c, so every value matches the standard tables exactly.
/// </summary>
public static class G711
{
    /// <summary>Static RTP payload type for PCMU (RFC 3551 table 4).</summary>
    public const int PayloadTypePcmu = 0;
    /// <summary>Static RTP payload type for PCMA (RFC 3551 table 4).</summary>
    public const int PayloadTypePcma = 8;
    /// <summary>G.711 is always 8000 samples per second.</summary>
    public const int SampleRate = 8000;
    /// <summary>The μ-law code for digital silence (0x7F and 0xFF both decode to 0).</summary>
    public const byte MuLawSilence = 0xFF;
    /// <summary>The A-law code for the smallest positive value (+8), used as A-law "silence".</summary>
    public const byte ALawSilence = 0xD5;

    private const int MuLawBias = 0x84;
    private const int MuLawClip = 32635;
    private const int SignBit = 0x80;
    private const int QuantMask = 0x0F;
    private const int SegShift = 4;
    private const int SegMask = 0x70;

    private static readonly short[] MuLawTable = BuildTable(DecodeMuLawReference);
    private static readonly short[] ALawTable = BuildTable(DecodeALawReference);

    public static short MuLawToLinear(byte code) => MuLawTable[code];
    public static short ALawToLinear(byte code) => ALawTable[code];

    public static void DecodeMuLaw(ReadOnlySpan<byte> source, Span<short> destination)
    {
        if (destination.Length < source.Length) throw new ArgumentException("Destination too small.", nameof(destination));
        for (int i = 0; i < source.Length; i++) destination[i] = MuLawTable[source[i]];
    }

    public static void DecodeALaw(ReadOnlySpan<byte> source, Span<short> destination)
    {
        if (destination.Length < source.Length) throw new ArgumentException("Destination too small.", nameof(destination));
        for (int i = 0; i < source.Length; i++) destination[i] = ALawTable[source[i]];
    }

    public static short[] DecodeMuLaw(ReadOnlySpan<byte> source)
    {
        var pcm = new short[source.Length];
        DecodeMuLaw(source, pcm);
        return pcm;
    }

    public static short[] DecodeALaw(ReadOnlySpan<byte> source)
    {
        var pcm = new short[source.Length];
        DecodeALaw(source, pcm);
        return pcm;
    }

    /// <summary>Encodes one linear sample to μ-law (reference algorithm; used by test fixtures).</summary>
    public static byte LinearToMuLaw(short sample)
    {
        int pcm = sample;
        int mask;
        if (pcm < 0) { pcm = -pcm; mask = 0x7F; }
        else mask = 0xFF;
        if (pcm > MuLawClip) pcm = MuLawClip;
        pcm += MuLawBias;
        int seg = Segment(pcm >> 8); // seg_end[i] = (0x100 << i) - 1
        int uval = (seg << 4) | ((pcm >> (seg + 3)) & QuantMask);
        return (byte)(uval ^ mask);
    }

    /// <summary>Encodes one linear sample to A-law (reference algorithm; used by test fixtures).</summary>
    public static byte LinearToALaw(short sample)
    {
        int pcm = sample >> 3; // A-law works on 13-bit magnitude
        int mask;
        if (pcm >= 0) mask = 0xD5;
        else { mask = 0x55; pcm = -pcm - 1; }
        int seg = Segment(pcm >> 5); // seg_aend[i] = (0x20 << i) - 1
        if (seg >= 8) return (byte)(0x7F ^ mask);
        int aval = seg << SegShift;
        aval |= seg < 2 ? (pcm >> 1) & QuantMask : (pcm >> seg) & QuantMask;
        return (byte)(aval ^ mask);
    }

    // Segment number for the companding curves: number of significant bits beyond the first segment.
    private static int Segment(int value)
    {
        int seg = 0;
        while (value > 0 && seg < 8) { value >>= 1; seg++; }
        return seg;
    }

    private static short DecodeMuLawReference(byte code)
    {
        int u = ~code & 0xFF;
        int t = ((u & QuantMask) << 3) + MuLawBias;
        t <<= (u & SegMask) >> SegShift;
        return (short)((u & SignBit) != 0 ? MuLawBias - t : t - MuLawBias);
    }

    private static short DecodeALawReference(byte code)
    {
        int a = code ^ 0x55;
        int t = (a & QuantMask) << 4;
        int seg = (a & SegMask) >> SegShift;
        switch (seg)
        {
            case 0: t += 8; break;
            case 1: t += 0x108; break;
            default: t += 0x108; t <<= seg - 1; break;
        }
        return (short)((a & SignBit) != 0 ? t : -t);
    }

    private static short[] BuildTable(Func<byte, short> decode)
    {
        var table = new short[256];
        for (int i = 0; i < 256; i++) table[i] = decode((byte)i);
        return table;
    }
}
