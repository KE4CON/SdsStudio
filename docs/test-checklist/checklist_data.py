# -*- coding: utf-8 -*-
"""
SDS Studio — Hardware Test Checklist: the items.

This file IS the checklist. build.py only lays it out. Edit an item here, run
`python docs/test-checklist/build.py`, and every PDF is rebuilt.

KEEP THIS IN STEP WITH THE PRODUCT. Every label, button, message, command and path below was
taken from the real source of truth (docs/user-manual/chapters, the .axaml views
and view-models, the `sds` and `sdsstudio-server` help text, the Installation Guide chapters and
scripts/). When a feature, label or command changes, change the item here in the same commit.

How an item is written
----------------------
    I(do, expect, m="both", os=None, star=None)

  do      the exact action. Use {{token}} for anything that differs per operating system
          (see OS below) — never a literal placeholder the tester might type.
  expect  the exact expected result.
  m       which radios it applies to:
            "both"  SDS100 and SDS200
            "100"   SDS100 only (the SDS200 column prints "n/a")
            "200"   SDS200 only (the SDS100 column prints "n/a") — network, UDP, audio
            "pc"    not about a radio (install, computer settings) — one "done" box
  os      the operating systems the item is on: any of "win", "mac", "linux", "pi".
          None = the section's own list.
  star    a key of UNVERIFIED below (or a tuple of keys): the item confirms something on
          CLAUDE.md's "Unverified on hardware" list. It gets a ★ and a row on the last page.
"""

DATE = "December 27, 2026"
REVISION = "1.2"   # 1.2: station sound, desktop through a station, SDS200 cabled to the Pi, test-release command
                   # 1.1: SDS200 front/back USB socket items (found on Jim's SDS200, 2026-11-08)
ISSUES_URL = "https://github.com/KE4CON/SdsStudio/issues"

DESKTOP = ("win", "mac", "linux")
ALL = ("win", "mac", "linux", "pi")

# ---------------------------------------------------------------------------------------------
# Per-operating-system values. Every example is an EXAMPLE: the "How to use" box and the items
# themselves tell the tester to use their own real value.
# ---------------------------------------------------------------------------------------------
OS = {
    "win": dict(
        key="win", name="Windows 10/11", short="Windows", file="Windows",
        sds='& "C:\\Program Files\\SDS Studio\\sds.exe"',
        app='& "C:\\Program Files\\SDS Studio\\SdsStudio.exe"',
        port="COM3",
        port_find="Device Manager (press the Windows key, type Device Manager, press Enter) → expand Ports (COM & LPT)",
        card="E:\\", card2="F:\\",
        card_note="the drive letter File Explorer shows for the card, e.g. E:\\",
        list1="E:\\BCDx36HP\\favorites_lists\\f_000001.hpd",
        settings="%APPDATA%\\SdsStudio", settings_eg="C:\\Users\\Jim\\AppData\\Roaming\\SdsStudio",
        recordings="%LOCALAPPDATA%\\SdsStudio\\Recordings",
        term="PowerShell (click Start, type PowerShell, click Windows PowerShell)",
        eject="in File Explorer, right-click the scanner's drive and choose Eject",
        cardpick="Select Folder", mod="Ctrl", exitcode="$LASTEXITCODE",
        testdir="mkdir $HOME\\sds-test; cd $HOME\\sds-test",
        copy_list="Copy-Item E:\\BCDx36HP\\favorites_lists\\f_000001.hpd .\\before.hpd",
        copy_list2="Copy-Item E:\\BCDx36HP\\favorites_lists\\f_000001.hpd .\\f_000001.hpd",
        player="Windows' own sound output (NAudio, built in) — nothing to install",
        card_appears="a new drive with its own letter (for example E:) under This PC in File Explorer",
        open_app="Double-click SDS Studio on the Desktop (or click Start, type SDS Studio, press Enter)",
        rig="rigctld -m 3073 -r COM4",
        perm_cmd="",
    ),
    "mac": dict(
        key="mac", name="macOS", short="macOS", file="macOS",
        sds="sds",
        app='open -a "SDS Studio" --args',
        port="/dev/cu.usbmodem1101",
        port_find="Terminal: ls /dev/cu.usbmodem*",
        card='"/Volumes/SDS CARD"', card2='"/Volumes/SDS CARD 2"',
        card_note='the card\'s real name under /Volumes, in quotes, e.g. "/Volumes/SDS CARD"',
        list1='"/Volumes/SDS CARD/BCDx36HP/favorites_lists/f_000001.hpd"',
        settings="~/Library/Application Support/SdsStudio", settings_eg="~/Library/Application Support/SdsStudio",
        recordings="~/Library/Application Support/SdsStudio/Recordings",
        term="Terminal (press Command + Space, type Terminal, press Return)",
        eject="click the eject arrow beside the card in the Finder sidebar",
        cardpick="Open", mod="Command", exitcode="echo $?",
        testdir="mkdir -p ~/sds-test && cd ~/sds-test",
        copy_list='cp "/Volumes/SDS CARD/BCDx36HP/favorites_lists/f_000001.hpd" before.hpd',
        copy_list2='cp "/Volumes/SDS CARD/BCDx36HP/favorites_lists/f_000001.hpd" f_000001.hpd',
        player="SoX's play program (install it with brew install sox)",
        card_appears="a new disk on the desktop and under Locations in the Finder sidebar",
        open_app="Open Applications in Finder and double-click SDS Studio",
        rig="rigctld -m 3073 -r /dev/cu.usbserial-1410",
        perm_cmd='ls -l "$HOME/Library/Application Support/SdsStudio/secrets.json"',
    ),
    "linux": dict(
        key="linux", name="Linux desktop", short="Linux", file="Linux",
        sds="sds",
        app="sdsstudio",
        port="/dev/ttyACM0",
        port_find="a terminal: ls /dev/ttyACM* (or ls /dev/serial/by-id/)",
        card="/media/jim/SDSCARD", card2="/media/jim/SDSCARD2",
        card_note="/media/, your user name and the card's name, e.g. /media/jim/SDSCARD",
        list1="/media/jim/SDSCARD/BCDx36HP/favorites_lists/f_000001.hpd",
        settings="~/.config/SdsStudio", settings_eg="/home/jim/.config/SdsStudio",
        recordings="~/.local/share/SdsStudio/Recordings",
        term="a terminal (press Ctrl + Alt + T, or search for Terminal)",
        eject="click the eject arrow beside the card in the file manager",
        cardpick="the confirm button (its wording depends on your desktop)", mod="Ctrl", exitcode="echo $?",
        testdir="mkdir -p ~/sds-test && cd ~/sds-test",
        copy_list="cp /media/jim/SDSCARD/BCDx36HP/favorites_lists/f_000001.hpd before.hpd",
        copy_list2="cp /media/jim/SDSCARD/BCDx36HP/favorites_lists/f_000001.hpd f_000001.hpd",
        player="ALSA's aplay program (from the alsa-utils package)",
        card_appears="a new drive in the file manager's sidebar (mounted under /media/ and your user name)",
        open_app="Open the applications menu and click SDS Studio (or type sdsstudio in a terminal)",
        rig="rigctld -m 3073 -r /dev/ttyUSB0",
        perm_cmd="ls -l ~/.config/SdsStudio/secrets.json",
    ),
    "pi": dict(
        key="pi", name="Raspberry Pi station server", short="Raspberry Pi", file="RaspberryPi",
        sds="sds",
        app="sdsstudio",
        port="/dev/ttyACM0",
        port_find="ls /dev/ttyACM* (or ls /dev/serial/by-id/)",
        card="/media/pi/SDSCARD", card2="/media/pi/SDSCARD2",
        card_note="/media/, your user name and the card's name, e.g. /media/pi/SDSCARD",
        list1="/media/pi/SDSCARD/BCDx36HP/favorites_lists/f_000001.hpd",
        settings="~/.config/SdsStudio", settings_eg="/home/pi/.config/SdsStudio",
        recordings="~/.local/share/SdsStudio/Recordings",
        term="the Pi's command line (ssh pi@raspberrypi.local from another computer, or Terminal on the Pi)",
        eject="sudo umount the card's folder (or click the eject arrow on a Pi desktop)",
        cardpick="", mod="Ctrl", exitcode="echo $?",
        testdir="mkdir -p ~/sds-test && cd ~/sds-test",
        copy_list="cp /media/pi/SDSCARD/BCDx36HP/favorites_lists/f_000001.hpd before.hpd",
        copy_list2="cp /media/pi/SDSCARD/BCDx36HP/favorites_lists/f_000001.hpd f_000001.hpd",
        player="", card_appears="", open_app="", rig="rigctld -m 3073 -r /dev/ttyUSB0",
        perm_cmd="ls -l ~/.config/SdsStudio/secrets.json",
    ),
}

