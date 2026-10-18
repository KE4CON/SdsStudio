using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Live tab's rig-link "Follow scanner" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class FollowScannerButtonTextConverter
{
    public static readonly FollowScannerButtonTextConverterInstance Instance = new();
}

public class FollowScannerButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Follow scanner: ON" : "Follow scanner: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
