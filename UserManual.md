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
5. [Copying between your two radios and restoring backups](#5-copying-between-your-two-radios-and-restoring-backups)
6. [Database tab](#6-database-tab-homepatrol-database)
7. [Import and export: CHIRP, ICS 205, RadioReference, RepeaterBook](#7-import-and-export-chirp-ics-205-radioreference-repeaterbook)
8. [Map tab](#8-map-tab)
9. [The trip planner](#9-the-trip-planner)
10. [Scanner Settings tab](#10-scanner-settings-tab)
11. [Live tab: connecting and controlling](#11-live-tab-connecting-and-controlling)
12. [Live audio, recordings and transcription (SDS200)](#12-live-audio-recordings-and-transcription-sds200)
13. [Waterfall, site analysis and rig link](#13-waterfall-site-analysis-and-rig-link)
14. [Activity tab](#14-activity-tab)
15. [Discovery results and the radio's own logs](#15-discovery-results-and-the-radios-own-logs)
16. [Reports: ICS 214 and database changes](#16-reports-ics-214-and-database-changes)
17. [Alerts tab](#17-alerts-tab)
18. [Preferences tab and updates](#18-preferences-tab-and-updates)
19. [The command-line tool `sds`](#19-the-command-line-tool-sds)
20. [Station server and web remote](#20-station-server-and-web-remote)
21. [Reference (Chapters 21–25): troubleshooting, glossary, keys, navigation, licenses](#reference-chapters-2125)

---

## 1. Introduction

SDS Studio is a free, open-source (GNU GPL v3) program by Jim, KE4CON, for the **Uniden SDS100
and SDS200 — and only those two**. It does not support the SDS150, BCD436HP or BCD536HP. It runs on
Windows, macOS, Linux and the Raspberry Pi.

It edits the programming on the scanner's **microSD card**, controls the scanner live over **USB
serial** (both models) or the **network** (SDS200 only), logs every transmission, records and
transcribes SDS200 audio, and sends alerts to your phone (ntfy) or Home Assistant (MQTT). It also
copies one radio's favorites lists to the other's card, restores backups, plans trips, imports
the radio's own Discovery results and logs, and makes ICS 214 activity logs.

The package contains three programs: the desktop app **SDS Studio**, the command-line tool
**`sds`**, and the headless **station server** `sdsstudio-server` with a phone/tablet **web remote**.

**The safety promise — never damage the card.**
- The first save after opening a card copies `favorites_lists` into `SdsStudio_backups` beside
  `BCDx36HP` (never inside `favorites_lists`). Settings files are backed up the same way. Card
  copies and restores make a fresh backup every time; **Backups…** shows and restores them.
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
**Activity** (unit names), the import windows, **Discovery…** and **Check against database…** use.
Their edits make the list *unsaved*; write them with **Save to card** on Program (edits from
**Discovery…** and **Check against database…** can be undone with **Undo**; the others clear the
list's undo history). **Scanner Settings** has its own **Save to card**. **Map** has two side
panels, **Sites and departments** and **Trip**.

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
**Import ▾**, **Export ▾**, **Copy to another card…** and **Backups…** (Chapter 5), **Check against
database…** (Chapter 16), **Discovery…** (Chapter 15), and the card path.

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
backup folder. Eject the card before unplugging. To restore, use **Backups…** (Chapter 5); by hand:
rename `favorites_lists` to `favorites_lists_broken`, copy the backup folder into `BCDx36HP`, rename
it `favorites_lists`, and delete `app_data.cfg`.

**Unsaved changes prompt.** Opening a card (**Open SD card…**, asked after you pick the folder),
restoring a backup with **Backups…**, or closing SDS Studio while any favorites list is unsaved
opens the **Unsaved changes** window: **Save your changes?** — *You have unsaved changes in 2
favorites lists: My Local, Weekend Trip. Save them to the card before continuing?* (with *, and in
the favorites-list quick keys (f_list.cfg)* added when those changed too, or *You have unsaved
changes to the favorites-list quick keys (f_list.cfg).* when only they did).
**Save** (Enter) = the normal **Save to card**, then carry on; **Don't save** = drop the changes and
carry on; **Cancel** (Esc, or closing the window) = stay, nothing lost (**Cancelled — your unsaved
changes are still here.**). If **Save** is blocked by errors or an unwritable card, a **Not saved**
window explains (*…so SDS Studio did not close. Nothing was lost…*), **OK** returns to the Program tab
with the problems listed (a blocked or cancelled restore just says **Restore not done …** / **Restore
cancelled — nothing was changed.**). Covers favorites lists and `f_list.cfg` (including Map, Database,
import, Discovery, database-change and Activity edits) — **not** Scanner Settings, which has its own
**Save to card**. **Copy to another card…** never asks: it refuses to write to the open card while it
has unsaved changes.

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

## 5. Copying between your two radios and restoring backups

**Copy to another card…** (Program toolbar; window **Copy to another card**): **Copy from** (the open
card) + **Browse…**, **Copy to** + **Browse…** (folder window **Select the other radio's card to copy TO
(or its BCDx36HP folder)**), **Remove lists that aren't on the source: OFF/ON**, **Also copy custom
searches: OFF/ON**, **Also copy fire tone-outs: OFF/ON**, **Also copy Close Call settings: OFF/ON**.
**What will change on the target card** lists every list with **Action** (**Add**, **Update**,
**Remove**, **Unchanged**, **Keep**), **Favorites list**, **File on target**, **Changes** and **Show the
changes**, under a summary such as **1 to add, 1 to update, 0 to remove, 0 unchanged, 1 kept (only on the
target).** **Apply** (target backed up first, list files copied byte for byte, `f_list.cfg` updated,
`app_data.cfg` deleted; **Report** ends *To undo it, open the target card on the Program tab and press
Backups… there.*), **Check again**, **Close**. Lists match by name; name, list quick key and number tag
are copied; each radio keeps its own `profile.cfg` (volume, squelch, backlight, battery, location,
display) and its Monitor, location-control, startup-key and system quick-key on/off settings.
Errors (a source list failing Validate, the same card twice) block **Apply**; an unsaved open target is
refused. *Not yet confirmed:* lists written by one model loaded into the other.

**Backups…** (window **Backups**, **Backups of this card**): **Backups (newest first)** — time, kind
(**Favorites lists**, **Scanner settings (profile.cfg)**, **Discovery sessions (discvery.cfg)**),
contents, list names; **Compared with the card now** — summary and per-list **Same / Changed / Only in
backup / Only on card** with **Restoring would: …** and **Show the changes**; **Restore this backup**,
**Restore just this list**, **Refresh**, **Close**. A restore asks the unsaved-changes question, then
**Restore …?** with **Restore** / **Cancel** (Cancel is the default — Enter cancels), makes a **safety
backup** first (restore that to undo), deletes `app_data.cfg`, and is never blocked by Validate errors.
Restoring a whole favorites backup removes lists made since (they are in the safety backup).

CLI: `sds sync`, `sds backups`, `sds restore` (Chapter 19).

---

## 6. Database tab (HomePatrol database)

Browse the HomePatrol database (`BCDx36HP/HPDB`, kept up to date by Sentinel) and copy systems into
the list open on Program. Read-only; nothing is written until **Save to card** on Program.

- Header: **HomePatrol database**, date and state/county counts; progress bar while reading.
- **Freshness line** (read from the card): model · firmware · **ZIP table** · **City table** ·
  **database N days old** (e.g. *SDS200 · firmware 1.25.00 · ZIP table 1.00.00 · City table 1.00.00 ·
  database 17 days old*). Older than **Preferences → Database age check** (30 days) turns it amber
  with *This database is 59 days old — dated August 20, 2026, older than the 30 days set in
  Preferences. …* and a tip to update with Uniden Sentinel (SDS Studio cannot download it).
- **Find systems** has three inner tabs and a **Search** button:
  - **State / county**: **State**, **County** (first choice **Whole state (every system)** — click
    Search), **Statewide systems: included / left out**. County picks search immediately.
  - **Location**: **Latitude (decimal degrees, north +)**, **Longitude (decimal degrees, east +)**,
    **Radius (miles)** (25 by default), **Search in** (one state or **All states (slower)**), **Use
    the scanner's saved location** (from `profile.cfg`, filled in automatically when present),
    **ZIP code (US) or postal code (Canada)** + **Use ZIP code** (Enter works too): looks the code
    up in the scanner's own ZIP table on the card (`BCDx36HP/firmware/ZipTable_….dat`), fills in its
    center and sets **Search in** to its state (*ZIP 60098 (IL) — center point from the scanner's
    ZIP table.*).
  - **Name**: **Name contains** (Enter searches), **Search in**.
- **Results**: systems with type and counts (and distance for location searches); departments and
  sites below, marked **search match** where they matched. Toggles: **Whole system / Whole system
  ✓** and **Pick / Picked ✓** (a trunked system with picked departments but no site brings all its
  sites). **Pick search matches**, **Clear picks**, and a picked count.
- **Channels / talkgroups**: the clicked item's **Freq / TGID**, **Name**, **Service**.
- **Add to favorites list**: **Adds to:** (the list), **Merge same-name systems: ON/OFF**, **Add to
  favorites list**, and a report (**Added:**, **Merged into existing:**, **Skipped:**).
- **Multi-state and statewide systems** are found: every search also reads the multi-state file
  (`s_000000.hpd`, where STARCOM21 lives) for systems covering the searched state, and
  `[AreaCounty] CountyId=0` marks a statewide system. *Not yet confirmed:* a state-listed system with
  no county at all treated as statewide; rectangles fall back to circles.

---

## 7. Import and export: CHIRP, ICS 205, RadioReference, RepeaterBook

From the Program toolbar's **Import ▾** (**From CHIRP (CSV file)…**, **From an ICS 205 radio plan
(CSV file)…**, **From RadioReference…**, **From RepeaterBook (ham repeaters)…**) and **Export ▾**
(needs an open list; each window shows **Into favorites list: …**). Every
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

**Import ▾ → From RepeaterBook (ham repeaters)…** (window **Import from RepeaterBook**). **Not usable
yet:** RepeaterBook must approve SDS Studio as a distributed app before anyone can make the personal
token it needs, and it has not done so yet.
1. **1. Your RepeaterBook token** (`rbuapp_…`), **Remember on this computer: OFF/ON** (`secrets.json`),
   **Get a token…** (opens repeaterbook.com/user/api_apps.php). Shared `app_` tokens are refused.
2. **2. Find repeaters** — **Search by**: **State and county**, **City**, or **ZIP code and distance**
   (**ZIP code** from the card's ZIP table + **within** … **miles**, 25); **Search** / **Cancel**.
   **Show**: **10 m, 6 m, 2 m, 1.25 m, 70 cm** (none = all), **FM analog, DMR, P25, NXDN** (all on),
   **On-air repeaters only: ON**. **Put them in**: **System** (**Ham Repeaters**), **Departments**
   (**One department per county** / **One department per band** / **All in one department** +
   **Department**), **Use the access tone if no output tone: OFF** (the default — ON can leave a
   channel silent; each use is warned), **Set department locations: ON** with **reach** 25 miles.
3. **3. Choose repeaters** — **✓ Selected** / **Select** per repeater (D-STAR/Fusion-only can't be
   selected), **Details…**, **Select all**, **Select none**; **Import**, **Close**.
Channels: output frequency, NFM/FM by bandwidth (else AUTO), output tone or DMR color code / P25 NAC /
NXDN RAN, service type **Ham**, named *call sign + city*. **Data courtesy of RepeaterBook.com.** is
shown in the window, the report and the CLI (required). On *too many requests* SDS Studio waits (60 s,
doubling to 15 min). *Not yet confirmed:* no live call has been made; reply field names come from other
clients; the ZIP search may change after RepeaterBook's review.

**Export ▾ → ICS 205 radio plan (CSV or printable form)…** (window **Export ICS 205**): **Which
channels** (**All conventional systems** or one system, with channel count); **Form details
(printable form only)**: **1. Incident name**, **2. Date / time prepared** + **Time**, **3.
Operational period from** + **Time from**, **Operational period to** + **Time to**, **5. Special
instructions**, **6. Prepared by (name)**; **Save CSV…**, **Save printable form…** (an HTML page laid out
like the FEMA form), **Close**.

---

## 8. Map tab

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
- The side panel's **Trip** tab is the trip planner (Chapter 9).

---

## 9. The trip planner

**Map → Trip** (needs a card open on Program; reads its database and ZIP table). **Stops, in the
order you'll drive them** (numbered, with **↑** and **✕**; **No stops yet**); **ZIP code or lat,lon
(Enter adds)** + **Add** (several comma-separated; Canadian postal codes work); **Click map to add
stops** / **Click the map… (Done)**; **Import GPX…** (**Choose a GPX track or route**); **Clear**; route
line such as **4 stops · 72.8 miles (straight lines between the points)**; **Corridor (miles each
side)** (10); **Find systems along the route**. Results: *9 systems within 10 mi of the route · 72.8
miles · PS → LK*, grouped by state leg (**mile 0–23 · 7 systems**), each system with **mile 0–73 ·
P25Standard · 3 in reach** and **Pick** / **Picked** (start unpicked); clicking one draws its
departments and sites in reach. **Pick all**, **Pick none**, **Picked: N systems**, **Create travel
list…** → window **Create travel list** (**Name for the new favorites list**, default *Trip - 60098 to
53703*; **Create** / **Cancel**). The new list is written at once (backup first, `app_data.cfg`
deleted) with **location control on**, copying each system's departments and sites in reach plus its
departments with no location. The scanner then needs GPS, or a location/ZIP set by hand as you travel.
Only searches the states the route crosses (from the ZIP table) plus multi-state systems.
*Not yet confirmed:* no travel list yet scanned on the road; location control with unlocated
departments; the nearest-ZIP state rule (15-mile margin); real-world GPX exports. CLI: `sds trip`.

---

## 10. Scanner Settings tab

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

## 11. Live tab: connecting and controlling

**Connection bar:** **USB serial** + port list + **↻**, or **Network (SDS200)** + address (UDP port
50536); **Connect**, **Disconnect**; badge **Not connected / Connecting… / Connected / No connection
— trying again…**; a red line explains errors in plain words. Settings are remembered. Keep the
SDS200 control port on your home network (VPN for remote use).

**SDS200 over USB: use the FRONT USB socket.** The back socket reaches a helper chip inside the radio,
not the scanner. Your computer still lists a port for it (on Windows, for example COM4), but the red
line says **This USB port reaches the scanner's helper chip … move the USB cable from the back port to
the FRONT USB port**. Move the cable, press **. / no** (Serial Port), click **↻** and pick the new port
(for example COM3), then **Connect**. (Found on a real SDS200 with firmware 1.27.00, 2026-11-08.)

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

## 12. Live audio, recordings and transcription (SDS200)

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

## 13. Waterfall, site analysis and rig link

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

## 14. Activity tab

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
- Toolbar also has **Export ICS 214…** (Chapter 16) and **Import from card…** (Chapter 15).
- Old hits are never deleted automatically.

---

## 15. Discovery results and the radio's own logs

**Program → Discovery…** (window **Discovery results**, read-only on the card): **Discovery run** (e.g.
**Conventional · Session0001 — run 1**), **Read the card again**, run summary (*25.0000–512.0000 MHz ·
AUTO · 5 channels found*). Columns **Frequency (MHz)** or **TGID**, **Mode / tone**, **Hits**, **Last
heard**, **Database name**, **Known?** (**Known** / **New**, **, avoided**), **♪** (recordings).
Details pane with **Recordings on the card**, **▶ Play**, **■ Stop**. **What was read from the card: …**
opens the skipped-lines list. **Add the selected items to** (*system → department*, *→ ＋ new
department*, or for conventional runs *＋ new conventional system "Discovery" → new department*),
**Department name**, **Add to favorites list** (undoable on Program), **Close**, **Import report**.
Ctrl/Shift-click or Ctrl+A to select. New names: database name, else **Disc 154.4150** / **Disc TG 125**;
duplicates skipped; L/O tones added as normal tones with a note.

**Activity → Import from card…** (the open card, or a folder you choose): reads `activity_log/*.log`
(talkgroup calls only — lines with a time and `Tid:`/`Gad:`) and the recordings in `audio/user_rec`,
`audio/inner_rec` and `alert` (copied into the recordings folder under `card-import`, in a folder named after the radio's serial number, its ESN). Report
window **Import from card — report**: **Activity logs read**, **Calls imported from the logs**, **Calls
already imported earlier**, **Recordings found**, **Recordings imported (copied)**, **Recordings already
imported earlier**, **Skipped**, then **Skipped** / **Note** rows; **Copy report**, **Close**. Never adds
duplicates. Calls appear under the log's system with channel **TGID n**; recordings under **Card
recordings** (**User / Replay / Alert recordings**). The status line suggests **Custom range** when the
hits are older than **Show**. *Not yet confirmed:* everything here (no real sample yet) — notably the
unpublished activity-log line format, discovery file layouts, and card WAV encoding. CLI:
`sds import-card-activity`.

---

## 16. Reports: ICS 214 and database changes

**Activity → Export ICS 214…** (window **Export ICS 214 Activity Log**) uses exactly the hits the
Activity filter shows (**Hits used:** *Last 7 days (Oct 12 – Oct 18), all systems*). Blocks: **1.
Incident name**, **2. Operational period from** / **Time from**, **Operational period to** / **Time to**
(month/day/year, 24-hour; filled from the filter), **3. Name (unit or resource)**, **4. ICS position**
(**Radio Operator**), **5. Home agency (and unit)**, **6. Resources assigned** (one per line: name, ICS
position, home agency), **8. Prepared by (name)**, **Position/title**, **Date/time prepared**. Options
**Include transcripts: ON/OFF** (ON), **Collapse repeated hits within** … **minutes (0 = off)** (0).
Preview **7. Activity Log preview — 26 hits → 22 activity rows, 2 pages.** Rows such as *14:02 McHenry
Fire: Dispatch — 154.2500 — 0:42*. **Save CSV…**, **Save printable form…** (HTML laid out like FEMA's
ICS 214 v3.1; print from a browser), **Save PDF…** (needs LibreOffice), **Close**. 24 rows on page 1,
36 on continuation pages. *Not yet confirmed:* PDF only measured with LibreOffice 24.2 on Linux.
CLI: `sds export-ics214`.

**Program → Check against database…** (window **Check against database**, heading **What changed in
the database**) compares the open list with the card's database (multi-state and statewide systems
included): **Check again**, **Apply all safe changes**, **Show** (**Everything**, **Renamed**, **Gone**,
**New**, **Service type changed**, **Notes**, **Only what can be applied**), **New sites: only near mine
/ all in the system**, **Show ignored**; summary (*5 renamed · 5 gone · 4 new · 1 service type changed ·
2 notes*), per system its match note (*database file s_000000.hpd (multiple states: …), statewide;
matched by name*), rows tagged **Renamed**, **Gone**, **New**, **Service type**, **Note** with **Apply**
(renames and additions only) and **Ignore**. Nothing is removed; each Apply is one Undo step; then
**Save to card**. *Not yet confirmed:* the matching rules are SDS Studio's own (names, frequencies,
TGIDs; renamed items must keep half their frequencies). CLI: `sds db-changes`.

---

## 17. Alerts tab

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

## 18. Preferences tab and updates

Bottom bar: **Save**, **Undo changes**, **You have unsaved changes.**; each section has **Reset to
defaults** and a **• changed** marker. Saving touches only these settings.

| Section | Controls |
| --- | --- |
| **Activity database** | **Database file** (empty = standard), **Browse…**, **Open folder**, **In use:**. Changing it restarts the live connection (**Save and disconnect** / **Don't save** when connected). |
| **Recordings and transcription (SDS200 network audio)** | **Recordings folder** (+ **Browse…**, **Open folder**), **Maximum size** (MB, 2048; 0 = no limit), **Keep for** (days, 30; 0 = forever), **Transcription: ON/OFF**, **Model file** (+ **Browse…**), **Language** (`en`). Applies next time audio starts. |
| **Map tiles** | **Download map tiles: ON/OFF**, **Tile server** (`https://tile.openstreetmap.org/{z}/{x}/{y}.png`), saved-tiles folder. Applies after restart. |
| **Updates** | **Check automatically: ON/OFF**, **Check now** + result, current version. Never downloads anything. |
| **RadioReference** | **Username**, **Forget saved password and app key**. |
| **Database age check** | **Warn after** … **days (0 = never warn)** (30). Drives the Database tab's amber warning and `sds card-info`. |
| **Where SDS Studio keeps its settings** | **Settings file**, **Secrets file**, **Open settings folder**. |
| **About SDS Studio** | Version (for example **SDS Studio 1.0.0**), copyright, the GNU GPL v3 notice (**absolutely no warranty**), **Read the license (GPL v3)**, **Source code**. Nothing to save. |

Settings folder: Windows `%APPDATA%\SdsStudio`, Mac `~/Library/Application Support/SdsStudio`,
Linux `~/.config/SdsStudio` — holding `settings.json`, `secrets.json`, `activity.db`,
`alert-rules.json`, `tiles`. `secrets.json` holds only what you chose to remember (MQTT/ntfy sign-ins,
RadioReference password and app key, RepeaterBook token). To update, click **Download** on the update bar and run the new
installer (Installation Guide, Chapter 8).

---

## 19. The command-line tool `sds`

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
| `card-info` | Model, ESN, firmware, database date/age (warns past `--warn-days` or Preferences), ZIP/City table versions, list counts | `sds card-info E:\` |
| `sync` | Copies one card's lists to the other (`--dry-run`, `--delete-extra`, `--with-searches`, `--with-tone-outs`, `--with-close-call`) | `sds sync E:\ F:\ --dry-run` |
| `backups` | Lists the card's backups and how each differs from the card | `sds backups E:\` |
| `restore` | Puts a backup back (`--list f_000001.hpd` for one list); safety backup first | `sds restore E:\ favorites_lists_20261018_143005` |
| `db` | Searches the HPDB (`--state`, `--county`, `--statewide`, `--near lat,lon --radius`, `--zip`, `--name`); multi-state systems included | `sds db E:\ --zip 60098 --radius 20` |
| `trip` | Systems along a route by state and mile (`--stops` ZIPs or lat,lon, `--width` 10, `--gpx`) | `sds trip E:\ --stops 60098,53703` |
| `db-changes` | What changed in the database since a list was made (`--state`, `--all-sites`); read-only | `sds db-changes E:\ f_000001.hpd` |
| `import-chirp` | CHIRP CSV (`--system`, default **CHIRP Import**; `--dept`) | `sds import-chirp radio.csv f_000001.hpd` |
| `import-ics205` | ICS 205 CSV (`--system`, default **ICS 205**) | `sds import-ics205 plan.csv f_000001.hpd` |
| `export-ics205` | ICS 205 CSV, or printable `.html` (`--incident`) | `sds export-ics205 f_000001.hpd plan.html` |
| `export-ics214` | ICS 214 from the activity database to `.html`/`.csv`/`.pdf` (`--from`, `--to`, `--incident`, `--system`, `--search`, `--name`, `--position`, `--agency`, `--prepared-by`, `--collapse`, `--no-transcripts`, `--db`) | `sds export-ics214 --from 2026-10-18 --incident "Fox River Flood" ics214.html` |
| `import-repeaterbook` | RepeaterBook repeaters into a list (`--state` + `--county`/`--city`, or `--zip` + `--card` [`--radius`]; `--band`, `--mode`, `--include-off-air`, `--system`, `--group county/band/one`, `--access-tone`, `--token-from-settings`) — not usable until RepeaterBook approves SDS Studio | `sds import-repeaterbook f_000001.hpd --state IL --county McHenry --token-from-settings` |
| `ports` | Lists serial ports | `sds ports` |
| `status` | Model, firmware and current activity | `sds status --serial COM3` |
| `monitor` | Live hits until Ctrl+C; logs to the activity database; applies saved alerts; `--log` CSV | `sds monitor --udp 192.168.1.50` |
| `key` | Presses a key (`press`/`long`/`hold`/`release`) | `sds key --serial COM3 Avoid` |
| `hold` | Holds `SYS`/`DEPT`/`CFREQ`/`TGID` by index | `sds hold --serial COM3 DEPT 12` |
| `scan` | Releases any hold, then resumes scanning | `sds scan --serial COM3` |
| `release` | Releases the hold at one level (`channel`, `department` or `system`; department if left out) | `sds release --serial COM3 department` |
| `raw` | Sends any remote command | `sds raw --serial COM3 "GLT,FL"` |
| `report` | Busiest channels and hours (`--days`, default 7) | `sds report --days 30` |
| `import-card-activity` | The radio's own logs and recordings into the activity database | `sds import-card-activity E:\` |
| `check-update` | Is a newer release available? | `sds check-update` |
| `--version` | Version, copyright and license notice (also `-V`, `version`) | `sds --version` |

Live commands need `--serial <port>` or `--udp <address>` (`--udp-port` if not 50536). Key names:
Menu, Func, Avoid, Replay, System, Department, Channel, Zip, ServiceType, Range, D0–D9, Dot,
Enter, KnobLeft, KnobRight, KnobPush, VolumePush, SquelchPush. Exit codes: 0 success; 1 validation
or profile errors, a sync stopped by errors, an error reply, or no activity/card database for
`export-ics214`/`db-changes`; 2 could not run. Files not on a card are kept as `.bak` before
saving. The RepeaterBook token is never accepted on the command line: `--token-from-settings`, the
`SDSSTUDIO_REPEATERBOOK_TOKEN` environment variable, or a hidden prompt.

---

## 20. Station server and web remote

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
  `--version` (version and license notice; also written to the log at start-up), `--help`. Config `/etc/sdsstudio/server.json`; scanners have `id`, `name`, `serial` or `udp`,
  optional `udpPort`, `pollIntervalMs`, `hitsCsv`.
- Keep it on your home network or a VPN; never port-forward it.
- *Not yet confirmed:* hold/next on talkgroups in ID Search mode; reconnect on some serial errors.
  Volume and squelch are read-only (no set command in the spec).

---

## Reference (Chapters 21–25)

The full manual ends with five reference chapters:

- **Troubleshooting and FAQ** (Chapter 21) — symptom → fix tables for every area (including two
  radios and backups, trips, card imports and reports), plus FAQs. First step for anything: read the
  status line. To recover programming, use **Backups…** or your own copy.
- **Glossary** (Chapter 22) — every term and abbreviation (AGC, CTCSS, DCS, ESN, FSA, GPX, HPDB,
  ICS, LCN, MQTT, NAC, P25, SAME, TGID, UDP, ZIP table, …).
- **Keyboard Shortcuts** (Chapter 23) — on the Program tab (outside text boxes) **Ctrl+Z** undo,
  **Ctrl+Y**/**Ctrl+Shift+Z** redo, **Ctrl+X/C/V** cut/copy/paste, **Delete** deletes the
  selection, **Ctrl+A** selects all channels; **Enter** in the Database **Name contains** box searches
  and in its ZIP box runs **Use ZIP code**; **Enter** adds a Trip stop; **Ctrl+A** selects all
  Discovery rows; in **Restore …?** windows **Enter** cancels;
  on the focused map, **+ / −** zoom and arrow keys pan; **Ctrl+C** stops `sds monitor` or a
  hand-run server; **Tab** commits the Program tab's frequency/tone/number-tag boxes. No shortcut for
  **Save to card**.
- **Menu and Navigation Reference** (Chapter 24) — every tab, inner tab, toolbar button, menu and
  window, with chapter numbers.
- **Licenses and Credits** (Chapter 25) — SDS Studio is GPL v3, © 2026 James Rospopo, KE4CON, with no
  warranty; the full text is the `LICENSE` file beside the installed program (Preferences → **About
  SDS Studio**, `sds --version`). Built
  on .NET/ASP.NET Core (MIT), Avalonia (MIT), CommunityToolkit.Mvvm (MIT), System.IO.Ports (MIT),
  Microsoft.Data.Sqlite (MIT), SQLitePCLRaw (Apache-2.0), MQTTnet (MIT), NAudio (MIT), Whisper.net
  (MIT). Map data © OpenStreetMap contributors. Repeater data: **Data courtesy of RepeaterBook.com.**
  Uniden's HPDB and ZIP table are read from your card only and are never redistributed.

*73 de KE4CON.*
