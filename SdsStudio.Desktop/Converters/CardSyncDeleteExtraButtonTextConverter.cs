using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the "Copy to another card" window's "remove lists that aren't on the source" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class CardSyncDeleteExtraButtonTextConverter
{
    public static readonly CardSyncDeleteExtraButtonTextConverterInstance Instance = new();
}

public class CardSyncDeleteExtraButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Remove lists that aren't on the source: ON" : "Remove lists that aren't on the source: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
