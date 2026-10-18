using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Phone alerts (ntfy) Enabled toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class NtfyEnabledButtonTextConverter
{
    public static readonly NtfyEnabledButtonTextConverterInstance Instance = new();
}

public class NtfyEnabledButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Phone alerts: ON" : "Phone alerts: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