# ---------------------------------------------------------------------------------------------
# CLAUDE.md "Unverified on hardware" items. `quote` must appear, word for word (whitespace
# folded), in CLAUDE.md — build.py checks it and prints the CLAUDE.md line number, so a reworded
# CLAUDE.md line fails the build instead of leaving a stale mapping.
# ---------------------------------------------------------------------------------------------
UNVERIFIED = {
    "key_modes":    ("Live keys", "KEY command press-mode letters (P/L/H/R)"),
    "gsi_udp":      ("Network", "Large GSI replies over UDP: reassembly works on split datagrams"),
    "audio_rtsp":   ("SDS200 audio (Phase 12)", "the flow follows Uniden's own RTSP.pdf trace"),
    "audio_one":    ("SDS200 audio (Phase 12)", "one listener at a time (a stale session blocks ~60 s)"),
    "audio_backoff":("SDS200 audio (Phase 12)", "server lockups after rapid reconnects (hence 2→60 s backoff)"),
    "audio_keep":   ("SDS200 audio (Phase 12)", "20 s keepalive"),
    "audio_silence":("SDS200 audio (Phase 12)", "u-law silence while squelched (15 s dead-stream check)"),
    "audio_winmac": ("SDS200 audio (Phase 12)", "Windows/macOS playback not yet run"),
    "whisper":      ("SDS200 audio (Phase 12)", "Whisper not yet run with a real model"),
    "aplay_crash":  ("SDS200 audio (Phase 12)", "aplay/play crash mid-stream is not auto-restarted"),
    "display_map":  ("profile.cfg (Phase 8)", "DisplayOption column map (highest risk)"),
    "backlight":    ("profile.cfg (Phase 8)", "Backlight reserve-column count"),
    "global_15_16": ("profile.cfg (Phase 8)", "GlobalSetting columns 15/16 names"),
    "srchid":       ("profile.cfg (Phase 8)", "LimitSearch `SrchId=` numbering base"),
    "toneout32":    ("profile.cfg (Phase 8)", "32 tone-out limit (inferred from app_data)"),
    "broadcast":    ("profile.cfg (Phase 8)", "CustomBroadcastScreen units (assumed Hz)"),
    "ifx_empty":    ("profile.cfg (Phase 8)", "how empty IfxFreqs/AvoidFreqs slots are written"),
    "productname":  ("profile.cfg (Phase 8)", "`SDS200` ProductName string"),
    "disc_kw":      ("profile.cfg (Phase 8)", "`DiscoveryTrunk` vs `TrunkDiscovery` keyword"),
    "battery":      ("profile.cfg (Phase 8)", "Battery alert units"),
    "disc_defaults":("profile.cfg (Phase 8)", "the defaults used for new discovery sessions"),
    "hpdb_statewide":("HPDB (Phase 5)", "a state-listed system with NO AreaCounty at all is still treated as statewide"),
    "hpdb_rect":    ("HPDB (Phase 5)", "\"Rectangles\" falls back to the circle"),
    "qk_sites":     ("Editing (Phase 6)", "which quick-key group sites belong to"),
    "numtag":       ("Editing (Phase 6)", "channel number tags unique per system (inferred)"),
    "blink":        ("Editing (Phase 6)", "alert-pattern spelling \"Slow Blink\""),
    "alert_tone":   ("Editing (Phase 6)", "C-Freq/TGID alert tone Off/1-9"),
    "wf_gst":       ("Waterfall/analyze (Phase 13)", "GST field units/formats"),
    "wf_onoff":     ("Waterfall/analyze (Phase 13)", "GWF/PWF ON/OFF values (1/0 sent)"),
    "wf_fft":       ("Waterfall/analyze (Phase 13)", "FFT value range"),
    "wf_ack":       ("Waterfall/analyze (Phase 13)", "whether PWF start/stop is acknowledged"),
    "jpm_wf":       ("Waterfall/analyze (Phase 13)", "JPM WF_MODE index (\"0\" sent)"),
    "analyze_units":("Waterfall/analyze (Phase 13)", "analyze frequency units (assumed 100 Hz)"),
    "lcn_digits":   ("Waterfall/analyze (Phase 13)", "LCN Finder accuracy digit meanings"),
    "ast_log":      ("Waterfall/analyze (Phase 13)", "LCN Finder accuracy digit meanings; activity-log line format"),
    "uid_tgid":     ("Unit IDs (Phase 10)", "but NOT on TGID, so talkgroup hits may never carry a unit ID"),
    "uid_place":    ("Unit IDs (Phase 10)", "Placement of exported `UnitIds` lines"),
    "alerts_live":  ("Alerts (Phase 11)", "untested against a live ntfy server or MQTT broker"),
    "ha_restart":   ("Alerts (Phase 11)", "Home Assistant config is not re-sent on HA restart"),
    "map_rect":     ("Map (Phase 9)", "how the radio interprets `[Rectangle]` records"),
    "map_pointer":  ("Map (Phase 9)", "mouse drag/pan/zoom only checked via unit-tested math, not real pointer input"),
    "rr_tag":       ("Importers (Phase 7)", "RadioReference tag id → Uniden FuncTagId used 1:1"),
    "rr_nac":       ("Importers (Phase 7)", "RR's NAC tone text form (\"293 NAC\" assumed)"),
    "rb_live":      ("RepeaterBook (Phase 7)", "No live call has been made: SDS Studio is not yet an approved app"),
    "srv_idsearch": ("Station server (Phase 14)", "hold/next on talkgroups in ID Search mode"),
    "srv_serialerr":("Station server (Phase 14)", "whether a serial ErrorReceived should force a reconnect"),
    "srv_direct":   ("Station server (Phase 14)", "An SDS200 cabled straight to the Pi has never been tried"),
    "srv_audio":    ("Station server (Phase 14)", "listening through the station has only met a simulated scanner"),
    "srv_audiophone":("Station server (Phase 14)", "sound on real phones (iPhone and Android), with the screen locked"),
    "srv_desktop":  ("Station server (Phase 14)", "SDS Studio on another computer has only used a simulated scanner this"),
    "srv_dtwater":  ("Station server (Phase 14)", "one computer's waterfall while others send commands"),
    "usb_ids":      ("Installers (Phase 16)", "SDS100/SDS200 USB product IDs are unpublished"),
    "ttyacm":       ("Installers (Phase 16)", "That the radios enumerate as /dev/ttyACM* in Serial mode."),
    "installers":   ("Installers (Phase 16)", "Windows/macOS installers, .rpm install, and signing are verified only in CI/structurally"),
    "codesign":     ("Installers (Phase 16)", "make-macos-app.sh's ad-hoc `codesign --force --deep --sign -`"),
    "dmg_link":     ("Installers (Phase 16)", "the hdiutil DMG's /Applications link"),
    "ip_menu":      ("Installers (Phase 16)", "The SDS200's menu path to its IP address is unverified"),
    "nfm":          ("Rig link (Phase 15)", "Hamlib has no narrow-FM mode, so NFM tunes as FM"),
    "sync_accept":  ("Card-to-card sync", "that each radio accepts list files written by the other model unchanged"),
    "sync_qk":      ("Card-to-card sync", "list quick key used twice in f_list.cfg (sync only warns)"),
    "sync_append":  ("Card-to-card sync", "lines belong when a target profile.cfg had none"),
    "restore_radio":("Backup browser / restore", "not yet checked in a radio after a restore"),
    "trip_road":    ("Trip planner", "yet been loaded into an SDS100/SDS200 and scanned on the road"),
    "trip_lc":      ("Trip planner", "LocationControl On and Quick key Off is scanned with no further setup"),
    "trip_unloc":   ("Trip planner", "a department with no location (SDS Studio copies a system's unlocated departments"),
    "trip_state":   ("Trip planner", "the state-by-nearest-ZIP-center rule and its 15-mile margin"),
    "trip_gpx":     ("Trip planner", "GPX files from real Garmin/phone exports"),
    "ics214_pdf":   ("ICS 214 export", "measured only with LibreOffice 24.2 on Linux"),
    "ics214_html":  ("ICS 214 export", "the HTML page itself was checked in WebKit, not in Chrome/Edge/Safari"),
    "dbchg_radio":  ("Database changes", "not yet loaded on a radio after an Apply"),
    "disc_layout":  ("Card folders", "Discovery: TAB-separated log lines"),
    "card_actlog":  ("Card folders", "Activity logs: the LINE FORMAT IS NOT IN THE SPEC"),
    "card_rec":     ("Card folders", "recordings is unknown"),
    "card_hex":     ("Card folders", "user_rec folder names decoded as the spec's hexadecimal FAT time stamp"),
}


def I(do, expect, m="both", os=None, star=None):
    return dict(do=do, expect=expect, m=m, os=os, star=star)


W, M, L, P = ("win",), ("mac",), ("linux",), ("pi",)

# ---------------------------------------------------------------------------------------------
# The sections, in order.
# ---------------------------------------------------------------------------------------------
SECTIONS = []


def section(num, title, intro, os=ALL, items=()):
    SECTIONS.append(dict(num=num, title=title, intro=intro, os=os, items=list(items)))


# 1 ------------------------------------------------------------------------------------------
section("1", "Before you start", "Gather everything, copy both SD cards, and write down each radio's firmware. "
        "Do not skip the card copies: they are your way back if anything goes wrong.", ALL, [
    I("Gather the equipment: the SDS100 (battery charged) and its USB cable; the SDS200, its USB cable (always in "
      "the SDS200's FRONT USB socket — the back one cannot control the radio) and an "
      "Ethernet cable to your router; a USB microSD card reader (two readers make the card-to-card tests easier); "
      "this computer; a phone on the same Wi-Fi.",
      "Everything is on the bench. Both USB cables are data cables: plugging one in makes the radio ask "
      "Select USB mode.", "pc"),
    I("Optional extras, used later: a phone with the free ntfy app; Home Assistant with an MQTT broker (the "
      "Mosquitto add-on); a ham rig with Hamlib's rigctld; a Whisper ggml model file such as ggml-base.en.bin; "
      "LibreOffice; a RadioReference Premium account with an app key.",
      "Note in the Notes column which of these you have. Items that need one you don't have are marked "
      "\"skipped\", not failed.", "pc", os=DESKTOP),
    I("Pick a busy local channel and a busy talkgroup you can hear from the bench (for example your county's fire "
      "dispatch frequency and a STARCOM21 talkgroup). Write both down.",
      "Written in Notes. Many later steps say \"your busy channel\" — this is it.", "both"),
    I("Close Uniden Sentinel, ProScan and any other scanner program.", "Nothing else holds the radio's USB "
      "port or the SDS200's network port while you test.", "pc"),
    I("Copy each radio's whole SD card before any test. Plug the radio in, press E / yes (Mass Storage) when "
      "it shows Select USB mode, make a folder named with the radio and the date (for example "
      "\"SDS100 card backup 2026-10-20\"), select everything on the card and copy it into that folder.",
      "Each backup folder contains a BCDx36HP folder with favorites_lists inside. Keep these copies until "
      "testing is finished.", "both", os=DESKTOP),
    I("Copy each radio's SD card before any test: put the card in a reader on another computer and copy the whole "
      "card into a dated folder (the Linux or Windows checklist, section 1, has the steps).",
      "Each backup folder contains BCDx36HP and favorites_lists.", "both", os=P),
    I("Record each radio's firmware and database date: in {{term}}, run  {{sds}} card-info {{card}}  "
      "(use your card's real location — {{card_note}}).",
      "It prints the model, ESN, firmware, the database date and age, the ZIP and City table versions, and "
      "list counts. Write each radio's firmware on the sign-off page.", "both"),
    I("Find the SDS200's network address in your router's connected-devices list (or the SDS200's own network "
      "settings menu) and write it down, for example 192.168.1.60. Give it a DHCP reservation in the router.",
      "Address written in Notes. If you found it in the radio's menu, write the exact menu path you used in "
      "Notes.", "200", star="ip_menu"),
])

# 2 ------------------------------------------------------------------------------------------
section("2", "Installation on Windows", "The one-command setup first, then the by-hand fallback, unsigned-app "
        "warnings, the COM port, updates, uninstall and reinstall. Wait for a release that lists a Windows file: the first test release (0.9.0-beta.1) has none.", W, [
    I("Open {{term}}. Paste  irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1 | iex  "
      "and press Enter.",
      "\"SDS Studio setup for Windows - Uniden SDS100 / SDS200 programming and control\", then "
      "\"OK: 64-bit Windows (AMD64)\" and \"OK: SDS Studio v… (SdsStudio-v…-windows-x64-Setup.exe)\".", "pc"),
    I("Press Enter at Download and install SDS Studio v…? [Y/n] and at Install with the recommended settings, "
      "without the installer screens? [Y/n].",
      "\"OK: Downloaded … MB\" and \"OK: Download checked (SHA-256)\". A User Account Control box names "
      "SdsStudio-v…-windows-x64-Setup.exe (Publisher: Unknown on an unsigned build). Click Yes.", "pc",
      star="installers"),
    I("Wait for the quiet install, then press Enter at Open SDS Studio now? [Y/n].",
      "\"OK: SDS Studio is installed in C:\\Program Files\\SDS Studio\" and \"==> All done\". The window "
      "SDS Studio — SDS100 / SDS200 opens on the Program tab with the status line \"Open your scanner's SD card "
      "(or a copy of it) to begin.\"", "pc"),
    I("Check what the setup installed.",
      "C:\\Program Files\\SDS Studio holds SdsStudio.exe and sds.exe; the Start menu has an SDS Studio folder "
      "with SDS Studio and Uninstall; the Desktop has an SDS Studio shortcut; Settings → Apps → Installed apps "
      "lists SDS Studio.", "pc"),
    I("Try a dry run: paste  & ([scriptblock]::Create((irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1))) -DryRun",
      "It shows what it would do and changes nothing.", "pc"),
    I("Plug in a radio and press . / no (Serial Port). Open {{port_find}}. Unplug the radio and plug it back "
      "in (Serial Port again).",
      "A COM port (for example COM3) appears with the radio and disappears without it. No yellow warning "
      "triangle. Write each radio's COM number in Notes — use it wherever this checklist says COM3.", "both"),
    I("The first time you connect to the SDS200 over the network (section 9), watch for a Windows Defender "
      "Firewall box.",
      "If it appears: tick Private networks and click Allow access. Afterward the SDS200 answers.", "200"),
    I("Check for updates: in PowerShell run  & \"C:\\Program Files\\SDS Studio\\sds.exe\" check-update",
      "\"SDS Studio … — no newer release found (or GitHub couldn't be reached).\" or \"SDS Studio … is "
      "available:\" with the release page link.", "pc"),
    I("Uninstall: close SDS Studio; Start → Settings → Apps → Installed apps (Windows 10: Apps & features) → "
      "SDS Studio → … → Uninstall → Uninstall; click Yes; in the uninstaller click Uninstall, then Close.",
      "C:\\Program Files\\SDS Studio, the Start-menu folder and the Desktop shortcut are gone. "
      "%APPDATA%\\SdsStudio is still there (kept on purpose).", "pc"),
    I("Reinstall by hand: on https://github.com/KE4CON/SdsStudio/releases, under Assets, download "
      "SdsStudio-v…-windows-x64-Setup.exe and double-click it. If a blue box says Windows protected your PC, "
      "click More info, then Run anyway.",
      "SmartScreen lets it run after More info → Run anyway (one time only). User Account Control asks; click "
      "Yes.", "pc", star="installers"),
    I("Click through the wizard: Next on Welcome to SDS Studio … Setup, I Agree on License Agreement, Install "
      "on Choose Install Location (C:\\Program Files\\SDS Studio), Finish on Completing SDS Studio … Setup.",
      "SDS Studio starts. Your earlier settings are still there (for example the Live tab remembers its "
      "connection choice once you have connected).", "pc"),
    I("Portable copy: download SdsStudio-v…-windows-x64.zip, right-click it → Extract All… → Extract, open the "
      "new folder and double-click SdsStudio.exe (More info → Run anyway if SmartScreen asks).",
      "SDS Studio runs with no install, no Start-menu entry and no uninstaller. Close it and delete the "
      "folder when done.", "pc"),
    I("Update over the top: run the one-command setup again (the first step of this section) and press Enter at each question, "
      "clicking Yes for Windows.",
      "\"All done\". Same folder, same shortcuts, settings unchanged.", "pc"),
])

