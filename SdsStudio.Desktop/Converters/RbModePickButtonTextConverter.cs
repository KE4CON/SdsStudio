using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the RepeaterBook import's mode filter toggles: [IsSelected, Label] → "✓ DMR" / "DMR".
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RbModePickButtonTextConverter
{
    public static readonly RbModePickButtonTextConverterInstance Instance = new();
}

public class RbModePickButtonTextConverterInstance : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var label = values.Count > 1 ? values[1] as string ?? "" : "";
        return values.Count > 0 && values[0] is true ? "✓ " + label : label;
    }
}
