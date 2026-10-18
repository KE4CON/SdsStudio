namespace SdsStudio.Services.RadioReference;

/// <summary>How a RadioReference trunked-system record becomes scanner programming.</summary>
public enum RrSystemKind
{
    /// <summary>A trunked system the SDS100/SDS200 can follow: [Trunk] + [Site] + [T-Freq] + [T-Group] + [TGID].</summary>
    Trunked,
    /// <summary>
    /// RR lists it under trunked systems, but each "site" is one conventional repeater with no
    /// control channel (DMR/NXDN/P25 "Conventional Networked"). Imported as a conventional system,
    /// one channel per site.
    /// </summary>
    ConventionalNetworked,
    /// <summary>The scanner cannot follow this system type; nothing is imported.</summary>
    Unsupported,
}

/// <param name="UnidenSystemType">[Trunk] "System Type" value from the SDS File Specification v2.00 (empty unless Trunked).</param>
/// <param name="Note">Something the user should know (shown as a warning), or null.</param>
public sealed record RrSystemMapping(RrSystemKind Kind, string UnidenSystemType, string Description, string? Note = null);

/// <summary>
/// RadioReference system type/flavor ids → Uniden [Trunk] System Type.
///
/// RR ids are the rows returned by the live getTrsType / getTrsFlavor calls (id 0 = all rows),
/// as captured 2026-08-15 by dsd-neo (tests/fixtures/radioreference/trs_types.xml and
/// trs_flavors.xml; github.com/arancormonk/dsd-neo). Uniden values are from the [Trunk]
/// "System Type" list of the SDS Series File Specification v2.00: Motorola, Edacs, Scat
/// (reserved), Ltr, P25Standard ("P25 Phase I &amp; II"), P25OneFrequency, P25X2_TDMA, MotoTrbo,
/// DmrOneFrequency, Nxdn, NxdnOneFrequency.
///
/// | RR type (sType)   | RR flavor (sFlavor)                                   | Result                              |
/// |-------------------|-------------------------------------------------------|-------------------------------------|
/// | 1 Motorola        | 2 Type II, 4 SmartZone, 5 SmartZone Omnilink, 23 VOC, 24 Smartnet | Trunked "Motorola"        |
/// | 1 Motorola        | 1 Type I, 3 Type IIi Hybrid                           | Unsupported here (needs a fleet map) |
/// | 2 EDACS           | 6,7 Standard, 8,9 Networked, 10,11 Narrowband, 39,40 Extended Addressing | Trunked "Edacs"  |
/// | 2 EDACS           | 22 SCAT                                               | Unsupported ("Scat" is reserved)    |
/// | 3 LTR             | 12 Standard, 13 MultiNet, 14 Passport, 15 Std+Passport, 34 Net | Trunked "Ltr" (only Standard is plain LTR — others warned) |
/// | 8 Project 25      | 20 Phase I, 33 Phase II                               | Trunked "P25Standard"               |
/// | 8 Project 25      | 30 Motorola X2-TDMA                                   | Trunked "P25X2_TDMA"                |
/// | 8 Project 25      | 48 Conventional Networked                             | ConventionalNetworked               |
/// | 11 NXDN           | 29 NEXEDGE 9600, 42 NEXEDGE 4800, 36/44 Icom IDAS Type D/C, 47 Kenwood Type D | Trunked "Nxdn" |
/// | 11 NXDN           | 45 Conventional Networked                             | ConventionalNetworked               |
/// | 12 DMR            | 31 Cap+ Single Site, 37 Cap+ Multi Site, 32 Connect Plus, 38 Tier 3 Standard, 49 Tier 3 Non-Standard | Trunked "MotoTrbo" |
/// | 12 DMR            | 41 Hytera XPT, 46 Tier 3 Capacity Max                 | Trunked "MotoTrbo" with a warning (unverified) |
/// | 12 DMR            | 43 Conventional Networked                             | ConventionalNetworked               |
/// | 4 MPT-1327, 5 TETRA, 6 Midland CMS, 7 OpenSky, 9 iDEN, 10 SmarTrunk, 90/91 Other | any          | Unsupported                         |
///
/// UNVERIFIED (marked in code and the report): whether the SDS firmware follows Hytera XPT,
/// Capacity Max, NXDN Type D (Kenwood/IDAS), and LTR MultiNet/Passport under these types.
/// </summary>
public static class RrSystemTypes
{
    // RR sType ids (getTrsType).
    public const int Motorola = 1, Edacs = 2, Ltr = 3, Mpt1327 = 4, Tetra = 5, MidlandCms = 6, OpenSky = 7,
        Project25 = 8, Iden = 9, SmarTrunk = 10, Nxdn = 11, Dmr = 12;