section("2", "Installation on macOS", "The one-command setup first, then the .dmg fallback, the one-time "
        "approval of an unsigned app, the serial device, SoX, updates, uninstall and reinstall. Wait for a release that lists a Mac file: the first test release (0.9.0-beta.1) has none.", M, [
    I("Apple menu → About This Mac. Note the chip (Apple M… or Intel) and the macOS version.",
      "macOS 12 (Monterey) or newer. Write the chip and version on the sign-off page.", "pc"),
    I("Open {{term}}. Paste  curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash  "
      "(no sudo) and press Return.",
      "\"SDS Studio setup for macOS — Uniden SDS100 / SDS200 programming and control\", then \"==> Checking "
      "this Mac\" with your macOS version and chip, and \"OK: SDS Studio v… (SdsStudio-v…-macos-arm64.dmg)\" "
      "(macos-x64 on an Intel Mac).", "pc"),
    I("Press Return at Install SDS Studio v… into /Applications? [Y/n]. At Also add the \"sds\" command-line "
      "tool to Terminal? (asks for your Mac password) [y/N] type y, press Return and type your Mac password "
      "(nothing shows as you type). Press Return at Open SDS Studio now? [Y/n].",
      "\"OK: Download checked (SHA-256)\", \"OK: SDS Studio is in /Applications\", \"==> All done\".", "pc",
      star="installers"),
    I("Negative check: paste the same command with sudo in front.",
      "It stops with \"Please run this WITHOUT sudo.\" and changes nothing.", "pc"),
    I("Open SDS Studio for the first time. If macOS says it cannot be opened because Apple cannot check it: "
      "macOS 12–14 — Finder → Applications → right-click SDS Studio → Open → Open. macOS 15 or newer — click "
      "Done (not Move to Trash), Apple menu → System Settings → Privacy & Security → Security → Open Anyway, "
      "and confirm.",
      "SDS Studio — SDS100 / SDS200 opens on the Program tab with \"Open your scanner's SD card (or a copy of "
      "it) to begin.\" Quit and double-click it again: it opens with no warning. (Write in Notes whether any "
      "warning appeared at all.)", "pc", star="codesign"),
    I("If instead you see \"SDS Studio is damaged and can't be opened\": click Cancel and run  "
      "xattr -dr com.apple.quarantine \"/Applications/SDS Studio.app\"  then open it again.",
      "Only if the message appeared: SDS Studio opens. Write in Notes how you got the app (setup or browser).",
      "pc"),
    I("Check the command-line tool: run  which sds  then  sds --help",
      "/usr/local/bin/sds, then the help text starting \"sds — SDS100 / SDS200 programming and control\".",
      "pc"),
    I("By hand: download SdsStudio-v…-macos-arm64.dmg (or -macos-x64.dmg) from the releases page and "
      "double-click it.",
      "A window named SDS Studio shows the SDS Studio app and an Applications folder shortcut.", "pc",
      star="dmg_link"),
    I("Drag SDS Studio onto the Applications shortcut; click Replace if asked; eject the disk image; open "
      "SDS Studio from Applications.",
      "The copy finishes and the app opens from Applications with your settings kept.", "pc", star="dmg_link"),
    I("Install SoX for audio: run  brew install sox  (install Homebrew from https://brew.sh first if needed), "
      "then  which play",
      "which play prints a path (for example /opt/homebrew/bin/play).", "pc"),
    I("Plug in a radio and press . / no (Serial Port). Run  ls /dev/cu.usbmodem*  — then unplug and run it "
      "again.",
      "A /dev/cu.usbmodem… device (for example /dev/cu.usbmodem1101) appears with the radio and is gone "
      "without it. Write each radio's name in Notes — use it wherever this checklist says /dev/cu.usbmodem1101.",
      "both"),
    I("macOS 15 or newer: the first time you connect to the SDS200 over the network (section 9), answer the "
      "question about finding devices on your local network.",
      "Click Allow. System Settings → Privacy & Security → Local Network shows SDS Studio switched on.", "200"),
    I("Check for updates: run  sds check-update",
      "\"SDS Studio … — no newer release found (or GitHub couldn't be reached).\" or \"SDS Studio … is "
      "available:\" with the link.", "pc"),
    I("Dry run: paste  curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash -s -- --dry-run",
      "It shows what it would do and changes nothing.", "pc"),
    I("Update over the top: run the setup command again.",
      "It asks \"SDS Studio is already installed. Replace it with v…? (your settings are kept) [Y/n]\". Press "
      "Return; it closes SDS Studio if open and installs. Settings unchanged.", "pc"),
    I("Uninstall: quit SDS Studio (Command + Q), drag it from Applications to the Trash and empty the Trash; "
      "run  sudo rm /usr/local/bin/sds",
      "SDS Studio is gone; ~/Library/Application Support/SdsStudio is still there (kept on purpose).", "pc"),
    I("Reinstall with the one-command setup (the second step of this section) and open SDS Studio.",
      "It installs and opens; your earlier settings are back.", "pc"),
])

section("2", "Installation on Linux", "The one-command setup first, then the .deb/.rpm fallback, the dialout group, "
        "the USB rule and /dev/ttyACM*, updates, uninstall and reinstall.", L, [
    I("Open {{term}}. Paste  curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 0.9.0-beta.1  "
      "press Enter and type your password at [sudo] password for … (nothing shows as you type).",
      "\"SDS Studio setup — Uniden SDS100 / SDS200 programming and control\", \"OK: Processor: x86_64 (amd64), "
      "packages: .deb\" (or .rpm on Fedora/RHEL/openSUSE), \"OK: Download checked (SHA-256)\".", "pc"),
    I("Let the package install run.",
      "\"OK: SDS Studio installed in /opt/sdsstudio  (commands: sdsstudio, sds)\" and \"OK: Added … to the "
      "dialout group — log out and back in (or restart) for this to take effect\".", "pc"),
    I("At Set up the station server on this computer? [y/N] press Enter (section 16 tests the server).",
      "\"Skipped. Run this setup again any time to add it.\", then \"==> All done\".", "pc"),
    I("Log out and back in (or restart). In a terminal run  groups",
      "The list includes dialout.", "pc"),
    I("Check what was installed: run  ls /opt/sdsstudio ; which sdsstudio sds sdsstudio-server ; "
      "ls /usr/lib/udev/rules.d/60-sdsstudio-uniden.rules ; systemctl is-enabled sdsstudio-server",
      "Program files in /opt/sdsstudio; /usr/bin/sdsstudio, /usr/bin/sds and /usr/bin/sdsstudio-server; the "
      "rule file exists; the service says disabled (switched off until set up).", "pc"),
    I("Start SDS Studio from the applications menu (SDS Studio), then close it and start it with  sdsstudio",
      "Both open the window SDS Studio — SDS100 / SDS200 on the Program tab.", "pc"),
    I("Plug in a radio and press . / no (Serial Port). Run  ls /dev/ttyACM*  and  ls /dev/serial/by-id/",
      "/dev/ttyACM0 (or ttyACM1…) appears, and a usb-…-if00 name in /dev/serial/by-id/. Write both in Notes.",
      "both", star="ttyacm"),
    I("With the radio still in Serial Port mode, run  lsusb | grep 1965",
      "One line \"ID 1965:xxxx …\". Write each radio's four-digit product ID (the xxxx) in Notes so the USB rule "
      "can be narrowed.", "both", star="usb_ids"),
    I("Run  ls -l /dev/ttyACM0  (use the name the ls /dev/ttyACM* step above showed).",
      "The owner group is dialout and the permissions read crw-rw---- (from the USB rule).", "both",
      star="usb_ids"),
    I("Check the audio player: run  which aplay",
      "A path such as /usr/bin/aplay. If nothing prints, run  sudo apt install alsa-utils  (Fedora: sudo dnf "
      "install alsa-utils).", "pc"),
    I("Check for updates: run  sds check-update",
      "\"SDS Studio … — no newer release found (or GitHub couldn't be reached).\" or \"SDS Studio … is "
      "available:\" with the link.", "pc"),
    I("Dry run: paste  curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 0.9.0-beta.1 --dry-run",
      "It lists every step and changes nothing.", "pc"),
    I("Uninstall: run  sudo apt remove sdsstudio  (Fedora: sudo dnf remove sdsstudio; openSUSE: sudo zypper "
      "remove sdsstudio).",
      "sdsstudio and sds are gone; ~/.config/SdsStudio is kept.", "pc"),
    I("Reinstall by hand: download the package from the releases page into Downloads, then  cd ~/Downloads  and  "
      "sudo apt install ./sdsstudio_1.0.0_amd64.deb  (type the exact name of the file you downloaded — press "
      "Tab to complete it). On Fedora/RHEL use  sudo dnf install ./  and the .rpm file name.",
      "It installs with its libraries; SDS Studio starts with your settings kept. If you used an .rpm, "
      "write \"rpm\" in Notes.", "pc", star="installers"),
    I("Update over the top: run the one-command setup again.",
      "The newest package installs over the old one; settings unchanged.", "pc"),
])

section("2", "Installation on the Raspberry Pi", "Raspberry Pi OS (64-bit), the one-command setup with every "
        "station question, the dialout group and the scanner's USB device.", P, [
    I("On the Pi, run  uname -m",
      "aarch64 (64-bit). armv7l means the 32-bit system — reinstall with Raspberry Pi OS (64-bit) in "
      "Raspberry Pi Imager.", "pc"),
    I("From another computer, run  ssh pi@raspberrypi.local  (use the user name and host name you set in "
      "Imager). Type yes at the first-time question, then the Pi password.",
      "The prompt changes to pi@raspberrypi:~ $ (with your names).", "pc"),
    I("Before the setup: plug the SDS100 into a Pi USB port and press . / no (Serial Port); plug the SDS200 "
      "into your network (and, if you want two USB scanners, its USB cable too, Serial Port).",
      "Both radios keep scanning normally.", "both"),
    I("Only if the SDS200 is cabled straight to the Pi (Pi on Wi-Fi): follow the Installation Guide, Chapter 5, An "
      "SDS200 Cabled Straight to the Pi. Then run  ping -c 3 10.42.0.5",
      "Three lines say 64 bytes from 10.42.0.5. Write the scanner's menu names for its network settings in Notes. In "
      "the step below that asks for the SDS200's address, type 10.42.0.5.", "200", star="srv_direct"),
    I("Run  curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 0.9.0-beta.1",
      "\"OK: Processor: aarch64 (arm64), packages: .deb, model: Raspberry Pi …\" with your model, "
      "\"OK: Download checked (SHA-256)\", \"OK: SDS Studio installed in /opt/sdsstudio  (commands: sdsstudio, "
      "sds)\", \"OK: Added pi to the dialout group …\".", "pc"),
    I("At Set up the station server on this computer? [Y/n] press Enter. At Web remote port [8536] press Enter. "
      "At Create a random access token (the password your phone uses)? [Y/n] press Enter.",
      "Each default is accepted (Yes, 8536, a random token).", "pc"),
    I("At each Use the USB scanner on /dev/serial/by-id/usb-…-if00 ? [Y/n] press Enter, then at Name for this "
      "scanner press Enter (or type a name such as Bench SDS100).",
      "The default is Y for a Uniden device. The suggested name is SDS100 or SDS200 when the device name "
      "contains it, otherwise Scanner 1 — write which you saw in Notes.", "both", star="ttyacm"),
    I("At Add an SDS200 by its network IP address? … type the SDS200's real address (for example "
      "192.168.1.60), Enter; Enter at Name for this scanner [SDS200]; then Enter on the empty line.",
      "\"OK: 2 scanner(s) added\" (your count) and \"OK: Settings saved to /etc/sdsstudio/server.json (only the "
      "server can read it)\".", "200"),
    I("If asked The ufw firewall is on. Allow port 8536 …? [Y/n], press Enter. Read the end of the output.",
      "\"OK: Station server is running and will start automatically after every restart\", the phone address "
      "(for example http://192.168.1.50:8536 and http://raspberrypi.local:8536) and \"Access token: …\". "
      "Write the address and token down.", "pc"),
    I("Log out (exit) and back in over ssh. Run  groups",
      "The list includes dialout.", "pc"),
    I("Run  ls /dev/ttyACM* ; ls /dev/serial/by-id/ ; lsusb | grep 1965",
      "/dev/ttyACM0 (and ttyACM1 with two USB radios), the usb-…-if00 names, and one \"ID 1965:xxxx\" line per "
      "radio. Write each product ID (xxxx) in Notes.", "both", star="usb_ids"),
    I("Check the update path: run  sds check-update",
      "\"SDS Studio … — no newer release found (or GitHub couldn't be reached).\" or \"SDS Studio … is "
      "available:\" with the link.", "pc"),
])

