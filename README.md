# SDS Studio

Cross-platform programming and live control for the Uniden **SDS100** and **SDS200**, written in C# / .NET 10 with an Avalonia desktop UI. Runs on Windows, macOS, Linux and Raspberry Pi.

📖 **Manuals:** read every guide online at **https://ke4con.github.io/SdsStudio/** — always the current version, searchable, with PDFs to download. In the program: **Help ▾ → User Manual (online)**.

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
SdsStudio.Core       SD card files: lossless .hpd/.cfg, favorites model, HomePatrol database reader,
                     validation, CSV / CHIRP / ICS 205, diff, card sync, trip planner
SdsStudio.Protocol   Remote commands: serial + UDP transports, response framing, ScannerClient,
                     GSI/PSI/waterfall parsing, RTSP/RTP audio framing
SdsStudio.Services   Hit log + SQLite activity store, audio, transcription, alerts (MQTT, ntfy),
                     RadioReference, RepeaterBook, rig link, settings, update check, station host
SdsStudio.Desktop    Avalonia desktop app
SdsStudio.Cli        `sds` command-line tool
SdsStudio.Server     Headless station server (Raspberry Pi) + phone/tablet web remote
SdsStudio.Tests      xUnit tests, spec-based fixtures, fake scanner transports
```

The layering rules (what each project may and may not do) are in [CLAUDE.md](CLAUDE.md).

## Build and run

```bash
dotnet build
dotnet test
dotnet run --project SdsStudio.Desktop                      # GUI
dotnet run --project SdsStudio.Desktop -- /Volumes/SDS100   # GUI, opening a card
dotnet run --project SdsStudio.Desktop -- --live 192.168.1.50   # GUI straight into live view
dotnet run --project SdsStudio.Cli -- help                  # CLI
```

Self-contained builds:

```bash
dotnet publish SdsStudio.Desktop -c Release -r osx-arm64   --self-contained
dotnet publish SdsStudio.Desktop -c Release -r win-x64     --self-contained
dotnet publish SdsStudio.Cli     -c Release -r linux-arm64 --self-contained   # Raspberry Pi
```

## CLI

```
sds help        # every command, with its options
sds --version   # version, copyright and license
```

A few examples: `sds lists E:\`, `sds validate E:\`, `sds diff old.hpd new.hpd`,
`sds monitor --udp 192.168.1.50 --log hits.csv`, `sds db E:\ --zip 60098 --radius 20`.
`validate` exits with code 1 if any list has errors, so it can gate a script. The User Manual,
Chapter 19, covers every command.

## Connecting

* **SD card.** You can point the tool at the card root, at its `BCDx36HP` folder, or at a copy on disk. Saving does three things:
  * It backs up `favorites_lists` to `SdsStudio_backups/` next to `BCDx36HP`.
  * It writes the list.
  * It deletes `app_data.cfg`, which Uniden's file spec requires after a PC writes program data.
* **USB serial.** On the SDS200, use the USB port on the front of the radio, not the one on the back. On the scanner, set the USB mode to *Serial* (mass-storage mode mounts the card instead). The port appears as `/dev/ttyACM0` on Linux, `/dev/cu.usbmodem*` on macOS, or `COMn` on Windows.
* **Network (SDS200).** The scanner listens on UDP port 50536. The protocol has no authentication, so keep it on your LAN or a VPN.

## Sources

* Uniden *SDS100/150/200 File Specification* v2.00 (2025-11-27): file layout, record columns, value rules.
* Uniden *SDS100 SDS200 Remote Command Specification* v1.02 (2023-12-22): commands, GSI/PSI XML, key codes.

Both PDFs are published by Uniden on info.uniden.com.

## Documentation

* **User Manual** — [printable PDF](docs/published/SdsStudio_User_Manual.pdf) ·
  [Word](docs/published/SdsStudio_User_Manual.docx) · [read on GitHub](docs/user-manual/SdsStudio_User_Manual.md).
  Every chapter opens with an "In a nutshell" summary.
* `docs/published/` — also the Installation Guide and Programming Guide (each as .docx and printable
  .pdf), the hardware test checklists, and an animated tour (`SdsStudio_Tour.html`).
* [docs/CHANGELOG.md](docs/CHANGELOG.md) — what changed, when, and why.

## Verified vs. still to confirm on real hardware

SDS Studio's support claim is deliberately narrow: the SDS100 and SDS200 only, because those are the
radios it can be tested on. A copy of a real SDS200 card (firmware 1.26.01) round-trips byte-for-byte.
Everything the specifications leave unclear, and everything not yet tried on a real radio, is listed
under "Verified on a real card" and "Unverified on hardware" in [CLAUDE.md](CLAUDE.md). The printable
test checklists in `docs/published/` mark each of those items with ★.

## License

SDS Studio is free software: you can redistribute it and/or modify it under the terms of the
GNU General Public License version 3 (GPL v3). It comes with ABSOLUTELY NO WARRANTY. See
[LICENSE](LICENSE) for the full text; every installed copy has the same file beside the program,
and the app shows the notice under Preferences → About SDS Studio (`sds --version` and
`sdsstudio-server --version` print it too).

Copyright © 2026 James Rospopo, KE4CON.

Uniden's HomePatrol database and ZIP table are read from your own card and are never redistributed.
Map data © OpenStreetMap contributors. Repeater data courtesy of RepeaterBook.com.
