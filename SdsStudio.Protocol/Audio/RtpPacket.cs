using System.Buffers.Binary;

namespace SdsStudio.Protocol.Audio;

/// <summary>
/// One RTP packet (RFC 3550 §5.1). Parsing honors CSRCs, the header extension and padding so
/// <see cref="Payload"/> is exactly the media bytes.
/// </summary>
public sealed record RtpPacket(
    bool Marker, int PayloadType, ushort SequenceNumber, uint Timestamp, uint Ssrc, ReadOnlyMemory<byte> Payload)
{
    public const int Version = 2;
    public const int FixedHeaderLength = 12;

    public static bool TryParse(ReadOnlySpan<byte> data, out RtpPacket? packet)
    {
        packet = null;
        if (data.Length < FixedHeaderLength) return false;
        byte b0 = data[0], b1 = data[1];
        if (b0 >> 6 != Version) return false;
        bool padding = (b0 & 0x20) != 0;
        bool extension = (b0 & 0x10) != 0;
        int csrcCount = b0 & 0x0F;
        int offset = FixedHeaderLength + csrcCount * 4;
        if (data.Length < offset) return false;
        if (extension)
        {
            if (data.Length < offset + 4) return false;
            int words = BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 2)..]);
            offset += 4 + words * 4;
            if (data.Length < offset) return false;
        }
        int end = data.Length;
        if (padding)
        {
            int pad = data[^1];
            if (pad == 0 || end - pad < offset) return false;
            end -= pad;
        }
        packet = new RtpPacket(
            Marker: (b1 & 0x80) != 0,
            PayloadType: b1 & 0x7F,
            SequenceNumber: BinaryPrimitives.ReadUInt16BigEndian(data[2..]),
            Timestamp: BinaryPrimitives.ReadUInt32BigEndian(data[4..]),
            Ssrc: BinaryPrimitives.ReadUInt32BigEndian(data[8..]),
            Payload: data[offset..end].ToArray());
        return true;
    }

    /// <summary>Serializes with a plain 12-byte header (no CSRC/extension/padding).</summary>
    public byte[] ToBytes()
    {
        var buffer = new byte[FixedHeaderLength + Payload.Length];
        buffer[0] = Version << 6;
        buffer[1] = (byte)((Marker ? 0x80 : 0) | (PayloadType & 0x7F));
        BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(2), SequenceNumber);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(4), Timestamp);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(8), Ssrc);
        Payload.Span.CopyTo(buffer.AsSpan(FixedHeaderLength));
        return buffer;
    }
}
