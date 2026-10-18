using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Live tab's rig-link Enable toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RigLinkButtonTextConverter
{
    public static readonly RigLinkButtonTextConverterInstance Instance = new();
}

public class RigLinkButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Rig link: ON" : "Rig link: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
