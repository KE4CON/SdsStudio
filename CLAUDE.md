# SDS Studio — Project Rules (CLAUDE.md)

## Project Identity
Name: SDS Studio (repository `KE4CON/SdsStudio`)
Author: Jim, KE4CON
Language: C# (.NET 10)
UI Framework: Avalonia 12.x (cross-platform desktop — Windows, macOS, Linux, Raspberry Pi).
Same version line and the same known-bug workarounds as IcomRigControl (see Coding Standards).
Target Scanners: Uniden SDS100 and SDS200 — the only two supported. See "Supported Scanners".
Connections: microSD card (offline programming), USB serial (both models), Ethernet/UDP
(SDS200 only).
License: GNU GPL v3 (software). Copyright © 2026 James Rospopo, KE4CON.

## Supported Scanners — Scope Decision (LOCKED 2026-10-18)
This project deliberately supports ONLY the Uniden SDS100 and SDS200. Jim owns both, so every
supported model can be PROPERLY TESTED against real hardware — the same "only claim support for
what you can test" principle as IcomRigControl. Uniden's v2.00 file specification also covers the
SDS150; DO NOT claim SDS150 support (or BCD436HP/BCD536HP, which share the file format) until
someone can test it on real hardware. Code may stay tolerant of those files (the parser is
lossless), but no document, UI label, or release note may claim support.

## Core Design Principle: Never Damage the Card (backup-of-record discipline)
The scanner's microSD card is the user's only working copy of hours of programming. Therefore:
- The file layer is LOSSLESS: an unedited file must round-trip byte-for-byte. Unknown records and
  columns are kept verbatim, in position. Typed properties read/write columns by index; they never
  rebuild a line from scratch.
- Every save to a card first backs up `favorites_lists` to `SdsStudio_backups/` beside
  `BCDx36HP` (never inside `favorites_lists`, where the scanner would see stray files).
- After writing program data, delete `app_data.cfg` — required by Uniden's file specification.
- Validation errors block saving in the UI. Warnings never block.
- The local hit log (SQLite) is the activity backup-of-record. MQTT, ntfy, web remote, and other
  integrations are one-way, best-effort additions; none may be a dependency that stops a hit from
  being logged locally, and none may throw back into the scanner polling loop.

## Architecture Layers (never mix concerns across layers)
Layer 1a — SdsStudio.Core: SD-card file formats (`.hpd`/`.cfg`), favorites model, HomePatrol
  database (HPDB) reader, validation, CSV/CHIRP/ICS-205 formats, diff. No UI, no radio I/O,
  no network.
Layer 1b — SdsStudio.Protocol: Uniden remote-command protocol — transports (serial, UDP),
  response framing, `ScannerClient`, GSI/PSI/GLT/AST/waterfall parsing, RTSP/RTP audio framing.
  No UI, no file formats.
Layer 2 — SdsStudio.Services: hit logging + SQLite activity store, audio playback/recording,
  transcription, alerts (MQTT, ntfy), RadioReference client, rig link (rigctld), settings,
  update check, station host. Consumes Core and Protocol only.
Layer 3 — Hosts: SdsStudio.Desktop (Avalonia views + view-models), SdsStudio.Cli (`sds`),
  SdsStudio.Server (headless/web remote). Consume Services (and Core/Protocol models). Hosts never
  speak the wire protocol or parse files themselves.
Tests — SdsStudio.Tests (xUnit). Every layer-1/2 class gets tests; fakes for transports/audio.

## Documentation Requirements
Two documents must be kept current, together, as a single discipline:
- CLAUDE.md (this file) — the developer/AI-facing project rules and phase status.
- UserManual.md (project root) — the end-user manual covering everything a completed phase adds
  or changes for the person using the app.
Whenever a phase (or sub-phase) is marked COMPLETE in Feature Priorities below, UserManual.md MUST
be updated in the same commit. The three core styled guides (Installation Guide, User Manual,
Programming Guide) live under `docs/` and follow the Documentation & Installer Standards at the
end of this file.

## Coding Standards
- C# 12+ features are fine (.NET 10 target). Nullable reference types enabled — no suppression
  without a comment explaining why.
- async/await everywhere I/O is involved — no blocking calls on the UI thread.
- CancellationToken passed through all async paths.
- Events raised off the UI thread are marshalled with Dispatcher.UIThread (Post/InvokeAsync).
- Records for immutable data.
- No magic numbers or magic command strings — Uniden command codes, ports, and file keywords are
  named constants (e.g. `ScannerCommands`, `UdpScannerTransport.DefaultPort`, record `Keyword`s).
- All scanner I/O goes through `IScannerTransport` so it can be faked in tests.
- Every protocol/file value comes from Uniden's published specifications (see Key References).
  Where the spec is silent, say so in a comment AND in "Unverified on hardware" below — never
  present a guess as fact.
- For tabular UI: prefer ItemsControl/ListBox + DataTemplate over Avalonia.Controls.DataGrid.
- AVOID Avalonia's CheckBox control — CONFIRMED BUG in Avalonia 12 (AvaloniaUI/Avalonia#20726,
  found in IcomRigControl). Use a ToggleButton instead.
