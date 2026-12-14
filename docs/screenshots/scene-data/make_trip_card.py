#!/usr/bin/env python3
"""
Writes the made-up "trip card" used by the Trip planner and ZIP-search guide pictures
(docs/screenshots/scene-data/trip-card/): a HomePatrol database (HPDB) with two invented states and a
ZIP table with invented ZIP codes.

    python docs/screenshots/scene-data/make_trip_card.py

EVERYTHING HERE IS MADE UP — no Uniden or RadioReference data. Only the positions are real places (the
drive from Woodstock, Illinois to Madison, Wisconsin), so the route lines up with the street map when the
picture is taken with OpenStreetMap tiles. Names, states ("Prairie State" PS, "Lakeland" LK), ZIP codes
(1000x, 2000x) and frequencies are invented. The formats follow the test data in
SdsStudio.Tests/Core/HpdbChangesTests.cs (SyntheticHpdb) and ZipTableTests.cs (ZipTableFixture), which
the program's own tests read. Run it again after changing anything below; it overwrites trip-card/.
"""
import os
import shutil
import struct

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "trip-card", "BCDx36HP")
HEADER = ["TargetModel\tBCDx36HP", "FormatVersion\t1.00"]

STATES = [(1, "Prairie State", "PS"), (2, "Lakeland", "LK")]
COUNTIES = [(101, 1, "Oak County"), (102, 1, "Pine County"), (201, 2, "Maple County")]

# (state, code, latitude, longitude). The trip's stops are 10001, 10002, 20002 and 20009.
ZIPS = [
    ("PS", "10001", 42.3148, -88.4481), ("PS", "10002", 42.4000, -88.7000), ("PS", "10003", 42.2000, -88.9500),
    ("PS", "10004", 42.4300, -89.3000), ("PS", "10005", 42.2500, -88.2500),
    ("LK", "20001", 42.6800, -88.5500), ("LK", "20002", 42.8000, -89.1500), ("LK", "20003", 42.6500, -89.0500),
    ("LK", "20009", 43.0731, -89.4012), ("LK", "20010", 43.0000, -88.9000),
]


def conventional(head, state, name):
    return f"Conventional\t{head}\tStateId={state}\t{name}\tOff\t\tConventional\tOff\tOff\t0\tOff\tOff\t400\tManual\t8"


def trunk(trunk_id, state, name):
    return (f"Trunk\tTrunkId={trunk_id}\tStateId={state}\t{name}\tOff\t\tP25Standard\tOff\tOff\tAuto\tIgnore\tSrch"
            "\tOff\tOff\t0\tOff\tOff\tIgnore\tOn\tOff\tOn\t")


def group(gid, owner, name, lat, lon, miles):
    return f"C-Group\tCGroupId={gid}\t{owner}\t{name}\tOff\t{lat:.6f}\t{lon:.6f}\t{miles:.1f}\tCircle\tOff\tGlobal"


def freq(fid, gid, name, mhz, svc, tone=""):
    return (f"C-Freq\tCFreqId={fid}\tCGroupId={gid}\t{name}\tOff\t{round(mhz * 1_000_000)}\tNFM\t{tone}\t{svc}"
            "\tOff\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff")


def site(sid, trunk_id, name, lat, lon, miles, *mhz):
    lines = [f"Site\tSiteId={sid}\tTrunkId={trunk_id}\t{name}\tOff\t{lat:.6f}\t{lon:.6f}\t{miles:.1f}\tAUTO\tStandard"
             "\tWide\tCircle\tOff\t400\tManual\t8\tOff\tSrch\tGlobal", f"BandPlan_P25\tSiteId={sid}\t0\t0"]
    return lines + [f"T-Freq\tTFreqId=0\tSiteId={sid}\t\tOff\t{round(m * 1_000_000)}\t0\tSrch" for m in mhz]


def tgroup(gid, trunk_id, name, lat, lon, miles):
    return f"T-Group\tTGroupId={gid}\tTrunkId={trunk_id}\t{name}\tOff\t{lat:.6f}\t{lon:.6f}\t{miles:.1f}\tCircle\tOff"


