using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Database tab's "include statewide systems" toggle (By state / county search).
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class IncludeStatewideButtonTextConverter
{
    public static readonly IncludeStatewideButtonTextConverterInstance Instance = new();
}

public class IncludeStatewideButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Statewide systems: included" : "Statewide systems: left out";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
