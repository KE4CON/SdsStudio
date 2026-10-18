using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Live tab's network-audio Listen toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class ListenButtonTextConverter
{
    public static readonly ListenButtonTextConverterInstance Instance = new();
}

public class ListenButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Listening: ON" : "Listen: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