def tg(tid, gid, name, tgid, svc):
    return f"TGID\tTid={tid}\tTGroupId={gid}\t{name}\tOff\t{tgid}\tALL\t{svc}\t2\t0\tOff\tAuto\tOff\tOn\tOff\tOff\tAny"


# Service types (File Specification): 2 Law Dispatch, 3 Fire Dispatch, 4 EMS Dispatch, 14 Public Works.
PRAIRIE = [  # s_000001.hpd — Prairie State
    conventional("CountyId=101", 1, "Oak County"), "AreaState\tCountyId=101\tStateId=1", "AreaCounty\tCountyId=101\tCountyId=101",
    group(1, "CountyId=101", "Sheriff", 42.3200, -88.4500, 15), freq(1, 1, "Sheriff Dispatch", 155.6100, 2),
    group(2, "CountyId=101", "Fire", 42.2500, -88.6000, 12), freq(2, 2, "Fire Dispatch", 154.4150, 3, "TONE=C100.0"),
    group(3, "CountyId=101", "Highway", 42.3000, -88.5000, 10), freq(3, 3, "Highway Dept", 155.0700, 14),
    conventional("CountyId=102", 1, "Pine County"), "AreaState\tCountyId=102\tStateId=1", "AreaCounty\tCountyId=102\tCountyId=102",
    group(10, "CountyId=102", "Sheriff", 42.6000, -89.0500, 8), freq(10, 10, "Pine Sheriff", 155.4900, 2),
    group(11, "CountyId=102", "Fire", 42.4800, -89.1500, 8), freq(11, 11, "Pine Fire", 154.3400, 3),
    conventional("AgencyId=301", 1, "Harbor City"), "AreaState\tAgencyId=301\tStateId=1", "AreaCounty\tAgencyId=301\tCountyId=101",
    group(20, "AgencyId=301", "Harbor City Police", 42.4300, -88.6200, 6), freq(20, 20, "Harbor City Police Disp", 154.1200, 2),
    conventional("AgencyId=302", 1, "Prairie State Police"), "AreaState\tAgencyId=302\tStateId=1", "AreaCounty\tAgencyId=302\tCountyId=0",
    group(30, "AgencyId=302", "District 2", 42.1000, -88.9500, 30), freq(30, 30, "District 2 Dispatch", 155.4750, 2),
    trunk(1001, 1, "Prairie Regional P25"), "AreaState\tTrunkId=1001\tStateId=1", "AreaCounty\tTrunkId=1001\tCountyId=101",
    *site(1101, 1001, "Woodstock Site", 42.3300, -88.4700, 20, 851.0125, 851.5125),
    *site(1102, 1001, "Marengo Site", 42.2500, -88.6200, 15, 852.0125),
    tgroup(1201, 1001, "Regional Fire", 42.3200, -88.5500, 25), tg(1, 1201, "Regional Fire Dispatch", "1201", 3),
    tgroup(1202, 1001, "Regional EMS", 42.3200, -88.5500, 25), tg(2, 1202, "Regional EMS Dispatch", "1301", 4),
    tgroup(1203, 1001, "Public Works", 0, 0, 0), tg(3, 1203, "Public Works", "3401", 14),
]

