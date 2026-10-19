using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the RepeaterBook import's "on-air repeaters only" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RbOnAirOnlyButtonTextConverter
{
    public static readonly RbOnAirOnlyButtonTextConverterInstance Instance = new();
}

public class RbOnAirOnlyButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "On-air repeaters only: ON" : "On-air repeaters only: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
