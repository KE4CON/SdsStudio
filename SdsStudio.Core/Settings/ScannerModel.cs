namespace SdsStudio.Core.Settings;

/// <summary>
/// The two scanners SDS Studio supports (CLAUDE.md scope lock). Anything else — including the
/// SDS150 and the BCDx36HP models that share the file format — reads as <see cref="Unknown"/>.
/// </summary>
public enum ScannerModel { Unknown, SDS100, SDS200 }

public static class ScannerModels
{
    /// <summary>File Spec, ProductName note: "UB383Z Model = "SDS100"".</summary>
    public const string Sds100Name = "SDS100";

    /// <summary>
    /// The spec only spells out the SDS100 value. "SDS200" is assumed by analogy — unverified on
    /// hardware (see the Phase 8 report / CLAUDE.md "Unverified on hardware").
    /// </summary>
    public const string Sds200Name = "SDS200";

    /// <summary>Maps a ProductName / scanner.inf model string to a supported model.</summary>
    public static ScannerModel Parse(string? productName) => productName?.Trim().ToUpperInvariant() switch
    {
        Sds100Name => ScannerModel.SDS100,
        Sds200Name => ScannerModel.SDS200,
        _ => ScannerModel.Unknown,
    };

    /// <summary>The spec's "Handy" (handheld) model. Battery settings only apply to it.</summary>
    public static bool IsHandheld(this ScannerModel model) => model == ScannerModel.SDS100;

    /// <summary>The spec's "Mobile" (base/mobile) model.</summary>
    public static bool IsMobile(this ScannerModel model) => model == ScannerModel.SDS200;
}
