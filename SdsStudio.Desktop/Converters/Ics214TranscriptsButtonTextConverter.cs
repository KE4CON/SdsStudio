using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the ICS 214 export's "include transcripts" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class Ics214TranscriptsButtonTextConverter
{
    public static readonly Ics214TranscriptsButtonTextConverterInstance Instance = new();
}

public class Ics214TranscriptsButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Include transcripts: ON" : "Include transcripts: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
