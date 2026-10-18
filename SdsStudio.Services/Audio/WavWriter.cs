using System.Buffers.Binary;
using System.Text;

namespace SdsStudio.Services.Audio;

/// <summary>
/// Streams 16-bit mono PCM to a WAV (RIFF) file in pure managed code — works on every platform with
/// no audio library. Writes a placeholder header, appends samples as they arrive, and patches the
/// RIFF/data sizes on <see cref="Close"/>. (Same design as IcomRigControl's WavWriter.)
/// </summary>
public sealed class WavWriter : IDisposable
{
    public const int HeaderLength = 44;
    public const short BitsPerSample = 16;
    public const short Channels = 1;
    private const short PcmFormatTag = 1;
    private const int FmtChunkLength = 16;

    private readonly FileStream _fs;
    private long _dataBytes;
    private bool _closed;

    public WavWriter(string path, int sampleRateHz)
    {
        if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRateHz));
        Path = path;
        SampleRate = sampleRateHz;
        _fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        WriteHeader(0); // placeholder; patched on Close
    }

    public string Path { get; }
    public int SampleRate { get; }
    public long SamplesWritten => _dataBytes / 2;
    public TimeSpan Duration => TimeSpan.FromSeconds((double)SamplesWritten / SampleRate);
    /// <summary>Total file size in bytes (header + data).</summary>
    public long FileLength => HeaderLength + _dataBytes;

    public void Write(ReadOnlySpan<short> samples)
    {
        if (_closed || samples.IsEmpty) return;
        var bytes = PcmBytes.FromSamples(samples);
        _fs.Write(bytes, 0, bytes.Length);
        _dataBytes += bytes.Length;
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        _fs.Seek(0, SeekOrigin.Begin);
        WriteHeader(_dataBytes);
        _fs.Flush();
        _fs.Dispose();
    }

    public void Dispose() => Close();

    private void WriteHeader(long dataBytes)
    {
        int data = (int)Math.Min(dataBytes, int.MaxValue - 36);
        Span<byte> h = stackalloc byte[HeaderLength];
        Encoding.ASCII.GetBytes("RIFF", h);
        BinaryPrimitives.WriteInt32LittleEndian(h[4..], 36 + data);
        Encoding.ASCII.GetBytes("WAVE", h[8..]);
        Encoding.ASCII.GetBytes("fmt ", h[12..]);
        BinaryPrimitives.WriteInt32LittleEndian(h[16..], FmtChunkLength);
        BinaryPrimitives.WriteInt16LittleEndian(h[20..], PcmFormatTag);
        BinaryPrimitives.WriteInt16LittleEndian(h[22..], Channels);
        BinaryPrimitives.WriteInt32LittleEndian(h[24..], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(h[28..], SampleRate * Channels * BitsPerSample / 8);
        BinaryPrimitives.WriteInt16LittleEndian(h[32..], (short)(Channels * BitsPerSample / 8));
        BinaryPrimitives.WriteInt16LittleEndian(h[34..], BitsPerSample);
        Encoding.ASCII.GetBytes("data", h[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(h[40..], data);
        _fs.Write(h);
    }

    /// <summary>One-shot: write a whole buffer to a WAV file.</summary>
    public static void WriteFile(string path, ReadOnlySpan<short> samples, int sampleRateHz)
    {
        using var writer = new WavWriter(path, sampleRateHz);
        writer.Write(samples);
    }
}

/// <summary>A decoded 16-bit PCM WAV file.</summary>
public sealed record WavData(int SampleRate, int Channels, int BitsPerSample, short[] Samples)
{
    public TimeSpan Duration => TimeSpan.FromSeconds((double)Samples.Length / Channels / SampleRate);
}

/// <summary>Reads 16-bit PCM WAV files (chunk-walking, so extra chunks such as LIST are skipped).</summary>
public static class WavReader
{
    public static WavData Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var span = bytes.AsSpan();
        if (span.Length < 12 || !span[..4].SequenceEqual("RIFF"u8) || !span[8..12].SequenceEqual("WAVE"u8))
            throw new InvalidDataException($"{path} is not a RIFF/WAVE file.");
        int pos = 12, rate = 0, channels = 0, bits = 0;
        short format = 0;
        while (pos + 8 <= span.Length)
        {
            var id = span.Slice(pos, 4);
            int len = BinaryPrimitives.ReadInt32LittleEndian(span[(pos + 4)..]);
            int body = pos + 8;
            if (len < 0 || body + len > span.Length) len = span.Length - body; // tolerate an unpatched header
            if (id.SequenceEqual("fmt "u8))
            {
                format = BinaryPrimitives.ReadInt16LittleEndian(span[body..]);
                channels = BinaryPrimitives.ReadInt16LittleEndian(span[(body + 2)..]);
                rate = BinaryPrimitives.ReadInt32LittleEndian(span[(body + 4)..]);
                bits = BinaryPrimitives.ReadInt16LittleEndian(span[(body + 14)..]);
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (format != 1 || bits != 16) throw new InvalidDataException($"{path}: only 16-bit PCM is supported.");
                var samples = new short[len / 2];
                for (int i = 0; i < samples.Length; i++) samples[i] = BinaryPrimitives.ReadInt16LittleEndian(span[(body + 2 * i)..]);
                return new WavData(rate, channels, bits, samples);
            }
            pos = body + len + (len & 1); // chunks are word-aligned
        }
        throw new InvalidDataException($"{path} has no data chunk.");
    }
}
