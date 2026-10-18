using System.Globalization;

namespace SdsStudio.Services.RigLink;

/// <summary>A Hamlib "M" command's arguments.</summary>
public sealed record HamlibMode(string Mode, int PassbandHz);

/// <summary>
/// Maps the scanner's modulation keywords (GSI "Mod": Auto/AM/NFM/FM/WFM/FMB) to Hamlib mode tokens.
/// Hamlib's documented tokens include AM, FM and WFM but no narrow-FM token, so NFM and FM both map
/// to "FM" and the passband is left to the rig backend's default (0). "Auto" and digital/unknown
/// modes return null — the rig keeps its current mode.
/// </summary>
public static class HamlibModes
{
    /// <summary>Hamlib passband value: "0 for the radio backend default".</summary>
    public const int BackendDefaultPassband = 0;
    /// <summary>Hamlib passband value: "-1 for no change".</summary>
    public const int NoChangePassband = -1;

    public const string Am = "AM", Fm = "FM", Wfm = "WFM";

    /// <summary>Scanner modulation keywords (spec "PSI, GSI Attribute" sheet).</summary>
    public const string ScannerAuto = "Auto", ScannerAm = "AM", ScannerNfm = "NFM", ScannerFm = "FM", ScannerWfm = "WFM", ScannerFmb = "FMB";

    public static HamlibMode? FromScannerModulation(string? modulation) => modulation?.Trim().ToUpperInvariant() switch
    {
        "AM" => new HamlibMode(Am, BackendDefaultPassband),
        "NFM" => new HamlibMode(Fm, BackendDefaultPassband),
        "FM" => new HamlibMode(Fm, BackendDefaultPassband),
        "WFM" => new HamlibMode(Wfm, BackendDefaultPassband),
        "FMB" => new HamlibMode(Wfm, BackendDefaultPassband),   // FM broadcast
        _ => null,
    };

    /// <summary>
    /// Parses the scanner's frequency text ("xxxx.xxxxMHz" per the spec, e.g. " 154.4150MHz", or a bare
    /// MHz number like the AST "851.0125") into Hz. Null if it is not a frequency.
    /// </summary>
    public static long? ParseScannerFrequencyHz(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        const string mhz = "MHz";
        if (t.EndsWith(mhz, StringComparison.OrdinalIgnoreCase)) t = t[..^mhz.Length].Trim();
        if (!decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) || value <= 0) return null;
        return (long)Math.Round(value * 1_000_000m);
    }
}
