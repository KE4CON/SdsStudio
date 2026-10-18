using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the rule editor's "send to Home Assistant (MQTT)" output toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class AlertMqttOutputButtonTextConverter
{
    public static readonly AlertMqttOutputButtonTextConverterInstance Instance = new();
}

public class AlertMqttOutputButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Home Assistant (MQTT): ON" : "Home Assistant (MQTT): OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
