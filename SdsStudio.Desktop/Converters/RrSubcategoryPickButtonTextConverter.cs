using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the per-row pick toggle in the RadioReference conventional-categories list.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RrSubcategoryPickButtonTextConverter
{
    public static readonly RrSubcategoryPickButtonTextConverterInstance Instance = new();
}

public class RrSubcategoryPickButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "✓ Selected" : "Select";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
