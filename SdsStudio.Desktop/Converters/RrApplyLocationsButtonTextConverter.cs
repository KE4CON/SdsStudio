using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the RadioReference import's "copy locations" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RrApplyLocationsButtonTextConverter
{
    public static readonly RrApplyLocationsButtonTextConverterInstance Instance = new();
}

public class RrApplyLocationsButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Copy locations: ON" : "Copy locations: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
