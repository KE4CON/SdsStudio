using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for a toggle cell in a Scanner Settings table (custom search Bank/Atten./Avoid, tone-out, discovery).
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class SettingCellToggleTextConverter
{
    public static readonly SettingCellToggleTextConverterInstance Instance = new();
}

public class SettingCellToggleTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "On" : "Off";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
