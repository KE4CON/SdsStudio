using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the RadioReference import's "include encrypted" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RrIncludeEncryptedButtonTextConverter
{
    public static readonly RrIncludeEncryptedButtonTextConverterInstance Instance = new();
}

public class RrIncludeEncryptedButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Include encrypted: ON" : "Include encrypted: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
