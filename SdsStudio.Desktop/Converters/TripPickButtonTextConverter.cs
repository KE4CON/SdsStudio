using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the Trip panel's per-system Pick toggle (on = goes into the travel list).
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class TripPickButtonTextConverter
{
    public static readonly TripPickButtonTextConverterInstance Instance = new();
}

public class TripPickButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Picked" : "Pick";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
