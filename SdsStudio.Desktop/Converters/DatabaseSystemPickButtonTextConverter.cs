using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Database tab's per-system "pick the whole system" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class DatabaseSystemPickButtonTextConverter
{
    public static readonly DatabaseSystemPickButtonTextConverterInstance Instance = new();
}

public class DatabaseSystemPickButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Whole system ✓" : "Whole system";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
