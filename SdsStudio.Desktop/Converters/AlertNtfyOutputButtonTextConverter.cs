using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the rule editor's "send to phone (ntfy)" output toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class AlertNtfyOutputButtonTextConverter
{
    public static readonly AlertNtfyOutputButtonTextConverterInstance Instance = new();
}

public class AlertNtfyOutputButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Phone (ntfy): ON" : "Phone (ntfy): OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
