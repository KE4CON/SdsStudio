using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the channel/talkgroup Avoid toggle in the channel editor.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class AvoidButtonTextConverter
{
    public static readonly AvoidButtonTextConverterInstance Instance = new();
}

public class AvoidButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Avoid: ON" : "Avoid: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
