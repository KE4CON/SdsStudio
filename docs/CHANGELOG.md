# SDS Studio — Change Log

A running list of changes, newest first, so you can see at a glance what was done and when. Each entry
notes the pull request (PR) it landed in, so it can always be traced back in the git history.
(KE4CON Engineering Standard — `standards/AUDIT-TRAIL.md`, §1.)

---

## 2026-12-27

### Guides rebuilt, with steps for the test release and a scanner cabled to the Pi (PR #23)

- The Word files, PDFs and printed test checklists now include listening through the station and using the full
  program through it. They had not been rebuilt since those features were added.
- The Installation Guide's Linux and Raspberry Pi commands now name the first test release, 0.9.0-beta.1. Without
  that ending the setup finds nothing to install. The Windows and Mac chapters say that their installers are not
  out yet.
- New in the Raspberry Pi chapter: plugging an SDS200 straight into the Pi, with the Pi on Wi-Fi. It is marked as
  not yet tried on real hardware.
- The PDFs can now be made with Microsoft Word on a Mac, and use the house font (Segoe UI) again.

### Mac: sound works when SDS Studio is opened from Finder (PR #22)

On a Mac, SDS Studio found the free SoX program, which plays the scanner's sound, only when it was started from
Terminal. Opened from Finder or the Dock, it said SoX was missing even when it was installed. It now also looks
in the folders where Homebrew and MacPorts install programs.

### Use the full program through the station (PR #21)

The **Live** tab has a third way to connect: **Station**. Type the address and access token of a station server
(for example a Raspberry Pi next to the scanner), and this computer uses its scanner as if it were plugged in
here: status, hold and avoid, keys, waterfall, site analysis, recording and sound. This computer only needs to
reach the station, not the scanner. Up to 8 computers can share one scanner, and extra computers do not make the
scanner work harder. The station and the computer both need this version. Tried so far only with a simulated
scanner: a real SDS200 and a Raspberry Pi are still to be tested.

### Listen to the SDS200 through the station (PR #20)

The station server (for example a Raspberry Pi next to the scanner) can now pass on the SDS200's sound. The web
page shows a **Listen** button on the SDS200's card, and several phones and computers can listen at once. The
scanner is reported to allow only one listener, so the station makes that one connection and copies the sound to
everyone. It connects only while someone is listening. There is nothing to set up for an SDS200 on the network;
one that is controlled over USB needs its network address added as `audioHost`. Tried so far only with a
simulated scanner: a real SDS200, a Raspberry Pi and phones are still to be tested.

## 2026-12-19 — Engineering foundation

- Sync 1.4.1 to 1.5.0. Align Codex and Claude with the Full tier. Record review gaps and the proposed recovery exercise in the findings ledger. No runtime changes.

## 2026-12-15

### The web remote picture, made by the program (PR #18)

The manuals now show a real picture of the web remote on a phone: two scanner cards (the first receiving
and held), the start of Recent hits, and a confirmation message. It is taken from the real station server's
page in a phone-sized browser, fed made-up scanner data, so no scanner or network is involved. The
Installation Guide's Raspberry Pi chapter shows it too, instead of a description of it. Two old pictures
that no guide used were removed. Every automatic picture in the manuals is now taken by the program.

## 2026-12-14

