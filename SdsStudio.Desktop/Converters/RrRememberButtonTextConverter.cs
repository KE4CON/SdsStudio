using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the RadioReference import's "remember password and app key" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RrRememberButtonTextConverter
{
    public static readonly RrRememberButtonTextConverterInstance Instance = new();
}

public class RrRememberButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Remember on this computer: ON" : "Remember on this computer: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