# 3 ------------------------------------------------------------------------------------------
section("3", "SD card and the Program tab", "Do every item once per radio. Open the card, edit, save, put the card "
        "back in the radio and confirm the change is really there.", DESKTOP, [
    I("Plug the radio's USB cable in and press E / yes (Mass Storage) at Select USB mode.",
      "The card appears as {{card_appears}}, and it holds a BCDx36HP folder.", "both"),
    I("{{open_app}}. On the Program tab click Open SD card…. In the window Select the scanner's SD card (or "
      "its BCDx36HP folder), click the card once and click {{cardpick}}.",
      "The status line names the model, firmware and list count, for example \"SDS100 (firmware 1.23.06) — "
      "12 favorites lists.\" The model and firmware match card-info (section 1). The card's BCDx36HP path "
      "shows at the top.", "both"),
    I("Compare the Favorites lists column with the favorites lists on the radio. Click one list and compare "
      "its systems and departments with the radio.",
      "Same lists, names, systems and departments as the radio shows.", "both"),
    I("Click Validate on each list (do not change anything first).",
      "\"No problems found.\" or a count such as \"0 error(s), 2 warning(s).\" Any Error on an unedited, "
      "Sentinel-written list is a bug — copy the line into Notes.", "both"),
    I("Click a conventional channel you can hear. In the channel editor add \" T1\" to the end of its Name.",
      "The list is now unsaved and Save to card turns blue.", "both"),
    I("Click Save to card.",
      "Status: \"Saved f_00000….hpd. Backup of the previous lists:\" and the backup folder. On the card, "
      "SdsStudio_backups/favorites_lists_YYYYMMDD_HHMMSS is beside BCDx36HP (not inside favorites_lists), "
      "and BCDx36HP/app_data.cfg is gone.", "both"),
    I("Eject the card ({{eject}}), unplug the cable and let the radio start scanning. Wait for that channel to "
      "become active.",
      "The radio shows the new name ending in \"T1\" and scans normally (it rebuilt app_data.cfg itself).",
      "both"),
    I("Back in SDS Studio (card reopened), paste a 65-character name into that channel's Name box and click "
      "Validate.",
      "An Error: \"Name is 65 characters; max is 64.\"", "both"),
    I("Click Save to card.",
      "\"Not saved — fix the errors listed below first.\" Nothing is written (no new backup folder). Press "
      "{{mod}}+Z (outside a text box) until the name is back.", "both"),
    I("Add a second channel with the same frequency and tone in the same department; click Validate, then Save "
      "to card.",
      "A Warning about the duplicate channel; the save still succeeds (warnings never block). Delete the "
      "duplicate and save again.", "both"),
    I("Click Export CSV… and save channels.csv. Open it in a spreadsheet program.",
      "Columns Type, System, SystemType, Department, Name, Frequency, TGID, Modulation, Tone, ServiceType, "
      "Delay, Avoid, NumberTag, Priority; one row per channel and talkgroup of the list.", "both"),
    I("Add one row: Type Conventional, System CSV Test, Department CSV Test, Name CSV Busy, Frequency = your "
      "busy channel. Save as CSV. Click Import CSV… and pick it, then Save to card.",
      "\"Imported 1 row(s).\" A CSV Test system appears. After the card goes back in, the radio stops on CSV Busy "
      "when that channel is active.", "both"),
    I("Make any edit, then click Open SD card… and pick the same card.",
      "A window Unsaved changes: \"Save your changes?\" naming the list. Click Cancel: the status line says "
      "\"Cancelled — your unsaved changes are still here.\"", "both"),
    I("Repeat, this time press Enter (Save).",
      "The list is saved as Save to card does (backup, app_data.cfg deleted), then the card reopens.",
      "both"),
    I("Make an edit, close SDS Studio, and choose Don't save.",
      "SDS Studio closes. Reopened, the card shows the last saved version.", "both"),
    I("In the Channels / talkgroups list, {{mod}}-click three channels.",
      "Bulk Edit replaces the channel editor; the toolbar shows Selected: … with the count.", "both"),
    I("In Bulk Edit pick Setting Delay, New value 2, click Apply to selection. Then try New value 7.",
      "First: Changed 3 (or Already set). Second: refused in a red box, nothing changed. One {{mod}}+Z undoes "
      "the whole apply.", "both"),
    I("Bulk Edit your busy channel: Alert Tone 3, Alert Light Color Blue, Alert Light Pattern Slow Blink. Save "
      "to card, put the card back in the radio, wait for the channel.",
      "When the channel is received the radio sounds alert tone 3 and the light blinks blue, slowly.", "both",
      star="blink"),
    I("Same channel, Alert Tone Off. Save and check the radio.",
      "No alert tone when it is received (the light still blinks). Write anything odd in Notes.", "both",
      star="alert_tone"),
    I("Select a department and click Copy ({{mod}}+C). Click another list under Favorites lists, select a "
      "conventional system and Paste ({{mod}}+V). Click Save to card.",
      "The department appears in the second list; the first list's unsaved edits were kept. The status line "
      "names every saved file.", "both"),
    I("Cut ({{mod}}+X) a channel and paste it into another department. Then Undo ({{mod}}+Z) and Redo "
      "({{mod}}+Y).",
      "Status \"Undone: …\" and \"Redone: …\"; the channel moves back and forth.", "both"),
    I("Open the Quick Keys tab. Quick-key space: Systems in this favorites list. Click a free key, pick a "
      "system under Everything in this space, click Move '…' to key …. Save to card.",
      "The key turns blue. On the radio, pressing that number key turns that system on and off.", "both"),
    I("Give two systems the same key.",
      "The cell turns red with \"2 items!\" and the conflict box lists both. Click Next free key to fix it.",
      "both"),
    I("Quick-key space: Departments and sites in the selected system, on a trunked system. Give one site its own "
      "free key. Save and put the card back in.",
      "On the radio, inside that system, the key you chose turns that site on and off. Write in Notes whether "
      "the radio treats sites as part of the department key group.", "both", star="qk_sites"),
    I("Quick-key space: Favorites lists (f_list.cfg). Move a favorites list to a free key. Save.",
      "f_list.cfg is written (the status line says so). On the radio that key turns the list on and off.",
      "both"),
    I("Select a department, Sort ▾ → By name (A to Z). Then Undo.",
      "Channels reorder A to Z; Undo puts them back.", "both"),
    I("Select a system, Number tags ▾: First number 1, Step 1, Renumber. Do the same on a second system. Look at "
      "Duplicate number tags. Save.",
      "\"None found in this favorites list.\" On the radio, the number-tag jump (owner's manual) reaches channel 1 "
      "of each system — the same tags in two systems do not clash.", "both", star="numtag"),
    I("Select a channel and click Avoid. Save and put the card back in.",
      "⊘ shows beside it. The radio skips it (shows it as avoided). Unavoid, save and check it scans again.",
      "both"),
    I("Type Checklist Test in Name for new item and click New list.",
      "The list is written to the card at once (with f_list.cfg). On the radio, a list named Checklist Test "
      "appears among the favorites lists.", "both"),
    I("In Checklist Test: type Bench in Name for new item, click + Conventional, then + Department, then type "
      "your busy frequency in Frequency (MHz) or TGID and click + Add. Save, put the card back in.",
      "The radio scans Checklist Test and stops on the new channel when it is active.", "both"),
    I("Select a channel and press Delete.",
      "It is gone with no question; {{mod}}+Z brings it back.", "both"),
])

# 4 ------------------------------------------------------------------------------------------
section("4", "Database tab", "Uses the HomePatrol database on the card open on Program. Copy something in and "
        "confirm the radio scans it.", DESKTOP, [
    I("Open the Database tab and read the line under HomePatrol database.",
      "Model · firmware · ZIP table · City table · database N days old, matching card-info. If older than the "
      "Preferences limit (30 days) it is amber with a reminder to update with Uniden Sentinel.", "both"),
    I("Find systems → State / county: pick your State and County, Statewide systems: included.",
      "The county's systems appear at once, plus statewide and multi-state systems (STARCOM21 in Illinois).",
      "both"),
    I("Switch to Statewide systems: left out.",
      "The statewide and multi-state systems disappear.", "both", star="hpdb_statewide"),
    I("County: Whole state (every system), click Search.",
      "Every system in the state is listed.", "both"),
    I("Location tab: type your ZIP code (for example 60098) in ZIP code (US) or postal code (Canada), click "
      "Use ZIP code.",
      "\"ZIP 60098 (IL) — center point from the scanner's ZIP table.\" (your ZIP); Latitude and Longitude "
      "fill in and Search in is set to the state.", "both"),
    I("Radius (miles) 25, click Search.",
      "Systems with their distance; multi-state systems included.", "both"),
    I("Look at Use the scanner's saved location.",
      "SDS200 with its location set by ZIP on the radio: nothing is filled in — the card stores 0/0, meaning "
      "\"not stored\" (expected, not a bug). A radio with GPS or a typed location: the box fills in from "
      "profile.cfg.", "both"),
    I("Name tab: type Starcom in Name contains and press Enter.",
      "STARCOM21 is found.", "both"),
    I("Pick: Whole system on a small local system; Pick on one department or site of STARCOM21. Adds to: names the "
      "list open on Program. Merge same-name systems: ON. Click Add to favorites list.",
      "A report with Added:, Merged into existing:, Skipped:. The Program list is now unsaved.", "both"),
    I("Program → Save to card. Put the card back in the radio.",
      "The radio scans the added systems and stops on their traffic.", "both"),
    I("If a statewide system came from a county search, let the radio scan it for a while.",
      "The radio receives it from your location like any other system. Note the system name.", "both",
      star="hpdb_statewide"),
])

# 5 ------------------------------------------------------------------------------------------
section("5", "Import and export", "CHIRP, ICS 205 both ways, RadioReference and RepeaterBook. Items that need an "
        "account or approval are marked; skip them if you don't have it.", DESKTOP, [
    I("Program → Import ▾ → From CHIRP (CSV file)…. In Import from CHIRP, Browse… to a CHIRP CSV export from a "
      "ham radio. Leave System name CHIRP Import, Service type Ham, Use transmit tone to receive: OFF. Click "
      "Import.",
      "An Import report with a summary line and any Skipped / Warning / Note rows with line numbers.", "both"),
    I("Save to card and put the card back in. Wait for a local repeater from the CHIRP file.",
      "The radio receives the repeater (tone squelch where CHIRP had TSQL/DTCS).", "both"),
    I("Program → Export ▾ → ICS 205 radio plan (CSV or printable form)…. Pick Which channels, fill in 1. Incident "
      "name (for example Checklist Test), 6. Prepared by (name). Click Save CSV…, then Save printable form….",
      "Both files are written. The printable form opens in a web browser laid out like the FEMA ICS 205.",
      "both"),
    I("Program → Import ▾ → From an ICS 205 radio plan (CSV file)…. Pick the CSV just saved, System name ICS Test. "
      "Import.",
      "Each Zone/Grp becomes a department of ICS Test with the RX frequencies and tones; an Import report. "
      "Undo afterwards ({{mod}}+Z) to remove it.", "both"),
    I("Needs RadioReference Premium + app key. Import ▾ → From RadioReference…. Fill in Username (not email), "
      "Password, App key; Remember on this computer: ON. Under Find your county type your ZIP code and click "
      "Look up.",
      "Trunked systems and Conventional frequencies for your county load, each with Select / ✓ Selected.",
      "both"),
    I("Select one trunked system and one conventional category; click Import; Save to card; put the card back.",
      "Import report; the radio scans the imported items. The service types shown on the radio match "
      "RadioReference's tags (for example Fire Dispatch).", "both", star="rr_tag"),
    I("If your county has a P25 conventional channel with a NAC, import it.",
      "The channel editor shows the NAC (for example NAC 293) and the radio receives it.", "both",
      star="rr_nac"),
    I("RepeaterBook — CONDITIONAL: only once RepeaterBook has approved SDS Studio. Import ▾ → From RepeaterBook "
      "(ham repeaters)…. Paste your rbuapp_ token, Search by State and county, Search, select a few, Import.",
      "Repeaters import into Ham Repeaters, named call sign + city. \"Data courtesy of RepeaterBook.com.\" is "
      "shown. Until approval, mark this item \"not yet possible\".", "both", star="rb_live"),
    I("RepeaterBook token check: paste a token that starts with app_ (a shared token).",
      "It is refused.", "pc"),
])