    // RR sFlavor ids (getTrsFlavor) that change the mapping.
    public const int MotoTypeI = 1, MotoTypeIIiHybrid = 3;
    public const int EdacsNarrowband = 10, EdacsNarrowbandNetworked = 11, EdacsScat = 22, EdacsEa = 39, EdacsEaEsk = 40;
    public const int LtrStandard = 12;
    public const int P25X2Tdma = 30, P25ConvNetworked = 48;
    public const int NxdnIdasD = 36, NxdnIdasC = 44, NxdnConvNetworked = 45, NxdnKenwoodD = 47;
    public const int DmrHyteraXpt = 41, DmrConvNetworked = 43, DmrCapacityMax = 46;

    // Uniden [Trunk] System Type values (SDS File Specification v2.00).
    public const string UMotorola = "Motorola", UEdacs = "Edacs", ULtr = "Ltr", UP25 = "P25Standard",
        UP25X2 = "P25X2_TDMA", UMotoTrbo = "MotoTrbo", UNxdn = "Nxdn";

    public static RrSystemMapping Map(int type, int flavor) => type switch
    {
        Motorola when flavor is MotoTypeI or MotoTypeIIiHybrid => new(RrSystemKind.Unsupported, "", "Motorola Type I / IIi Hybrid",
            "Type I and Hybrid systems need a fleet map that RadioReference does not supply in Uniden form; program this system by hand."),
        Motorola => new(RrSystemKind.Trunked, UMotorola, "Motorola Type II"),
        Edacs when flavor == EdacsScat => new(RrSystemKind.Unsupported, "", "EDACS SCAT",
            "EDACS SCAT is listed as a reserved system type in Uniden's file specification."),
        Edacs => new(RrSystemKind.Trunked, UEdacs, flavor is EdacsEa or EdacsEaEsk ? "EDACS Extended Addressing" : "EDACS"),
        Ltr => new(RrSystemKind.Trunked, ULtr, "LTR", flavor == LtrStandard ? null :
            "LTR MultiNet/Passport/Net is imported as plain LTR; the scanner may not follow it. (Unverified.)"),
        Project25 when flavor == P25ConvNetworked => new(RrSystemKind.ConventionalNetworked, "", "P25 Conventional Networked"),
        Project25 when flavor == P25X2Tdma => new(RrSystemKind.Trunked, UP25X2, "Motorola X2-TDMA"),
        Project25 => new(RrSystemKind.Trunked, UP25, "Project 25"),
        Nxdn when flavor == NxdnConvNetworked => new(RrSystemKind.ConventionalNetworked, "", "NXDN Conventional Networked"),
        Nxdn => new(RrSystemKind.Trunked, UNxdn, "NXDN", flavor is NxdnIdasD or NxdnKenwoodD
            ? "NXDN Type D trunking: support on the SDS100/SDS200 is unverified." : null),
        Dmr when flavor == DmrConvNetworked => new(RrSystemKind.ConventionalNetworked, "", "DMR Conventional Networked"),
        Dmr => new(RrSystemKind.Trunked, UMotoTrbo, "DMR", flavor is DmrHyteraXpt or DmrCapacityMax
            ? "Hytera XPT / Capacity Max: whether the SDS100/SDS200 follows this system is unverified." : null),
        Mpt1327 => Unsupported("MPT-1327"),
        Tetra => Unsupported("TETRA"),
        MidlandCms => Unsupported("Midland CMS"),
        OpenSky => Unsupported("OpenSky"),
        Iden => Unsupported("iDEN"),
        SmarTrunk => Unsupported("SmarTrunk"),
        _ => Unsupported($"RadioReference system type {type}"),
    };

    private static RrSystemMapping Unsupported(string what) =>
        new(RrSystemKind.Unsupported, "", what, $"{what} systems cannot be followed by the SDS100/SDS200.");
}
