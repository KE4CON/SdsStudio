using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the map view's "Set location here" toggle (armed = waiting for a map click).
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class SetLocationButtonTextConverter
{
    public static readonly SetLocationButtonTextConverterInstance Instance = new();
}

public class SetLocationButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Click the map… (Cancel)" : "Set location here";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