# 6 ------------------------------------------------------------------------------------------
section("6", "Map tab and the trip planner", "Pins, range circles, moving a site, then a travel list scanned on "
        "the road. Map pictures need the internet.", DESKTOP, [
    I("Open the Map tab with a card and list open.",
      "Sites and departments listed with Site/Department · system and their location; pins with range circles "
      "(blue = trunked site, red = conventional department, green = trunked department); © OpenStreetMap "
      "contributors in the corner.", "both"),
    I("Zoom with the mouse wheel, drag to pan, use +, − and ⤢. Click the map, then use the + / − keys and the "
      "arrow keys.",
      "Each one zooms or pans smoothly, centered where you expect. Note anything that jumps.", "pc",
      star="map_pointer"),
    I("Select a department, click Set location here (it reads Click the map… (Cancel)), and click the map.",
      "The pin moves; the list shows the new lat, lon · range mi; the Program list is unsaved.", "both"),
    I("Type 5 in Range (miles), click Apply. Then drag the orange circle's edge.",
      "The circle becomes 5 miles, then follows the drag (0.1–999.9 mi).", "both", star="map_pointer"),
    I("Program → Save to card; reopen the card; open Map.",
      "The moved location and range are still there.", "both"),
    I("If a system in your list shows a dashed box (N rectangle(s)), note it, and when you are inside and "
      "outside that box with location control on, watch the radio.",
      "Inside the box the radio scans it; outside it does not. Mark \"not tested\" if no list has rectangles.",
      "both", star=("map_rect", "hpdb_rect")),
    I("Map → Trip. Type your home ZIP and a destination ZIP (for example 60098, 53703) in ZIP code or lat,lon "
      "(Enter adds) and press Enter.",
      "Two numbered stops; a route line such as \"2 stops · … miles (straight lines between the points)\".",
      "pc"),
    I("Click Click map to add stops, click a point between them, then Click the map… (Done). Use ↑ and ✕.",
      "A third stop is added where you clicked; ↑ moves it, ✕ removes it.", "pc"),
    I("Corridor (miles each side) 10, click Find systems along the route.",
      "Results such as \"… systems within 10 mi of the route · … miles\", grouped by state leg (mile …–… · N "
      "systems), each with Pick. Systems from both states appear near the state line.", "pc",
      star="trip_state"),
    I("Import GPX… → Choose a GPX track or route: pick a GPX exported from a real Garmin or phone app.",
      "The track's points become the route. Write the device or app in Notes.", "pc", star="trip_gpx"),
    I("Pick the systems you want (or Pick all), click Create travel list…. Keep the name Trip - … to …, click "
      "Create.",
      "\"Created \"Trip - …\" (f_00000….hpd) with N systems, location control on.\" and the backup folder; the "
      "list appears on Program at once.", "100"),
    I("Put the card in the SDS100. Turn your home lists off with their list quick keys. Give the radio its "
      "location (GPS, or set your location/ZIP on the radio as you travel).",
      "The travel list is on and is scanned with no other setup.", "100", star="trip_lc"),
    I("Drive the route (as a passenger). Update the radio's location or ZIP as you go if it has no GPS.",
      "The radio picks up the systems in reach along the way and drops ones left behind. Write where it "
      "changed in Notes.", "100", star="trip_road"),
    I("While on the road, watch a system whose talkgroup departments have no location of their own.",
      "Those talkgroups are scanned whenever one of the system's sites is in reach. Note what you saw.", "100",
      star="trip_unloc"),
])

# 7 ------------------------------------------------------------------------------------------
section("7", "Scanner Settings tab", "Once per radio. Change ONE value, Save to card, put the card back, and "
        "confirm the radio's own menu shows it. Put each value back afterwards.", DESKTOP, [
    I("Open the Scanner Settings tab.",
      "Scanner model: SDS100 (handheld) on the SDS100's card, SDS200 (base/mobile) on the SDS200's.", "both",
      star="productname"),
    I("Open BCDx36HP/profile.cfg on the card in a text editor and find the ProductName line.",
      "SDS200 on the SDS200's card. Write the SDS100's exact ProductName in Notes.", "both",
      star="productname"),
    I("General → Key beep: change it. Click Save to card.",
      "The old profile.cfg is backed up into SdsStudio_backups with a timestamp and app_data.cfg is deleted. "
      "On the radio, the key beep setting shows the new value.", "both"),
    I("General → open the Volume and Squelch lists. Pick a Volume a few steps from the current one and Save.",
      "SDS100's card: Volume 0–15, Squelch 0–15. SDS200's card: Volume 0–29, Squelch 0–19. After the card goes "
      "back in, the radio starts at the volume you picked.", "both"),
    I("General → Search with scan list and Search with scan: system avoid: flip each one (a yellow note says "
      "the names are garbled in the spec). Save.",
      "The radio's search-with-scan settings change to match. Write which radio setting each one changed.",
      "both", star="global_15_16"),
    I("Search & Close Call → Delay (seconds): change it. Save.",
      "The radio's search delay shows the new value.", "both"),
    I("Custom search ranges: click + Add range; set Name Checklist, Lower MHz 154.0000, Upper MHz 156.0000. "
      "Save.",
      "The radio's custom search list shows Checklist at the same position as the # column (write the # and "
      "the radio's number in Notes).", "both", star="srchid"),
    I("Close Call: change Alert light color and Bands to check. Save.",
      "The radio's Close Call settings show both changes.", "both"),
    I("Fire tone-out: count the rows, click + Add channel (if fewer than 32), set Name, Freq MHz, Tone A Hz, "
      "Tone B Hz. Save.",
      "The radio's tone-out list shows the new channel with those tones, and the same number of entries as "
      "the table.", "both", star="toneout32"),
    I("Weather & SAME: + Add group, Name Checklist, County 1 your county's FIPS code. Save.",
      "The radio's SAME groups show Checklist with that county code.", "both"),
    I("Location & clock: change Time zone (hours from UTC) by 1. Save.",
      "The radio's clock moves by an hour. Put it back.", "both"),
    I("Location & clock on a radio whose location was set by ZIP on the radio.",
      "Latitude and Longitude show the zeros stored on the card (0/0 = \"not stored\"). Expected, not a "
      "bug: the radio keeps using its ZIP.", "both"),
    I("Display & backlight: change ONE field at a time (Simple mode, Color mode, Motorola talkgroup format, "
      "EDACS talkgroup format, Flash LED), saving and checking each on the radio.",
      "Each change shows up as that same setting on the radio — not a different one. Note any mismatch.",
      "both", star="display_map"),
    I("Display & backlight, SDS100: Brightness, Key backlight. SDS200: Dimmer mode, Manual level, Dimmer "
      "low/middle/high (%). Change one, save, check.",
      "The radio's backlight/dimmer shows the new value; nothing else moved.", "both", star="backlight"),
    I("Battery (SDS100 only): change Low-battery alert interval and Battery save. Save.",
      "The SDS100's battery settings show the same values (note the units the radio uses).", "100",
      star="battery"),
    I("Service types: turn one type you never hear Off. Save.",
      "The radio shows that service type off. Turn it back on.", "both"),
    I("Avoid & IFX lists: type a frequency in Slot 1 of Search / Close Call avoid list (up to 16), leave the "
      "rest empty. Save.",
      "The radio's avoid list shows that one frequency and empty slots — no zeros or junk entries.", "both",
      star="ifx_empty"),
    I("Broadcast screen: Custom bands 0 → Screen On, Lower MHz 88.0000, Upper MHz 108.0000. Save.",
      "The radio's broadcast-screen custom band 0 shows 88–108 MHz (not a value off by 1000 or 1,000,000).",
      "both", star="broadcast"),
    I("Discovery sessions: + Add session under Conventional discovery (and under Trunked discovery for a trunked "
      "system). Save.",
      "discvery.cfg is written (created if missing) and backed up first. The radio's Discovery menu lists "
      "both sessions with the values shown.", "both", star="disc_defaults"),
    I("On the radio, open the new trunked discovery session.",
      "The radio reads it as a trunked session (proves the keyword SDS Studio writes).", "both",
      star="disc_kw"),
    I("Change a value and click Revert.",
      "The value goes back to what is on the card.", "both"),
])

# 8 ------------------------------------------------------------------------------------------
section("8", "Copy to another card, backups and restore", "Both cards connected at once (a reader for one, the "
        "radio in Mass Storage for the other).", DESKTOP, [
    I("Open the SDS200's card on Program. Click Copy to another card…. Copy to → Browse… → pick the SDS100's "
      "card in Select the other radio's card to copy TO (or its BCDx36HP folder).",
      "Copy from shows \"SDS200 — N favorites lists\"; What will change on the target card lists every list with "
      "Action Add / Update / Remove / Unchanged / Keep, and a summary line.", "both"),
    I("Click Show the changes on an Update row.",
      "+ lines (target gains) and - lines (target loses).", "both"),
    I("Click Apply.",
      "\"Done. The target card now has the source's favorites lists.\" The Report ends \"To undo it, open the "
      "target card on the Program tab and press Backups… there.\" The target has a new SdsStudio_backups folder "
      "and no app_data.cfg.", "both"),
    I("Eject, put the card in the SDS100 and scan the copied lists.",
      "The SDS100 loads every copied list and scans it normally.", "100", star="sync_accept"),
    I("On the SDS100, check volume, backlight, battery and location.",
      "Unchanged — each radio keeps its own profile.cfg.", "100"),
    I("Copy back: open the SDS100's card, Copy to the SDS200's card with Also copy custom searches: ON. Apply.",
      "Done; the SDS200's profile.cfg was backed up and only its custom searches changed.", "200",
      star="sync_append"),
    I("Put the card in the SDS200; scan the lists and look at its custom searches.",
      "The SDS200 loads the SDS100-written lists unchanged and shows the copied custom searches.", "200",
      star="sync_accept"),
    I("If the change list showed a Warning about a list quick key used twice, look at those two lists on the "
      "radio.",
      "Note what the radio does with the shared key. Mark \"not tested\" if no warning appeared.", "both",
      star="sync_qk"),
    I("Pick the same card for Copy from and Copy to.",
      "An Error; Apply is faded.", "pc"),
    I("Program → Backups…. Read Backups (newest first) and Compared with the card now.",
      "Each backup with time and kind (Favorites lists, Scanner settings (profile.cfg), Discovery sessions "
      "(discvery.cfg)), and per-list Same / Changed / Only in backup / Only on card.", "both"),
    I("Pick an older backup, a Changed list, click Restore just this list, then press Enter in Restore …?.",
      "Enter cancels (Cancel is the default): nothing changes. Click it again and click Restore: a safety backup "
      "is made first and app_data.cfg is deleted.", "both"),
    I("Put the card in the radio.",
      "The radio scans the restored version of that list.", "both", star="restore_radio"),
    I("Backups… → the safety backup → Restore this backup → Restore.",
      "The card is back to how it was before the restore; lists made since the older backup return.", "both",
      star="restore_radio"),
])

# 9 ------------------------------------------------------------------------------------------
section("9", "Live tab", "USB serial for both radios, then the network for the SDS200. Keep the radio "
        "scanning your busy channel.", DESKTOP, [
    I("Unplug and replug the radio, press . / no (Serial Port). On Live click USB serial, pick the port "
      "(for example {{port}}; click ↻ if missing), click Connect.",
      "Badge Connecting… then Connected (green). Status \"Connected to the SDS100 (Serial {{port}}).\" (your "
      "model and port).", "both"),
    I("SDS200 wrong-socket check: click Disconnect, move the USB cable to the radio's BACK USB socket (if it asks "
      "Select USB mode, press . / no), click ↻, pick the port that appears and click Connect. Afterwards move the "
      "cable back to the FRONT socket and connect again.",
      "On the back socket the badge never turns green and the red line says \"This USB port reaches the scanner's "
      "helper chip (it answered \"SDS100-SUB\"), not the scanner itself. On an SDS200, move the USB cable from the "
      "back port to the FRONT USB port, then press Connect again.\" Back on the front socket it connects normally.",
      "200"),
    I("Compare the dark status card with the radio's display for a few minutes.",
      "Model and firmware, mode, favorites list, system, department, site, channel, frequency (TGID first for "
      "trunked), service type and signal bars match the radio. ● RX shows while it receives.", "both"),
    I("Turn the radio's volume and squelch knobs.",
      "Vol / Sql on the card follow the knobs (they are read-only in SDS Studio).", "both"),
    I("Act on: Channel → Hold channel; then Release channel. Repeat with Department and System.",
      "The radio holds (Channel / Dept / System HOLD shows in orange); the button reads Release …; releasing "
      "returns to scanning.", "both"),
    I("Act on: Department → Avoid (temporary) → Yes, avoid it.",
      "The yellow strip asks \"Avoid the whole department \"…\" until the scanner is turned off?\"; the radio "
      "then skips it. Resume scan releases every hold.", "both"),
    I("Click ◀ Previous and Next ▶ with each Act on choice.",
      "The radio steps to the previous / next channel, department or system.", "both"),
    I("Scanner keys: click Menu, then ◀ Knob and Knob ▶, Knob push, then Menu again. Try Func, Replay and "
      "Avoid key.",
      "Each acts exactly like pressing that key on the radio (one press each).", "both", star="key_modes"),
    I("Wait for a transmission on your busy channel.",
      "When it ends, a row appears in Recent hits (Time, Channel / department, Frequency / TGID, Length). The "
      "same hit is on the Activity tab.", "both"),
    I("Click Clear list.",
      "Recent hits empties; the Activity tab still has the hit.", "both"),
    I("Pull the USB cable for 20 seconds, then plug it back in and press . / no.",
      "Badge \"No connection — trying again…\", status \"Lost contact with the scanner — trying again…\"; it "
      "returns to Connected by itself.", "both"),
    I("Click Disconnect. Choose Network (SDS200), type the SDS200's real address (for example 192.168.1.60), "
      "click Connect.",
      "\"Connecting to the SDS200 at 192.168.1.60…\" then \"Connected to the SDS200 (UDP …).\" (your address).",
      "200"),
    I("Over the network, let it scan a busy trunked system for 10 minutes, with long names and many display "
      "lines.",
      "The card keeps updating with complete, correct lines; no garbled or stuck fields and no Lost contact.",
      "200", star="gsi_udp"),
    I("Unplug the SDS200's Ethernet cable for 30 seconds, then plug it back in.",
      "No connection — trying again…, then Connected again by itself.", "200"),
    I("Close SDS Studio. Start it with  {{app}} --live 192.168.1.60  (your SDS200's address) in {{term}}.",
      "It opens straight on Live, connected to the SDS200.", "200"),
    I("Close and reopen SDS Studio normally; open Live.",
      "The last connection choice and port or address are remembered.", "pc"),
    I("Disconnect, leave the port box empty (or pick Network with no address) and click Connect.",
      "A red line: \"Pick a serial port (set the scanner's USB mode to Serial), or choose Network for an "
      "SDS200.\" or \"Type the SDS200's IP address (for example 192.168.1.50) first.\"", "pc"),
])

