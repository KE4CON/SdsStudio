using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the RepeaterBook import's band filter toggles: [IsSelected, Label] → "✓ 2 m" / "2 m".
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RbBandPickButtonTextConverter
{
    public static readonly RbBandPickButtonTextConverterInstance Instance = new();
}

public class RbBandPickButtonTextConverterInstance : IMultiValueConverter
{
    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        var label = values.Count > 1 ? values[1] as string ?? "" : "";
        return values.Count > 0 && values[0] is true ? "✓ " + label : label;
    }
}