- **Engineering Standard 1.4.1 (PR #17).** Updated the shared rules from 1.4.0. Before proposing a change, check prior decisions, corrections and commitments. Explain what changed and keep the approved choice until the owner agrees to a replacement.


### Trip planner and ZIP-search pictures taken by the program (PR #16)

The four Trip planner pictures and the Database tab's ZIP-code search are now retaken by the program
itself, on a made-up test card ("Prairie State" and "Lakeland", with invented ZIP codes) that is now kept
in the repository with the script that makes it. On a computer that can reach OpenStreetMap the Trip
pictures show street maps; elsewhere they show the map grid, and the grid versions are what is in the
manual until they are retaken on the owner's computer.

### RadioReference and RepeaterBook pictures taken by the program (PR #15)

The Import from RadioReference window (after a ZIP-code look-up) and the Import from RepeaterBook window
(empty, after a search, and after an import) are now retaken by the program itself. They use saved test
replies, so nothing is sent to RadioReference or RepeaterBook and no account or token is needed.

## 2026-12-13

### Eight more manual pictures taken by the program (PR #14)

The program now also retakes Bulk Edit, the open **Import ▾** menu, the database "days old" warning, the
three **Backups** pictures (compare, the restore question, and the report after a restore) and the two
**Copy to another card** pictures. They use made-up cards with made-up backups and a second made-up
radio card, all in a throw-away folder. Folder paths are blanked out as before. 12 pictures are left:
RadioReference, RepeaterBook, Live, the Trip planner, the ZIP-code search and the web remote.

### Nine more manual pictures taken by the program (PR #13)

The program now also retakes the pictures of its pop-up windows: Export ICS 205 and ICS 214, Import from
CHIRP and from an ICS 205 plan (after an import, with the report), the Discovery results window (with its
"What was read from the card" section opened), the Import from card report, and the Check against
database window — before and after **Apply all safe changes**. All of them use made-up test data in a
throw-away folder. Folder paths in these pictures are blanked out as before.

A small fix came with it: the program's developer-only picture mode could mistake an example value for
the card's folder when the same option was given twice. It has a test now.

### More manual pictures taken by the program (PR #12)

Six more pictures in the User Manual are now retaken straight from the program: Scanner Settings' **Custom
search ranges** and **Fire tone-out**, the **Alerts** Rules tab, and the **Activity** tab's Hits, Reports
and Unit names. The Alerts and Activity pictures use made-up example rules and a made-up week of activity,
created fresh in a throw-away folder each time, so they never show anyone's real history. The capture
command can now open a section, select a row and click a button before taking the picture.

### Engineering standard 1.4.0 (PR #11)

- The project's copy of the KE4CON Engineering Standard moves to 1.4.0: one shared PDF maker for every project's
  guides, and the rule that picture capture can never see the owner's own data (SDS Studio's capture command
  already works that way — the rule came from here). The guides' PDF maker is now the standard's template,
  which was made from SDS Studio's own; nothing about how the PDFs come out changes.

## 2026-12-12

### Manual pictures are now taken by the program itself

Twelve of the pictures in the manuals were retaken straight from the program, so they show what SDS Studio
looks like today — including the **Help ▾** button and the newer toolbar buttons that the October pictures
were missing. A new command, `python docs/screenshots/capture.py`, retakes them whenever a window changes,
using a made-up test card (never your real one) and a throw-away home folder, so your own activity history
and settings can never appear in a picture. It runs on Linux (including WSL on Windows). A list of every picture in
the manuals says which ones the command makes and which ones need a real scanner; the remaining pictures
will be moved over to the command step by step. Also: the engineering standard copy is updated to 1.3.2.

### Read the manuals in your web browser; new Help button

