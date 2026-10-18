using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the Preferences tab's "download map tiles" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class OnlineTilesButtonTextConverter
{
    public static readonly OnlineTilesButtonTextConverterInstance Instance = new();
}

public class OnlineTilesButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Download map tiles: ON" : "Download map tiles: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
