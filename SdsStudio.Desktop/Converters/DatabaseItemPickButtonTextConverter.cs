using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Database tab's per-department/site pick toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class DatabaseItemPickButtonTextConverter
{
    public static readonly DatabaseItemPickButtonTextConverterInstance Instance = new();
}

public class DatabaseItemPickButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Picked ✓" : "Pick";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