- EVERY ToggleButton NEEDS THE FULL THREE-SELECTOR STYLE SET (:checked, :pointerover,
  :checked:pointerover), and each new ToggleButton gets its own dedicated text converter.
- FOR TOGGLEBUTTON BOUND TO BOTH IsChecked AND Command: IsChecked binding Mode=OneWay when the
  Command's handler sets the underlying property.
- FOR EVENLY-SPACED ITEMS: ItemsControl + UniformGrid (Rows="1"), not Canvas + converter.
- FOR PER-ROW LOOKUPS AGAINST A VIEWMODEL COLLECTION: IMultiValueConverter + MultiBinding.
- Custom-drawn controls (waterfall, map) may need InvalidateVisual() on the specific child element.
- WHEN A SERVICE HAS PLATFORM-SPECIFIC IMPLEMENTATIONS (audio output!), construct it only through
  its factory, and grep for every construction site before calling a platform port done.
- REAL-SOCKET/BACKGROUND-TASK TESTS USE GENEROUS TIMEOUTS (5–10 s) OR POLLING with a clear
  failure message — never a single tight fixed delay. (Confirmed here 2026-10-18: a 500 ms fake-
  transport timeout flaked under full-suite load; fixed with 5 s.)
- Network-calling services never throw back to the caller's polling/event loop — catch, record,
  surface in status.
- Microsoft.Data.Sqlite transitively pulls a vulnerable native SQLite (CVE-2025-6965). Pin
  SQLitePCLRaw.lib.e_sqlite3 to 3.50.3+ in every project referencing Microsoft.Data.Sqlite.
- Never store RadioReference credentials, MQTT passwords, web-remote tokens, or any other secret
  in a source-controlled file. User settings live in the OS app-data folder (`settings.json`,
  also in .gitignore).
- Environment.SpecialFolder.MyDocuments may be OneDrive/iCloud-redirected — verify real output
  paths when debugging file I/O.
- Avalonia apps built OutputType=WinExe swallow Console output on Windows — use
  AttachConsole(ATTACH_PARENT_PROCESS) if the desktop app ever needs console output.
- Settings windows LOAD-then-modify the settings object (never build a fresh one), so settings
  owned by other windows are not reset (IcomRigControl bug, 2026-08-15).
- Read a git commit message back against the real staged diff (`git diff --cached --stat`)
  before committing — every time.
- WHEN VERIFYING A LARGE FILE WROTE COMPLETELY, check its size/line count against expectation and
  spot-check both its start and end — not just a keyword search.

## Feature Priorities (build in this order)
Phase 1: SD-card file layer — lossless .hpd/.cfg, favorites tree, f_list.cfg, validation, CSV,
  diff, backups — COMPLETE 2026-10-18 (51 tests).
Phase 2: Live control — serial + UDP transports, framing, ScannerClient, GSI parsing, hit log,
  CLI, desktop Program + Live tabs — COMPLETE 2026-10-18 (69 tests total).
Phase 3: House-standards alignment — this CLAUDE.md, root layout + .slnx, Services layer,
  CheckBox → ToggleButton, GPL v3, docs pipeline, CI — COMPLETE 2026-11-08 (1,257 tests). Closed out
  with: GPL v3 notice in every host (`AppInfo` in Services → Preferences "About SDS Studio",
  `sds --version`, `sdsstudio-server --version` + start-up line), LICENSE copied beside every
  program (Directory.Build.targets), shared assembly metadata (Directory.Build.props), the unused
  Protocol → Core reference removed (Protocol now references no other layer), README brought up
  to date. Audit: no CheckBox; every ToggleButton has the three selectors and its own converter;
  0 build warnings; CI green on Windows/macOS/Linux.
Phase 4: Real-hardware verification against Jim's own cards and radios — IN PROGRESS 2026-10-18.
  A copy of Jim's SDS200 card (firmware 1.26.01, HPDB dated 10/04/2026) is verified — see
  "Verified on a real card" below. 2026-11-08: SDS200 card re-copied after a firmware update to
  1.27.00 (same HPDB date; card copies live in git-ignored `SD Card Backups/`) — all 21 real-card
  tests pass; SDS200 USB serial connects and shows live status (see "Verified on a real radio").
  2026-11-29 (Windows laptop, front USB = COM6): PSI interval and QSH units confirmed, KEY letters
  accepted; hold release fixed and confirmed (HLD toggles; JPM does not release). Still to do: how
  long press/hold differ, avoid, the desktop Live tab buttons, UDP, audio, and the SDS100 (deferred
  by Jim for now).
  Re-run the card checks with `SDSSTUDIO_REAL_CARD=<copy> dotnet test --filter RealCardTests`
  (PowerShell: `$env:SDSSTUDIO_REAL_CARD = "<copy>"; dotnet test --filter RealCard`).
Phase 5: HomePatrol database browser — pick systems/departments by state/county/location radius
  from the card's HPDB and copy them into a favorites list.
