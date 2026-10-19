using SdsStudio.Core;
using SdsStudio.Core.Geo;
using SdsStudio.Core.Hpd;

namespace SdsStudio.Tests.Core;

/// <summary>
/// A SYNTHETIC card for trip-planner tests — invented states, systems and ZIP codes, no Uniden data.
///
/// The route runs due east along latitude 40° from 10001 (40, -90) to 20002 (40, -88): about 106
/// miles, at roughly 53 miles per degree of longitude. Westland (WL, StateId 1) holds ZIPs 10001 and
/// 10002 (-89.4); Eastland (EL, StateId 2) holds 20001 (-88.6) and 20002, so the state line by nearest
/// ZIP center is at -89.0 (about mile 53). Farland (FL, StateId 3) is far away (ZIP 30001 at 45, -80).
///
/// Along the route, in order (each item has Range 2, so it reaches a 10-mile corridor 12 miles out):
///   West Fire      C-Group  lon -89.8  (≈ mile 10.6)  first reached at mile 0       [West County, WL]
///   West North     Site     lon -89.4  (≈ mile 31.8)  first ≈ 20                    [West Trunk, WL]
///   Border Site    Site     lon -89.0  (≈ mile 53)    first ≈ 41                    [Two-State Net, multi-state WL+EL]
///   East Fire      C-Group  lon -88.4  (≈ mile 84.9)  first ≈ 73                    [East County, EL]
/// Never found with the ZIP table:
///   West Far Away  C-Group  41.0 N — 69 miles off the route                         [West County]
///   Far Site       Site on the route, but in Farland's file (Farland isn't on the route) [Far Trunk, FL]
///   Other Site     Site on the route, multi-state file, [AreaState] Farland only    [Other Multi]
/// Corridor-width probes (West County):
///   Edge Point     C-Group  40.18 N, -89.2, Range 0 — ≈ 12.4 miles north: found at 15, not at 10
///   West Strip     C-Group  Rectangles box 40.25–40.30 N — ≈ 17.3 miles north: found at 20, not at 10
/// West Trunk also has "West Talk", a T-Group with no location (0/0).
/// </summary>
internal sealed class TripFixture : IDisposable
{
    public const int Westland = 1, Eastland = 2, Farland = 3;
    public static readonly GeoPoint Start = new(40, -90), End = new(40, -88);

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "sds-trip-" + Guid.NewGuid().ToString("N"));
    public SdCard Card { get; }

    public TripFixture(bool withZipTable = true)
    {
        Card = SdCard.CreateEmpty(Root);
        Directory.CreateDirectory(Card.HpdbFolder);
        Write(Path.Combine(Card.HpdbFolder, "hpdb.cfg"),
            "TargetModel\tBCDx36HP",
            "FormatVersion\t1.00",
            "DateModified\t10/01/2026 12:34:56",
            "StateInfo\tStateId=0\tCountryId=0\t_MultipleStates\t",
            "StateInfo\tStateId=1\tCountryId=1\tWestland\tWL",
            "StateInfo\tStateId=2\tCountryId=1\tEastland\tEL",
            "StateInfo\tStateId=3\tCountryId=1\tFarland\tFL",
            "CountyInfo\tCountyId=101\tStateId=1\tWest County",
            "CountyInfo\tCountyId=201\tStateId=2\tEast County",
            "CountyInfo\tCountyId=301\tStateId=3\tFar County");
        Write(Path.Combine(Card.HpdbFolder, "s_000001.hpd"),
            "TargetModel\tBCDx36HP",
            "FormatVersion\t1.00",
            Conventional(101, 1, "West County"),
            "AreaState\tCountyId=101\tStateId=1",
            "AreaCounty\tCountyId=101\tCountyId=101",
            Group(1, 101, "West Fire", 40.0, -89.8, 2.0), Freq(1, 1, "Fire Dispatch", 154415000),
            Group(2, 101, "West Far Away", 41.0, -89.5, 2.0), Freq(2, 2, "Far Ops", 154430000),
            Group(3, 101, "Edge Point", 40.18, -89.2, 0.0), Freq(3, 3, "Edge Ops", 154445000),
            "C-Group\tCGroupId=4\tCountyId=101\tWest Strip\tOff\t0.000000\t0.000000\t0.0\tRectangles\tOff\tGlobal",
            "Rectangle\tCGroupId=4\t40.300000\t-89.750000\t40.250000\t-89.700000",
            Freq(4, 4, "Strip Ops", 154460000),
            Trunk(1001, 1, "West Trunk"),
            "AreaState\tTrunkId=1001\tStateId=1",
            "AreaCounty\tTrunkId=1001\tCountyId=101",
            Site(5001, 1001, "West North", 40.0, -89.4, 2.0), TFreq(5001, 851012500),
            "T-Group\tTGroupId=2001\tTrunkId=1001\tWest Talk\tOff\t0.000000\t0.000000\t0.0\tCircle\tOff",
            Tgid(1, 2001, "West Dispatch", 1001));
        Write(Path.Combine(Card.HpdbFolder, "s_000002.hpd"),
            "TargetModel\tBCDx36HP",
            "FormatVersion\t1.00",
            Conventional(201, 2, "East County"),
            "AreaState\tCountyId=201\tStateId=2",
            "AreaCounty\tCountyId=201\tCountyId=201",
            Group(21, 201, "East Fire", 40.0, -88.4, 2.0), Freq(21, 21, "East Dispatch", 154475000));
        Write(Path.Combine(Card.HpdbFolder, "s_000003.hpd"),
            "TargetModel\tBCDx36HP",
            "FormatVersion\t1.00",
            Trunk(3001, 3, "Far Trunk"),
            "AreaState\tTrunkId=3001\tStateId=3",
            Site(5301, 3001, "Far Site", 40.0, -88.7, 2.0), TFreq(5301, 852012500),
            "T-Group\tTGroupId=2301\tTrunkId=3001\tFar Talk\tOff\t40.000000\t-88.700000\t2.0\tCircle\tOff",
            Tgid(31, 2301, "Far Dispatch", 3001));
        Write(Path.Combine(Card.HpdbFolder, "s_000000.hpd"),
            "TargetModel\tBCDx36HP",
            "FormatVersion\t1.00",
            Trunk(9001, 0, "Two-State Net"),
            "AreaState\tTrunkId=9001\tStateId=1",
            "AreaState\tTrunkId=9001\tStateId=2",
            "AreaCounty\tTrunkId=9001\tCountyId=0",
            Site(9101, 9001, "Border Site", 40.0, -89.0, 2.0), TFreq(9101, 853012500),
            "T-Group\tTGroupId=9201\tTrunkId=9001\tState Patrol\tOff\t40.000000\t-89.000000\t2.0\tCircle\tOff",
            Tgid(91, 9201, "Patrol Dispatch", 1284),
            Trunk(9002, 0, "Other Multi"),
            "AreaState\tTrunkId=9002\tStateId=3",
            Site(9102, 9002, "Other Site", 40.0, -88.9, 2.0), TFreq(9102, 854012500));

        if (withZipTable)
        {
            Directory.CreateDirectory(Card.FirmwareFolder);
            File.WriteAllBytes(Path.Combine(Card.FirmwareFolder, "ZipTable_V1_00_00.dat"), ZipTableFixture.Build(
                ("WL", "10001", 40.0, -90.0), ("WL", "10002", 40.0, -89.4),
                ("EL", "20001", 40.0, -88.6), ("EL", "20002", 40.0, -88.0),
                ("FL", "30001", 45.0, -80.0)));
        }
        // The resume-state file the spec says a PC app must delete after writing program data.
        File.WriteAllText(Card.AppDataPath, "TargetModel\tBCDx36HP\r\n");
    }

    public ZipTable Zips => Card.LoadZipTable()!;

    private static string Conventional(int countyId, int stateId, string name) =>
        $"Conventional\tCountyId={countyId}\tStateId={stateId}\t{name}\tOff\t\tConventional\tOff\tOff\t0\tOff\tOff\t400\tManual\t8";

    private static string Trunk(int id, int stateId, string name) =>
        $"Trunk\tTrunkId={id}\tStateId={stateId}\t{name}\tOff\t\tP25Standard\tOff\tOff\tAuto\tIgnore\tSrch\tOff\tOff\t0\tOff\tOff\tIgnore\tOn\tOff\tOn\t";

    private static string Group(int id, int countyId, string name, double lat, double lon, double range) =>
        FormattableString.Invariant($"C-Group\tCGroupId={id}\tCountyId={countyId}\t{name}\tOff\t{lat:F6}\t{lon:F6}\t{range:F1}\tCircle\tOff\tGlobal");

    private static string Freq(int id, int groupId, string name, long hz) =>
        $"C-Freq\tCFreqId={id}\tCGroupId={groupId}\t{name}\tOff\t{hz}\tNFM\t\t3\tOff\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff";

    private static string Site(int id, int trunkId, string name, double lat, double lon, double range) =>
        FormattableString.Invariant($"Site\tSiteId={id}\tTrunkId={trunkId}\t{name}\tOff\t{lat:F6}\t{lon:F6}\t{range:F1}\tAUTO\tStandard\tWide\tCircle\tOff\t400\tManual\t8\tOff\tSrch\tGlobal\tFDMA");

    private static string TFreq(int siteId, long hz) => $"T-Freq\tTFreqId=0\tSiteId={siteId}\t\tOff\t{hz}\t0\tSrch";

    private static string Tgid(int id, int groupId, string name, int tgid) =>
        $"TGID\tTid={id}\tTGroupId={groupId}\t{name}\tOff\t{tgid}\tALL\t2\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff\tAny";

    private static void Write(string path, params string[] lines) =>
        File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", HpdFile.FileEncoding);

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
