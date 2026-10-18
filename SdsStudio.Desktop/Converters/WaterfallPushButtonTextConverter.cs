using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Live tab's waterfall Start/Stop toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class WaterfallPushButtonTextConverter
{
    public static readonly WaterfallPushButtonTextConverterInstance Instance = new();
}

public class WaterfallPushButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Stop waterfall" : "Start waterfall";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
