# SDS Studio — User Manual (summary)

*Programming, monitoring and control for the Uniden **SDS100** and **SDS200** scanners.*

> **This is the plain-Markdown summary of the user manual.** The full, illustrated manual — every
> screen, every field, worked examples, and a Troubleshooting section for every feature — is
> **`docs/published/SdsStudio_User_Manual.docx`** (with a printable `.pdf` beside it), built from `docs/user-manual/chapters/*.json`
> (run `python docs/user-manual/build.py`). Its Markdown mirror is
> `docs/user-manual/SdsStudio_User_Manual.md`. Installing is covered in the separate
> **Installation Guide** (`docs/published/SdsStudio_Installation_Guide.docx`).

Chapter numbers below refer to the full manual.

---

## Contents

1. [Introduction](#1-introduction)
2. [A tour of the window](#2-a-tour-of-the-window)
3. [Opening a card and the Program tab](#3-opening-a-card-and-the-program-tab)
4. [Program tab editing tools](#4-program-tab-editing-tools)
5. [Database tab](#5-database-tab-homepatrol-database)
6. [Import and export: CHIRP, ICS 205, RadioReference](#6-import-and-export-chirp-ics-205-radioreference)
7. [Map tab](#7-map-tab)
8. [Scanner Settings tab](#8-scanner-settings-tab)
9. [Live tab: connecting and controlling](#9-live-tab-connecting-and-controlling)
10. [Live audio, recordings and transcription (SDS200)](#10-live-audio-recordings-and-transcription-sds200)
11. [Waterfall, site analysis and rig link](#11-waterfall-site-analysis-and-rig-link)
12. [Activity tab](#12-activity-tab)
13. [Alerts tab](#13-alerts-tab)
14. [Preferences tab and updates](#14-preferences-tab-and-updates)
15. [The command-line tool `sds`](#15-the-command-line-tool-sds)
16. [Station server and web remote](#16-station-server-and-web-remote)
17. [Reference: troubleshooting, glossary, keys, navigation, licenses](#17-reference)

---

## 1. Introduction

SDS Studio is a free, open-source (GNU GPL v3) program by Jim, KE4CON, for the **Uniden SDS100
and SDS200 — and only those two**. It does not support the SDS150, BCD436HP or BCD536HP. It runs on
Windows, macOS, Linux and the Raspberry Pi.

It edits the programming on the scanner's **microSD card**, controls the scanner live over **USB
serial** (both models) or the **network** (SDS200 only), logs every transmission, records and
transcribes SDS200 audio, and sends alerts to your phone (ntfy) or Home Assistant (MQTT).

The package contains three programs: the desktop app **SDS Studio**, the command-line tool
**`sds`**, and the headless **station server** `sdsstudio-server` with a phone/tablet **web remote**.

**The safety promise — never damage the card.**
- The first save after opening a card copies `favorites_lists` into `SdsStudio_backups` beside
  `BCDx36HP` (never inside `favorites_lists`). Settings files are backed up the same way.
- Only the lines you changed are rewritten; everything else — even parts SDS Studio does not
  understand — is written back exactly as it was.
- **Validate** checks lists against Uniden's rules. Errors block saving; warnings never do.
- After writing programming, `app_data.cfg` is deleted, as Uniden's specification requires; the
  scanner rebuilds it.
- Make your own full copy of the card before first use anyway.

**Not yet confirmed on a real radio.** Everything follows Uniden's File Specification v2.00 and
Remote Command Specification v1.02 and is tested against sample files and simulated scanners, but
the final checks on real SDS100/SDS200 radios and Sentinel-written cards are not finished. The
manual labels each affected feature. The most basic one: the column layout of Sentinel-written
`.hpd` files has not yet been compared with SDS Studio's reading of them.

---

## 2. A tour of the window

The window, titled **SDS Studio — SDS100 / SDS200**, has eight tabs: **Program, Database, Map,
Scanner Settings, Live, Activity, Alerts, Preferences**. Each tab has a toolbar along its top and a
**status line** at its bottom that says what just happened — read it whenever something seems not
to work. SDS Studio reopens the last card automatically if it is still connected.

| You see | Meaning |
| --- | --- |
| Blue button | The main action on that screen |
| Faded button | Not available yet (open a card, make a change, or **Connect** first) |
| Button ending **ON**/**OFF** (or **On/Off**, **Pick/Picked ✓**, **Select/✓ Selected**) | A toggle button; the text shows its state |
| Button ending **…** | Opens a window or a file/folder picker |
| Button ending **▾** | Opens a short menu |
| Red-outlined box with red text | The value is not allowed; the text says why |

Some boxes apply as you type (a channel **Name**); others apply when you leave the box (**Freq /
TGID**, **Tone / NAC**, **Number tag**) — press **Tab**.

**Tabs share work.** The card and list opened on **Program** are the ones **Database**, **Map**,
**Activity** (unit names) and the import windows use. Their edits make the list *unsaved*; write
them with **Save to card** on Program. **Scanner Settings** has its own **Save to card**.

**Update bar.** When a newer release exists, a yellow bar above the tabs says, for example,
**SDS Studio 1.2.0 is available (you have 1.0.0).** with **Download** (opens the release page; never
installs anything) and **Dismiss** (until next start).

**Start-up options.** Add a card location to open it (`sdsstudio /media/pi/SDSCARD`), or
`--live` and an SDS200 address to go straight to Live connected (`sdsstudio --live 192.168.1.60`).

---

## 3. Opening a card and the Program tab

**Open:** connect the card (scanner USB in **Mass Storage** mode, or a card reader). Click
**Open SD card…**, pick the card or its `BCDx36HP` folder in the window **Select the scanner's SD
card (or its BCDx36HP folder)**, and confirm. The status line names the model and counts the lists.

**Toolbar:** **Open SD card…**, **Validate**, **Save to card**, **Import CSV…**, **Export CSV…**,
**Import ▾**, **Export ▾**, and the card path.

| Column | Shows | Controls under it |
| --- | --- | --- |
| **Favorites lists** | Each list's name and file (`f_000001.hpd`) | **Name for new item**, **New list** |
| **Systems and departments** | Systems; under each, departments and (trunked) sites, with counts; **⊘** = avoided | **+ Conventional**, **+ Trunked** + system-type list, **+ Department**, **+ Site**, **Delete** |
| **Channels / talkgroups** | Frequency or TGID, name, service type, **⊘** | **Frequency (MHz) or TGID**, **+ Add**, **Delete**, channel editor |

- Type a name in **Name for new item** before clicking an add button; empty gives defaults such as
  **New Department**.
- **+ Site** uses a frequency typed in the Frequency/TGID box as the site's first frequency.
- Trunked types: **P25Standard, P25OneFrequency, P25X2_TDMA, Motorola, Edacs, Ltr, MotoTrbo,
  DmrOneFrequency, Nxdn, NxdnOneFrequency**.
- **Delete** (both) deletes every selected item, with no confirmation — **Undo** brings them back.
- **Switching lists keeps unsaved changes** (and each list's undo history and selection); **Save to
  card** saves every changed list.
- The second toolbar row (**Undo** … **Unavoid**) and the **Quick Keys** inner tab are Chapter 4.
- **New list** writes the new empty list and `f_list.cfg` to the card immediately.

**Channel editor**

| Field | Meaning / values |
| --- | --- |
| **Name** | Up to 64 printable ASCII characters |
| **Freq / TGID** | MHz (`154.415`, `154.4150 MHz`) or talkgroup ID; unreadable input is ignored |
| **Mode** | Channels **AUTO, AM, NFM, FM**; talkgroups **ALL, ANALOG, DIGITAL** |
| **Tone / NAC** | Conventional only: `100.0`, `D023`, `NAC 293`, or empty; shown in file form (**Tone=C100.0**) |
| **Service** | Service type (Law Dispatch, Fire Dispatch, Ham, …) |
| **Delay** | 30, 10, 5, 4, 3, 2, 1, 0, -5, -10 seconds |
| **Number tag** (beside **Delay**) | 0–999, or Off/empty |
| **Avoid: ON/OFF**, **Priority: ON/OFF** (row below) | Skip it / check it often |

**Validate** lists problems worst-first above the status line. **Errors** (block saving): bad
frequency, mode, tone/NAC, TGID for the system type, trunked system without sites, site without
frequencies, name too long or unprintable, bad delay/quick key/number tag, bad location.
**Warnings**: out of SDS100/SDS200 coverage, duplicate channel or TGID, empty name, conventional
system with no departments. **Info**: list has no systems.

**Validate** checks the list on screen. **Save to card** validates every changed list, then (first
time) backs up to `SdsStudio_backups/favorites_lists_YYYYMMDD_HHMMSS`, writes every changed list
(and `f_list.cfg` if favorites-list quick keys changed), deletes `app_data.cfg`, and reports the
backup folder. Eject the card before unplugging. To restore: rename `favorites_lists`
to `favorites_lists_broken`, copy the backup folder into `BCDx36HP`, rename it `favorites_lists`.

**Unsaved changes prompt.** Opening a card (**Open SD card…**, asked after you pick the folder) or
closing SDS Studio while any favorites list is unsaved opens the **Unsaved changes** window: **Save
your changes?** — *You have unsaved changes in 2 favorites lists: My Local, Weekend Trip. Save them
to the card before continuing?* (or *…to the favorites-list quick keys (f_list.cfg).*).
**Save** (Enter) = the normal **Save to card**, then carry on; **Don't save** = drop the changes and
carry on; **Cancel** (Esc, or closing the window) = stay, nothing lost (**Cancelled — your unsaved
changes are still here.**). If **Save** is blocked by errors or an unwritable card, a **Not saved**
window explains (*…so SDS Studio did not close. Nothing was lost…*), **OK** returns to the Program tab
with the problems listed. Covers favorites lists and `f_list.cfg` (including Map, Database, import
and Activity edits) — **not** Scanner Settings, which has its own **Save to card**.

**CSV spreadsheets.** Columns: **Type, System, SystemType, Department, Name, Frequency, TGID,
Modulation, Tone, ServiceType, Delay, Avoid, NumberTag, Priority**. Import creates conventional
systems and departments by name; talkgroups need an existing trunked system; sites cannot come from
CSV. Template: `samples/channels_template.csv`.

---

## 4. Program tab editing tools

**Selecting several.** **Ctrl-click** (Command on a Mac) or **Shift-click** in the **Systems and
departments** tree or the **Channels / talkgroups** list; **Ctrl+A** selects every channel. Several
departments (or a whole system) show all their channels in one list, each row naming its
department. One channel selected shows the channel editor; two or more show **Bulk Edit**. Cut,
Copy, Delete, Avoid and Unavoid act on whichever pane you clicked in last.

**Editing toolbar** (second row, needs an open list): **Undo**, **Redo**, **Cut**, **Copy**,
**Paste**, **Sort ▾**, **Number tags ▾**, **Avoid**, **Unavoid**, then **Selected: …** (or
**Nothing selected**) and **Clipboard: …** (or **Clipboard: empty**).

**Bulk Edit** — **Setting**, **New value** (type or pick; case ignored), **Apply to selection**.
The gray line lists the allowed values; a refused value changes nothing and is shown in a red box.
Results: **Changed**, **Already set**, **Skipped** (no such setting). One apply = one undo step.

| Setting | Allowed values | Applies to |
| --- | --- | --- |
| **Service Type** | A service-type name or number (e.g. `Law Dispatch`, `2`) | Both |
| **Delay** | 30, 10, 5, 4, 3, 2, 1, 0, -5, -10 | Both |
| **Avoid**, **Priority** | Off, On | Both |
| **Volume Offset** | -3 … 3 (`+2` accepted) | Both |
| **Alert Tone** | Off, 1–9 | Both |
| **Alert Volume** | Auto, 1–15 | Both |
| **Alert Light Color** | Off, Blue, Red, Magenta, Green, Cyan, Yellow, White | Both |
| **Alert Light Pattern** | On, Slow Blink, Fast Blink | Both |
| **Attenuator** | Off, On | Channels only |
| **Audio Type** | ALL, ANALOG, DIGITAL | Talkgroups only |
| **TDMA Slot** | 1, 2, Any | Talkgroups only |
| **Modulation** | AUTO, AM, NFM, FM | Channels only |

**Cut / Copy / Paste** (Ctrl+X / Ctrl+C / Ctrl+V). Copying a department or system takes everything
in it. Paste goes: channels/talkgroups → after the selected channel, or into the selected
(conventional/trunked) department; departments and sites → the selected system (matching type);
systems → after the selected system, or the end of the list. To paste into another list, click it
under **Favorites lists** — unsaved edits are kept. Pastes are all-or-nothing (**Can't paste here.**
plus the reason), make fresh copies each time, and also travel through the system clipboard (so a
second SDS Studio window can paste them). Talkgroup IDs that don't suit the new system are warnings.

**Undo / Redo** (Ctrl+Z; Ctrl+Y or Ctrl+Shift+Z). Every list change is one step (add, delete, each
editor field, Bulk Edit, cut, paste, sort, renumber, avoid, quick keys, Import CSV…). Up to 100
steps per list; each list keeps its own history while you switch lists; saving keeps it. Status:
**Undone: …** / **Redone: …**. **Edits made by the Map, Database or Activity tab or an import
window clear that list's history** (the status line says so); an import that adds nothing changes
nothing and keeps the history. Favorites-list quick keys
(`f_list.cfg`) are not covered by Undo.

**Quick Keys tab** (beside **Channels**). **Quick-key space**: **Favorites lists (f_list.cfg)**,
**Systems in this favorites list** (default), **Departments and sites in the selected system**.
A 10×10 grid of keys 0–99: blue = in use, red = conflict (**2 items!**), orange border = selected,
faded = switched off on the scanner (status from `profile.cfg` for favorites lists — none faded if the
card has no `profile.cfg` yet — from `f_list.cfg` for systems, from the system's own status line for
departments; hover a cell for **Scanner status: On./Off.**); summary such as **1 of 100 keys used · 0 item(s) with no key ·
1 conflict(s) · next free key: 0**; red conflict box. Click a key, pick an item in **Used by the
selected key** or **Everything in this space**, then **Move '…' to key …**, **Next free key** or
**Turn key off**. **Items selected in the tree:** **Turn their keys off**, **Give each a free key**
(skips items that already have their own key). *Not yet confirmed:* sites are planned in their
system's department space.

**Sort ▾**: **By name (A to Z / Z to A)**, **By frequency (low to high / high to low)**
(conventional only), **By TGID (low to high / high to low)** (trunked only); acts on the selected
departments, or every department of a selected system. **Number tags ▾**: **First number**,
**Step** (default 1, 1), **Renumber** — numbers every channel and talkgroup of the whole selected
system, 0–999, in file order; **Duplicate number tags** lists clashes or **None found in this
favorites list.** **Avoid** / **Unavoid** work on any selected items.

**Keys** work only when the cursor is not in a text box; **Delete** only after clicking in the tree
or the channel list.

**Save to card** writes every changed list (plus `f_list.cfg` when favorites-list quick keys
changed); errors in any of them block the save, and lines from other lists start with
**[list name]**. **Open SD card…** again, or closing the app, first asks **Save** / **Don't save** /
**Cancel** when anything is unsaved (Chapter 3).

---

## 5. Database tab (HomePatrol database)

Browse the HomePatrol database (`BCDx36HP/HPDB`, kept up to date by Sentinel) and copy systems into
the list open on Program. Read-only; nothing is written until **Save to card** on Program.

- Header: **HomePatrol database**, date and state/county counts; progress bar while reading.
- **Find systems** has three inner tabs and a **Search** button:
  - **State / county**: **State**, **County** (first choice **Whole state (every system)** — click
    Search), **Statewide systems: included / left out**. County picks search immediately.
  - **Location**: **Latitude (decimal degrees, north +)**, **Longitude (decimal degrees, east +)**,
    **Radius (miles)** (25 by default), **Search in** (one state or **All states (slower)**), **Use
    the scanner's saved location** (from `profile.cfg`, filled in automatically when present).
  - **Name**: **Name contains** (Enter searches), **Search in**.
- **Results**: systems with type and counts (and distance for location searches); departments and
  sites below, marked **search match** where they matched. Toggles: **Whole system / Whole system
  ✓** and **Pick / Picked ✓** (a trunked system with picked departments but no site brings all its
  sites). **Pick search matches**, **Clear picks**, and a picked count.
- **Channels / talkgroups**: the clicked item's **Freq / TGID**, **Name**, **Service**.
- **Add to favorites list**: **Adds to:** (the list), **Merge same-name systems: ON/OFF**, **Add to
  favorites list**, and a report (**Added:**, **Merged into existing:**, **Skipped:**).
- ZIP-code lookup is not available. *Not yet confirmed:* several HPDB format details (statewide
  inference, multi-state systems searched only in the chosen state, rectangles fall back to circles).

---

## 6. Import and export: CHIRP, ICS 205, RadioReference

From the Program toolbar (needs an open list; each window shows **Into favorites list: …**). Every
import ends with an **Import report** — a summary line, then **Skipped**, **Warning** and **Note**
rows with file line numbers.

**Import ▾ → From CHIRP (CSV file)…** (window **Import from CHIRP**): **CHIRP file** + **Browse…**,
**System name** (default **CHIRP Import**), **Department name** (default: file name), **Service type**
(default **Ham**), **Use transmit tone to receive: ON/OFF** (CHIRP "Tone" is transmit-only, so off by
default; TSQL/DTCS/Cross keep their tones), **Skipped channels → Avoid: ON/OFF**, **Import**,
**Close**.

**Import ▾ → From an ICS 205 radio plan (CSV file)…** (window **Import ICS 205**): CSV columns
**Zone/Grp, Ch #, Function, Channel Name, Assignment, RX Freq, RX Tone/NAC, TX Freq, TX Tone/NAC,
Mode, Remarks**. **ICS 205 file**, **System name**, **Department if blank** (default **ICS 205**).
Each Zone/Group becomes a department; RX frequency/tone are used; talkgroup rows without a
frequency are skipped.

**Import ▾ → From RadioReference…** (window **Import from RadioReference**; needs a Premium
Subscription and an app key):
1. **Sign in to RadioReference** — **Username** (not email), **Password**, **App key**, **Remember
   on this computer: ON/OFF** (stored in `secrets.json`, never `settings.json`), **Get an app key…**.
2. **Find your county** — **ZIP code**, **Look up** (with **Cancel** while busy). Options **Include
   encrypted: ON/OFF** (encrypted items come in avoided) and **Copy locations: ON/OFF** (on by
   default).
3. **Choose what to import** — **Trunked systems** and **Conventional frequencies** (by category),
   each with **Select / ✓ Selected**; **Put them in system** names the conventional system. Types
   the scanner cannot follow are listed but cannot be selected. **Import**, **Close**.
*Not yet confirmed:* RR tag → service type mapping, NAC text, LTR TGIDs, some system types (imported
with a warning).

**Export ▾ → ICS 205 radio plan (CSV or printable form)…** (window **Export ICS 205**): **Which
channels** (**All conventional systems** or one system, with channel count); **Form details
(printable form only)**: **1. Incident name**, **2. Date / time prepared** + **Time**, **3.
Operational period from** + **Time from**, **Operational period to** + **Time to**, **5. Special
instructions**, **6. Prepared by (name)**; **Save CSV…**, **Save printable form…** (an HTML page laid out
like the FEMA form), **Close**.

---

## 7. Map tab

Shows every site and department of the open list on an OpenStreetMap street map with range circles.

- **Sites and departments** list: name; **Site** or **Department** · system; location
  (`lat, lon · range mi`, **N rectangle(s)**, or **No location set**).
- Selected-item box: **Set location here** (becomes **Click the map… (Cancel)**; then click the
  map), **Range (miles)** + **Apply**, **Zoom to selected**.
- Map buttons: **+**, **−**, **⤢** (show everything); scale bar; **© OpenStreetMap contributors**
  (or **Offline — cached tiles and grid only** / **No map tiles — grid only**).
- Colors: blue = trunked site, red = conventional department, green = trunked department; dashed
  box = rectangles; orange = selected (drag its edge to change range, 0.1–999.9 mi).
- Mouse wheel zooms, drag pans; with the map focused, **+/−** zoom and arrow keys pan.
- Edits change only the latitude/longitude or range columns and make the list unsaved — **Save to
  card** on Program.
- *Not yet confirmed:* how the radio uses rectangle areas; pointer handling verified by unit tests
  of the map math only.

---

## 8. Scanner Settings tab

Edits `profile.cfg` and `discvery.cfg` on the open card. Toolbar: **Save to card** (backs up the old
file(s) to `SdsStudio_backups` with a timestamp, deletes `app_data.cfg`), **Revert**, **Scanner
model:** (**SDS100 (handheld)**, **SDS200 (base/mobile)**, or **Unknown — showing the settings for
both models**). Fields that only one model has are marked **SDS100 only** / **SDS200 only**. Yellow
**ⓘ** notes flag best readings of garbled specification text. Sections (left list):

| Section | Contents |
| --- | --- |
| **General** | Scanning: **Scan full database**, **Priority scan** (Off/DND/Priority), **Priority interval (seconds)** 1–10, **Priority max channels** 1–100, **Weather priority**. Volume, squelch and keys: **Volume** (0–15 SDS100, 0–29 SDS200), **Squelch** (0–15 / 0–19), **Key beep**, **Key lock**, **Search key 1/2/3** (Off, Custom0–9, ToneOut, CloseCall, Waterfall). Search with scan: **Search with scan list**, **Search with scan: system avoid** (names garbled in spec). Receiver: **Global attenuator**, **Global filter**, **Site NAC operation**, **Audio off time (ms)**. |
| **Search & Close Call** | **Repeater find**, **Attenuator**, **Delay (seconds)**, **Modulation** (Auto, AM, NFM, FM, WFM, FMB), **Analog AGC**, **Digital AGC**, **Digital waiting time (ms)**, **Digital threshold mode**, **Digital threshold level** 5–13, **Filter**. |
| **Custom search ranges** | Table (max 10): **#**, **Name**, **Lower MHz**, **Upper MHz**, **Modulation**, **Step**, **Delay**, **Bank**, **Atten.**, **Avoid**; **+ Add range** (copies the last range, Bank off), **Remove**. Numbering base 0/1 unconfirmed. |
| **Close Call** | **Close Call mode**; **Bands to check** (VHF Low 1/2, Air, VHF High 1/2, UHF, 800 MHz); **Alert tone**, **Alert volume**, **Alert light color**, **Alert light pattern**, **Pause time (seconds)**; **Avoid**, **Hold time (seconds)**. |
| **Fire tone-out** | Table (max 32, inferred): **#**, **Name**, **Freq MHz**, **Mod.**, **Tone A Hz**, **Tone B Hz**, **Delay**, **Tone**, **Vol.**, **Light**, **Pattern**, **Atten.**, **AGC**; **+ Add channel**. |
| **Weather & SAME** | **Delay (seconds)**, **Attenuator**, **Analog AGC**; **SAME groups** (max 5) with **Name** and **County 1–8** FIPS codes; **+ Add group**. |
| **Location & clock** | **Latitude**, **Longitude**, **Range (miles)** 0–50; **Time zone (hours from UTC)**, **Daylight saving**. |
| **Display & backlight** | **Motorola talkgroup format**, **EDACS talkgroup format**, **Simple mode**, **Color mode**; SDS100: **Brightness**, **Key backlight**, **External power light**; both: **Flash LED**, **Squelch light (seconds)**, **Key light (seconds)**; SDS200: **Dimmer mode**, **Auto polarity**, **Manual level**, **Dimmer low/middle/high (%)**, **Key backlight**. Highest-risk section (garbled spec). |
| **Battery** (SDS100) | **Battery save**, **Low-battery alert interval**, **Low-battery alert tone**, **Low-battery alert volume** (units unconfirmed). |
| **Service types** | On/Off per standard type (e.g. **03 Fire Dispatch**) and custom types. |
| **Avoid & IFX lists** | **Search / Close Call avoid list (up to 16)** and **IFX frequencies (up to 16)**, **Slot 1–16** in MHz. |
| **Broadcast screen** | **Preset bands** (Pagers, FM broadcast, UHF TV, VHF TV, NOAA weather); **Custom bands** 0–9 with **Screen**, **Lower MHz**, **Upper MHz**. |
| **Discovery sessions** | **Conventional discovery** (Name, Lower/Upper MHz, Mod., Step, Delay, Logging, Compare DB, Record (s), Time-out, Auto store) and **Trunked discovery** (same plus read-only System, Site, Favorites list); **+ Add session**. Creates `discvery.cfg` on save if absent. |

SDS Studio never invents a missing record — set the feature up on the scanner first.

---

## 9. Live tab: connecting and controlling

**Connection bar:** **USB serial** + port list + **↻**, or **Network (SDS200)** + address (UDP port
50536); **Connect**, **Disconnect**; badge **Not connected / Connecting… / Connected / No connection
— trying again…**; a red line explains errors in plain words. Settings are remembered. Keep the
SDS200 control port on your home network (VPN for remote use).

**Status card:** model and firmware, **● RX**, mode, favorites list, system, department, site,
channel, frequency (with **TGID** for trunked), service type, **Unit ID**, signal bar (0–4), **Vol /
Sql**, hold flags (**System HOLD**, **Dept HOLD**, **Channel HOLD**), extra display lines.

**Control:** **Act on:** **Channel / Department / System**; **Hold channel** (… **department** /
**system**; reads **Release …** when held), **Avoid (temporary)** (asks **Yes, avoid it** /
**Cancel** for a department or system), **Resume scan**, **◀ Previous**, **Next ▶**.

**Scanner keys:** **Menu**, **Func**, **Avoid key**, **Replay**, **◀ Knob**, **Knob push**,
**Knob ▶**. *Not yet confirmed:* key press-mode encoding, status poll interval format, large replies
over UDP.

**Recent hits** (last 500, newest first): **Time**, **Channel / department** (+ transcript),
**Frequency / TGID** (+ unit), **Length**, **▶ Play** (if recorded), **Tune rig** (if rig link on);
**Clear list** (Activity keeps everything). Hits are logged only while connected.

Panel tabs: **Audio**, **Rig link**, **Waterfall**, **Site analysis**. Saving some Alerts or
Preferences settings restarts the live session — click **Connect** again.

---

## 10. Live audio, recordings and transcription (SDS200)

**Audio panel** (SDS200 only — an SDS100 shows **The connected scanner is an SDS100 — it can't send
audio over the network.**): **SDS200 address**, **Listen: OFF / Listen: ON**, **Mute: OFF /
Mute: ON**, **Volume** (0–200%), **Record each transmission: OFF/ON**, **Recordings folder:**, status
(**Not listening.**, **Connecting to the scanner's audio…**, **Listening**, **Audio lost — trying
again…**). Uses RTSP on port 554. Mac needs SoX; Linux needs `aplay`. Only one listener at a time.

**Recording** needs both listening and **Connect** (start/end come from the scanner's status).
Files: `Recordings/YYYY-MM-DD/YYYYMMDD-HHMMSS_Channel.wav` (+ `.txt` transcript). Standard folder:
Windows `%LOCALAPPDATA%\SdsStudio\Recordings`, Mac `~/Library/Application Support/SdsStudio/Recordings`,
Linux `~/.local/share/SdsStudio/Recordings`. Size/age limits are on Preferences (2048 MB, 30 days).
Play from **▶ Play** in Recent hits (default player) or on Activity (in-app **▶ Play / ■ Stop**).

**Transcription:** Preferences → **Transcription: ON**, **Model file** (a ggml Whisper `.bin` you
download, e.g. `ggml-base.en.bin`), **Language** (`en`, `es`, …); runs locally, nothing is sent out.

*Not yet confirmed:* audio tested only against a simulated server; one-listener rule, ~60 s stale
session, lockups after rapid reconnects (hence 2→60 s backoff), silence while squelched are
community reports; Windows/macOS playback and real Whisper models not yet run; a crashed `aplay` is
not auto-restarted.

---

## 11. Waterfall, site analysis and rig link

**Waterfall:** **Enter waterfall mode**, **Start waterfall / Stop waterfall**, **Read band edges**,
**Clear**, line count; picture of the last 300 lines with lower/center/upper labels.

**Site analysis** (scanner in Scan mode, site in a favorites list): **Mode** (**Current Activity**,
**LCN Monitor**, **LCN Finder**, **Activity Log**, **System Status**), **Site index**, **Use current
site**, **Start**, **Pause / Resume** (not for LCN Finder), **Clear**. Columns **LCN, Frequency,
TGID, Unit ID, Mode, Type / status**. Stop with **Resume scan**.

**Rig link** (Hamlib `rigctld`, e.g. `rigctld -m 3073 -r /dev/ttyUSB0`): **rigctld computer**
(127.0.0.1), **Port** (4532), **Rig link: OFF/ON**, **Follow scanner: OFF/ON** (at most once a
second), **Tune rig to scanner now**, **Last result**; per-hit **Tune rig**. NFM tunes as FM.

*Not yet confirmed:* waterfall/analysis units and value ranges, LCN Finder accuracy digits,
start/stop acknowledgements.

---

## 12. Activity tab

All hits from the activity database (`activity.db`), shown at the bottom with its size.

- Filters: **Show** (**Today**, **Last 7 days**, **Last 30 days**, **Custom range** with **From** /
  **To**), **System**, search box (system, department, channel, frequency, TGID, service type, list,
  transcript, unit ID, unit name), **Refresh** (also automatic).
- **Hits**: **Time, System, Department, Channel, Freq / TGID, Unit, Length, ♪, Transcript**; 100 per
  page with **◀ Newer / Older ▶**; details panel with every field, **▶ Play / ■ Stop**, transcript.
- **Reports**: **Measure by** (**Number of transmissions** / **Total airtime**); busiest 15
  channels/talkgroups, **By hour of day**, **By day of week**, **By system** (Hits, Airtime,
  Channels, Units, Last heard).
- **Unit names**: per system and unit ID, **Name** (≤64) + **Save**, Hits, Airtime, Last heard.
  **Export names to favorites list…** → **Names heard on system**, **Into trunked system**,
  **Export**, **Cancel**; then **Save to card** on Program. *Not yet confirmed:* unit IDs on
  talkgroup hits; placement of exported `UnitIds` lines.
- Old hits are never deleted automatically.

---

## 13. Alerts tab

Rules check every logged hit and send to **ntfy** and/or **Home Assistant (MQTT)**. Alerts are
best-effort extras; the hit is always saved locally first.

**Rules:** list with **On/Off**; **Add rule**, **Delete rule**, **Save rules** (in effect at once),
**Undo changes**; saved in `alert-rules.json`. Editor: **Rule name**; match boxes **System,
Department, Channel, Talkgroup ID (TGID), Frequency, Service type, Unit ID** (empty = anything; `*`,
`?`, `|`, numeric ranges for TGID/Unit ID; case-insensitive); **Trigger** (**When someone starts
talking** / **When they stop talking**), **Minimum length (seconds)** (stop trigger only), **Quiet
time after an alert (seconds)** (60 by default), **Phone priority** (1 Min … 5 Urgent; 3 = tab
default), **Tags**, **Phone (ntfy): ON/OFF**, **Home Assistant (MQTT): ON/OFF**.

**Phone alerts (ntfy):** **Phone alerts: ON/OFF**, **Server address** (`https://ntfy.sh`),
**Topic** + **Suggest a topic** (use a long random name — public topics have no password),
**Default priority**, optional **Access token** / **Username** / **Password** (kept in
`secrets.json`), **Send test notification**, **Save phone settings**, **Last error**.

**Home Assistant (MQTT):** **Home Assistant: ON/OFF**, **Broker address**, **Port** (1883/8883),
**Encrypted (TLS): ON/OFF**, **Username**, **Password**, **Scanner name**, **Scanner ID**, **Model**,
**Test connection** (up to 20 s), **Save Home Assistant settings**, **Last error**; Advanced: **Base
topic** (`sdsstudio`), **Discovery prefix** (`homeassistant`), **Auto-create sensors: ON/OFF**.
Sensors: Receiving, System, Department, Channel, Frequency, Talkgroup ID, Unit ID, Service type, Last
hit; topics `…/state`, `…/hit`, `…/alert`, `…/availability`.

Saving phone or Home Assistant settings restarts the connections; if the scanner is connected, the
first click warns and a second click saves (then reconnect on Live). *Not yet confirmed:* live ntfy
server / MQTT broker; discovery not resent on Home Assistant restart.

---

## 14. Preferences tab and updates

Bottom bar: **Save**, **Undo changes**, **You have unsaved changes.**; each section has **Reset to
defaults** and a **• changed** marker. Saving touches only these settings.

| Section | Controls |
| --- | --- |
| **Activity database** | **Database file** (empty = standard), **Browse…**, **Open folder**, **In use:**. Changing it restarts the live connection (**Save and disconnect** / **Don't save** when connected). |
| **Recordings and transcription (SDS200 network audio)** | **Recordings folder** (+ **Browse…**, **Open folder**), **Maximum size** (MB, 2048; 0 = no limit), **Keep for** (days, 30; 0 = forever), **Transcription: ON/OFF**, **Model file** (+ **Browse…**), **Language** (`en`). Applies next time audio starts. |
| **Map tiles** | **Download map tiles: ON/OFF**, **Tile server** (`https://tile.openstreetmap.org/{z}/{x}/{y}.png`), saved-tiles folder. Applies after restart. |
| **Updates** | **Check automatically: ON/OFF**, **Check now** + result, current version. Never downloads anything. |
| **RadioReference** | **Username**, **Forget saved password and app key**. |
| **Where SDS Studio keeps its settings** | **Settings file**, **Secrets file**, **Open settings folder**. |

Settings folder: Windows `%APPDATA%\SdsStudio`, Mac `~/Library/Application Support/SdsStudio`,
Linux `~/.config/SdsStudio` — holding `settings.json`, `secrets.json`, `activity.db`,
`alert-rules.json`, `tiles`. To update, click **Download** on the update bar and run the new
installer (Installation Guide, Chapter 8).

---

## 15. The command-line tool `sds`

On Windows type `& "C:\Program Files\SDS Studio\sds.exe"` instead of `sds`. Examples use example
values (`E:\`, `COM3`, `/dev/ttyACM0`, `192.168.1.50`) — substitute your own.

| Command | Does | Example |
| --- | --- | --- |
| `lists` | Lists favorites lists on a card | `sds lists E:\` |
| `show` | Prints a list as a tree | `sds show f_000001.hpd` |
| `validate` | Checks a list or every list on a card | `sds validate E:\` |
| `diff` | Differences between two lists | `sds diff old.hpd new.hpd` |
| `export` / `import` | CSV out / in (import backs up first) | `sds export f_000001.hpd channels.csv` |
| `new-list` | Creates an empty list | `sds new-list E:\ "Fox River Trip"` |
| `profile` | Shows and checks `profile.cfg` | `sds profile E:\` |
| `db` | Searches the HPDB (`--state`, `--county`, `--statewide`, `--near lat,lon --radius`, `--name`) | `sds db E:\ --state IL --county McHenry` |
| `import-chirp` | CHIRP CSV (`--system`, default **CHIRP Import**; `--dept`) | `sds import-chirp radio.csv f_000001.hpd` |
| `import-ics205` | ICS 205 CSV (`--system`, default **ICS 205**) | `sds import-ics205 plan.csv f_000001.hpd` |
| `export-ics205` | ICS 205 CSV, or printable `.html` (`--incident`) | `sds export-ics205 f_000001.hpd plan.html` |
| `ports` | Lists serial ports | `sds ports` |
| `status` | Model, firmware and current activity | `sds status --serial COM3` |
| `monitor` | Live hits until Ctrl+C; logs to the activity database; applies saved alerts; `--log` CSV | `sds monitor --udp 192.168.1.50` |
| `key` | Presses a key (`press`/`long`/`hold`/`release`) | `sds key --serial COM3 Avoid` |
| `hold` | Holds `SYS`/`DEPT`/`CFREQ`/`TGID` by index | `sds hold --serial COM3 DEPT 12` |
| `scan` | Resumes scanning | `sds scan --serial COM3` |
| `raw` | Sends any remote command | `sds raw --serial COM3 "GLT,FL"` |
| `report` | Busiest channels and hours (`--days`, default 7) | `sds report --days 30` |
| `check-update` | Is a newer release available? | `sds check-update` |

Live commands need `--serial <port>` or `--udp <address>` (`--udp-port` if not 50536). Key names:
Menu, Func, Avoid, Replay, System, Department, Channel, Zip, ServiceType, Range, D0–D9, Dot,
Enter, KnobLeft, KnobRight, KnobPush, VolumePush, SquelchPush. Exit codes: 0 success; 1 validation
or profile errors / error reply; 2 could not run. Files not on a card are kept as `.bak` before
saving.

---

## 16. Station server and web remote

Install with the one-command setup — **Installation Guide, Chapter 5**. The station connects to one
or more scanners, logs every hit (Pi default `/var/lib/sdsstudio/activity.db`), and serves the web
remote, e.g. `http://192.168.1.50:8536` (port 8536).

- First visit: **Access token needed** → **Access token**, **Connect** (remembered by the browser;
  or append `/?token=` and the token once). Rejected: **That token wasn't accepted.**
- Each scanner card: name, **RX** badge, mode · list, channel (or **No connection**), system ›
  department, frequency, **TG**, service type, signal bars, footer (status, connection, model and
  firmware, Vol/Sql, last error).
- **Channel / Dept / System**, then **Hold** (reads **Release** when held), **Avoid** (confirms for
  department/system), **Scan**, **Next**; a toast confirms each command.
- **Recent hits**: last 50 across all scanners (**Nothing heard yet.**).
- Badge: **Live**, **Connecting…/Reconnecting…**, **Station unreachable**, **Token needed /
  rejected**.
- Server options: `--config`, `--port` (8536), `--bind` (0.0.0.0 / 127.0.0.1), `--token` (also
  `SDSSTUDIO_TOKEN` or the config file; **required**), `--https` (self-signed), `--generate-token`,
  `--help`. Config `/etc/sdsstudio/server.json`; scanners have `id`, `name`, `serial` or `udp`,
  optional `udpPort`, `pollIntervalMs`, `hitsCsv`.
- Keep it on your home network or a VPN; never port-forward it.
- *Not yet confirmed:* hold/next on talkgroups in ID Search mode; reconnect on some serial errors.
  Volume and squelch are read-only (no set command in the spec).

---

## 17. Reference

The full manual has five reference chapters:

- **Troubleshooting and FAQ** (Chapter 17) — symptom → fix tables for every area, plus FAQs. First
  step for anything: read the status line. To recover programming, restore from
  `SdsStudio_backups` or your own copy.
- **Glossary** (Chapter 18) — every term and abbreviation (AGC, CTCSS, DCS, HPDB, LCN, MQTT, NAC,
  P25, SAME, TGID, UDP, …).
- **Keyboard Shortcuts** (Chapter 19) — on the Program tab (outside text boxes) **Ctrl+Z** undo,
  **Ctrl+Y**/**Ctrl+Shift+Z** redo, **Ctrl+X/C/V** cut/copy/paste, **Delete** deletes the
  selection, **Ctrl+A** selects all channels; **Enter** in the Database **Name contains** box searches;
  on the focused map, **+ / −** zoom and arrow keys pan; **Ctrl+C** stops `sds monitor` or a
  hand-run server; **Tab** commits the Program tab's frequency/tone/number-tag boxes. No shortcut for
  **Save to card**.
- **Menu and Navigation Reference** (Chapter 20) — every tab, inner tab, toolbar button, menu and
  window, with chapter numbers.
- **Licenses and Credits** (Chapter 21) — SDS Studio is GPL v3, © 2026 James Rospopo, KE4CON. Built
  on .NET/ASP.NET Core (MIT), Avalonia (MIT), CommunityToolkit.Mvvm (MIT), System.IO.Ports (MIT),
  Microsoft.Data.Sqlite (MIT), SQLitePCLRaw (Apache-2.0), MQTTnet (MIT), NAudio (MIT), Whisper.net
  (MIT). Map data © OpenStreetMap contributors. Uniden's HPDB is read from your card only and is
  never redistributed.

*73 de KE4CON.*
