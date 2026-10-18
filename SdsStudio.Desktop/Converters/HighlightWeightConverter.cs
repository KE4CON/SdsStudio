using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace SdsStudio.Desktop.Converters;

/// <summary>Bold text for highlighted site-analysis rows (control channel, active LCN, LCN found).</summary>
public static class HighlightWeightConverter
{
    public static readonly HighlightWeightConverterInstance Instance = new();
}

public class HighlightWeightConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? FontWeight.SemiBold : FontWeight.Normal;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