# 10 -----------------------------------------------------------------------------------------
section("10", "Live audio (SDS200 network)", "SDS200 only. On this computer the audio player is {{player}}. "
        "Connect on Live over the network first.", DESKTOP, [
    I("Connect the SDS100 (USB) and open the Audio panel.",
      "\"The connected scanner is an SDS100 — it can't send audio over the network.\" and the listen button is "
      "faded.", "100"),
    I("Connect the SDS200 over the network. Audio panel: check SDS200 address, click Listen: OFF.",
      "It reads Listen: ON; status Connecting to the scanner's audio… then Listening; you hear the radio "
      "through this computer when it receives.", "200", star="audio_rtsp"),
    I("This is the first real playback test on this OS: listen to a full transmission.",
      "Clear audio with no stutter. Write the computer's speaker/headset in Notes.", "200", os=("win", "mac"),
      star="audio_winmac"),
    I("Click Mute: OFF (reads Mute: ON), then off again; move Volume between 50% and 150%.",
      "Mute silences the speakers only; Volume changes the loudness.", "200"),
    I("Keep listening through at least 2 minutes with nothing received.",
      "Status stays Listening (silence while squelched is normal); no Audio lost.", "200", star="audio_silence"),
    I("Keep listening for 10 minutes in a row.",
      "The stream never drops (the session is kept alive).", "200", star="audio_keep"),
    I("While listening, unplug the SDS200's Ethernet cable. Plug it back in after 30 seconds.",
      "Within about 15 seconds: Audio lost — trying again…. After replugging it returns to Listening by "
      "itself (may take up to a minute). Write the seconds in Notes.", "200", star="audio_silence"),
    I("Click Listen ON/OFF five times quickly, then leave it ON.",
      "Audio comes back. Write how long it took and whether the radio ever stopped streaming.", "200",
      star="audio_backoff"),
    I("Second listener: while this computer listens, start Listen on a second computer (or second SDS Studio).",
      "The second one shows Audio lost — trying again… while the first keeps playing. Note it.", "200",
      star="audio_one"),
    I("Stop the first listener (Listen: ON → OFF).",
      "The second gets audio within about a minute. Write the seconds in Notes.", "200", star="audio_one"),
    I("Pull the first listener's network cable while it listens (abrupt stop), then try to listen from the "
      "second.",
      "The second gets audio after a delay. Write the seconds (community reports say about 60).", "200",
      star="audio_one"),
    I("Turn Record each transmission: OFF to ON (listening and connected). Wait for a transmission.",
      "A ▶ Play button on its Recent hits row; a file Recordings/YYYY-MM-DD/YYYYMMDD-HHMMSS_Channel.wav in "
      "{{recordings}}; ▶ Play opens it in the default player.", "200"),
    I("Disconnect (keep listening) with recording ON.",
      "\"Recording needs a scanner connection (Connect first) — listening only.\"", "200"),
    I("Preferences → Transcription: ON, Model file → Browse… to a ggml model (for example ggml-base.en.bin), "
      "Language en, Save. Stop and start listening.",
      "A few seconds after each recorded call: an italic transcript under the channel in Recent hits, a .txt "
      "beside the .wav, and text in the Activity tab's Transcript column. Write the model and how accurate.",
      "200", star="whisper"),
    I("Linux: while listening, run  pkill aplay  in a terminal. macOS: run  pkill play",
      "The sound stops and is NOT restarted by itself; Listen OFF then ON brings it back. Write what the "
      "status said.", "200", os=("mac", "linux"), star="aplay_crash"),
])

# 11 -----------------------------------------------------------------------------------------
section("11", "Waterfall, site analysis, LCN finder and rig link", "Panels under Recent hits on the Live tab. "
        "Connect first.", DESKTOP, [
    I("Waterfall panel → Enter waterfall mode.",
      "\"The scanner is on its waterfall screen.\" and the radio shows its waterfall.", "both", star="jpm_wf"),
    I("Click Read band edges.",
      "Lower, center and upper labels (for example 153.9750 MHz, 154.4150 MHz, 154.8550 MHz) match the radio's "
      "own waterfall screen.", "both", star="wf_gst"),
    I("Click Start waterfall; key up a nearby transmitter (or wait for your busy channel).",
      "Lines scroll down; the signal is a stripe at the right frequency, brighter when stronger. The line "
      "count rises.", "both", star="wf_fft"),
    I("Click Stop waterfall, then Start again.",
      "Lines stop arriving, then resume. No error in the status line.", "both", star="wf_onoff"),
    I("After Stop, watch the status line and line count for 10 seconds.",
      "No new lines and no error (the scanner accepted the stop). Note any message.", "both", star="wf_ack"),
    I("Click Resume scan (left). Let the radio stop on a trunked site in a favorites list. Site analysis → Use "
      "current site.",
      "\"Site \"…\" (index N).\"", "both"),
    I("Mode Current Activity → Start.",
      "\"Current Activity running. Press Resume scan (left) to stop.\" Rows with LCN, Frequency, TGID, Unit ID, "
      "Mode, Type / status; the frequencies are the site's real frequencies (compare with RadioReference).",
      "both", star="analyze_units"),
    I("Mode LCN Monitor → Start; then Pause / Resume; Clear.",
      "Each LCN shows Signal or Quiet; Pause stops updates, Resume restarts, Clear empties.", "both"),
    I("Mode LCN Finder → Start (on an EDACS or LTR site if you have one, otherwise any trunked site).",
      "Accuracy digits change as it works; found LCN-to-frequency pairs match RadioReference. Write what the "
      "digits did.", "both", star="lcn_digits"),
    I("Mode Activity Log → Start for a few minutes.",
      "One line per control-channel message, newest at the top. Copy two sample lines into Notes.", "both",
      star="ast_log"),
    I("Mode System Status → Start. Then Resume scan.",
      "name: value lines for the site; Resume scan returns the radio to scanning.", "both"),
    I("Start Hamlib for your rig in {{term}}: find its model number with  rigctl -l  then run, for example,  {{rig}}  "
      "(use your own model number and your rig cable's real port).",
      "rigctld keeps running.", "pc"),
    I("Rig link panel: rigctld computer 127.0.0.1, Port 4532, click Rig link: OFF.",
      "Rig link: ON; Last result \"Rig link on — rigctld at 127.0.0.1:4532. Nothing tuned yet.\"", "both"),
    I("Click Tune rig on a hit; then Tune rig to scanner now; then Follow scanner: ON.",
      "The rig tunes to the hit (\"hh:mm:ss Tuned to … MHz\"), then to the current frequency, then follows "
      "new frequencies (at most once a second).", "both"),
    I("Tune the rig to an NFM channel.",
      "The rig is set to FM with its normal filter (Hamlib has no narrow FM). Note the rig's mode.", "both",
      star="nfm"),
])

# 12 -----------------------------------------------------------------------------------------
section("12", "Activity tab", "History, search, reports, unit IDs, the radio's own logs, Discovery, ICS 214 and "
        "database changes.", DESKTOP, [
    I("Open Activity, Show: Today.",
      "Hits with Time, System, Department, Channel, Freq / TGID, Unit, Length, ♪, Transcript. The bottom "
      "says Activity database: {{settings}}/activity.db (size).", "both"),
    I("Type your busy channel's name, then its frequency, then a TGID in the search box.",
      "Only matching hits show each time.", "both"),
    I("Click a hit.",
      "Every field; ▶ Play / ■ Stop when recorded (SDS200), otherwise \"No recording was saved for this hit. "
      "…\"", "both"),
    I("Reports: Measure by Number of transmissions, then Total airtime.",
      "Busiest channels and talkgroups, By hour of day, By day of week, By system (Hits, Airtime, Channels, "
      "Units, Last heard).", "both"),
    I("Let the radio hear a digital conventional channel (P25 or DMR conventional) that sends unit IDs.",
      "The hit's Unit column shows the radio ID.", "both"),
    I("Let the radio hear a digital trunked talkgroup (for example STARCOM21).",
      "Write whether the Unit column fills in for talkgroup hits — yes or no is the answer we need.", "both",
      star="uid_tgid"),
    I("Search for a unit ID you saw.",
      "Only hits with that unit show.", "both"),
    I("Unit names: type Engine 3 (or a real name) for a unit and click Save.",
      "Status: \"Unit … on … is now \"Engine 3\".\"", "both"),
    I("Export names to favorites list… → Names heard on system, Into trunked system → Export. Program → Save to "
      "card. Put the card back in.",
      "\"Added or renamed N unit IDs in \"…\". …\" The radio shows the unit's name when that unit talks.", "both",
      star="uid_place"),
    I("On the radio: run a Discovery session (conventional, on a busy band) for a few minutes, and make a user "
      "recording with the radio's record key.",
      "The radio saves the session and the recording on its card.", "both"),
    I("Card in Mass Storage, open it on Program. Activity → Import from card….",
      "A window Import from card — report titled with the radio and ESN; counts for Activity logs read, Calls "
      "imported from the logs, Recordings found, Recordings imported (copied), Skipped. Click Copy report and "
      "keep it for the developer.", "both", star="card_actlog"),
    I("Show → Custom range covering the dates the status line names. Find the imported items.",
      "Log calls under their system as TGID n; the recording under Card recordings → User recordings, with the "
      "right date and time.", "both", star="card_hex"),
    I("Play the imported recording.",
      "It plays (or a note says it is not 16-bit PCM). Write which.", "both", star="card_rec"),
    I("Click Import from card… again.",
      "Counts under … already imported earlier; nothing is added twice.", "both"),
    I("Program → Discovery…. In Discovery results pick the run you made.",
      "Rows with Frequency (MHz), Mode / tone, Hits, Last heard, Database name, Known?, ♪; the run summary "
      "line; What was read from the card: … with few or no skipped lines.", "both", star="disc_layout"),
    I("Select two rows, Add the selected items to → ＋ new conventional system \"Discovery\" → new department, "
      "click Add to favorites list. Save to card, put the card back.",
      "\"Added 2 items. …\" The radio scans the new Disc … channels.", "both", star="disc_layout"),
    I("Activity → Show Last 7 days → Export ICS 214…. Fill 1. Incident name, 3. Name, 8. Prepared by (name). Click "
      "Save CSV…, Save printable form…, Save PDF….",
      "Three files. The preview reads \"7. Activity Log preview — N hits → N activity rows, N pages.\" Save PDF… is "
      "faded without LibreOffice.", "pc"),
    I("Open the PDF from Save PDF….",
      "24 rows on page 1, 36 on later pages, nothing cut off. Write the LibreOffice version in Notes.", "pc",
      os=("win", "mac"), star="ics214_pdf"),
    I("Open the printable form in Chrome or Edge (and Safari on a Mac) and print it.",
      "Every block prints on Letter paper as the FEMA form; nothing runs off the page.", "pc",
      star="ics214_html"),
    I("Program → Check against database…. Read What changed in the database.",
      "A summary such as \"… renamed · … gone · … new\" and rows tagged Renamed, Gone, New, Service type, Note.",
      "both"),
    I("Click Apply all safe changes, check the list on Program, Save to card, put the card back.",
      "\"Apply N database changes: done …\" (Undo would take it back). The radio scans the renamed and added "
      "items correctly.", "both", star="dbchg_radio"),
])

