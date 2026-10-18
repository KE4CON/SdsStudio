using System.Globalization;

namespace SdsStudio.Protocol;

/// <summary>[WF_MODE] of the GST reply.</summary>
public enum WaterfallScannerMode
{
    /// <summary>0: "Normal Mode" — scan, search, etc. (not a waterfall mode).</summary>
    Normal = 0,
    /// <summary>1: Waterfall.</summary>
    Waterfall = 1,
    /// <summary>2: Menu / Direct Entry.</summary>
    MenuOrDirectEntry = 2,
    /// <summary>Value not listed in the spec.</summary>
    Unknown = -1,
}

/// <summary>[FFT_SIZE] of the GST reply: "FFT Area Size (0 :25%, 1:50%, 2:75%, 3:100%)".</summary>
public enum FftAreaSize
{
    Percent25 = 0,
    Percent50 = 1,
    Percent75 = 2,
    Percent100 = 3,
    Unknown = -1,
}

/// <summary>[FFT_TYPE] of PWF / GWF. The spec lists a single type.</summary>
public enum FftType
{
    /// <summary>1: "Dispalyed FFT (240)".</summary>
    DisplayedFft = 1,
}

/// <summary>One display line of a GST reply ([Lx_CHAR],[Lx_MODE]).</summary>
public sealed record DisplayLine(string Text, string Mode);

/// <summary>
/// Parsed GST reply ("Get scanner status (for WF)"):
/// <c>GST,[DSP_FORM],[L1_CHAR],[L1_MODE],…,[L20_CHAR],[L20_MODE],[MUTE],[RSV],[RSV],
/// [WF_MODE],[FREQ],[MOD],[MF_POS],[CF],[LOWER],[UPPER],[RSV],[FFT_SIZE]</c>.
/// </summary>
/// <remarks>
/// The spec does not give units or formats for FREQ, CF, LOWER, UPPER or MF_POS, nor the values
/// of MUTE and Lx_MODE, so those are kept as the raw strings the scanner sends (unverified on
/// hardware). The display-line count is taken from the reply itself (fields between DSP_FORM and
/// the 12 fixed trailing fields) instead of assuming exactly 20 lines.
/// Per the spec, all-blank Lx_CHAR/Lx_MODE arrive as "" and a comma inside Lx_CHAR arrives as TAB;
/// <see cref="DisplayLine.Text"/> converts the TAB back to a comma.
/// </remarks>
public sealed record WaterfallStatus(
    string DisplayForm,
    IReadOnlyList<DisplayLine> Lines,
    string Mute,
    WaterfallScannerMode Mode,
    string MarkFrequency,
    string Modulation,
    string MarkerPosition,
    string CenterFrequency,
    string LowerFrequency,
    string UpperFrequency,
    FftAreaSize FftSize,
    string Raw)
{
    /// <summary>Fields after the display lines: MUTE,RSV,RSV,WF_MODE,FREQ,MOD,MF_POS,CF,LOWER,UPPER,RSV,FFT_SIZE.</summary>
    public const int TrailingFieldCount = 12;
    /// <summary>Display lines the spec lists (L1..L20).</summary>
    public const int SpecDisplayLineCount = 20;

    public bool IsWaterfallMode => Mode == WaterfallScannerMode.Waterfall;

    public static WaterfallStatus Parse(ScannerResponse r)
    {
        if (r.Command != ScannerCommands.GetWaterfallStatus)
            throw new FormatException($"Not a GST reply: {r.Raw}");
        var f = r.Fields;
        var lineFieldCount = f.Count - 1 - TrailingFieldCount;
        if (lineFieldCount < 0 || lineFieldCount % 2 != 0)
            throw new FormatException($"GST reply has {f.Count} fields; expected DSP_FORM, pairs of line fields and {TrailingFieldCount} trailing fields: {r.Raw}");

        var lines = new List<DisplayLine>(lineFieldCount / 2);
        for (int i = 1; i < 1 + lineFieldCount; i += 2)
            lines.Add(new DisplayLine(f[i].Replace('\t', ','), f[i + 1]));

        int t = 1 + lineFieldCount;
        return new WaterfallStatus(
            DisplayForm: f[0],
            Lines: lines,
            Mute: f[t],
            Mode: f[t + 3] switch { "0" => WaterfallScannerMode.Normal, "1" => WaterfallScannerMode.Waterfall, "2" => WaterfallScannerMode.MenuOrDirectEntry, _ => WaterfallScannerMode.Unknown },
            MarkFrequency: f[t + 4],
            Modulation: f[t + 5],
            MarkerPosition: f[t + 6],
            CenterFrequency: f[t + 7],
            LowerFrequency: f[t + 8],
            UpperFrequency: f[t + 9],
            FftSize: f[t + 11] switch { "0" => FftAreaSize.Percent25, "1" => FftAreaSize.Percent50, "2" => FftAreaSize.Percent75, "3" => FftAreaSize.Percent100, _ => FftAreaSize.Unknown },
            Raw: r.Raw);
    }
}

/// <summary>
/// One FFT line from GWF (reply) or PWF (push): <c>PWF,[DATA1],[DATA2],…,[DATA_n],[\r]</c>.
/// Note the trailing comma before CR in the spec; it is dropped here.
/// </summary>
/// <remarks>
/// The spec gives no value range, scale (dB? 0-255?) or number format for DATAx. Values are parsed
/// as integers (unverified on hardware); a non-integer value makes the line invalid.
/// GWF always carries <see cref="DisplayedFftPoints"/> values; PWF carries "n" (240 for the
/// displayed FFT type), so the count is not enforced.
/// </remarks>
public sealed record WaterfallFft(IReadOnlyList<int> Values, string Raw)
{
    /// <summary>"Dispalyed FFT (240)".</summary>
    public const int DisplayedFftPoints = 240;

    public static WaterfallFft Parse(ScannerResponse r)
    {
        var fields = r.Fields;
        int count = fields.Count;
        if (count > 0 && fields[count - 1].Length == 0) count--;   // trailing comma
        var values = new int[count];
        for (int i = 0; i < count; i++)
        {
            if (!int.TryParse(fields[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i]))
                throw new FormatException($"{r.Command} FFT value #{i + 1} '{fields[i]}' is not an integer: {Truncate(r.Raw)}");
        }
        return new WaterfallFft(values, r.Raw);
    }

    /// <summary>True when this is a data line rather than an OK/NG/ERR acknowledgement.</summary>
    public static bool IsData(ScannerResponse r) =>
        !r.IsError && !r.IsOk && r.Xml is null && r.Fields.Count > 0 && r.Fields[0].Length > 0;

    private static string Truncate(string s) => s.Length <= 80 ? s : s[..80] + "…";
}
