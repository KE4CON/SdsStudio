# SDS Studio — Findings Ledger

Every audit and test session, newest first, and what happened to each finding.
(KE4CON Engineering Standard — `standards/QA.md` and `standards/AUDIT-TRAIL.md`, §2.)

Status: ☑ fixed (names the regression test) · ◐ partial · ☐ open · ⏸ won't-fix (gives the reason).

## Adoption audit — KE4CON Engineering Standard v1.5.0 (2026-12-19)

Reviewed 9278fb7e98 against Engineering-Standards 6dca62e482 (Full). Confirmed the Claude import, version workflow, Git attributes, ignore file and change log. Updated the local copy from 1.4.1. This review covers repository setup. Product behavior remains unverified.

- ☐ Principles and audit trail. Record an independent source, relevant decision and observed result for the scenario below.
- ☐ Documentation. Run the existing rebuild and drift check. Check recovery steps against the current guide.
- ☐ QA and workflow. Confirm all three platform jobs on this revision.
- ☐ Distribution. Verify release evidence for applicable targets, including signing where required. Record any inapplicable gates with reasons.
- ☐ .NET. Check framework and package pins, cancellation and UI dispatch against STACK-DOTNET.md for applicable code.
- ☐ P17. Disconnect a scanner during a profile read. Confirm the saved profile survives and reconnecting cannot initiate a write. Record first use, repeat use and recovery by supported platform, including elapsed time, errors, prompts and help needed.

## Audit hooks

| Hook | SDS Studio |
|---|---|
| **Languages / stack** | C# .NET 10 + Avalonia 12. Layers: Core (SD-card files, HPDB) and Protocol (remote commands) → Services → Hosts (Desktop, `sds` CLI, station Server). Uniden SDS100 and SDS200 only. |
| **Build command** | `dotnet build SdsStudio.slnx` (zero warnings) |
| **Test command** | `dotnet test SdsStudio.slnx` (1,261 tests on 2026-12-12). Real-card tests: set `SDSSTUDIO_REAL_CARD` to a card copy. |
| **Coverage command** | `dotnet test SdsStudio.slnx --collect:"XPlat Code Coverage"` (coverlet.collector is referenced) |
| **Static analysis / lint** | .NET analyzers, nullable enabled; `shellcheck` on `scripts/*.sh` in CI |
| **Run / launch the app** | `dotnet run --project SdsStudio.Desktop`; `dotnet run --project SdsStudio.Cli -- help`; `dotnet run --project SdsStudio.Server -- --help` |
| **Input-parsing surfaces** (M3) | `.hpd`/`.cfg` favorites and profile files; HPDB state files and `ZipTable_*.dat`; `scanner.inf`; discovery logs, activity logs, recording folder names; remote-command response framing (`ResponseFramer`), GSI/PSI XML, waterfall/AST pushes; RTSP/SDP/RTP audio; CSV, CHIRP, ICS 205, RadioReference and RepeaterBook imports; GPX |
| **Reference oracle** (M2) | Uniden File Specification v2.00 and Remote Command Specification v1.02 (CLAUDE.md "Key References"); Uniden's RTSP.pdf trace; Sentinel-written files; real replies captured from Jim's SDS200 (CLAUDE.md "Verified on a real radio") |
| **Concurrency hot spots** (M5) | `ScannerClient` request/response matching; serial and UDP transports' receive events; `StationHost`/`StationScanner` polling loop; `LiveSession`; RTSP audio stream and recorder; alert engine (MQTT, ntfy); rig link; tile store |
| **Security-sensitive surfaces** (M6) | Station server web remote (token auth, HTTPS, WebSocket); SDS200 UDP control port; `secrets.json`; RadioReference/RepeaterBook credentials; file paths from card contents |
| **Real-world side effects** (P8) | Writes to the SD card (backup first, delete `app_data.cfg`); card sync and restore; radio commands that change state (hold, avoid, key presses, Quick Search Hold, jump, waterfall/analyze modes) |
| **Canonical spec / docs** (M9) | The Uniden specifications; CLAUDE.md; the generated guides (`docs/*/chapters/*.json`); the test checklist; `docs/CHANGELOG.md` |
| **Known-latent list** | CLAUDE.md "Unverified on hardware" |