# 13 -----------------------------------------------------------------------------------------
section("13", "Alerts", "ntfy to your phone and MQTT to Home Assistant. Alerts fire only while connected on Live.",
        DESKTOP, [
    I("Alerts → Phone alerts (ntfy): click Phone alerts: OFF (reads ON), Server address https://ntfy.sh, click "
      "Suggest a topic. Subscribe to that exact topic in the ntfy phone app.",
      "A long random topic and \"Looks good. Subscribe to this exact topic in the ntfy app on your phone.\"",
      "pc"),
    I("Click Send test notification, then Save phone settings.",
      "\"Sent at hh:mm:ss. It should appear on your phone within a few seconds.\" and it arrives on the phone.",
      "pc", star="alerts_live"),
    I("Rules → Add rule. Rule name Checklist test; Channel = your busy channel's name; Trigger When someone "
      "starts talking; Phone (ntfy): ON. Click Save rules.",
      "The rule is listed On with its summary. Connected on Live, the next transmission sends a phone alert "
      "titled Checklist test.", "both", star="alerts_live"),
    I("Wait for a second transmission within 60 seconds.",
      "No second alert (Quiet time after an alert, 60 s).", "both"),
    I("Change the Trigger to When they stop talking, Minimum length (seconds) 5. Save rules.",
      "Only transmissions longer than 5 seconds alert, after they end.", "both"),
    I("Home Assistant (MQTT): Home Assistant: ON, Broker address (your Home Assistant, for example "
      "192.168.1.20), Port 1883, Username, Password, Scanner name SDS200 Scanner, Scanner ID sds200, Model SDS200. "
      "Click Test connection.",
      "\"Success: connected to …\" within 20 seconds.", "both", star="alerts_live"),
    I("Click Save Home Assistant settings (while connected on Live).",
      "First click: \"The scanner is connected. Saving will disconnect it. Click Save again to continue, or "
      "change a field to cancel.\" Second click saves; reconnect on Live.", "both"),
    I("In Home Assistant, open the MQTT integration's devices.",
      "A device named SDS200 Scanner with Receiving, System, Department, Channel, Frequency, Talkgroup ID, Unit "
      "ID, Service type and Last hit, updating as hits arrive.", "both", star="alerts_live"),
    I("Turn the rule's Home Assistant (MQTT): ON, Save rules, wait for a hit.",
      "Home Assistant receives the alert on sdsstudio/sds200/alert (your Scanner ID).", "both",
      star="alerts_live"),
    I("Restart Home Assistant (and its MQTT broker) while SDS Studio stays connected.",
      "After it comes back, the device and its sensors are still there and keep updating. Write what you saw.",
      "both", star="ha_restart"),
    I("Stop the broker and let a hit come in.",
      "The hit is still on Activity, scanning continues, and Last error shows the problem.", "both"),
])

# 14 -----------------------------------------------------------------------------------------
section("14", "Preferences, saved settings and secrets", "", DESKTOP, [
    I("Change Keep for, look at the bottom bar, click Undo changes.",
      "• changed by the section and \"You have unsaved changes.\"; Undo: \"Changes undone.\"", "pc"),
    I("Click Reset to defaults in Map tiles.",
      "\"Defaults filled in — click Save to keep them, or Undo changes.\"", "pc"),
    I("Activity database → Browse… to a new file, Save while connected on Live.",
      "\"Saving will disconnect the scanner (the live connection restarts with the new activity database).\" "
      "→ Save and disconnect. In use: shows the new file; new hits go there. Set it back afterwards.", "pc"),
    I("Map tiles → Download map tiles: ON → OFF, Save, restart SDS Studio, open Map.",
      "\"Offline — cached tiles and grid only\". Turn it back on.", "pc"),
    I("Updates → Check now.",
      "\"You have the latest version (…).\", \"SDS Studio … is available (you have …).\" or \"Couldn't check "
      "for updates: …\"; This is SDS Studio version … shows your version (write it on the sign-off page).",
      "pc"),
    I("Database age check → Warn after 1 day, Save; open Database; run  {{sds}} card-info {{card}}",
      "The freshness line turns amber and card-info prints \"OLDER THAN 1 DAYS.\" Set it back to 30.",
      "pc"),
    I("Where SDS Studio keeps its settings → Open settings folder.",
      "{{settings}} opens (for example {{settings_eg}}) with settings.json, secrets.json (if anything was "
      "remembered), activity.db, alert-rules.json and tiles.", "pc"),
    I("Click Help ▾ (right end of the tab row) → User Manual (online); then Help ▾ → What's new; then "
      "Help ▾ → About SDS Studio.",
      "The browser opens ke4con.github.io/SdsStudio with the Installation Guide, User Manual, Programming "
      "Guide and Change Log, each with a PDF button; What's new opens the Change Log section; About switches "
      "to the Preferences tab.", "pc"),
    I("Scroll to About SDS Studio at the bottom of Preferences; click Read the license (GPL v3), then Source code.",
      "SDS Studio and the same version as the Updates section, \"Copyright © 2026 James Rospopo, KE4CON\" and "
      "the notice \"SDS Studio is free software … ABSOLUTELY NO WARRANTY …\". The browser opens the GNU GPL v3 "
      "page, then github.com/KE4CON/SdsStudio.", "pc"),
    I("Open settings.json in a text editor and search for your RadioReference password, MQTT password and ntfy "
      "token.",
      "None of them are in settings.json; they are only in secrets.json.", "pc"),
    I("Check who can read secrets.json: run  {{perm_cmd}}",
      "-rw------- (owner only).", "pc", os=("mac", "linux")),
    I("Check secrets.json's place: it is in your own %APPDATA%\\SdsStudio, not beside the program.",
      "Only your Windows account's profile holds it.", "pc", os=W),
    I("RadioReference → Forget saved password and app key.",
      "Takes effect at once; the button fades; the RR password and key are gone from secrets.json.", "pc"),
    I("Close SDS Studio and reopen it.",
      "Every saved preference, alert rule, Live connection choice and audio volume is as you left it.", "pc"),
])

# 15 -----------------------------------------------------------------------------------------
section("15", "Command-line tool (sds)", "Every sds command. Type the commands in {{term}}. Use your own card "
        "location ({{card_note}}), port and address — the ones shown are examples. Before starting, make a test "
        "folder:  {{testdir}}  — and Disconnect the desktop app's Live tab so the port is free. "
        "After a command, {{exitcode}} shows its exit code.", ALL, [
    I("{{sds}} --help",
      "The full list under SD card / favorites lists, Import / export, Live control, Activity and app.", "pc"),
    I("{{sds}} frobnicate   (a made-up command), then {{exitcode}}",
      "\"Unknown command 'frobnicate'.\" and the help; exit code 2.", "pc"),
    I("{{sds}} lists {{card}}",
      "The model and firmware, Data folder:, then one line per list (QK, name, file, counts).", "both"),
    I("{{sds}} show {{list1}}",
      "The list as a tree of systems, sites, departments and channels.", "both"),
    I("{{sds}} validate {{card}}  then {{exitcode}}",
      "Each problem and a total; exit code 0 with no errors (1 with errors).", "both"),
    I("{{copy_list}}  — then change a channel name in the desktop app, save — then  "
      "{{sds}} diff before.hpd {{list1}}",
      "Each change on its own line and a count at the end.", "both"),
    I("{{sds}} export {{list1}} channels.csv",
      "channels.csv is written in the test folder.", "both"),
    I("On a copy only:  {{copy_list2}}  then  {{sds}} import channels.csv f_000001.hpd",
      "Rows are added to the copy (import adds; existing channels stay) and f_000001.hpd.bak is kept beside it.",
      "both"),
    I("{{sds}} new-list {{card}} \"Checklist CLI\"",
      "The list is created (backup first, app_data.cfg deleted). The radio shows Checklist CLI.", "both"),
    I("{{sds}} profile {{card}}",
      "Volume, squelch, priority, Close Call, location and counts of custom searches and tone-outs; no errors.",
      "both"),
    I("{{sds}} card-info {{card}} --warn-days 1",
      "Model, ESN, firmware, database date and age with OLDER THAN … warning, ZIP/City table versions, list "
      "counts.", "both"),
    I("{{sds}} sync {{card}} {{card2}} --dry-run   (source first; both cards connected)",
      "Each list as Add / Update / Remove / Unchanged / Keep with its changes; nothing is written.", "both"),
    I("{{sds}} backups {{card}}",
      "Every backup in SdsStudio_backups, newest first, with name, time, kind, contents and how it differs.",
      "both"),
    I("{{sds}} restore {{card}} favorites_lists_20261018_143005 --list f_000001.hpd   (type the exact backup name "
      "backups printed, not this example)",
      "The card is backed up first, then that one list is put back. A wrong name: \"No backup called '…'. Run "
      "'sds backups …' to see them.\"", "both", star="restore_radio"),
    I("{{sds}} db {{card}} --state IL --county McHenry --statewide   (your state and county)",
      "The county's systems plus statewide and multi-state ones (STARCOM21 in Illinois).", "both"),
    I("{{sds}} db {{card}} --zip 60098 --radius 20   (your ZIP)",
      "The ZIP's state and position from the card's ZIP table, then systems within 20 miles.", "both"),
    I("{{sds}} db {{card}} --near 42.31,-88.45 --radius 20 --state IL   and   {{sds}} db {{card}} --name "
      "\"Starcom\" --state IL",
      "Systems near that point; then STARCOM21. Without --state: \"Add --state with --near …\".", "both"),
    I("{{sds}} trip {{card}} --stops 60098,53703 --width 10   (your ZIP codes)",
      "Systems along the route by state, in order, with their miles.", "both", star="trip_state"),
    I("{{sds}} db-changes {{card}} f_000001.hpd",
      "Renamed, gone, new and service-type changes, with can apply on the safe ones; nothing changed.", "both"),
    I("{{sds}} import-chirp radio.csv f_000001.hpd   (a CHIRP export and the copy in the test folder)",
      "Skipped rows, warnings and notes, then a one-line summary; system CHIRP Import.", "both"),
    I("{{sds}} export-ics205 f_000001.hpd plan.html --incident \"Checklist Test\"  then  "
      "{{sds}} export-ics205 f_000001.hpd plan.csv  then  {{sds}} import-ics205 plan.csv f_000001.hpd",
      "plan.html (printable form) and plan.csv are written; the import adds an ICS 205 system with a summary.",
      "both"),
    I("{{sds}} export-ics214 --from 2026-10-20 --incident \"Checklist Test\" ics214.html   (today's date), then "
      "the same with ics214.csv and ics214.pdf",
      "Each file is written (the .pdf needs LibreOffice). Exit code 1 if there is no activity database yet.",
      "pc"),
    I("RepeaterBook — CONDITIONAL (after approval):  {{sds}} import-repeaterbook f_000001.hpd --state IL "
      "--county McHenry --token-from-settings",
      "Repeaters imported and \"Data courtesy of RepeaterBook.com.\" printed. Until approval mark \"not yet "
      "possible\".", "pc", star="rb_live"),
    I("{{sds}} import-repeaterbook f_000001.hpd --state IL --county McHenry --token abc",
      "Refused: the token is never accepted on the command line.", "pc"),
    I("Radio in Mass Storage mode:  {{sds}} ports",
      "\"No serial ports found. Is the scanner's USB mode set to Serial?\"", "pc"),
    I("Radio in Serial Port mode:  {{sds}} ports",
      "The radio's port is listed (for example {{port}}).", "both"),
    I("{{sds}} status --serial {{port}}",
      "Model, firmware and via …, then Mode, List, System, Department, Channel, Volume / Squelch / Signal.",
      "both"),
    I("{{sds}} status --udp 192.168.1.60   (your SDS200's address)",
      "The same, over the network.", "200"),
    I("{{sds}} monitor --serial {{port}} --log hits.csv   — wait for two transmissions, then press Ctrl+C.",
      "A live line per hit; hits.csv has them; the hits are in the activity database; saved alert rules fire "
      "(phone/Home Assistant) if set up on this account.", "both"),
    I("{{sds}} monitor --udp 192.168.1.60   (your SDS200), then Ctrl+C",
      "The same over the network.", "200"),
    I("{{sds}} key --serial {{port}} Menu   then   {{sds}} key --serial {{port}} Menu press",
      "Each opens or closes the radio's menu exactly like one short press.", "both", star="key_modes"),
    I("{{sds}} key --serial {{port}} Func long",
      "The radio does what a long press of that key does (see the owner's manual). Write what happened.",
      "both", star="key_modes"),
    I("{{sds}} key --serial {{port}} Func hold   then, 3 seconds later,   {{sds}} key --serial {{port}} Func release",
      "The radio acts as if the key were held down, until release. Write what happened.", "both",
      star="key_modes"),
    I("{{sds}} key --serial {{port}} D5   and   {{sds}} key --serial {{port}} KnobRight",
      "The radio sees a 5 and one knob click right. A wrong name: \"Unknown key '…'. Keys: …\"", "both"),
    I("While the radio sits on a department, run  {{sds}} raw --serial {{port}} \"GSI\"  and find the "
      "Department line's Index=\"…\" number. Then  {{sds}} hold --serial {{port}} DEPT 12  (that number).",
      "The radio holds that department.", "both"),
    I("{{sds}} release --serial {{port}} department   (with the department from the step above still held)",
      "Prints Released department '…'. and the radio scans again. Run it once more: \"The department isn't "
      "held.\" and the radio is not held again.", "both"),
    I("Hold the department again (step above), then  {{sds}} scan --serial {{port}}",
      "Prints \"Released the hold — scanning.\" and the radio scans again with no hold left on (before "
      "2026-11-29 scan left holds on).", "both"),
    I("{{sds}} raw --serial {{port}} \"GLT,FL\"",
      "XML listing the favorites lists; exit code 0.", "both"),
    I("{{sds}} raw --serial {{port}} \"PSI,1000\"   then   {{sds}} raw --serial {{port}} \"PSI,0\"",
      "Each prints PSI,OK and exits with code 0 (on the SDS200 the interval is milliseconds and PSI,0 stops "
      "the pushes — confirmed 2026-11-29).", "both"),
    I("{{sds}} raw --serial {{port}} \"QSH,1544150\"   (your busy frequency in units of 100 Hz: 154.4150 MHz "
      "→ 1544150). Then  {{sds}} scan --serial {{port}}",
      "The radio goes to Quick Search Hold on exactly your frequency (not ten or a hundred times off), then "
      "scans again. (100 Hz units confirmed on the SDS200, 2026-11-29.)", "both"),
    I("{{sds}} report --days 7",
      "Busiest channels and talkgroups by talk time and a by-hour chart.", "pc"),
    I("{{sds}} import-card-activity {{card}}",
      "The same report as Activity → Import from card…; a second run adds nothing twice.", "both",
      star="card_actlog"),
    I("{{sds}} --version",
      "Three lines: SDS Studio and its version, \"Copyright © 2026 James Rospopo, KE4CON\", and the GNU GPL v3 "
      "notice with ABSOLUTELY NO WARRANTY. A file named LICENSE sits beside the installed sds program.", "pc"),
    I("{{sds}} check-update",
      "\"SDS Studio … — no newer release found (or GitHub couldn't be reached).\" or \"SDS Studio … is "
      "available:\" with the link.", "pc"),
])

