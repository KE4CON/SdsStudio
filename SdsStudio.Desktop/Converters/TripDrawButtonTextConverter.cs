using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the Trip panel's "Click map to add stops" toggle (on = each map click adds the next stop).
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class TripDrawButtonTextConverter
{
    public static readonly TripDrawButtonTextConverterInstance Instance = new();
}

public class TripDrawButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Click the map… (Done)" : "Click map to add stops";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