All the SDS Studio guides — the Installation Guide, the User Manual, the Programming Guide and this Change
Log — are now published as one web page at **https://ke4con.github.io/SdsStudio/**. It is rebuilt every
time a change is merged, so it is always the current version; you can search every guide at once, read it
on a phone or tablet, and still download a PDF of any guide to print. In the program, a new **Help ▾** button
at the right end of the tab row opens it (**User Manual (online)**), opens the Change Log (**What's new**), or
shows the version and license (**About SDS Studio**). Preferences → About gained a **User Manual (online)**
button too. Also: the engineering standard copy is updated to 1.3.0.

### Signing account details removed before the repository goes public

Jim decided (2026-12-12) to make SDS Studio's repository public. Before that, the Windows signing shim
(`build/sign-windows.ps1`) and the release workflow no longer name the signing account, the certificate
profile, the signing endpoint or the folder that holds the shared signer on Jim's computer — the standard's
DISTRIBUTION.md keeps those out of public repositories. Signing works exactly as before in GitHub's release
builds. On a computer that signs locally, set the `SIGN_SCRIPT` environment variable once to the shared
`sign.ps1` (the shim no longer guesses its folder); without it, the build is simply left unsigned, as before.

### Standard updated to 1.2.2

The copy of the KE4CON Engineering Standard in `standards/` is now 1.2.2. Nothing changes in the app.
New for the project since 1.1.1: the house visual style is decided ("Look B" — exactly the values this
project's `docs/docs_generators/style.py` already uses), tools must work on both Windows and Mac, every
computer keeps the standard current by itself, and the CLAUDE.md template names DISTRIBUTION.md.

### Front USB port reminders in more places (PR #6)

On the SDS200 only the USB port on the **front** of the radio controls the scanner (the back port is a
helper processor — see CLAUDE.md "Verified on a real radio", 2026-11-08). The guides already said so in
the connecting chapter, the Live tab chapter and the FAQ; now the reminder is also where a reader may
start instead: the README, the Raspberry Pi set-up and troubleshooting chapters of the Installation
Guide, and the User Manual's "what you need" table and Program tab chapter. These lines were written
for an earlier pull request (#3) that was closed as a duplicate before they reached `main`.

### Standard updated to 1.1.1 (PR #5)

The copy of the KE4CON Engineering Standard in `standards/` is now version 1.1.1. Nothing changes for
the person using the app. New for the project: "Rule #1" is now about the order of work (never redo
finished work); every value is checked a second, independent way; project status lines are updated in
the same PR; documentation highlighting and chapter-grouping rules; and a new DISTRIBUTION.md on code
signing. SDS Studio's three lessons (test every "undo" command on the radio, probe every port of a
multi-port device, ignore date stamps in the docs check) are now rules for every project, so the
findings ledger marks them promoted.

### SDS Studio adopts the KE4CON Engineering Standard 1.0.1 (PR #4)

SDS Studio now follows the same engineering principles, quality assurance process, audit trail and
development workflow as every KE4CON project. Nothing changes for the person using the app. For the
project:

- A copy of the standard lives in `standards/`, and CLAUDE.md imports its one-page summary, so every
  development session works by it.
- This change log, and a findings ledger (`docs/internal/audit/FINDINGS.md`) recording every audit and
  hardware test session, including the adoption audit itself.
- `python docs/build_all.py` rebuilds every guide and checklist with one command; `--check` is a new CI
  job that fails if a published guide was not rebuilt after its chapters changed.
- The 17 test classes that use real sockets, timers or background loops now run on their own (the
  `SerialIo` collection), so they cannot be starved of CPU and fail at random on CI.
- A weekly CI check warns when the copy of the standard falls behind.
- **One user manual.** The short hand-written `UserManual.md` is retired; the full User Manual (PDF,
  Word, and readable on GitHub — linked from the README) is the only manual. Every chapter already opens
  with an "In a nutshell" summary. A stale copy of IcomRigControl's audit notes was removed as well.
- **Nothing from another project.** A sweep found no IcomRigControl files left; code comments and guide
  passages that cited IcomRigControl now cite the KE4CON Engineering Standard instead (only the rule
  that the rig link shares no code with IcomRigControl still names it, because it protects that line).

## 2026-11-29

### Hold release fixed; PSI and QSH confirmed on the SDS200 (PR #2)

Tested on Jim's SDS200 (firmware 1.27.00) over the front USB port:
- **Fixed:** Release, Resume scan, `sds scan` and the phone remote could never undo a hold. The radio
  treats the hold command as an on/off switch, and "scan" does not release a hold. Release now sends the
  hold command again (only when the radio reports that level held), and scan releases every hold first.
  New command: `sds release`.
- **Confirmed:** the status-push interval (PSI) is in milliseconds; Quick Search Hold frequencies are in
  100 Hz steps; the radio accepts all four key-press modes.

## 2026-11-08

### The SDS200's two USB ports (PR #2)

The SDS200 has two USB sockets; only the **front** one controls the scanner. The back one reaches a
helper chip. SDS Studio now recognizes the helper chip's reply and says "move the USB cable … to the
FRONT USB port" instead of a misleading "the scanner did not answer". The SDS200 card copy was refreshed
after the firmware update to 1.27.00.

### Phase 3 complete: house standards (PR #1)

GPL v3 notice in every program (Preferences → About SDS Studio, `sds --version`,
`sdsstudio-server --version`); the license file installed beside every program; shared assembly
information; an unused reference between the bottom layers removed; README brought up to date.

---

## History before the change log

Built between 2026-10-18 and 2026-10-20, one feature branch per phase (see `git log --first-parent main`):

- **2026-10-18 — the foundation:** Phase 1 SD-card file layer (lossless `.hpd`/`.cfg`, favorites, validation,
  CSV, diff, backups) and Phase 2 live control (serial and network, `sds` command line, Program and Live
  tabs). Then, in phase order: Phase 8 scanner settings, Phase 13 waterfall and site analysis with Phase 15
  rig link, Phase 10 activity history with Phase 11 alerts, Phase 9 map, Phase 14 station server and web
  remote, Phase 12 SDS200 network audio, Phase 7 importers (CHIRP, ICS 205, RadioReference), Phase 16
  installers and releases, Phase 5 HomePatrol database reader and Phase 6 editing tools; the desktop tabs
  for all of them; the three guides (Installation, User Manual, Programming) with printable PDFs.
- **2026-10-18 — real-card verification:** a copy of Jim's SDS200 card round-trips byte-for-byte; ZIP-code
  search; card-to-card sync and the backup browser; the trip planner; ICS 214 export and the "what changed in
  the database" report; discovery and card-log import; RepeaterBook import.
- **2026-10-19 – 10-20:** all three guides updated for the new features; printable hardware test checklists
  per operating system; the animated, narrated tour; a crash on a damaged ZIP table fixed.
