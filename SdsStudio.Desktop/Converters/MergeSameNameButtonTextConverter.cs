using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Database tab's "merge into a system with the same name" copy option.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class MergeSameNameButtonTextConverter
{
    public static readonly MergeSameNameButtonTextConverterInstance Instance = new();
}

public class MergeSameNameButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Merge same-name systems: ON" : "Merge same-name systems: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
