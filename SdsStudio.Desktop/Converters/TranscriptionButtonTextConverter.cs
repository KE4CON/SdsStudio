using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the Preferences tab's transcription toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class TranscriptionButtonTextConverter
{
    public static readonly TranscriptionButtonTextConverterInstance Instance = new();
}

public class TranscriptionButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Transcription: ON" : "Transcription: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
