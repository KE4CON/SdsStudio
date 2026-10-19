using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the "Copy to another card" window's Close Call toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class CardSyncCloseCallButtonTextConverter
{
    public static readonly CardSyncCloseCallButtonTextConverterInstance Instance = new();
}

public class CardSyncCloseCallButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Also copy Close Call settings: ON" : "Also copy Close Call settings: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
