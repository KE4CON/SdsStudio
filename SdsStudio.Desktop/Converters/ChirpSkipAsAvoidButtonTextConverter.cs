using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the CHIRP import's "skipped channels become Avoid" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class ChirpSkipAsAvoidButtonTextConverter
{
    public static readonly ChirpSkipAsAvoidButtonTextConverterInstance Instance = new();
}

public class ChirpSkipAsAvoidButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Skipped channels → Avoid: ON" : "Skipped channels → Avoid: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
