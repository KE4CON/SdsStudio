using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Home Assistant (MQTT) Enabled toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class MqttEnabledButtonTextConverter
{
    public static readonly MqttEnabledButtonTextConverterInstance Instance = new();
}

public class MqttEnabledButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Home Assistant: ON" : "Home Assistant: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
