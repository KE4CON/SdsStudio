using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the MQTT "create sensors automatically" (Home Assistant discovery) toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class MqttDiscoveryButtonTextConverter
{
    public static readonly MqttDiscoveryButtonTextConverterInstance Instance = new();
}

public class MqttDiscoveryButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Auto-create sensors: ON" : "Auto-create sensors: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
