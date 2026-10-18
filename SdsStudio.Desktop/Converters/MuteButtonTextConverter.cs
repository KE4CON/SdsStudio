using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Live tab's network-audio Mute toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class MuteButtonTextConverter
{
    public static readonly MuteButtonTextConverterInstance Instance = new();
}

public class MuteButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Mute: ON" : "Mute: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
