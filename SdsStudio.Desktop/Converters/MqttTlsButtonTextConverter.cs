using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the MQTT "use TLS encryption" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class MqttTlsButtonTextConverter
{
    public static readonly MqttTlsButtonTextConverterInstance Instance = new();
}

public class MqttTlsButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Encrypted (TLS): ON" : "Encrypted (TLS): OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
