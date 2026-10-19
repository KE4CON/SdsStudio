using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the RepeaterBook import's per-repeater pick toggle in the results list.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RbRepeaterPickButtonTextConverter
{
    public static readonly RbRepeaterPickButtonTextConverterInstance Instance = new();
}

public class RbRepeaterPickButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "✓ Selected" : "Select";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