Phase 6: Editing power tools — multi-select bulk edit, copy/paste between lists, undo/redo,
  quick-key planner (0–99 grid with conflicts).
Phase 7: Importers — CHIRP CSV, ICS-205 (import + export), RadioReference web service
  (premium account + app key).
  RepeaterBook export API (ham repeaters; each user's own `rbuapp_` token) — added 2026-10-18;
  SDS Studio still needs RepeaterBook's approval as a distributed app before users can make tokens.
Phase 8: Scanner settings editors — custom search ranges, Close Call, fire tone-out, global
  settings (profile.cfg, discvery.cfg, per the File Specification).
Phase 9: Map view — sites and departments with range circles; set location visually.
Phase 10: Activity history — SQLite hit store, reports (busiest talkgroups, time of day),
  Unit ID capture and naming.
Phase 11: Alerts — MQTT with Home Assistant discovery, ntfy phone push, per-talkgroup rules.
Phase 12: SDS200 network audio — RTSP/RTP stream, playback, per-hit recordings, optional local
  speech-to-text transcripts.
Phase 13: Waterfall and site analysis — GWF/PWF waterfall, AST current-activity / LCN monitor.
Phase 14: Station server — headless Pi host, web remote (phone/tablet), several scanners at once.
Phase 15: Rig link — tune a rig to a hit via Hamlib rigctld (protocol-level only; no code shared
  with IcomRigControl — the apps stay separate, as IcomRigControl's Phase 6 decision requires).
Phase 16: Installers + releases — NSIS/DMG/.deb/.rpm, dormant signing, update check, one-command
  Pi setup script.
Docs (continuous): UserManual.md every phase; Installation Guide, User Manual, Programming Guide
  via the house pipeline.

## Verified on a real card (2026-10-18, copy of Jim's SDS200 card, firmware 1.26.01)
- All 77 `.hpd`/`.cfg`/`.avd`/`.inf` files (favorites, profile, discovery, app_data, scanner.inf,
  hpdb.cfg and 68 HPDB state files, ~57 MB) round-trip byte-for-byte — including profile.cfg, which
  mixes CRLF and LF line endings.
- Favorites column layout matches the typed views for every record type present: Conventional,
  C-Group, C-Freq, Trunk, Site, T-Freq, T-Group, TGID, DQKs_Status (frequencies in Hz; tones as
  `TONE=C146.2`/`TONE=D155`/`ColorCode=1`; NAC on Site col 16). Not present on this card, so still
  unverified: Rectangle, UnitIds, AvoidTgids, BandPlan_* in favorites.
- HPDB: `s_xxxxxx.hpd` IS numbered by zero-padded StateId; the keyword is `CountyInfo`; AreaState/
  AreaCounty values use the `StateId=17`/`CountyId=646` form; avoid file is `s_000000.avd` with
  `Avoid StateId= TrunkId= TGroupId=` rows. NOT in the spec, found on the card and now handled:
  StateId 0 `_MultipleStates` / `s_000000.hpd` holds every multi-state system (STARCOM21 lives
  there, not in Illinois' file), and `[AreaCounty] CountyId=0` marks a statewide system.
- ZIP table (`firmware/ZipTable_V1_00_00.dat`, not described in the spec): 16-byte records — state,
  ZIP (or Canadian FSA), big-endian lat/lon in 1/600000° offset +90/+360; 60098, 90210, 10001 and
  98101 decode within a mile of public centroids. Jim's SDS200 has no GPS and its location is set
  by ZIP on the radio, which leaves profile.cfg's CurrentLocation at 0/0 — "not stored", not a bug.
- profile.cfg: ProductName is `SDS200`; 10 LimitSearch and 32 ToneOut records; Close Call alert
  pattern spelled `Slow Blink`.

## Verified on a real radio (2026-11-08, Jim's SDS200, firmware 1.27.00, Windows 11)
- The SDS200 has two USB sockets. FRONT = the remote-command port: USB 1965:001A, Windows' in-box
  driver ("USB Serial Device (COMn)"); `MDL` → `MDL,SDS200`, `VER` → `VER,Version 1.27.00`, `STS`
  answers with the full display. SDS Studio's Live tab connects on it and shows live status.
- BACK = a helper (sub) processor, NOT IN THE SPEC: USB 1965:0019, also a COM port; `MDL` → a bare
  `SDS100-SUB` (no `MDL,` prefix) and `VER` → `Version 1.03.15` (= scanner.inf's SCPU_Ver), each
  repeated four times; `STS`/`GSI` get no reply. DTR/RTS on or off makes no difference.
  `ScannerClient` turns that reply into `HelperProcessorPortException` ("move the USB cable … to
  the FRONT USB port"), and `StationScanner` stops that attempt instead of polling GSI into timeouts.

## Verified on a real radio (2026-11-29, Jim's SDS200, firmware 1.27.00, Windows, front USB = COM6)
- `PSI,<ms>`: the argument IS milliseconds. `PSI,1000` → `PSI,OK`, then a push every 1.03–1.06 s;
  `PSI,2000` → every 2.03–2.06 s; `PSI,0` → `PSI,OK` and the pushes stop. The first push arrives one
  interval after the OK. Each push is `PSI,<XML>,` + CR + the ScannerInfo XML (~1,000 characters).
- QSH frequency: IS 100 Hz units. `QSH,1542050` → `QSH,OK`, and GSI then reads Mode "Quick Search
  Hold" at exactly 154.205000 MHz. `sds scan` (`JPM,SCN_MODE,…`) returns the radio to scanning.
- KEY press-mode letters: the radio ACCEPTS all four (`KEY,F,P` / `H` / `R` / `L` each → `KEY,OK`;
  P, H and L each light the Func "F" briefly; R shows nothing). How L and H differ from P is still
  open — see "Unverified on hardware".
- `sds status` over serial shows the right model, firmware, mode, list, system, department, channel,
  volume, squelch and signal.
- HLD is an ON/OFF SWITCH, NOT IN THE SPEC: `HLD,DEPT,11,4` holds the department (GSI Hold="On");
  the same HLD again releases it and the radio scans on. A Department key press (`KEY,B,P`) also
  releases. `JPM,SCN_MODE` (sds scan / Resume scan) does NOT release: system and department stayed
  held through two scans until a power cycle. Fixed: station action `release` (Live tab Release …,
  web remote Release, `sds release`) re-sends HLD only for a level GSI reports held; `scan` releases
  every held level (channel, department, system) before JPM.
  Confirmed on the radio the same night: `sds release … department` → "Released department 'EMS
  Agencies and Hospitals'."; again with nothing held → "The department isn't held." (no hold set);
  hold then `sds scan` → "Released the hold — scanning." Live tab/web remote buttons not yet clicked.

## Unverified on hardware (must be confirmed in Phase 4 — never present as fact)
- KEY command press-mode letters (P/L/H/R) — undocumented in the spec; from community tools. The
  SDS200 accepts all four (see "Verified on a real radio", 2026-11-29), but what long press (L) and
  hold (H) do differently from P is not yet seen: Func behaves the same for each. Test with a key
  whose long press has its own action (owner's manual).
- Large GSI replies over UDP: reassembly works on split datagrams; no retransmission.
- SDS200 audio (Phase 12): the flow follows Uniden's own RTSP.pdf trace (RTSP 1.0, TCP 554,
  rtsp://<ip>/au:scanner.au, G.711 u-law PT 0, RTP over UDP, 60 s session) but is tested only
  against a fake server. Community-only: 320-byte/40 ms packets, one listener at a time (a stale
  session blocks ~60 s), server lockups after rapid reconnects (hence 2→60 s backoff), 20 s
  keepalive, u-law silence while squelched (15 s dead-stream check), the 4-byte firewall punch,
  RTP-over-TCP (probably unsupported). Windows/macOS playback not yet run; Whisper not yet run
  with a real model; aplay/play crash mid-stream is not auto-restarted.
- profile.cfg layouts where the spec's tables are garbled (Phase 8, flagged in code comments):
  DisplayOption column map (highest risk), Backlight reserve-column count, GlobalSetting columns
  15/16 names, LimitSearch `SrchId=` numbering base, 32 tone-out limit (inferred from app_data),
  CustomBroadcastScreen units (assumed Hz), how empty IfxFreqs/AvoidFreqs slots are written,
  `SDS200` ProductName string, `DiscoveryTrunk` vs `TrunkDiscovery` keyword (both read; writes
  `TrunkDiscovery`), Battery alert units, and the defaults used for new discovery sessions.
- HPDB (Phase 5): LM/LM_Frequency kept raw (garbled in spec); dept-vs-site avoid rows; location
  rules (range 0 = point, 0/blank coords = no location, "Rectangles" falls back to the circle, no
  antimeridian boxes); a state-listed system with NO AreaCounty at all is still treated as
  statewide (CountyId=0 is the real marker); the meaning of the two ASCII digits after a Canadian FSA
  in ZipTable_*.dat (ignored). See "Verified on a real card" for what is now settled.
- Editing (Phase 6): which quick-key group sites belong to (planned with the system's department
  keys); channel number tags unique per system (inferred); alert-pattern spelling "Slow Blink"/
  "Fast Blink" (spec text, no file example); service-type ids 5/10/18/19/27/28/35/36 are "non" on
  the Service Type sheet — bulk edit rejects them while Validator accepts the spec's 1-37/208-218
  range (deliberate: Validator mirrors the parameter range); C-Freq/TGID alert tone Off/1-9 vs the
  Trunk record's 0. UI note: undo/redo rebuilds the list in place — re-read the tree on Changed.
- Waterfall/analyze (Phase 13): GST field units/formats; GWF/PWF ON/OFF values (1/0 sent), FFT
  value range, and whether PWF start/stop is acknowledged; JPM WF_MODE index ("0" sent); analyze
  frequency units (assumed 100 Hz); band-scope span/step tables (garbled in the spec text);
  LCN Finder accuracy digit meanings; activity-log line format. AST RAW_DATA_OUTPUT is
  deliberately not offered (binary over USB would break text framing).
- Unit IDs (Phase 10): the spec lists `U_Id` on ConvFrequency/SrchFrequency/discovery elements
  but NOT on TGID, so talkgroup hits may never carry a unit ID. Placement of exported `UnitIds`
  lines in a favorites file (written right after the Trunk line) must be checked against a
  Sentinel-written file; the 64-char name limit comes from the remote-command spec.
- Alerts (Phase 11): untested against a live ntfy server or MQTT broker; Home Assistant config is
  not re-sent on HA restart (relies on retained discovery messages).
- Map (Phase 9): how the radio interprets `[Rectangle]` records / "Rectangles" location type;
  mouse drag/pan/zoom only checked via unit-tested math, not real pointer input.
- Importers (Phase 7): RadioReference tag id → Uniden FuncTagId used 1:1 (two samples agree, not
  proven); RR's NAC tone text form ("293 NAC" assumed); LTR TGID layout; NXDN RAN meaning; whether
  the SDS follows Hytera XPT / Capacity Max / NXDN Type D / LTR MultiNet-Passport (imported with a
  warning); writing "Sprinter"/"Narrow" band types; reverse DCS polarity (no file column). RR test
  fixtures for subcat freqs and modes are hand-built. RR fixtures trimmed from dsd-neo are
  GPL-3.0-or-later (compatible) and credited in the test files.
- RepeaterBook (Phase 7): the API page (repeaterbook.com/wiki/doku.php?id=api, read 2026-10-18) shows
  NO JSON key names or sample reply — keys come from QDMR, CHIRP and the "repeaterbook" Python package
  (see `RbFields`). Only that package shows State ID, Country, Precise, FM Bandwidth (" kHz" form),
  NXDN, APCO P-25, P-25 NAC, M17, Tetra, Last Update; no source shows an NXDN RAN key in the JSON (the
  CSV export has one), so NXDN channels usually import with no RAN. Unverified: `county` parameter
  value form (sent without " County"), city search, tone text forms ("100.0", "D023", "CSQ",
  "Restricted" — CHIRP's parse_tone), "On-air" status spelling, the error-body shape, whether 429
  carries Retry-After, and the 60 s → 15 min back-off (our own choice; limits are unpublished). No
  live call has been made: SDS Studio is not yet an approved app, so no token exists. ZIP search is
  a state query filtered by distance (the API has no lat/lon parameter); RepeaterBook's terms list
  "nearby repeater discovery tools" as generally not authorized — confirm with RepeaterBook when
  applying. The department reach (default 25 mi) is the user's estimate, not data.
- Station server (Phase 14): hold/next on talkgroups in ID Search mode (GSI doesn't say which mode;
  sends TGID with the index); the `CCHIT` target keyword; whether a serial ErrorReceived should force
  a reconnect (it currently does). Volume/squelch are read-only — the v1.02 spec has no set command.
- Installers (Phase 16): SDS100/SDS200 USB product IDs are unpublished (usb.ids lacks them), so
  the udev rule matches Uniden vendor 1965 for any product — narrow it after running `lsusb` with
  each radio. SDS200 now read from Windows (front 001A, back 0019 — see "Verified on a real radio");
  the SDS100's ID is still unknown, so the rule stays broad until both are known. That the radios enumerate as /dev/ttyACM* in Serial mode. Windows/macOS installers,
  .rpm install, and signing are verified only in CI/structurally, not on real machines — including
  make-macos-app.sh's ad-hoc `codesign --force --deep --sign -` and the hdiutil DMG's /Applications
  link. The SDS200's menu path to its IP address is unverified, so the setup script and guides
  point to "the network settings menu" and the manual instead of naming menu items.
- Rig link (Phase 15): Hamlib has no narrow-FM mode, so NFM tunes as FM with the rig's default
  passband.
- Card-to-card sync (`CardSync`, `sds sync`): not yet run on Jim's SDS100 card or put in either radio
  — tested on synthetic cards and on a copy of the SDS200 card synced to a synthetic SDS100 profile.
  Unverified: that each radio accepts list files written by the other model unchanged (the spec says
  favorites are one shared format, header `TargetModel BCDx36HP`); how a radio handles a favorites-
  list quick key used twice in f_list.cfg (sync only warns); where LimitSearch/ToneOut/CloseCall
  lines belong when a target profile.cfg had none (they are appended before trailing blank lines).
  Design choice, not a spec fact: f_list.cfg UserName/Quick key/NumberTag sync; LocationControl,
  Monitor, Startup keys and S-Qkey_00..99 stay per radio (see the CardSync class comment).
- Backup browser / restore (`CardBackups`, `sds backups`/`sds restore`): restoring a whole favorites
  backup deletes list files made since (they go into the safety backup first); not yet checked in a
  radio after a restore.
- Trip planner (Map tab → Trip, `sds trip`): checked on a real card only as a search (60098 → 53703
  finds STARCOM21 and WISCOM; a travel list built from all 157 hits validates) — no travel list has
  yet been loaded into an SDS100/SDS200 and scanned on the road. Unverified: that a list with
  LocationControl On and Quick key Off is scanned with no further setup; how location control treats
  a department with no location (SDS Studio copies a system's unlocated departments along with its
  matched sites); the state-by-nearest-ZIP-center rule and its 15-mile margin (a heuristic; the
  ZIP table has centers, not boundaries); GPX files from real Garmin/phone exports (tested only
  with hand-written GPX 1.0/1.1). The route is straight great-circle lines between stops, not roads.
- ICS 214 export (Activity tab, `sds export-ics214`): layout and block labels follow FEMA's ICS 214
  v3.1 PDF (training.fema.gov); page 1 = 24 activity rows, continuation = 36 (counted on that PDF);
  long rows are paged at ~95 characters per printed row (an estimate). PDF goes through LibreOffice's
  "HTML (StarWriter)" import + writer_pdf_Export — measured only with LibreOffice 24.2 on Linux, not
  yet on Windows/macOS; the HTML page itself was checked in WebKit, not in Chrome/Edge/Safari.
- Database changes (Program tab "Check against database…", `sds db-changes`): the matching rules are
  SDS Studio's own (favorites carry no HPDB ids, so names, frequencies and TGIDs decide; a renamed
  department/site must keep half its frequencies; "nearby" new sites = tower inside the range circle
  of a site you have). Added talkgroups/channels/sites are copied like the Database tab copies them
  (HPDB lines verbatim, ids blanked) — not yet loaded on a radio after an Apply.
- Card folders (discovery import, card activity import, freshness — built 2026-10-18 from the File
  Spec text alone; Jim's card has these folders but EMPTY, so nothing here has a real sample):
  - Discovery: TAB-separated log lines (comma split is a fallback); the `RunInfo_C/T`,
    `Summary_C/T_Log`, `Detail_C/T_Log` column orders; channel folder names
    `<Hz>_<MOD>_<tone>` with tone strings C67.0/D023/N<hex>/ColorCode0/RAN0/Area0/CommonID1/None
    (spec's "Discovery folder name String" column); trunk folders `<TGID>_<suffix>` — the suffix
    ("A" in `125_A`) is undocumented and only shown; discovery WAV names taken as drawn,
    `ss-mm-hh_DD-MM-YYYY.wav` (reverse of every other recording name; both orders accepted);
    Detail "Color Code=1" vs Summary "ColorCode=1" spellings; ",L/O" tone-lockout suffix (added to
    favorites as a plain tone with a note). Discovered names are "Disc 154.4150" / "Disc TG 125"
    unless the log gives a database name.
  - Activity logs: the LINE FORMAT IS NOT IN THE SPEC (only `YYYY-MM-DD_hh-mm-ss_SystemName.log`).
    Read on the assumption that lines follow the remote spec's `AST,ACTIVITY_LOG` layout (time
    `MM/DD/YYYY hh:mm:ss`, Data, Message, `Tid:`/`Gad:`/`Uid:`/`Sad:` descriptions); only lines with
    a time and a talkgroup become hits (zero length); everything else is reported as skipped.
  - Recordings: user_rec folder names decoded as the spec's hexadecimal FAT time stamp — its example
    "4D786CA" has lost a digit (2018-11-24 13:37:24 = 0x4D786CAC; the 7-digit text decodes to 1982)
    and its C sample parses with base 10 (a bug; parsed as hex here). The WAV encoding of card
    recordings is unknown: anything but 16-bit PCM is still copied but can't be played in the app.
    What fills `alert/` and `inner_rec/` is inferred (alert recordings; replay recordings).
  - scanner.inf column order Model/ESN/F_Ver/R_Ver/Reserve/Zip_Ver/City_Ver/WiFi_Ver/SCPU_Ver is
    CONFIRMED on Jim's SDS200 (F_Ver has a trailing space, trimmed); table versions also come from
    the `ZipTable_Vx_xx_xx.dat` / `CityTable_…` names. Uniden's database download service is
    undocumented and deliberately not used — the Database tab and `sds card-info` point to Sentinel.

## NuGet Packages (list here BEFORE adding — see "What NOT to do")
- Avalonia 12.x (Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Fonts.Inter),
  CommunityToolkit.Mvvm — UI.
- System.IO.Ports — USB serial (Protocol).
- xunit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk, coverlet.collector — tests.
- Microsoft.Data.Sqlite 10.0.13 + SQLitePCLRaw.lib.e_sqlite3 3.53.3 (CVE-2025-6965 pin; Services,
  Phase 10 activity store). A test asserts the loaded native SQLite is >= 3.50.2.
- MQTTnet 5.2.0.1603 (Services, Phase 11 MQTT / Home Assistant). MQTTnet.Server is NOT added;
  an in-process broker test would need it (test project only).
- NAudio 3.2.0 + NAudio.Wasapi 3.2.0 (Services, Phase 12 Windows audio output). NAudio.Wasapi is
  required because NAudio 3.x ships no playback classes for a plain net10.0 target.
- Whisper.net 1.9.1 + Whisper.net.Runtime 1.9.1 (Services, Phase 12 optional offline transcription;
  the user supplies the ggml model file — the app never downloads models).
- Map (Phase 9) — DECIDED 2026-10-18: custom-drawn MapControl, NO package. Mapsui.Avalonia12 5.1.0
  exists but pins a PREVIEW SkiaSharp (3.119.4-preview) beside Avalonia's own and adds ~15
  transitive packages. OSM tiles follow the OSM tile usage policy (identifying User-Agent, cache
  headers honored with a 7-day floor, ETag revalidation, no prefetch, attribution always drawn).
- ASP.NET Core (Phase 14) is a shared-framework reference, not a NuGet package. DECIDED 2026-10-18:
  used instead of IcomRigControl's hand-rolled TcpListener server for correct HTTP/WebSocket/TLS
  and SIGTERM handling; cost: the Pi needs aspnetcore-runtime-10.0 or a self-contained build.

## What NOT to do
- Do not implement features out of phase order without explicit instruction.
- Do not add NuGet packages without listing them here first.
- Do not claim support for any scanner other than the SDS100 and SDS200.
- Do not rebuild an `.hpd` line from typed fields — edit columns in place.
- Do not write to a card without the backup and the `app_data.cfg` delete.
- Do not redistribute Uniden's HPDB data files or bundle them in the repo or installers.
- Do not put protocol or file-format logic in ViewModels, the CLI, or the server.
- Do not put UI code in Core, Protocol, or Services.
- Do not use Thread.Sleep — use Task.Delay with a CancellationToken.
- Do not swallow exceptions silently — log and surface them.
- Do not hardcode ports, hosts, or serial port names — read from settings/arguments.
- Do not store credentials/tokens in plain text in source-controlled files.
- Do not expose the SDS200 UDP control port or the web remote beyond a trusted LAN/VPN, and never
  run the web remote with an empty token.
- Do not use Avalonia's CheckBox — use ToggleButton.
- Do not write a ToggleButton style block with only some of the three required selectors.
- Do not use a single tight fixed delay in a test that relays through background tasks/sockets.
- Do not mark a phase COMPLETE without updating UserManual.md in the same commit.
- Do not trust a large paste/write without checking size and both ends of the file.
- Do not begin a UI redesign pass without first getting the user's input.

## Key References
- Uniden SDS100/150/200 File Specification v2.00 (2025-11-27):
  info.uniden.com/twiki/pub/UnidenMan4/SDS100FirmwareUpdate/SDS_Series_File_Specification_V2_00.pdf
- Uniden SDS100/SDS200 Remote Command Specification v1.02 (2023-12-22):
  info.uniden.com/twiki/pub/UnidenMan4/SDS200FirmwareUpdate/SDS200_RemoteCommand_Specification_V1_02.pdf
- Uniden SDS200 RTSP audio trace (official): info.uniden.com/twiki/pub/UnidenMan4/SDS200FirmwareUpdate/RTSP.pdf
- SDS200 network control UDP port 50536: pypi.org/project/sds200 (community library).
- Avalonia 12 rendering bug tracking: github.com/AvaloniaUI/Avalonia/issues/20726
- SQLitePCLRaw CVE tracking: github.com/advisories/GHSA-2m69-gcr7-jv3q

## Related Projects
- IcomRigControl (KE4CON) — the template for this project's standards, layering, docs pipeline,
  and installers. Separate app; no shared code.
- FieldCommand IMS (KE4CON) — incident management. Separate app. ICS-205 import/export here is a
  file-format exchange only, not an integration.
- Uniden Sentinel and ARC536 — the programs SDS Studio improves on; feature-parity reference only.

## Session Start Checklist
1. Read this file.
2. Run `dotnet build SdsStudio.slnx` and `dotnet test SdsStudio.slnx` before changing anything.
3. Confirm which Phase is active and that the layer being touched matches it.
4. Do not refactor other layers unless the current Phase requires it.
5. When completing a phase, update UserManual.md in the same commit.
6. Never use CheckBox in new UI — ToggleButton with the full three-selector style set.
7. For any platform-specific service, grep every construction site.
8. For tests relaying through background tasks/sockets, use generous timeouts or polling.
9. Before committing, read the message back against `git diff --cached --stat`.

## Deployment Targets
Desktop: Windows 10/11 (primary dev machine), macOS (Apple Silicon + Intel), Linux x64.
Headless station server: Raspberry Pi 4/5, 2 GB minimum (4 GB with transcription off;
8 GB Pi 5 recommended with transcription on). Storage: 32 GB+ microSD (A2) or SSD for recordings.

---

## Documentation & Installer Standards

These apply to **every** user-facing document (installation guide, user manual, programming guide, README) and **every** installer / setup script in this repo. Locked house standards.

### Audience & voice
- Assume a **lazy, non-technical reader**: does the least effort, won't read ahead, copy-pastes literally.
- **Plain, simple, layman's language**; short sentences. Detailed but easy to follow.
- **Spell out every step and click**; name the exact button/menu/field label. Say **what the reader will see** after each action.
- **Front-load a short "In a nutshell" / "Quick version" summary** at the top of each document and each chapter, so a skimmer still succeeds.
- **Define every acronym in full on first use** — e.g. "Application Programming Interface (API)" — then use the short form.
- **Never use a placeholder a reader might type literally** (e.g. `SERVER-IP`). Tell them to substitute their real value and give a concrete example.
- **Anticipate common errors** and say exactly what to do about each.
- **Length is not a concern — thoroughness is.** Never trade completeness for brevity.
- **American English spelling** (color, center, meters).

### User manuals — depth standard (the APRS-Command User Manual is the benchmark)
- Roughly **1,500–1,800 words and ~33 content blocks per chapter**.
- **Name every UI element exactly**; **tabulate every field / column / option** with a plain-language "what it means".
- Use sub-sections for variations/edge cases; **end every feature chapter with a Troubleshooting section** (symptom → fix).
- Include dedicated **reference chapters**: Troubleshooting & FAQ, Glossary, Keyboard Shortcuts, Menu/Navigation Reference (and Licenses & Credits where relevant).
- **Ground every step in the real application UI / source** — read the actual screens; never guess a label.

### Installation guides — standard (the OpenTrack Installation Guide is the model)
- Lead with a short **"In a nutshell"** summary of the whole install (download → run → answer prompts → done).
- **Spell out every click**, name exact buttons/menus, and say **what the reader will see** after each step.
- **Automate first:** the primary path is a **one-command setup script** with **interactive prompts** (Enter accepts each default); keep by-hand steps only as a clearly-marked fallback.
- Never use a literal placeholder (e.g. `SERVER-IP`) in a step — tell the reader to use their real value with a concrete example (`http://192.168.1.50:5035`).
- Remove tricks that cause failures (e.g. "drag the folder into the window" instead of typing a path); use the real folder/file names.
- Cover **every operating system** the product supports (e.g. Windows and macOS), each spelled out.
- End with a **Troubleshooting** section (symptom → fix) and a backups / keeping-it-running note where relevant.

### Programming guides — standard (the APRS-Command / OpenTrack Programming Guide is the model)
- A developer / maintainer book that explains **how AND why** the code works — plain enough for a curious non-programmer to follow, deep enough for a maintainer.
- Every section answers **What it does → Why it was built this way → How it works**.
- **Define jargon inline** with a "Jargon, in plain words" callout; open each chapter with a "What This Is / What It Is For" and a one-sentence-version callout; close with "Why It Matters / Design Takeaways" and a **maintainer's rule** callout.
- **Ground every claim in the real source** — read the actual files and quote exact code excerpts; never invent class names, methods, or paths.
- Built on the same per-chapter-JSON pipeline (Markdown is the living source of truth). No screenshots — it is a code book.

### Installers / setup
- **Automate as much as possible**: a **one-command setup script** with **interactive prompts** whose defaults are accepted by pressing **Enter**. The fewer chances to fail installing, the better.

### House doc pipeline
- Navy + gold python-docx house style (`style.py`). **Markdown is the living source of truth**; the styled `.docx` / PDF is generated from **per-chapter JSON** (`chapters/*.json` + a `build.py`) — the same pipeline as the APRS-Command manual and the OpenTrack guides.
- Each project ships three core documents: **Installation Guide, User Manual, Programming Guide.**
- **Every guide is published as both .docx and a printable .pdf** in `docs/published/` (Jim prints
  them — 2026-10-18). Each `build.py` writes the PDF automatically through
  `docs/docs_generators/make_pdf.py`, which fills in the Contents page with real page numbers (a
  plain `soffice --convert-to pdf` leaves it empty). Engine (2026-11-08): **Microsoft Word on
  Windows** when installed (`word_pdf.ps1` — never saves the .docx; always `Quit([ref]0)`), else
  LibreOffice over UNO; `PDF_ENGINE=word|libreoffice` overrides. Word's page breaks differ from
  LibreOffice's, so rebuild all three guides with the same engine. Rebuild all PDFs with
  `python docs/docs_generators/make_pdf.py`. Commit the .pdf with its .docx, always together.
- **Hardware test checklist** (`docs/test-checklist/`): printable SDS100/SDS200 test sheets, one PDF
  per OS (Windows, macOS, Linux, Raspberry Pi station) plus a combined one, in `docs/published/
  SdsStudio_Test_Checklist_*.pdf`. The items live in `checklist_data.py`; `python
  docs/test-checklist/build.py` prints them to PDF with headless Chromium via Playwright — on
  Windows the installed Microsoft Edge, so only `pip install playwright` is needed (no browser
  download); `CHECKLIST_BROWSER=msedge|chrome|chromium` overrides. **Update the
  checklist in the same commit whenever a feature, UI label, message, command or install step
  changes**, and keep its ★ items in step with "Unverified on hardware" above — the build fails if a
  ★ item's quoted CLAUDE.md line no longer exists (move settled lines to "Verified", then drop the ★).
