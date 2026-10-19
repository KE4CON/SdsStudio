using System.Buffers.Binary;

namespace SdsStudio.Services.Audio;

/// <summary>
/// Reads just a WAV file's header to learn its length — for recordings whose encoding SDS Studio
/// may not be able to play (the scanner's own card recordings: their sample format is not in the
/// File Specification). Works for any RIFF/WAVE format with a byte rate; never throws.
/// </summary>
public static class WavInfo
{
    /// <summary>The header never needs more than this to reach the data chunk in practice.</summary>
    public const int MaxHeaderBytes = 64 * 1024;

    public sealed record Header(short Format, int Channels, int SampleRate, int BitsPerSample, int ByteRate, long DataBytes)
    {
        public TimeSpan Duration => ByteRate > 0 ? TimeSpan.FromSeconds((double)DataBytes / ByteRate) : TimeSpan.Zero;
        public bool IsPcm16 => Format == 1 && BitsPerSample == 16;
    }

    /// <summary>The header, or null with <paramref name="problem"/> saying why.</summary>
    public static Header? TryRead(string path, out string? problem)
    {
        problem = null;
        try
        {
            using var fs = File.OpenRead(path);
            var length = fs.Length;
            var buf = new byte[(int)Math.Min(MaxHeaderBytes, length)];
            fs.ReadExactly(buf);
            var span = buf.AsSpan();
            if (span.Length < 12 || !span[..4].SequenceEqual("RIFF"u8) || !span[8..12].SequenceEqual("WAVE"u8))
            {
                problem = "not a RIFF/WAVE file";
                return null;
            }
            int pos = 12;
            short format = 0;
            int channels = 0, rate = 0, byteRate = 0, bits = 0;
            bool haveFmt = false;
            while (pos + 8 <= span.Length)
            {
                var id = span.Slice(pos, 4);
                long len = BinaryPrimitives.ReadUInt32LittleEndian(span[(pos + 4)..]);
                int body = pos + 8;
                if (id.SequenceEqual("fmt "u8) && body + 16 <= span.Length)
                {
                    format = BinaryPrimitives.ReadInt16LittleEndian(span[body..]);
                    channels = BinaryPrimitives.ReadInt16LittleEndian(span[(body + 2)..]);
                    rate = BinaryPrimitives.ReadInt32LittleEndian(span[(body + 4)..]);
                    byteRate = BinaryPrimitives.ReadInt32LittleEndian(span[(body + 8)..]);
                    bits = BinaryPrimitives.ReadInt16LittleEndian(span[(body + 14)..]);
                    haveFmt = true;
                }
                else if (id.SequenceEqual("data"u8))
                {
                    if (!haveFmt) { problem = "the data chunk comes before the format chunk"; return null; }
                    // Tolerate an unpatched (0 or too large) size: use what is really in the file.
                    var available = length - body;
                    var data = len == 0 || len > available ? Math.Max(0, available) : len;
                    return new Header(format, channels, rate, bits, byteRate, data);
                }
                pos = (int)Math.Min(int.MaxValue, body + len + (len & 1));
            }
            problem = haveFmt ? "no data chunk in the first 64 KB" : "no format chunk";
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
            problem = ex.Message;
            return null;
        }
    }
}
