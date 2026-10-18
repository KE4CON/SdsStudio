# SDS Studio

Cross-platform programming and live control for the Uniden **SDS100** and **SDS200**, written in C# / .NET 10 with an Avalonia desktop UI. Runs on Windows, macOS, Linux and Raspberry Pi.

It covers the two jobs that Sentinel and ARC536 split between them:

* **Offline programming**: it edits the favorites lists on the scanner's microSD card directly.
* **Live control**: it controls the scanner over USB serial (either model) or over Ethernet (SDS200).

## What it improves on

| | Sentinel | ARC536 | SDS Studio |
|---|---|---|---|
| Runs on macOS / Linux / Pi | – | – | ✔ |
| Lossless file edits (unknown columns and records kept byte-for-byte) | – | ? | ✔ |
| Validation before writing (coverage, TGID formats, tones, duplicates, siteless trunks) | minimal | some | ✔ |
| Automatic backup of `favorites_lists` before every save | – | – | ✔ |
| Diff two lists (before/after an update, or in git) | – | – | ✔ `sds diff` |
| CSV import/export with friendly input (`107.2`, `D023`, `NAC 293`) | – | ✔ | ✔ |
| Scriptable CLI | – | – | ✔ `sds …` |
| Live display, hold/avoid, keys over USB **and** network | – | ✔ | ✔ |
| Hit log of every transmission to CSV | – | partial | ✔ |
| Headless use (Pi monitoring station, `--live` kiosk start) | – | – | ✔ |

## Layout

```
src/SdsStudio.Core       SD card files: .hpd/.cfg parser-writer, favorites model, validation, CSV, diff
src/SdsStudio.Protocol   Remote commands: serial + UDP transports, response framing, ScannerClient, hit logger
src/SdsStudio.Cli        `sds` command-line tool
src/SdsStudio.Desktop    Avalonia desktop app (Program tab + Live tab)
tests/SdsStudio.Tests    xUnit tests (69), spec-based fixtures, fake scanner transport
```

## Build and run

```bash
dotnet build
dotnet test
dotnet run --project src/SdsStudio.Desktop                      # GUI
dotnet run --project src/SdsStudio.Desktop -- /Volumes/SDS100   # GUI, opening a card
dotnet run --project src/SdsStudio.Desktop -- --live 192.168.1.50   # GUI straight into live view
dotnet run --project src/SdsStudio.Cli -- help                  # CLI
```

Self-contained builds:

```bash
dotnet publish src/SdsStudio.Desktop -c Release -r osx-arm64   --self-contained
dotnet publish src/SdsStudio.Desktop -c Release -r win-x64     --self-contained
dotnet publish src/SdsStudio.Cli     -c Release -r linux-arm64 --self-contained   # Raspberry Pi
```

## CLI

```
sds lists     <card>                     sds ports
sds show      <file.hpd>                 sds status  --serial /dev/ttyACM0
sds validate  <card | file.hpd>          sds monitor --udp 192.168.1.50 --log hits.csv
sds diff      <before.hpd> <after.hpd>   sds key     --udp … KnobPush [press|long|hold]
sds export    <file.hpd> <out.csv>       sds hold    --udp … DEPT 286
sds import    <in.csv> <file.hpd>        sds scan    --udp …
sds new-list  <card> "<name>"            sds raw     --serial COM3 "GLT,FL"
```

`validate` exits with code 1 if any list has errors, so it can gate a script.

## Connecting

* **SD card.** You can point the tool at the card root, at its `BCDx36HP` folder, or at a copy on disk. Saving does three things:
  * It backs up `favorites_lists` to `SdsStudio_backups/` next to `BCDx36HP`.
  * It writes the list.
  * It deletes `app_data.cfg`, which Uniden's file spec requires after a PC writes program data.
* **USB serial.** On the scanner, set the USB mode to *Serial* (mass-storage mode mounts the card instead). The port appears as `/dev/ttyACM0` on Linux, `/dev/cu.usbmodem*` on macOS, or `COMn` on Windows.
* **Network (SDS200).** The scanner listens on UDP port 50536. The protocol has no authentication, so keep it on your LAN or a VPN.

## Sources

* Uniden *SDS100/150/200 File Specification* v2.00 (2025-11-27): file layout, record columns, value rules.
* Uniden *SDS100 SDS200 Remote Command Specification* v1.02 (2023-12-22): commands, GSI/PSI XML, key codes.

Both PDFs are published by Uniden on info.uniden.com.

## Verified vs. still to confirm on real hardware

Verified:
* The 69 unit tests pass.
* Every CLI command was run against a sample card.
* The live commands and the GUI were run against a simulated SDS200 over real UDP.

**Not yet verified against a real scanner or real Sentinel output.** Please check these:

1. **Column layout of real `.hpd` files.** Typed fields follow the spec's column order. Unknown columns are always preserved, so a mismatch shows up as a wrong value in the UI, never as file damage. Run `sds show` on your own lists and compare with Sentinel.
2. **The `KEY` press-mode letters (P/L/H/R) and the `PSI,<ms>` interval format.** The spec leaves both undocumented, so these values come from existing community tools.
3. **Units for `QSH` frequencies.** These are assumed to be 100 Hz, inferred from the spec's `AVD,AFREQ,4060000` example.
4. **Large GSI replies over UDP.** The client reassembles split replies but doesn't request retransmission.

## Next steps

* HomePatrol database (`HPDB/`) browser: pick systems from the full database and add them to a favorites list.
* RadioReference import (needs a premium account and an app key).
* SQLite activity history and reports: busiest talkgroups and time of day.
* SDS200 network audio (RTSP) in the Live tab, recorded per hit.
* Profile and settings editing (`profile.cfg`, `discvery.cfg`).
