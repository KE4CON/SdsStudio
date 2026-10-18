using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for a toggle in a Scanner Settings form (General, Close Call bands, service types...).
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class SettingFieldToggleTextConverter
{
    public static readonly SettingFieldToggleTextConverterInstance Instance = new();
}

public class SettingFieldToggleTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "On" : "Off";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
