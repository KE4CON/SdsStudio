using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the "Copy to another card" window's fire tone-outs toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class CardSyncToneOutsButtonTextConverter
{
    public static readonly CardSyncToneOutsButtonTextConverterInstance Instance = new();
}

public class CardSyncToneOutsButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Also copy fire tone-outs: ON" : "Also copy fire tone-outs: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
