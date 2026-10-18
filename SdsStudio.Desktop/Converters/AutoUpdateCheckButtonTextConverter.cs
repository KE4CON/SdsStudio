using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the Preferences tab's automatic update-check toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class AutoUpdateCheckButtonTextConverter
{
    public static readonly AutoUpdateCheckButtonTextConverterInstance Instance = new();
}

public class AutoUpdateCheckButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Check automatically: ON" : "Check automatically: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