# 16 -----------------------------------------------------------------------------------------
section("16", "Station server and web remote", "The headless server and the phone/tablet web remote. "
        "It ships in the Linux packages (the Raspberry Pi and Linux desktop).", ("linux", "pi"), [
    I("Linux desktop only: run the one-command setup again and answer y at Set up the station server on this "
      "computer? [y/N]; answer the questions as in the Raspberry Pi checklist (port, token, scanners).",
      "\"OK: Station server is running and will start automatically after every restart\", the address and "
      "the token.", "pc", os=L),
    I("Run  systemctl status sdsstudio-server  (press q to leave).",
      "active (running).", "pc"),
    I("Run  sudo journalctl -u sdsstudio-server -n 50",
      "\"Activity database: /var/lib/sdsstudio/activity.db\", \"SDS Studio station: N scanner(s): …\" naming "
      "each scanner, and the web remote address.", "pc"),
    I("Run  sudo ls -l /etc/sdsstudio/server.json  and  sudo cat /etc/sdsstudio/server.json",
      "Owner sdsstudio, -rw------- (only the server can read it). The file has port, bind, token, activityDb "
      "and one entry per scanner.", "pc"),
    I("Run  sdsstudio-server --help  and  sdsstudio-server --generate-token",
      "The options list (--config, --port, --bind, --token, --https, --generate-token, --version, --help); then a new "
      "random token.", "pc"),
    I("On the phone (same Wi-Fi, not cellular) open the address the setup printed, for example "
      "http://192.168.1.50:8536. Type a wrong token and tap Connect.",
      "A dark page SDS Studio Station with Access token needed; then \"That token wasn't accepted. Check it and "
      "try again.\" and the badge Token rejected.", "pc"),
    I("Type the right token, tap Connect.",
      "One card per scanner, Recent hits (\"Nothing heard yet.\" at first), badge Live.", "pc"),
    I("Open http://raspberrypi.local:8536 (your host name) on the phone; then a fresh browser tab with the "
      "address plus /?token= and your token.",
      "The .local name works (or note it doesn't on this phone). The ?token= link logs in and the token "
      "disappears from the address bar.", "pc"),
    I("Compare each card with its radio.",
      "Name, mode · list, channel, system › department, frequency, TG, service type, signal bars and the footer "
      "(connection, model and firmware, Vol · Sql) match. The RX badge pulses amber while receiving.", "both"),
    I("Tap Channel, then Hold; tap Release. Repeat with Dept and System.",
      "The radio holds; the button turns amber and reads Release; a message confirms (for example \"Holding "
      "channel '…'.\"); Release resumes.", "both"),
    I("Tap Dept, then Avoid; confirm.",
      "The browser asks \"Avoid this whole department until the scanner is turned off?\"; the radio skips it.",
      "both"),
    I("Tap Scan, then Next.",
      "The radio resumes scanning, then steps to the next channel.", "both"),
    I("On the SDS200's card tap Listen. Wait for a transmission.",
      "The button turns green and reads Stop listening; the line under it goes from Connecting to the scanner's "
      "sound… to Listening. You hear the radio on the phone, clear and without gaps, within about a second. The "
      "SDS100's card has no Listen button.", "200", star="srv_audio"),
    I("Keep the phone listening and tap Listen on a second phone or computer too.",
      "Both hear the scanner at the same time.", "200", star="srv_audio"),
    I("Tap Stop listening on both, wait 15 seconds, then listen straight from the desktop app's Audio panel (the "
      "SDS200's own address).",
      "The desktop app gets the sound: the station has let go of the scanner.", "200", star="audio_one"),
    I("While listening, unplug the SDS200's Ethernet cable for 30 seconds, then plug it back in.",
      "The line under the button turns amber (No sound from the scanner yet; trying again…); the sound returns by "
      "itself, within about two minutes. Write how long it took.", "200", star="audio_backoff"),
    I("Listen on an iPhone and on an Android phone; lock each screen for a minute, then unlock.",
      "Write for each phone whether the sound went on while locked and whether it came back by itself.", "200",
      star="srv_audiophone"),
    I("On another computer open SDS Studio's Live tab, click Station, type the Pi's address and the access token, "
      "and click Connect (pick the SDS200 if a Scanner list appears).",
      "The badge turns green and the card shows the same channel as the radio. Hold, Release, Avoid and Next each "
      "work within about a second.", "200", star="srv_desktop"),
    I("In its Audio panel click Listen while a phone is also listening through the station.",
      "The panel says Sound comes through the station; both play the radio.", "200", star="srv_desktop"),
    I("Start the waterfall on that computer. From the phone page, tap Hold and then Release.",
      "The waterfall keeps moving and the phone's buttons still work. Write anything that stalls.", "200",
      star="srv_dtwater"),
    I("Turn the Pi's Wi-Fi or network off for a minute, then on again, with SDS Studio still connected.",
      "The badge says No connection — trying again…, then turns green by itself. Write how long it took.", "200",
      star="srv_desktop"),
    I("Put the radio in ID Search mode on a trunked system (owner's manual). Tap Channel, Hold on a talkgroup, "
      "then Next.",
      "The radio holds that talkgroup, then steps to the next one. Write what happened.", "both",
      star="srv_idsearch"),
    I("With both radios on the station, use each card's buttons.",
      "A tap on one card never affects the other. Recent hits mixes both, with each scanner's name.", "both"),
    I("Turn a radio's volume and squelch knobs.",
      "Vol · Sql on its card follow; the page has no way to change them (read-only by design).", "both"),
    I("Unplug the USB radio for 20 seconds, plug it back in and press . / no (Serial Port).",
      "Its card shows No connection and a red error line, then reconnects by itself. If it only came back after "
      "sudo systemctl restart sdsstudio-server, mark Fail and write it.", "both", star="srv_serialerr"),
    I("Unplug the SDS200's Ethernet cable for 30 seconds, then plug it back in.",
      "Its card shows No connection, then recovers by itself.", "200"),
    I("Run  sudo reboot  — after a few minutes, look at the phone page (without retyping the token) and run  "
      "systemctl status sdsstudio-server",
      "Reconnecting…, then Live with both cards; active (running).", "pc"),
    I("Run  ls -l /var/lib/sdsstudio/activity.db  before and after a few hits.",
      "The file exists and grows.", "pc"),
    I("Copy /var/lib/sdsstudio/activity.db to a desktop computer and point Preferences → Activity database → "
      "Database file at the copy.",
      "The station's hits appear on that computer's Activity tab.", "pc"),
    I("Optional: open  sudo nano /etc/sdsstudio/server.json  and add  \"hitsCsv\": \"/var/lib/sdsstudio/sds100-hits.csv\"  "
      "to one scanner (comma-separated like the other settings); save with Ctrl+O, Enter, Ctrl+X; then run  "
      "sudo systemctl restart sdsstudio-server",
      "That CSV fills with the scanner's hits.", "pc"),
    I("Misspell a setting (udpport instead of udpPort), restart, read the journal. Then fix it and restart.",
      "The server refuses to start and the journal names the bad setting; fixed, it starts.", "pc"),
    I("Optional: add  \"https\": true,  restart, open https://… on the phone.",
      "The browser warns once about the certificate; after continuing, the page works over https.", "pc"),
    I("Run the setup again and press Enter at Settings already exist in /etc/sdsstudio/server.json. Keep them "
      "(and the same access token)? [Y/n].",
      "The station restarts with the same token; the phone keeps working without retyping.", "pc"),
    I("Back up the station: run the five commands from the Installation Guide, Chapter 9 (mkdir, systemctl stop, "
      "cp -a, systemctl start, chown) with today's date.",
      "~/sdsstudio-backup-… holds server.json and the sdsstudio folder; the station is running again.", "pc"),
    I("Check the router: no port forwarding for 8536 or 50536.",
      "Neither port is forwarded (home network or VPN only).", "pc"),
])

section("16", "Station server", "The station server ships only in the Linux packages. On this computer there is "
        "nothing to install or test here.", ("win", "mac"), [
    I("Nothing to run on this computer. If you have a Raspberry Pi or Linux station, test the web remote from "
      "this computer's browser using the Raspberry Pi checklist, section 16.",
      "Marked n/a on this computer.", "pc"),
])

# Pi-only extras -------------------------------------------------------------------------------
section("3–14", "What the Raspberry Pi checklist leaves out", "These desktop-app sections are not part of the "
        "headless station test. If this Pi runs the desktop (not Lite), run the Linux desktop checklist on it "
        "for them.", P, [
    I("Program, Database, Map and trip planner, Scanner Settings, Copy to another card / Backups (sections 3–8 "
      "of the desktop checklists).",
      "n/a here — desktop app only. Card commands in section 15 need the card mounted; Raspberry Pi OS Lite "
      "does not mount it by itself, so skip them on Lite.", "pc"),
    I("Live tab, Live audio, Waterfall / site analysis / rig link (sections 9–11).",
      "n/a here — the station server has no audio, waterfall or rig link. Live control is tested through the "
      "web remote and sds.", "pc"),
    I("Activity tab, Alerts tab, Preferences (sections 12–14).",
      "n/a here. sds monitor (section 15) uses the alert settings saved by the desktop app on the same account; "
      "on a headless Pi with none saved, it only logs hits.", "pc"),
    I("Updating and removing on the Pi: run the one-command setup again and keep the settings; later  "
      "sudo apt remove sdsstudio  and reinstall.",
      "Update: the station restarts with the same token. Remove: the service is stopped and switched off, "
      "/etc/sdsstudio and /var/lib/sdsstudio are kept; after reinstalling, phones keep working.", "pc"),
])