---

## Candidates for the standard

Lessons from this project that may belong in the KE4CON Engineering Standard for every project
(`standards/ADOPTION.md`, "How the standard grows").

- ☑ **Test every "undo" command on the real device** — never assume from the specification that one
  command reverses another. Evidence: 2026-11-29, "scan" (JPM) did not release holds on the SDS200; the
  hold command itself was the on/off switch. General because: any program that controls hardware has
  undo-type commands (release, stop, unmute, restore).
- ☑ **A device with more than one port: probe every port and recognize the wrong one by its reply.**
  Evidence: 2026-11-08, the SDS200's back USB port answered `SDS100-SUB`, and the app reported a
  misleading timeout until it learned to recognize that reply. General because: radios, GPS units and
  modems often expose a second (helper/debug) port that enumerates just like the real one.
- ☑ **A drift guard must ignore date stamps.** Evidence: 2026-12-12, the guides' Markdown mirrors carry a
  "Generated <date>" line, so a plain diff (as in the standard's description) would fail every day; SDS
  Studio's `build_all.py --check` normalizes that line. General because: every project using the house
  pipeline has the same line.

All three were promoted to the standard in 1.1.0 (2026-12-12; Engineering-Standards PR #4): QA.md
"Testing against real hardware" and the date-masked drift guard (WORKFLOW.md, `templates/build_all.py`).

- ☐ **Word on a Mac makes the final PDFs too.** Evidence: 2026-12-27, Word for Mac 16.118.1 driven by
  `docs/docs_generators/word_pdf.applescript` produced PDFs with the real Segoe UI embedded. General because: every
  project uses the same PDF maker, and DOCUMENTATION.md says final files need Windows. Needs `make_pdf.py` and the
  new script in the standard's `templates/`.

---

## Sessions

### 2026-12-27 — Guides rebuilt with Word on Jim's Mac (PR #23)
- Method: all three guides built on the MacBook with Word for Mac 16.118.1, checklists with Google Chrome. The fonts
  inside each PDF were read back, the Contents page numbers were compared with the pages the chapters start on, and
  sample pages were looked at.
- Result: Installation Guide 81 pages, Programming Guide 234, User Manual 231. Segoe UI is embedded in all three, all
  666 Contents entries point to the right page, and no page is blank.
- ☑ The published PDFs and checklists were out of date since PR #20 and #21. Rebuilt.
- ☑ The Linux and Pi setup command in the guides could not install anything: with only a pre-release published,
  GitHub's "latest release" answers 404. The guides and checklists now name the version.
- ☐ In that case the setup script says "Could not reach GitHub", which is misleading. The script was not changed here.
- ☐ When the first finished release is out, take `--version 0.9.0-beta.1` and the "not available yet" boxes out of the
  Installation Guide (Chapters 1 to 5, 8 and 9) and the checklists.
- ☐ An SDS200 cabled straight to a Pi: test checklist, Raspberry Pi section 2.
- ☐ Still old: the four live-*.png pictures and web-remote-preview.png (see the PR #20 and #21 entries).

### 2026-12-27 — SoX on Jim's Mac (PR #22)
- Method: SoX 14.4.2 installed with Homebrew on the MacBook (Apple Silicon). The program's own macOS sound output was
  started twice: with Terminal's PATH, and with the short PATH an app opened from Finder gets.
- ☑ With Finder's PATH, "Could not start SoX 'play'" although SoX was installed. Fixed: `MacStreamOutput.FindPlayer`
  also looks in the Homebrew and MacPorts folders. Test: `Mac_player_is_found_when_the_app_is_opened_from_Finder`.
- ☐ Nobody has yet confirmed by ear that sound from a real SDS200 is clear on this Mac.

### 2026-12-27 — The desktop program through a station (PR #21)
- Method: MacBook (macOS), the real main window (its own temporary settings folder) connected to the real
  `sdsstudio-server` with a simulated SDS200 behind it. No scanner or Pi was involved, and both programs ran on
  one computer, so Wi-Fi delay and dropouts were not tried.
- Result: a wrong token was refused in plain words; then status, a department hold and its release, the waterfall
  and the audio connection all worked through the station. Speaker output was not heard: this Mac has no SoX.
- Tests: `StationRelayTests` (exact replies, shared status polling, refused commands, time-outs, waterfall sharing,
  lost scanner and lost station, wrong token, HTTPS, sound, and the Live tab from Connect to Disconnect).
- ☐ Real SDS200 and Raspberry Pi over Wi-Fi: test checklist section 16, the Station steps.
- ☐ The four live-*.png pictures predate the **Station** choice. They need Jim's SDS200 (marked retake).
- ☐ The published PDFs and checklists were not rebuilt (final files are built on Windows).

### 2026-12-27 — Shared station audio (PR #20)
- Method: MacBook (macOS), the real `sdsstudio-server`, a simulated SDS200 (UDP commands plus an RTSP/RTP server
  sending a 440 Hz tone, one second on, one second off), and the web page in a Chromium browser. No scanner, Pi or
  phone was involved.
- Result: a sound meter in the page read the tone at the level sent (0.24 of full scale), on and off each second,
  with 0 gaps between 151 pieces. After the server was stopped and restarted, the sound came back with no tap.
- Tests: `StationAudioTests` (one scanner connection for many listeners, release after the last one leaves, slow
  listener, refusals, shutdown).
- ☐ Real SDS200, Raspberry Pi, iPhone and Android: test checklist section 16, the Listen steps.
- ☐ web-remote-preview.png predates the Listen button. Retake it on Linux or WSL: `python docs/screenshots/capture.py
  web-remote-preview.png`.
- ☐ The published PDFs and checklists were not rebuilt (final files are built on Windows).

### 2026-12-15 — Web remote picture; every AUTO picture scripted (PR #18)
- ☑ web-remote-preview.png never existed (the User Manual showed a placeholder; its path also pointed at
  docs/internal/ instead of docs/internal/screenshots/, and the Installation Guide had a text placeholder).
  capture.py's new `web_remote` scene runs the real sdsstudio-server on 127.0.0.1 (throw-away HOME, a
  placeholder scanner on a serial port that doesn't exist) and a 390x844 headless browser at scale 2
  whose /api and /ws answers come from `docs/screenshots/scene-data/web-remote.json`; it clicks Scan so the
  confirmation shows. Needs Python Playwright. Both guides now use the picture.
- ☑ live.png and import-radioreference-report.png (no guide used them) removed from the shot list and repo.
- Result: 45 of 45 AUTO pictures are made by capture.py (3 trip pictures to retake on the owner's computer
  for street maps); 4 LIVE pictures remain the owner's.

### 2026-12-14 — Engineering Standard 1.4.1 (PR #17)

Compared the 1.4.0 copy at `51b7202` with the shared standard. Checked the 12 generated files against `sync_standard.py` output from Engineering-Standards commit `5cca288`. This check covers the standards files only. Application behavior was outside its scope.

### 2026-12-14 — Trip planner pictures (batch 6, PR #16)
- ☑ The trip/ZIP pictures' made-up card existed only in an old scratch folder. Rebuilt as
  `docs/screenshots/scene-data/make_trip_card.py` → `trip-card/` (HPDB + ZipTable, formats from the test
  fixtures SyntheticHpdb and ZipTableFixture; real positions Woodstock IL → Madison WI, invented names).
  The four-stop trip finds the same 9 systems over 72.8 miles as the October picture.
- ☑ Scripted: trip-1-results, trip-2-create-travel-list, trip-3-list-created, trip-4-click-map-stops,
  database-zip-search. New screenshot-mode options: `--step` (an ordered list of sets, commands — awaited —
  and one-argument method calls such as `Map.Trip.AddPoint(42.3148,-88.4481)`) and `--online-map`.
  Test: `ScreenshotModeTests` (6).
- ◐ Street maps (owner's decision, CLAUDE.md 2026-12-14): the committed trip pictures show the grid only,
  because tile.openstreetmap.org is blocked in the cloud session; retake trip-1, trip-3 and trip-4 on the
  owner's computer for street maps. Not checked here how they look with tiles.
- Remaining: web-remote-preview.png (never existed); live.png and import-radioreference-report.png are
  unused rows.

### 2026-12-14 — Guide pictures, batch 5 (PR #15)
- ◐ Scripted now: import-radioreference, import-repeaterbook, import-repeaterbook-results,
  import-repeaterbook-report. New screenshot-mode options `--repeaterbook-results` (a saved export shown as
  results) and `--radioreference-replies` (`Preview/RadioReferenceReplay.cs` replays the saved test replies);
  `--set`/`--set-after` can name a list item by its text (`Systems[SARA Network].IsSelected=true`).
  Test: `ScreenshotModeTests` (6).
- ⏸ live.png and import-radioreference-report.png are AUTO rows no guide uses; left unscripted (the Live
  chapter uses the LIVE pictures from the real radio).
- ◐ Still to do: trip-1..4 and database-zip-search need the made-up "Prairie State" card rebuilt (HPDB + ZIP
  table); the old pictures also show OpenStreetMap tiles, which screenshot mode turns off (the picture
  would show the grid only) — owner to decide. web-remote-preview.png has never existed.

### 2026-12-13 — Guide pictures, batch 4 (PR #14)
- ◐ 12 AUTO pictures still need a scene (was 20). Scripted now: bulk-edit, import-menu-repeaterbook,
  database-header-freshness, backups-compare, backups-restore-confirm, backups-restore-report,
  copy-to-card-preview, copy-to-card-report. New screenshot-mode steps: `--tree`, `--open-menu`,
  `--then-click`; `--set`/`--run` follow dotted paths and `--set` picks a drop-down choice by its text.
  capture.py: `hpdb_age_days`, `home_folders`; made-up cards in `docs/screenshots/scene-data/backups-card`
  and `sync-target-card`. Test: `ScreenshotModeTests` (6).
- ☑ An open drop-down menu was not in the picture (menus are separate windows on Linux). Screenshot mode now
  draws pop-ups inside the window (X11 `OverlayPopups`). Side effect found by retaking every picture: the
  tooltip under the resting mouse pointer appeared in quick-key-planner.png; tooltips are now off in
  screenshot mode, and a full retake changes only pictures with dates or throw-away folder names in them.
- ◐ trip-1..4 and database-zip-search were taken on a made-up card ("Prairie State", "Harbor City") that
  only ever existed in a scratch folder; it must be rebuilt (HPDB + ZIP table) before they can be scripted.
  import-radioreference* and import-repeaterbook* need fake web-service replies; live.png needs a radio
  (or a fake one); web-remote-preview.png has never existed.

### 2026-12-13 — Guide pictures of pop-up windows (batch 3, PR #13)
- ◐ 20 AUTO pictures still need a scene (was 29). Scripted now: export-ics205, export-ics214, import-chirp,
  import-ics205, discovery-window, discovery-window-read-report, activity-import-from-card-report,
  db-changes, db-changes-applied. New screenshot-mode steps on the pop-up: `--click` on a drop-down menu
  choice, `--set` (example field values), `--run` (a command, e.g. Import), multi-row `--select-row`,
  `--expand`, `--close-popup`. Tests: `ScreenshotModeTests` (6), `StartupArgsTests` (3),
  `ScreenshotSceneDataTests` (1).
- ☑ With `--set` given twice, the second value was opened as the card folder (only each switch's first
  value was skipped), so the export window saw no list ("0 channels"). Card-path rule moved to
  `StartupArgs.CardPath`. Test: `StartupArgsTests.A_repeated_switch_value_is_never_taken_for_the_card_path`.
- ☑ The pop-up pictures were full-screen grabs with the main window behind; they are now the pop-up alone,
  so their crop boxes are gone and the path boxes were re-measured.
- ☑ The db-changes pictures need a made-up database that only existed inside the tests; a copy lives in
  `docs/screenshots/scene-data/db-changes-card/` and `ScreenshotSceneDataTests` fails if it drifts.

### 2026-12-13 — More guide pictures made by the program (batch 2, PR #12)
- ◐ 29 AUTO pictures still need a scene (was 35). Scripted now: Scanner Settings' Custom search ranges and
  Fire tone-out (`--section`), the Alerts Rules tab (three example rules placed by the scene's `files`
  option), and the three Activity pictures (`--example-activity`: 220 made-up hits, a recording and
  transcripts, one unit name, only ever written to a NEW database in the throw-away home; `--select-row`;
  `--click`, which runs a button's command). Tests: `ScreenshotModeTests` (6, two new for the example
  history: same hits every time, all inside the last 7 days; refuses an existing database).
- ☑ Raising a button's Click event in screenshot mode did not run its bound command (the Export unit names
  box stayed shut); `--click` now executes the command. Seen on the retaken picture, fixed the same day.
- ☑ The Activity pictures were cropped to 1280x792 from the October size, which on the 1300x880 window cut
  off the paging buttons and the detail panel's edge; the crop is gone and the database path line is
  blanked instead.

### 2026-12-12 — Guide pictures made by the program (standard 1.3.2)
- ☑ Guide pictures were hand-kept screenshots from October and already stale (no Help button; Copy to
  another card, Backups, Check against database and Discovery missing from the toolbar). — Shot list
  (51 rows) + `docs/screenshots/capture.py` + the program's screenshot mode; 12 pictures retaken from the
  real program on the synthetic card. Test: `ScreenshotModeTests` (4).
- ◐ 35 AUTO pictures still need a scene (dialog windows and states such as "after an import"); they keep
  their October pictures and are listed by `capture.py --report`. 4 LIVE pictures need an SDS200 on the
  network. `web-remote-preview.png` (a phone browser on the web remote) is referenced but has never existed.
- ☑ The redaction boxes for the retaken pictures were measured on frame-included screen grabs; re-measured on
  the new window-only pictures and checked that every path is covered.
- ☑ Privacy: the program reads its activity database, recordings and tile cache from the user's own
  folders, so a capture on the owner's computer could have put his real hits into a picture. — capture.py
  runs only on Linux with HOME/XDG pointed at a throw-away folder (checked: Preferences shows the temp path).
- Candidate for the standard: "a capture command must isolate the program from the owner's data (Linux:
  HOME/XDG; refuse where that is impossible)" — add to standard 1.3.3.
- Not covered: Map tiles (this machine cannot download them, so the Map picture shows the offline grid —
  retake on a computer with internet); not run on Windows or macOS.

### 2026-12-12 — Web manuals and the Help button (standard 1.3.0)
- ☑ Manuals only as Word/PDF (hundreds of pages; DOCUMENTATION.md 1.3.0 asks for an always-current web
  page). — `docs/build_reader.py` + `.github/workflows/pages.yml` from the standard's templates; checked
  locally (3 guides + Change Log, 3 PDF links). Not yet seen live: needs the owner's one-time Pages setting.
- ☑ No visible way from the program to its manual. — **Help ▾** button in the main window (User Manual
  (online), What's new, About SDS Studio) and a User Manual button in Preferences → About. Test:
  `HelpMenuTests` (4). Seen in the running app under Xvfb on Linux; the drop-down itself was not clicked.

### 2026-12-12 — Pre-publication history scan (before making the repository public)
Scope: all 101 commits — every file ever added, blobs over 3 MB, secret patterns in every added line,
password/token literals, signing specifics, emails and phone numbers. Not covered: image contents.
- ☑ Signing account, certificate profile, endpoint and local signer path named in `build/sign-windows.ps1`
  and `release.yml` — removed from the current files (DISTRIBUTION.md). Older commits still show them;
  accepted (names, not credentials — owner decision 2026-12-12). Test: shim run with no setting (skips,
  exit 0) and with `SIGN_SCRIPT` / `SIGNING_DIR` pointing at a stand-in signer (delegates).
- ☑ Test fixtures (HPDB, favorites, ZIP/City tables) are synthetic ("Alpha County", empty tables) — no Uniden
  data or real card copy was ever committed.
- ☑ Passwords/tokens in history are test values only (`hunter2`, `s3cret-Pa55`, `rbuapp_TESTTOKEN`).
- ⏸ Owner's email in older commit metadata — accepted (owner decision 2026-12-12); GitHub's "keep my email
  private" setting covers future commits.

### 2026-12-12 — Adoption audit: KE4CON Engineering Standard 1.0.0 (synced to 1.0.1 in the same PR) (M0, M0b, M9 against the standard)
Scope: the whole repository against every document of the standard. Not covered: a full M1 multi-lens
code audit (not run in this session).

Baseline before changes: build 0 warnings, 0 errors; 1,261 tests pass. M0b: `dotnet list package
--vulnerable --include-transitive` — no vulnerable packages in any of the 7 projects.

- ☑ **No changelog** (AUDIT-TRAIL §1) — `docs/CHANGELOG.md` added, with the history so far.
- ☑ **No findings ledger** (AUDIT-TRAIL §2) — this file.
- ☑ **No single docs rebuild command and no drift guard** (WORKFLOW §5) — `docs/build_all.py` (`--no-pdf`,
  `--check`) and the CI job `docs-drift`. Proven to catch drift: a deliberate edit to a chapter made
  `--check` fail (exit 1, naming the User Manual mirror); reverted.
- ☑ **Timing/socket tests ran in the parallel pool** (QA "Keeping tests trustworthy") — the `SerialIo`
  collection (`SdsStudio.Tests/Support/SerialIoCollection.cs`) now holds the 17 test classes that use real
  sockets, background loops or timed waits. Three consecutive full runs: 1,261/1,261 each (13 s, was 6 s).
- ☑ **CLAUDE.md did not reference the standard** — section added and duplicated general rules trimmed;
  project-specific rules kept.
- ☑ **No check that the standard copy is current** — `.github/workflows/standard-check.yml`.
- ☐ **The change log is not yet published as .docx/.pdf** (WORKFLOW §5 manifest) — needs a changelog
  builder (`docs/changelog/build.py`) on the house pipeline.
- ☐ **The desktop app does not label unconfirmed controls** (PRINCIPLES P5, the honesty gate) — the
  manuals and CLAUDE.md say what is unverified, but the screens do not (e.g. waterfall/analyze modes, key
  long-press/hold, the audio stream on Windows/macOS). Needs a UI decision with Jim (P14) before changing
  screens.
- ☐ **No in-CI fuzzer** (QA M3) over the input-parsing surfaces listed above — the `.hpd` parser and
  `ResponseFramer` first.
- ☐ **No coverage report has been run** (QA M8) — coverlet is referenced; run once and attack the
  uncovered error paths.
- ☐ **No secret scan over the history** (QA M0b) — `gitleaks` was not available in this session.
- ☐ **PDF engine** — the User Manual and Programming Guide PDFs were last built with LibreOffice; the
  standard builds with Word on Windows. Rebuild all three guides on the Windows laptop
  (`python docs/build_all.py`) so their page breaks match.
- ☑ **Two user manuals** (the short hand-written root `UserManual.md` beside the generated full manual —
  every change written twice, the short one outside the drift guard) — Jim decided 2026-12-12 to retire
  `UserManual.md`; the generated User Manual is the only manual. Decision recorded in CLAUDE.md.
- ☑ **A stale copy of IcomRigControl's audit catalog** (`docs/internal/audit/AUDIT_METHODS.md`, copied in
  Phase 3 with IcomRigControl's own hooks and findings ledger) — removed; replaced by `standards/QA.md`
  and this ledger.
- ☑ **Cross-project content** (Jim: "keep the projects separate") — sweep of all tracked files: no
  IcomRigControl files remain; ~25 comments and Programming Guide passages that cited IcomRigControl were
  reworded to cite the standard; `docs_generators/style.py` no longer says to keep it in sync with
  IcomRigControl. Kept on purpose: the rule that the rig link shares no code with IcomRigControl, and the
  Related Projects entry saying the apps are separate. History entries (this ledger, the changelog) keep
  their wording.
- ☑ **Flaky test found by this PR's CI** — `LiveViewModelTests.A_replaced_live_session_is_resubscribed`
  failed on the macOS runner (timed out waiting for a hit): it held the fake transmission for a bare
  300 ms, racing the 100 ms status poll. Fixed: it now waits until the card shows RX before ending the
  transmission (the same pattern its sibling test already used). All other fake-transmission tests
  checked — they already wait for the observed state. Live tests 5/5 and the full suite pass locally.
- ☐ **A cheat-sheet chapter in the full User Manual** — Jim's idea (2026-12-12), not scheduled.

### 2026-11-29 — M12 Real-endpoint (Jim's SDS200, firmware 1.27.00, Windows laptop, front USB = COM6)
Scope: the `KEY`, `PSI`, `QSH`, `HLD`, `JPM` commands and `sds status`.
- ☑ **"scan" (JPM) did not release holds** — fixed: station action `release` re-sends HLD for a held
  level; `scan` releases held levels before JPM (PR #2). Tests:
  `StationHostTests.Release_sends_hld_again_only_for_a_held_level`,
  `StationHostTests.Scan_releases_every_held_level_before_jumping_to_scan`. Confirmed on the radio.
- ☑ `PSI,<ms>` is milliseconds; QSH is 100 Hz units — confirmed, moved to CLAUDE.md "Verified".
- ☐ How long press (L) and hold (H) differ from press (P) — Func behaves the same for all three; needs a
  key whose long press has its own action.

### 2026-11-08 — M12 Real-endpoint (Jim's SDS200, firmware 1.27.00, Windows 11)
Scope: USB connection on both of the SDS200's USB ports; card re-copied after the firmware update.
- ☑ **The back USB port gave a misleading "did not answer" error** — it reaches a helper chip answering
  `SDS100-SUB`. `ScannerClient` now raises `HelperProcessorPortException` ("move the USB cable … to the
  FRONT USB port") and `StationScanner` stops polling (PR #2). Tests:
  `ProtocolTests.Helper_processor_port_is_recognized_not_timed_out`,
  `StationHostTests.Helper_processor_port_reports_the_front_port_and_never_polls`.
- ☑ Real-card tests updated for firmware 1.27.00; all 21 pass on the new copy.

### 2026-10-18 — M2 Oracle against a real SDS200 card (copy, firmware 1.26.01)
Scope: every `.hpd`/`.cfg`/`.avd`/`.inf` file on the card (77 files, ~57 MB).
- ☑ All 77 files round-trip byte-for-byte (`RealCardTests`).
- ☑ Not in the specification, found on the card and handled: StateId 0 `_MultipleStates`, `CountyId=0` for
  statewide systems, the ZIP table record layout. Details in CLAUDE.md "Verified on a real card".

### 2026-10-18 — M1 review and flaky-test fix (before the standard existed)
- ☑ Review findings across core, services, protocol and hosts — fixed in `feat/fix-bugs` (see that merge).
- ☑ Flaky LCN monitor/finder test — now polls for push events and is order-independent.
- ☑ A 500 ms fake-transport timeout flaked under full-suite load — raised to 5 s (CLAUDE.md coding standards).
