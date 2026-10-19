using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the "Copy to another card" window's custom-searches toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class CardSyncSearchesButtonTextConverter
{
    public static readonly CardSyncSearchesButtonTextConverterInstance Instance = new();
}

public class CardSyncSearchesButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Also copy custom searches: ON" : "Also copy custom searches: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
