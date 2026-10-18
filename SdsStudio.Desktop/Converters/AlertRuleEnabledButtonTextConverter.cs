using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the On/Off toggle on each row of the alert rules list.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class AlertRuleEnabledButtonTextConverter
{
    public static readonly AlertRuleEnabledButtonTextConverterInstance Instance = new();
}

public class AlertRuleEnabledButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "On" : "Off";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
