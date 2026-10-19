using System.Globalization;
using Avalonia.Data.Converters;

namespace SdsStudio.Desktop.Converters;

/// <summary>Dedicated label for the database-changes window's "only sites near mine" toggle.
/// House rule: every ToggleButton gets its own text converter (never reuse another feature's).</summary>
public static class DbChangesNearbySitesButtonTextConverter
{
    public static readonly DbChangesNearbySitesButtonTextConverterInstance Instance = new();
}

public class DbChangesNearbySitesButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "New sites: only near mine" : "New sites: all in the system";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