LAKELAND = [  # s_000002.hpd — Lakeland
    conventional("CountyId=201", 2, "Maple County"), "AreaState\tCountyId=201\tStateId=2", "AreaCounty\tCountyId=201\tCountyId=201",
    group(50, "CountyId=201", "Sheriff", 42.8500, -89.2000, 15), freq(50, 50, "Maple Sheriff", 460.1250, 2),
    group(51, "CountyId=201", "Fire", 42.9000, -89.1000, 10), freq(51, 51, "Maple Fire", 154.2650, 3),
    conventional("AgencyId=401", 2, "Capital City"), "AreaState\tAgencyId=401\tStateId=2", "AreaCounty\tAgencyId=401\tCountyId=201",
    group(60, "AgencyId=401", "Capital City Police", 43.0700, -89.4000, 8), freq(60, 60, "Capital Police Dispatch", 460.3500, 2),
    group(61, "AgencyId=401", "Capital City Fire", 43.0700, -89.3800, 8), freq(61, 61, "Capital Fire Dispatch", 154.1900, 3),
    trunk(2001, 2, "Lakeland Statewide P25"), "AreaState\tTrunkId=2001\tStateId=2", "AreaCounty\tTrunkId=2001\tCountyId=0",
    *site(2101, 2001, "Walworth Site", 42.6000, -88.4500, 25, 853.1125),
    *site(2102, 2001, "Janesville Site", 42.6800, -89.0200, 20, 853.6125),
    *site(2103, 2001, "Capital Site", 43.0700, -89.4000, 20, 854.1125),
    tgroup(2201, 2001, "State Patrol", 0, 0, 0), tg(10, 2201, "State Patrol District 1", "2101", 2),
    tgroup(2202, 2001, "Statewide Interop", 0, 0, 0), tg(11, 2202, "Statewide Mutual Aid", "2901", 2),
]

MULTI = [  # s_000000.hpd — systems covering both states (StateId 0, "_MultipleStates")
    trunk(9001, 0, "Two-State Interop Net"), "AreaState\tTrunkId=9001\tStateId=1", "AreaState\tTrunkId=9001\tStateId=2",
    "AreaCounty\tTrunkId=9001\tCountyId=0",
    *site(9101, 9001, "South Simulcast", 42.3500, -88.7500, 20, 855.0125),
    *site(9102, 9001, "North Simulcast", 42.9000, -89.2500, 20, 855.5125),
    tgroup(9201, 9001, "Interop", 0, 0, 0), tg(20, 9201, "Two-State Calling", "9001", 2),
]


def write_hpd(name, lines):
    with open(os.path.join(OUT, "HPDB", name), "w", encoding="utf-8", newline="") as f:
        f.write("\r\n".join(HEADER + lines) + "\r\n")


def zip_table():
    """Same layout as SdsStudio.Tests/Core/ZipTableTests.cs ZipTableFixture.Build."""
    data = b"START_ZIP_TABLE\0"
    for state, code, lat, lon in ZIPS:
        rec = bytearray(16)
        rec[0:2] = state.encode("ascii")
        rec[2:7] = code.encode("ascii")
        struct.pack_into(">II", rec, 8, round((lat + 90) * 600_000), round((lon + 360) * 600_000))
        data += bytes(rec)
    return data + bytes(16) + b"END_ZIP_TABLE\0"


def main():
    shutil.rmtree(os.path.join(HERE, "trip-card"), ignore_errors=True)
    os.makedirs(os.path.join(OUT, "HPDB"))
    os.makedirs(os.path.join(OUT, "firmware"))
    cfg = ["DateModified\t10/01/2026 08:00:00", "StateInfo\tStateId=0\tCountryId=0\t_MultipleStates\t"]
    cfg += [f"StateInfo\tStateId={i}\tCountryId=1\t{n}\t{a}" for i, n, a in STATES]
    cfg += [f"CountyInfo\tCountyId={c}\tStateId={s}\t{n}" for c, s, n in COUNTIES]
    with open(os.path.join(OUT, "HPDB", "hpdb.cfg"), "w", encoding="utf-8", newline="") as f:
        f.write("\r\n".join(HEADER + cfg) + "\r\n")
    write_hpd("s_000000.hpd", MULTI)
    write_hpd("s_000001.hpd", PRAIRIE)
    write_hpd("s_000002.hpd", LAKELAND)
    with open(os.path.join(OUT, "firmware", "ZipTable_V1_00_00.dat"), "wb") as f:
        f.write(zip_table())
    print("Wrote", os.path.relpath(os.path.join(HERE, "trip-card"), os.getcwd()))


if __name__ == "__main__":
    main()
