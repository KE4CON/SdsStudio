using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the CHIRP import's "use the transmit tone for receive" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class ChirpToneAsSquelchButtonTextConverter
{
    public static readonly ChirpToneAsSquelchButtonTextConverterInstance Instance = new();
}

public class ChirpToneAsSquelchButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Use transmit tone to receive: ON" : "Use transmit tone to receive: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
