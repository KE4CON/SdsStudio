using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace SdsStudio.Desktop.Converters;

/// <summary>Background of the Live tab's connection badge: green while the scanner answers, gray otherwise.</summary>
public static class OnlineBrushConverter
{
    public static readonly OnlineBrushConverterInstance Instance = new();
}

public class OnlineBrushConverterInstance : IValueConverter
{
    private static readonly IBrush Online = new SolidColorBrush(Color.FromRgb(0x2E, 0x8B, 0x57));
    private static readonly IBrush Offline = new SolidColorBrush(Color.FromRgb(0x7A, 0x86, 0x96));

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Online : Offline;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
