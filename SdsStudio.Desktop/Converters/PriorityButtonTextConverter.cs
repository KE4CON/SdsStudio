using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the channel/talkgroup Priority toggle in the channel editor.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class PriorityButtonTextConverter
{
    public static readonly PriorityButtonTextConverterInstance Instance = new();
}

public class PriorityButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Priority: ON" : "Priority: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
