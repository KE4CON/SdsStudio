namespace SdsStudio.Services.Audio;

/// <summary>Small DSP helpers (pure managed).</summary>
public static class AudioDsp
{
    /// <summary>
    /// Linear-interpolation resample of 16-bit mono PCM to float samples in [-1, 1].
    /// Good enough for speech recognition (Whisper wants 16 kHz float; the scanner sends 8 kHz).
    /// </summary>
    public static float[] ResampleToFloat(ReadOnlySpan<short> input, int fromRate, int toRate)
    {
        if (fromRate <= 0 || toRate <= 0) throw new ArgumentOutOfRangeException(nameof(fromRate));
        if (input.IsEmpty) return Array.Empty<float>();
        const float Scale = 1f / 32768f;
        int outLength = (int)((long)input.Length * toRate / fromRate);
        var output = new float[outLength];
        double step = (double)fromRate / toRate;
        for (int i = 0; i < outLength; i++)
        {
            double src = i * step;
            int i0 = (int)src;
            int i1 = Math.Min(i0 + 1, input.Length - 1);
            double frac = src - i0;
            output[i] = (float)((input[i0] * (1 - frac) + input[i1] * frac) * Scale);
        }
        return output;
    }

    /// <summary>Applies a gain (1.0 = unchanged) with clipping; returns a new array.</summary>
    public static short[] ApplyGain(ReadOnlySpan<short> input, double gain)
    {
        var output = new short[input.Length];
        for (int i = 0; i < input.Length; i++)
            output[i] = (short)Math.Clamp(Math.Round(input[i] * gain), short.MinValue, short.MaxValue);
        return output;
    }
}
