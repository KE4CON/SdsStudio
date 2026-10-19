using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the RepeaterBook import's "use the access tone when no output tone is listed" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class RbAccessToneButtonTextConverter
{
    public static readonly RbAccessToneButtonTextConverterInstance Instance = new();
}

public class RbAccessToneButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Use the access tone if no output tone: ON" : "Use the access tone if no output tone: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
