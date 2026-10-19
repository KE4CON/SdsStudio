using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the RepeaterBook import's "set department locations" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RbApplyLocationsButtonTextConverter
{
    public static readonly RbApplyLocationsButtonTextConverterInstance Instance = new();
}

public class RbApplyLocationsButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Set department locations: ON" : "Set department locations: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
