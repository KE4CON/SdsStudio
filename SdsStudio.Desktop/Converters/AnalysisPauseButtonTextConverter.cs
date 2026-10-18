using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated on/off label for the Live tab's site-analysis Pause toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class AnalysisPauseButtonTextConverter
{
    public static readonly AnalysisPauseButtonTextConverterInstance Instance = new();
}

public class AnalysisPauseButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Resume" : "Pause";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
