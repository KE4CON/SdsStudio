# SDS Studio User Manual

*Every screen, button, and option in SDS Studio, explained in plain language.*

*Generated October 18, 2026 · Markdown is the living source of truth.*


---


# 1. Introduction

*What SDS Studio does, which scanners it works with, and how to get the most from this manual.*

> **In a nutshell** — SDS Studio is a free program for the **Uniden SDS100** and **SDS200** scanners. It edits the programming on the scanner's **microSD card**, controls the scanner live over a USB cable or (SDS200 only) your home network, keeps a history of everything the scanner hears, and can alert your phone or Home Assistant. It runs on Windows, macOS, Linux and the Raspberry Pi. It always backs up your card before it changes anything. If you only read one thing in this manual, read Chapter 3, **Opening a Card and the Program Tab**.


## What SDS Studio Is

Your scanner keeps all of its programming — the favorites lists, the systems, the channels you listen to, and its own settings — as files on a small **microSD card** inside the radio. Uniden's own program for editing those files is called **Sentinel**. SDS Studio does the same job in a different way, and adds things Sentinel does not do: it checks your lists for mistakes before they reach the scanner, shows your sites on a map, keeps a searchable log of every transmission, records audio from an SDS200, and sends alerts.

SDS Studio is open-source software released under the **GNU General Public License version 3 (GPL v3)**. It is written and maintained by Jim, amateur radio call sign **KE4CON**. You do not need an account, a subscription, or an internet connection to use the main features.


## The Two Scanners It Supports

SDS Studio supports exactly two scanners. Both are made by Uniden and both use the same card format and the same remote-control commands.

| Scanner | What it is | How SDS Studio talks to it |
| --- | --- | --- |
| **SDS100** | Uniden's handheld digital scanner. | Its microSD card (through the USB cable in **Mass Storage** mode, or a card reader), and live control over the USB cable in **Serial** mode. |
| **SDS200** | Uniden's base/mobile digital scanner with an Ethernet (network) port. | Its microSD card, live control over USB **Serial**, and live control plus audio over your home network. |

> **Only these two.** — Uniden makes other scanners that store their programming in a similar way (for example the SDS150, BCD436HP and BCD536HP). SDS Studio does **not** support them. They have not been tested, so nothing in this manual applies to them, and you should not use SDS Studio on their cards.


## What You Can Do With It

The main window has eight tabs across the top. Each tab is one job. This table is your map of the whole program; each tab has its own chapter.

| Tab | What it is for | Chapter |
| --- | --- | --- |
| **Program** | Open the scanner's SD card and edit favorites lists, systems, departments, sites, channels and talkgroups. Check them (**Validate**), save them (**Save to card**), and bring channels in or out as spreadsheets or from CHIRP, an ICS 205 plan, or RadioReference. | 3, 4, 6 |
| **Database** | Browse the big radio database Uniden puts on the card (the HomePatrol database) by county, by distance from a spot, or by name, and copy what you want into a favorites list. | 5 |
| **Map** | See your sites and departments on a street map with their coverage circles, and set their location and range by clicking and dragging. | 7 |
| **Scanner Settings** | Change the scanner's own settings stored on the card: volume, squelch, custom searches, Close Call, fire tone-out, weather alerts, display, battery, service types and more. | 8 |
| **Live** | Connect to the scanner and watch what it hears. Hold, avoid, skip, press its keys, listen to an SDS200 through your computer, record, see a waterfall, analyze a trunked site, and tune a ham radio to what you hear. | 9, 10, 11 |
| **Activity** | The history of every transmission heard while connected, with charts of the busiest channels and times, and names for the radios (unit IDs) you hear. | 12 |
| **Alerts** | Rules that send a notification to your phone (using the free ntfy app) or to Home Assistant when something you care about is heard. | 13 |
| **Preferences** | Where SDS Studio keeps its history and recordings, speech-to-text, map downloads, update checks, and your RadioReference user name. | 14 |


## The Three Programs in the Package

When you install SDS Studio you get three programs. Most people only ever use the first one.

| Program | What it is | Who it is for |
| --- | --- | --- |
| **SDS Studio** (the desktop app) | The windowed program with the eight tabs described above. | Everyone. |
| **sds** (the command-line tool) | The same card and live-control features, typed as commands in a terminal window. Handy for scripts and quick checks. | People comfortable typing commands. See Chapter 15. |
| **sdsstudio-server** (the station server) | A program with no window that runs on a Raspberry Pi (or any computer), connects to one or more scanners, logs every hit, and serves a **web remote** page you open on your phone or tablet. | People who want to control a scanner from the couch or another room. See Chapter 16. |

![The SDS Studio window, showing the Program tab with a favorites list open. (This picture also shows the yellow “new version available” bar that appears above the tabs when an update has been released.)](../internal/screenshots/update-banner.png)

*Figure: The SDS Studio window, showing the Program tab with a favorites list open. (This picture also shows the yellow “new version available” bar that appears above the tabs when an update has been released.)*


## The Safety Promise: Your SD Card Comes First

Your scanner's card may hold hours of careful programming. SDS Studio is built around one rule: **never damage the card**. In practice that means:

- **A backup before every save.** The first time you save after opening a card, SDS Studio copies the whole `favorites_lists` folder into a new folder called `SdsStudio_backups` beside the scanner's own `BCDx36HP` folder. Changes to the scanner's settings files are backed up the same way. Chapter 3 explains where to find these copies and how to put one back.
- **Nothing you did not change is touched.** When SDS Studio saves a list, every line and column it did not edit is written back exactly as it was, even parts it does not understand.
- **Mistakes are caught before they reach the radio.** **Validate** checks every list against Uniden's rules. Errors (things the scanner would reject or mis-scan) stop a save; warnings never do.
- **The scanner is told to rebuild its index.** After writing programming, SDS Studio deletes a file called `app_data.cfg`, exactly as Uniden's file specification requires. The scanner rebuilds it the next time it starts. This is normal and expected.

> **Make your own copy too.** — Before you use SDS Studio for the first time, copy your whole SD card to a folder on your computer (the Installation Guide, Chapter 6, walks you through it). SDS Studio's automatic backups are a safety net, not a replacement for your own copy.


## What Has Been Checked on a Real Radio

SDS Studio follows Uniden's published documents: the **SDS100/SDS200 File Specification** (version 2.00) and the **Remote Command Specification** (version 1.02). Every feature has automatic tests against sample files and simulated scanners. However, the final round of checks against real SDS100 and SDS200 radios and real Sentinel-written cards has **not been finished yet**.

Where Uniden's documents are silent or garbled, SDS Studio had to make a careful best reading. This manual says so plainly wherever it matters, in a callout like this one:

> **Not yet confirmed on a real radio.** — When you see this label, the feature works in testing but has not yet been confirmed with a real scanner. Keep your backup, check the result on the scanner, and report anything that looks wrong.

The biggest of these is the most basic one: the exact column layout of `.hpd` list files written by Sentinel has not yet been compared line-by-line with SDS Studio's reading of them. SDS Studio is designed so that anything it does not understand is kept exactly as it was, which is why your backup copy matters.


## What You Need

| Item | Why |
| --- | --- |
| An SDS100 or SDS200 | The scanner SDS Studio works with. |
| The scanner's USB cable | To open the card (Mass Storage mode) or for live control (Serial mode). |
| A computer running Windows 10 or 11, macOS, Linux, or a Raspberry Pi | SDS Studio runs on all of these. See the Installation Guide. |
| Optional: a home network | For SDS200 network control and audio, and for the station server's web remote. |
| Optional: an internet connection | For map pictures, update checks, RadioReference imports, and ntfy phone alerts on the public server. |


## How to Read This Manual

- **Start with Chapters 2 and 3.** They cover the window and the Program tab, which is where most of the work happens.
- **Skip what you do not need.** Every chapter starts with an **In a nutshell** box. If that is enough, move on.
- **Words in bold** are the exact words you will see on the screen: button names, tab names, and messages.
- **Text in `this style`** is something you type, a file or folder name, or a command.
- **About the pictures.** They were taken with sample lists and a simulated scanner, so the names and numbers are examples. Folder and file paths from the computer used to take them have been blanked out; on your screen those spots show your own folders.
- **Examples use made-up values.** When you see an address such as `192.168.1.50` or a card drive such as `E:\`, use your own real value instead.
- **Each feature chapter ends with Troubleshooting**, and Chapters 17 to 21 are reference chapters: Troubleshooting and FAQ, a Glossary of every term and abbreviation, Keyboard Shortcuts, a Menu and Navigation Reference, and Licenses and Credits.
- **Installing is a separate book.** How to install SDS Studio, connect the cable, and set up a Raspberry Pi station is in the **SDS Studio Installation Guide**.


## Troubleshooting

- **I have an SDS150, BCD436HP or BCD536HP.** — SDS Studio does not support these scanners. Use Uniden's Sentinel software instead.
- **I am not sure which model I have.** — Look at the front of the radio: the SDS100 is the handheld; the SDS200 is the desktop or car unit with a network port on the back. On the **Scanner Settings** tab, SDS Studio also shows **Scanner model:** after you open the card.
- **I am nervous about my programming.** — Copy your whole SD card to your computer first (Installation Guide, Chapter 6). Then try SDS Studio on that copy instead of the real card. Everything works the same, and nothing you do can affect the scanner.
- **A feature in this manual is not in my copy of SDS Studio.** — You may have an older release. See Chapter 14, **Updates**, to check your version and update.
- **A word in this manual is unfamiliar.** — Look it up in Chapter 18, **Glossary**.


# 2. A Tour of the Window

*The parts of the SDS Studio window that every tab shares, and the conventions used everywhere.*

> **In a nutshell** — The window has a row of eight tabs at the top: **Program, Database, Map, Scanner Settings, Live, Activity, Alerts, Preferences**. Click a tab to switch jobs. Each tab has its own buttons along its top and a **status line** at its bottom that tells you what just happened. Blue buttons are the main action. Toggle buttons say what they do and whether they are **ON** or **OFF** right on the button. Hover over any button to see a short tip.


## Starting SDS Studio

| Computer | How to start it |
| --- | --- |
| Windows | Double-click **SDS Studio** on the Desktop, or click **Start**, type `SDS Studio`, and press **Enter**. |
| Mac | Open **Applications** in Finder and double-click **SDS Studio**. |
| Linux or Raspberry Pi with a screen | Click **SDS Studio** in your applications menu, or type `sdsstudio` in a terminal and press **Enter**. |

A window titled **SDS Studio — SDS100 / SDS200** opens on the **Program** tab. If you opened a card last time and it is still connected, SDS Studio opens it again by itself. Otherwise the bottom of the window says **Open your scanner's SD card (or a copy of it) to begin.**

The window can be resized and maximized like any other. It will not get smaller than about 960 by 620 pixels, so every control stays visible.


## The Parts of the Window

![The main window. From top to bottom: the yellow update bar (only when a newer version exists), the row of eight tabs, the Program tab's toolbar, its three columns, and the status line at the very bottom.](../internal/screenshots/update-banner.png)

*Figure: The main window. From top to bottom: the yellow update bar (only when a newer version exists), the row of eight tabs, the Program tab's toolbar, its three columns, and the status line at the very bottom.*

| Part | Where | What it does |
| --- | --- | --- |
| **Update bar** | Very top, yellow | Appears only when a newer SDS Studio has been released. See **The update bar** below. |
| **Tabs** | Top row | The eight jobs. The selected tab is underlined in blue. |
| **Toolbar** | Under the tabs | The tab's main buttons, such as **Open SD card…**, **Validate** and **Save to card** on the Program tab. |
| **Work area** | Middle | Lists, trees, forms and charts for the selected tab. Many tabs split it into columns; drag the thin gap between two columns to make one wider. |
| **Status line** | Very bottom | One sentence describing the last thing that happened, such as **Saved f_000001.hpd.** or an error message. Read it whenever something does not seem to work. |


## The Eight Tabs

| Tab | In one sentence | Needs |
| --- | --- | --- |
| **Program** | Open the card and edit your favorites lists. | A card (or a copy) |
| **Database** | Copy systems from Uniden's database on the card into a list. | A card with its database |
| **Map** | Place sites and departments on a map. | A list open on Program |
| **Scanner Settings** | Edit the scanner's own settings stored on the card. | A card |
| **Live** | Connect to the scanner and control it. | A cable or network |
| **Activity** | Look back at what was heard. | Hits from **Live** |
| **Alerts** | Get notified when something is heard. | **Live** connected |
| **Preferences** | SDS Studio's own options. | Nothing |

Several tabs also have their own smaller row of tabs inside them. For example, **Activity** has **Hits**, **Reports** and **Unit names**, and **Live** has **Audio**, **Rig link**, **Waterfall** and **Site analysis**. They work the same way: click one to switch.


## Buttons, Toggle Buttons and Drop-Down Lists

| You see | What it means |
| --- | --- |
| A **blue** button (for example **Save to card**, **Search**, **Import**) | The main action on that screen. |
| A **gray** button | An ordinary action. |
| A **faded** button you cannot click | Not available right now. Usually something else must happen first — for example **Save to card** stays faded until you change something. |
| A button whose words end in **ON** or **OFF** (for example **Avoid: OFF**) | A **toggle button**. Click it to switch. The words always show the current state; when ON it also turns blue. |
| A button marked **On**/**Off**, **Pick**/**Picked ✓**, or **Select**/**✓ Selected** | Also toggle buttons, used in long lists where space is short. |
| A box with a small arrow (**▾** or **⌄**) | A drop-down list. Click it and choose from the list. |
| A button ending in **…** (for example **Open SD card…**, **Browse…**) | Opens a window where you choose a file or folder, or fill in more details. |
| A button ending in **▾** (for example **Import ▾**) | Opens a short menu of choices. |
| A box with a red outline and red text under it | The value typed there is not allowed. The red text says why. |

> **Hover for help.** — Almost every button and many labels show a short explanation if you rest the mouse pointer on them for a moment.

Some boxes take effect as you type (such as a channel **Name**). Others take effect only when you leave the box — by pressing **Tab** or clicking somewhere else. The frequency, tone and number-tag boxes on the Program tab work this way, so the program can check what you typed in one go.


## Status Lines and Messages

SDS Studio rarely pops up a message window. Instead it writes a short sentence in the **status line** at the bottom of the tab. Some tabs also show a colored strip with a question when it needs a yes or no from you — for example **Save and disconnect** / **Don't save** on the **Preferences** tab, or **Yes, avoid it** / **Cancel** on the **Live** tab.

Lists of problems (from **Validate** on the Program tab or the checks on the Scanner Settings tab) appear just above the status line. Each line starts with **Error**, **Warning** or **Info**, then says which item it is about and what is wrong.


## How Tabs Share Your Work

- **One card, one open list.** The card and favorites list you open on **Program** are the same ones the **Database**, **Map**, **Activity** (unit names) and the import windows work on.
- **Edits made elsewhere still need saving on Program.** When the **Database** tab adds systems, the **Map** tab moves a site, or an import adds channels, the list becomes *unsaved*. Go back to **Program** and click **Save to card** to write it to the card. Such an edit also clears the Program tab's **Undo** history for that list (Chapter 4).
- **Scanner Settings saves itself.** Its own **Save to card** button writes the scanner's settings files; it does not save your favorites lists, and Program's button does not save settings.
- **Live, Activity and Alerts share one connection.** Connecting on **Live** is what feeds **Activity** and **Alerts**.


## The Update Bar

If update checks are on (the default — see Chapter 14), SDS Studio quietly asks the project's GitHub page whether a newer version exists each time it starts. If one does, a yellow bar appears above the tabs, for example **SDS Studio 1.2.0 is available (you have 1.0.0).**

| Button | What it does |
| --- | --- |
| **Download** | Opens the release page in your web browser. SDS Studio never downloads or installs anything by itself. |
| **Dismiss** | Hides the bar until SDS Studio is started again. |


## Starting With a Card Open, or Straight Into Live

You can add extra words to the command that starts SDS Studio. This is optional and mostly useful for a dedicated scanner screen.

| Add this | What happens | Example |
| --- | --- | --- |
| The card's location | That card opens on the Program tab. | `sdsstudio /media/pi/SDSCARD` |
| `--live` and an SDS200's network address | SDS Studio switches to the **Live** tab, chooses **Network (SDS200)**, fills in the address and connects. | `sdsstudio --live 192.168.1.60` |

Use your own card location and your own SDS200 address. The Installation Guide, Chapter 7, shows the exact command for Windows, Mac and Linux.


## Where SDS Studio Keeps Its Own Files

Your preferences, the activity history and your alert rules live in your own user folder, never next to the program and never on the scanner's card. The **Preferences** tab shows the exact location under **Where SDS Studio keeps its settings**, with an **Open settings folder** button. Chapter 14 lists every file.


## Troubleshooting

- **A button is faded and will not click.** — Something has to happen first. Most Program-tab buttons need a card open; **Save to card** needs an unsaved change; Live controls need **Connect**. Hover over the button for a hint, and read the status line.
- **I clicked something and nothing seemed to happen.** — Read the status line at the bottom of the tab. It almost always says what happened or what is missing.
- **My edit to a frequency did not stick.** — Press **Tab** or click another box after typing. Frequency, tone and number-tag boxes only take effect when you leave them.
- **I changed something on the Database or Map tab but the scanner did not change.** — Those edits go into the list in memory. Return to **Program** and click **Save to card**.
- **The yellow update bar keeps coming back.** — **Dismiss** only hides it until the next start. To stop the checks, turn **Check automatically** OFF on the **Preferences** tab, or install the update.
- **The window is too small to show everything.** — Maximize it, or drag the gaps between columns. On small screens, scroll bars appear inside the tabs that need them.


# 3. Opening a Card and the Program Tab

*Open the scanner's SD card safely, find your way around favorites lists, systems, departments and channels, edit them, check them, save them, and move them in and out as spreadsheets.*

> **In a nutshell** — On the **Program** tab click **Open SD card…** and pick the scanner's card or its `BCDx36HP` folder. Pick a list on the left, a department in the middle, and a channel on the right; edit it in the box at the bottom right. Click **Validate** to check for mistakes, then **Save to card**. The first save backs up your old lists into `SdsStudio_backups` on the card. You can switch between lists freely — unsaved changes are kept, and **Save to card** saves every list you changed. If you open another card or close SDS Studio while changes are still unsaved, it asks first: **Save**, **Don't save** or **Cancel**. Chapter 4 covers the editing tools: multi-select, Bulk Edit, cut, copy and paste, undo and the quick-key planner.


## Before You Start: the Backup Habit

Think of the SD card as the only copy of your scanner's brain. SDS Studio protects it in three ways, but the first one is up to you.

1. **Your own copy.** Before the very first time, copy the whole card to a folder on your computer, for example `SDS100 card backup 2026-10-18` in your Documents folder. The Installation Guide, Chapter 6, shows how. If you are just exploring, open that copy instead of the real card — SDS Studio cannot tell the difference, and the scanner is never at risk.
2. **SDS Studio's automatic backup.** The first time you click **Save to card** after opening a card, SDS Studio copies the card's whole `favorites_lists` folder into a new, dated folder before writing anything.
3. **Careful saving.** SDS Studio only rewrites the lines you changed. Everything else — including parts it does not understand — is written back exactly as it was.

> **Not yet confirmed on a real radio.** — SDS Studio reads list files by Uniden's published column order. That order has not yet been compared with files written by Sentinel on a real card. Unchanged lines are always kept exactly as they were, but keep your own copy until this check is done.


## Opening a Card

Connect the card first: plug the scanner in with its USB cable and choose **Mass Storage** on the scanner's screen, or put the card in a card reader. (Installation Guide, Chapter 6.)

1. Click the **Program** tab, then click **Open SD card…** at the top left.
2. A folder window opens, titled **Select the scanner's SD card (or its BCDx36HP folder)**.
3. Click the card once so it is highlighted. On Windows click **This PC** and then the scanner's drive (for example **E:**); on a Mac click the card under **Locations**; on Linux click it in the sidebar. To open your backup copy instead, go to that folder.
4. Click the button that confirms the folder (**Select Folder** on Windows, **Open** on a Mac). You may choose either the top of the card or the `BCDx36HP` folder inside it.
5. If a card is already open and any favorites list has unsaved changes, a small **Unsaved changes** window asks what to do with them first — see **If You Have Unsaved Changes** later in this chapter. Click **Save** to keep them, **Don't save** to drop them, or **Cancel** to stay where you are without opening anything.
6. The folder's path appears next to the buttons, and the status line names the scanner and counts the lists, for example **SDS100 (firmware 1.23.06) — 4 favorites lists.** The first list opens by itself.

SDS Studio remembers the card. Next time you start it with the same card connected, it opens it again automatically.


## The Three Columns

![The Program tab: Favorites lists on the left, Systems and departments in the middle, and on the right the Channels and Quick Keys tabs, with the channel list and the channel editor underneath. The second row of buttons is the editing toolbar (Chapter 4).](../internal/screenshots/program-editing.png)

*Figure: The Program tab: Favorites lists on the left, Systems and departments in the middle, and on the right the Channels and Quick Keys tabs, with the channel list and the channel editor underneath. The second row of buttons is the editing toolbar (Chapter 4).*

| Column | What it shows | Buttons under it |
| --- | --- | --- |
| **Favorites lists** | Every list on the card, by name, with its file name (such as `f_000001.hpd`) in small gray text. | A **Name for new item** box and **New list**. |
| **Systems and departments** | The chosen list's systems as a tree. Under each system are its departments, and for trunked systems its sites. Each line shows a count, such as **Fire (2)**. A **⊘** at the end means it is set to Avoid. **Ctrl-click** or **Shift-click** selects several (Chapter 4). | **+ Conventional**, **+ Trunked**, a system-type list, **+ Department**, **+ Site**, **Delete**. |
| **Channels / talkgroups** | On the **Channels** tab: the channels (or talkgroups) of the department you clicked — or of every department you selected — with frequency or TGID, name, service type, and **⊘** if avoided. The **Quick Keys** tab beside it is the quick-key planner (Chapter 4). | A **Frequency (MHz) or TGID** box, **+ Add**, **Delete**, and the channel editor. |

Drag the thin gaps between the columns to make one wider. The toolbar along the top holds **Open SD card…**, **Validate**, **Save to card**, **Import CSV…**, **Export CSV…**, **Import ▾** and **Export ▾**. The row under it — **Undo**, **Redo**, **Cut**, **Copy**, **Paste**, **Sort ▾**, **Number tags ▾**, **Avoid**, **Unavoid** — is the editing toolbar, explained in Chapter 4.


## Favorites Lists

A **favorites list** is a named collection of systems you want to scan — for example “My Local” or “Vacation”. The scanner can turn whole lists on and off.

1. To open a list, click its name in the **Favorites lists** column. Its systems appear in the middle and the status line counts them, for example **My Local: 2 systems, 3 channels, 2 talkgroups.**
2. To make a new list, type a name in the **Name for new item** box under the column (for example `Fox River Trip`) and click **New list**. If you leave the box empty it is called **New List 2** (or the next number).

> **Switching lists keeps your changes.** — Click from list to list as often as you like: each list you opened keeps its unsaved changes, its Undo history and what you had selected until you click **Save to card**, which saves them all. The status line reminds you with **(Unsaved changes from earlier in this session are kept.)** Only **Open SD card…** again, or closing SDS Studio, starts fresh from the card — and both ask first when anything is unsaved (see **If You Have Unsaved Changes** below).

> **New list writes straight away.** — **New list** creates the empty list file and adds it to the card's list index (`f_list.cfg`) immediately — you do not need to click **Save to card** for the new list to exist. Do this only on a card (or copy) you have backed up.


## Systems, Departments and Sites

Inside a list, a **system** is one radio system: either a **conventional** system (plain frequencies) or a **trunked** system (talkgroups that move between a site's frequencies). A **department** groups channels or talkgroups, such as “Fire” or “Sheriff”. A trunked system also needs at least one **site** — a tower with its frequencies — or the scanner cannot follow it.

The **Name for new item** box under the Favorites lists column names whatever you add next. Type a name first, then click one of these buttons. Leave it empty to get a standard name such as **New Department**.

| Button | What it adds | Select this first |
| --- | --- | --- |
| **+ Conventional** | A conventional system (default name **New Conventional System**). | A list |
| **+ Trunked** | A trunked system of the type shown in the drop-down list beside it (default name **New Trunked System**). | A list |
| **+ Department** | A department in the selected system (default name **New Department**). | Any line of a system |
| **+ Site** | A site in the selected trunked system (default name **New Site**). If the **Frequency (MHz) or TGID** box holds a frequency, it becomes the site's first frequency. | A trunked system |
| **Delete** | Removes every selected system, department and site, with everything under them. There is no confirmation, but **Undo** brings them back. | The items to remove (Ctrl-click for several) |

The drop-down list beside **+ Trunked** chooses the trunked system type. Pick the one that matches the real system (RadioReference or the Database tab will tell you).

| Type in the list | What it means |
| --- | --- |
| **P25Standard** | Project 25 (P25) Phase I system with a control channel. The most common public-safety digital system. |
| **P25X2_TDMA** | P25 Phase II (two voice paths per frequency, called TDMA). |
| **P25OneFrequency** | P25 on a single frequency with no control channel. |
| **Motorola** | Motorola Type II (or Type I) analog/mixed trunking. |
| **Edacs** | EDACS (Enhanced Digital Access Communications System). |
| **Ltr** | LTR (Logic Trunked Radio). |
| **MotoTrbo** | MOTOTRBO, Motorola's Digital Mobile Radio (DMR) trunking. |
| **DmrOneFrequency** | DMR on a single frequency. |
| **Nxdn** | NXDN trunking. |
| **NxdnOneFrequency** | NXDN on a single frequency. |


## Channels and Talkgroups

1. Click a department in the middle column. Its channels appear on the right, and the first one is selected.
2. To add one, type in the **Frequency (MHz) or TGID** box under the channel list: a frequency in megahertz for a conventional department (for example `154.4150`), or a talkgroup number for a trunked department (for example `1201`). To add a frequency to a site, click the site in the middle and type the site frequency.
3. If you want a name, type it in **Name for new item** first. Otherwise a conventional channel is named after its frequency and a talkgroup is named **TG** plus its number.
4. Click **+ Add**. The new channel appears at the bottom of the list and is selected so you can edit it.
5. To remove channels, select one (or several, with **Ctrl-click**) and click the **Delete** button beside **+ Add**. There is no confirmation, but the status line says, for example, **Deleted 2 channels. Press Undo (Ctrl+Z) to bring them back.**


## The Channel Editor

The box under the channel list edits the selected channel or talkgroup. Changes go into the list straight away (the list becomes unsaved), and each one is a separate **Undo** step; nothing reaches the card until **Save to card**. With two or more channels selected, the **Bulk Edit** box takes its place (Chapter 4).

| Field | What it means | What to type or pick |
| --- | --- | --- |
| **Name** | The name the scanner shows. | Up to 64 characters. Plain letters, numbers and punctuation only — no accents or emoji. |
| **Freq / TGID** | The channel's frequency, or the talkgroup's ID. | Frequency in MHz such as `154.415` or `154.4150 MHz`. Takes effect when you leave the box. A value it cannot read is ignored. |
| **Mode** | How the signal is decoded. | Channels: **AUTO**, **AM**, **NFM** (narrow FM), **FM**. Talkgroups: **ALL**, **ANALOG**, **DIGITAL**. |
| **Tone / NAC** | Conventional channels only. A tone or code the scanner must hear before it plays the channel. | A CTCSS tone such as `100.0`, a DCS code such as `D023`, or a P25 NAC such as `NAC 293`. Leave empty for none. It is shown in the card's own form afterwards, such as **Tone=C100.0**. |
| **Service** | The category of the channel (Law Dispatch, Fire Dispatch, Ham, …). The scanner can mute whole categories. | Pick from the list. |
| **Delay** | Seconds the scanner waits after a transmission ends before moving on. | **30, 10, 5, 4, 3, 2, 1, 0**, or **-5** and **-10**, which listen that many seconds and then move on even if the talking continues. |
| **Number tag** | A number (0–999) you can type on the scanner to jump straight to this channel. | A number, or **Off** (or empty) for none. Its box is beside **Delay**. Takes effect when you leave the box. **Number tags ▾** can number a whole system at once (Chapter 4). |
| **Avoid: ON/OFF** | ON makes the scanner skip this channel. | Click to switch. |
| **Priority: ON/OFF** | ON makes it a priority channel the scanner checks often. | Click to switch. |


## Validate: Checking Before You Save

Click **Validate** in the toolbar. A list of problems appears above the status line, worst first, and the status line sums it up, for example **1 error(s), 2 warning(s).** or **No problems found.** **Validate** checks only the list on screen; **Save to card** checks every list you changed.

| Kind | Examples | Blocks saving? |
| --- | --- | --- |
| **Error** | Invalid frequency; mode not AUTO/AM/NFM/FM; bad tone or NAC; TGID not valid for the system type; trunked system with no sites; site with no frequencies; name longer than 64 characters or with characters the scanner cannot show; bad delay, quick key or number tag; location not in decimal degrees. | Yes |
| **Warning** | Frequency outside the SDS100/SDS200's receive range; duplicate channel (same frequency and tone) or duplicate TGID in one system; empty name; conventional system with no departments. | No |
| **Info** | **List has no systems.** | No |


## Save to Card

1. Make your changes, in as many lists as you like. **Save to card** turns blue when there is something to save.
2. Click **Save to card**. SDS Studio checks every list you changed first. If any has errors, nothing is written and the status line says **Not saved — fix the errors listed below first.** Problems in a list other than the one on screen start with its name in brackets, such as **[Weekend Trip]**.
3. Otherwise it backs up the old lists (first save only), writes every changed list (and `f_list.cfg` if you changed favorites-list quick keys), and deletes `app_data.cfg`. The status line says, for example, **Saved f_000001.hpd, f_000002.hpd. Backup of the previous lists:** followed by the backup folder.
4. Eject the card safely (Windows: **Eject**; Mac: drag to the Trash or click the eject arrow) before unplugging. The scanner rebuilds its index the next time it starts.

```
(the card)
├── BCDx36HP
│   └── favorites_lists               ← the scanner's lists
└── SdsStudio_backups
    └── favorites_lists_20261018_143005   ← copy made before the first save
```

The numbers in the backup folder are the date and time (here October 18, 2026 at 2:30:05 PM). One backup is made per opening of the card; to make a fresh one, open the card again with **Open SD card…**.


### Putting a Backup Back

1. Close SDS Studio and connect the card in Mass Storage mode.
2. Open the card's `BCDx36HP` folder and rename `favorites_lists` to `favorites_lists_broken`.
3. Copy the backup folder you want from `SdsStudio_backups` into `BCDx36HP`, and rename the copy to `favorites_lists`.
4. Eject the card and unplug. Your old lists are back.


## If You Have Unsaved Changes: Save, Don't Save or Cancel

Opening a card — a different one, or the same one again — and closing SDS Studio both start fresh from what is on the card. So whenever a favorites list still has changes you have not saved, SDS Studio stops and asks first. A small window titled **Unsaved changes** opens with the heading **Save your changes?** and names every list involved, in the order they appear on the left, for example:

> **What the window says** — **You have unsaved changes in 2 favorites lists: My Local, Weekend Trip. Save them to the card before continuing?** If you changed only favorites-list quick keys (Chapter 4), it says **You have unsaved changes to the favorites-list quick keys (f_list.cfg).** instead.

| Button | What happens |
| --- | --- |
| **Save** (blue; pressing **Enter** picks it) | Saves every changed list exactly as **Save to card** does — checks for errors first, makes the backup, writes the files and deletes `app_data.cfg` — and then carries on: the other card opens, or SDS Studio closes. |
| **Don't save** | Carries on without saving. The unsaved changes are thrown away and the card keeps what was last saved. This cannot be undone. |
| **Cancel** (or **Esc**, or closing the small window) | Nothing else happens: no card is opened, or SDS Studio stays open, and every change is still there, unsaved. The status line says **Cancelled — your unsaved changes are still here.** |

With **Open SD card…** the question comes after you pick the folder, so closing the folder window without picking anything never asks. When nothing is unsaved, the window does not appear at all.


### When Save Is Blocked

**Save** in this window follows the same rules as **Save to card**, so an error in any changed list stops it (and so does a card that cannot be written to, for example one that was unplugged). A second window titled **Not saved** then explains, for example **Your changes were not saved, so SDS Studio did not close. Nothing was lost — your changes are still there.** (or **…did not open the other card.**), followed by the reason, such as **Not saved — fix the errors listed below first.**

1. Click **OK**. SDS Studio stays open on the **Program** tab, with the problems listed above the status line.
2. Fix each **Error** line. A line starting with a list name in brackets, such as **[Weekend Trip]**, is in that list: click the list to fix it.
3. Click **Save to card**, then open the other card or close SDS Studio again. This time nothing is unsaved, so nobody asks.
4. If you really want to drop the changes instead, close again and choose **Don't save**.

> **What the question covers.** — It covers the favorites lists and `f_list.cfg`, including changes made on the **Map** and **Database** tabs, by imports, and by naming units on **Activity** — those all edit the list that is open on the Program tab. Changes on the **Scanner Settings** tab are separate and are **not** covered: save them on that tab with its own **Save to card** before you close SDS Studio or open another card.


## Spreadsheets: Import CSV… and Export CSV…

A **CSV** (comma-separated values) file is a simple spreadsheet that Excel, Numbers, LibreOffice and Google Sheets can open. **Export CSV…** saves every channel and talkgroup of the open list to one; **Import CSV…** adds rows from one.

| Column | What goes in it |
| --- | --- |
| **Type** | `Conventional` or `Talkgroup`. If empty, a row with a TGID is treated as a talkgroup. |
| **System** | System name. Required. A conventional system is created if missing; a talkgroup's trunked system must already exist. |
| **SystemType** | Written on export (for example `Conventional` or `P25Standard`). |
| **Department** | Department name. Required. Created if missing. |
| **Name** | Channel or talkgroup name. |
| **Frequency** | MHz, for conventional rows. |
| **TGID** | Talkgroup ID, for talkgroup rows. |
| **Modulation** | AUTO/AM/NFM/FM for channels (AUTO if empty); ALL/ANALOG/DIGITAL for talkgroups. |
| **Tone** | Same forms as the **Tone / NAC** field. |
| **ServiceType** | A service type name such as `Fire Dispatch`. Unknown names become **Other**. |
| **Delay**, **Avoid**, **NumberTag**, **Priority** | As in the editor. Avoid and Priority take `On`/`Yes` or `Off`. |

After an import the status line says **Imported 12 row(s).** and lists up to three problem lines. Sites cannot come from a spreadsheet. The repository's `samples/channels_template.csv` is a ready-made starting file.


## Troubleshooting

- **No BCDx36HP data in … Pick the SD card root or its BCDx36HP folder.** — You picked the wrong folder. Click **Open SD card…** again and choose the top of the card or `BCDx36HP`.
- **The card is not in the folder window.** — The scanner is in Serial mode, or the card is not inserted. Reconnect and choose **Mass Storage** on the scanner.
- **… is listed in f_list.cfg but missing.** — The card's index names a list file that is not there. Do not save. Compare with your backup copy and restore if needed.
- **Save to card stays faded.** — Nothing has changed yet, or no card is open.
- **Not saved — fix the errors listed below first.** — Fix each **Error** line and save again. Warnings can stay. A line starting with a list name in brackets, such as **[Weekend Trip]**, is in that list: click the list to fix it.
- **My changes disappeared.** — **Don't save** was chosen in the **Unsaved changes** window when a card was opened or SDS Studio was closed. That cannot be undone: make the changes again and save. (Switching lists never loses changes. If you only just made a mistake inside a list, try **Undo**.)
- **A window asks “Save your changes?” although I did not edit anything.** — Another tab changed the open list: the **Map** tab moved a site, the **Database** tab added systems, an import added channels, or **Activity** named a unit. Click **Save** to keep that change or **Don't save** to drop it.
- **Not saved … so SDS Studio did not close (or did not open the other card).** — An error in a changed list, or a card that could not be written, blocked the save. Click **OK**, fix the **Error** lines on the Program tab, click **Save to card**, and try again — or choose **Don't save** if you want to drop the changes.
- **I changed Scanner Settings and they were not saved when I closed.** — The unsaved-changes question covers favorites lists only. Save Scanner Settings on their own tab before closing.
- **I typed a frequency and it went back to the old value.** — SDS Studio could not read it. Type digits and one dot, such as `460.0250`.
- **Select a system first. / Select a trunked system first. / Select a department (or site) first.** — Click the right kind of line in the middle column before the button.
- **Enter a frequency in MHz, e.g. 154.4150 / Enter a TGID.** — The **Frequency (MHz) or TGID** box is empty or unreadable.
- **A CSV line says trunked system … must already exist.** — Create the trunked system (with a site) first, then import its talkgroups.
- **The scanner shows old programming after a save.** — Make sure you ejected the card before unplugging, then restart the scanner so it rebuilds its index.


# 4. Program Tab Editing Tools

*Select many items at once, change them together with Bulk Edit, cut, copy and paste within and between lists, undo and redo, plan quick keys, sort, number, and avoid.*

> **In a nutshell** — **Ctrl-click** or **Shift-click** to select several items. With two or more channels selected, **Bulk Edit** changes one setting on all of them. **Cut**, **Copy** and **Paste** work within and between lists. **Undo** (**Ctrl+Z**) takes back any edit. The **Quick Keys** tab shows keys 0–99 with clashes in red. **Save to card** saves every list you changed.


## Selecting Several Items at Once

![The editing toolbar (second row of buttons) above the Program tab, with the Fire department selected in the tree, its two channels listed on the right, and the channel editor under them. Select several departments, or a whole system, to list their channels together.](../internal/screenshots/program-editing.png)

*Figure: The editing toolbar (second row of buttons) above the Program tab, with the Fire department selected in the tree, its two channels listed on the right, and the channel editor under them. Select several departments, or a whole system, to list their channels together.*

Hold **Ctrl** (**Command** on a Mac) and click to add items one at a time, or hold **Shift** and click to take a whole run. This works in the **Systems and departments** tree and the **Channels / talkgroups** list; in the channel list **Ctrl+A** selects every row. **Cut**, **Copy**, **Delete**, **Avoid** and **Unavoid** act on whichever of the two you clicked in **last**.

| You select | What you see |
| --- | --- |
| Several departments, or a whole system, in the tree | All of their channels and talkgroups in one list. Each row also shows its department's name in gray. |
| One channel | The channel editor (Chapter 3). |
| Two or more channels | The **Bulk Edit** box replaces the channel editor. |


## The Editing Toolbar

| Control | What it does |
| --- | --- |
| **Undo** / **Redo** | Take back the last edit, or put it back. Hover to see which, for example **Undo: Delete 2 channels (Ctrl+Z)**. |
| **Cut** / **Copy** / **Paste** | Remove or copy the selected items, then put them where you select next. |
| **Sort ▾** | Sorts channels or talkgroups by name, frequency or TGID. |
| **Number tags ▾** | Renumbers channels and talkgroups, and lists duplicate numbers. |
| **Avoid** / **Unavoid** | Turn Avoid on or off for every selected item. The status line counts them, for example **Avoid: 3 changed, 1 already avoided.** |
| **Selected: …** | What the buttons act on, for example **Selected: 3 channels, 2 talkgroups**, or **Nothing selected**. |
| **Clipboard: …** | What **Paste** will put in, for example **Clipboard: 2 channels**. |


## Bulk Edit: Change Many Channels at Once

1. Select two or more channels or talkgroups. The **Bulk Edit** box opens and says what it will change, for example **Changes 3 channels, 2 talkgroups.**
2. Pick a **Setting** (it starts on **Delay**). The gray line underneath lists the allowed values.
3. Type a value in **New value**, or click the box and pick one. Capitals do not matter: `nfm` becomes **NFM**.
4. Click **Apply to selection**. A bold summary and one line per item appear: **Changed**, **Already set**, or **Skipped** (that item has no such setting).

![Bulk Edit after setting Modulation to NFM: one channel changed, two already had NFM, and the two talkgroups were skipped.](../internal/screenshots/bulk-edit.png)

*Figure: Bulk Edit after setting Modulation to NFM: one channel changed, two already had NFM, and the two talkgroups were skipped.*

| Setting | Allowed values | Applies to |
| --- | --- | --- |
| **Service Type** | A name or number from the **Service** list, such as `Law Dispatch` or `2` | Both |
| **Delay** | 30, 10, 5, 4, 3, 2, 1, 0, -5, -10 (seconds) | Both |
| **Avoid** | Off, On | Both |
| **Priority** | Off, On | Both |
| **Volume Offset** | -3 to 3 (`+2` is accepted) | Both |
| **Alert Tone** | Off, 1 to 9 | Both |
| **Alert Volume** | Auto, 1 to 15 | Both |
| **Alert Light Color** | Off, Blue, Red, Magenta, Green, Cyan, Yellow, White | Both |
| **Alert Light Pattern** | On, Slow Blink, Fast Blink | Both |
| **Attenuator** | Off, On | Channels only |
| **Audio Type** | ALL, ANALOG, DIGITAL | Talkgroups only |
| **TDMA Slot** | 1, 2, Any | Talkgroups only |
| **Modulation** | AUTO, AM, NFM, FM | Channels only |

A value that is not allowed changes nothing: a red box explains why, for example **'7' is not allowed for Delay; use one of: 30, 10, 5, …**. Each **Apply to selection** is one step, so **Undo** puts every old value back at once.


## Cut, Copy and Paste

1. Select channels in the channel list, or departments, sites or systems in the tree. A department or system comes with everything inside it.
2. Click **Copy** (**Ctrl+C**) or **Cut** (**Ctrl+X**). The status line says, for example, **Copied 2 channels. Select where it should go (in this or another favorites list) and press Paste (Ctrl+V).**
3. To paste into another list, click it under **Favorites lists**. Unsaved edits in the first list are kept.
4. Select the destination (see the table) and click **Paste** (**Ctrl+V**). The status line says, for example, **Pasted 2 channels into 'Ham'.**

| Pasting | Select first | Where it goes |
| --- | --- | --- |
| Channels | A channel (click in the channel list last), or a conventional department | Right after that channel, or at the end of the department |
| Talkgroups | A talkgroup, or a trunked department | The same way |
| Departments or sites | The system, or anything in it | Into that system (a conventional department needs a conventional system; trunked departments and sites need a trunked system) |
| Systems | A system, or nothing | Right after that system, or at the end of the list |

> **All or nothing, as often as you like.** — If any item does not fit, nothing is pasted and the status line says why. Every paste makes fresh copies, so you can paste again and again. A copy also goes on your computer's clipboard, so a second SDS Studio window can paste it. A talkgroup number that does not suit the new system is listed as a warning.


## Undo and Redo

- Every change to a list is one step: adding, deleting, each editor field, Bulk Edit, cut, paste, sort, renumber, Avoid, quick keys and **Import CSV…**.
- Each list keeps its own history of up to 100 steps, even while you work on another list, and saving does not erase it.
- The status line confirms, for example **Undone: Delete 2 channels.**, and your selection comes back.
- Undo back to what is on the card and that list counts as unchanged again.

> **Edits on other tabs clear the history.** — When the **Map** or **Database** tab, **Activity** unit names, or an import window changes the open list, its Undo history is erased — undoing older steps would also throw that change away. The status line says so, for example **The Map tab changed this list, so Undo/Redo history was cleared …**. An import that brings in nothing (every row skipped) leaves the list, and its Undo history, exactly as they were. Favorites-list quick keys are never covered by Undo.


## The Quick-Key Planner

A **quick key** is a number from 0 to 99 that switches a list, system or department on or off from the scanner's keypad. Two items with the same key in the same space clash: one key then switches both. Click the **Quick Keys** tab beside **Channels**, then choose a **Quick-key space**:

| Quick-key space | Shows |
| --- | --- |
| **Favorites lists (f_list.cfg)** | Every favorites list on the card. |
| **Systems in this favorites list** | The systems of the open list (the starting choice). |
| **Departments and sites in the selected system** | The departments and sites of the system selected in the tree. (Uniden does not say whose keys a site shares; planning sites here is not yet confirmed on a real radio.) |

![The Quick Keys tab for the systems in My Local: keys 1 and 2 are in use (blue). The grid, the Move / Next free key / Turn key off buttons, both lists and the “Items selected in the tree” buttons all fit in the window without scrolling.](../internal/screenshots/quick-key-planner.png)

*Figure: The Quick Keys tab for the systems in My Local: keys 1 and 2 are in use (blue). The grid, the Move / Next free key / Turn key off buttons, both lists and the “Items selected in the tree” buttons all fit in the window without scrolling.*

Blue cells are in use, red cells clash (**2 items!**), an orange border marks the clicked cell, and faded cells are keys the scanner has switched off. The summary reads, for example, **1 of 100 keys used · 0 item(s) with no key · 1 conflict(s) · next free key: 0**. Hover over a cell to see who uses it and, where the card records it, **Scanner status: On.** or **Scanner status: Off.**

| Quick-key space | Where the on/off status (faded cells) comes from |
| --- | --- |
| **Favorites lists (f_list.cfg)** | The card's `profile.cfg` (its **QuickKeys** line). A card with no `profile.cfg` yet shows no faded cells here — turn the scanner on with the card in once so it writes one. |
| **Systems in this favorites list** | The open list's own line in `f_list.cfg`. |
| **Departments and sites in the selected system** | The system's department quick-key status line inside the list file. |

1. Click a red cell. The text under the grid says, for example, **Quick key 1 is used by 2 items — a conflict. Move all but one to another key.**
2. Under **Used by the selected key**, click the item to move. It is now *picked*.
3. Click **Next free key**, or click an empty cell and then **Move 'Sample P25' to key 7** (the words follow your choices).
4. The red disappears. Click **Save to card** to keep it.

| Button | What it does |
| --- | --- |
| **Move '…' to key …** | Gives the picked item the clicked key. If that key is taken, the move still happens and the status line warns of the clash. |
| **Next free key** | Gives the picked item the lowest unused key. |
| **Turn key off** | Sets the picked item's key to Off. |
| **Turn their keys off** | Turns off the keys of every system, department and site selected in the tree. |
| **Give each a free key** | Gives each item selected in the tree a free key, leaving alone any that already have their own. |


## Sort and Number Tags

**Sort ▾** sorts the channels of every selected department (a selected system sorts all its departments): **By name (A to Z)**, **By name (Z to A)**, **By frequency (low to high)**, **By frequency (high to low)**, **By TGID (low to high)**, **By TGID (high to low)**. Frequency works on conventional departments only, TGID on trunked ones only; other departments are skipped and the status line says so.

**Number tags ▾** opens a box. A number tag (0–999) lets you jump to a channel by typing its number on the scanner. Select a system or one of its departments, set **First number** and **Step** (both start at 1), and click **Renumber**: the **whole system** is numbered in order, department by department. **Duplicate number tags** lists numbers used twice, or says **None found in this favorites list.**


## Keyboard Shortcuts

| Keys (Command instead of Ctrl on a Mac) | What it does |
| --- | --- |
| **Ctrl+Z** | Undo |
| **Ctrl+Y** or **Ctrl+Shift+Z** | Redo |
| **Ctrl+X**, **Ctrl+C**, **Ctrl+V** | Cut, Copy, Paste |
| **Delete** | Deletes the selected items. Works only after clicking in the tree or the channel list. |
| **Ctrl+A** | Selects every row of the channel list. |
| Any of these while typing in a box | Edits the text in the box instead, never the list. |


## Saving Every Changed List

**Save to card** saves **every** favorites list you changed since opening the card, plus `f_list.cfg` if favorites-list quick keys changed. Errors in any of them stop the whole save; lines from other lists start with the list's name in brackets, such as **[Weekend Trip]**. The status line then names each file: **Saved f_000001.hpd, f_000002.hpd.** If you click **Open SD card…** again, or close SDS Studio, while any list is unsaved, the **Unsaved changes** window names those lists and asks **Save**, **Don't save** or **Cancel** (Chapter 3). **Save** there is this same save, so errors block it there too.


## Troubleshooting

- **The editing buttons are faded.** — Open a card and click a list; **Cut** and **Copy** also need a selection. **Bulk Edit** needs two or more channels selected.
- **Can't paste here. Channels can only be pasted into a conventional department (C-Group).** (or similar) — Select a destination from the paste table, or click a department first.
- **The clipboard doesn't hold favorites items that can be pasted.** — Your computer's clipboard holds other text. Copy the items again in SDS Studio.
- **Ctrl+Z undid my typing, not my edit.** — The cursor was in a text box. Click the channel list, then press **Ctrl+Z**.
- **Undo is faded after using the Map or Database tab.** — Its history was cleared on purpose (see the warning above).
- **Numbering … would reach …; the highest number tag is 999.** — Use a smaller **First number** or **Step**.
- **Skipped 1: Only trunked departments can be sorted by TGID.** — Sort conventional departments by name or frequency.
- **My edits disappeared.** — **Don't save** was chosen in the **Unsaved changes** window when the card was reopened or SDS Studio closed. Make them again and save.
- **No cell is ever faded in Favorites lists (f_list.cfg).** — The card has no `profile.cfg` yet, so SDS Studio cannot tell which list keys are switched off. Turn the scanner on with the card in once, then reopen the card.
- **Undo still works after an import added nothing.** — Normal: an import that adds nothing does not change the list, so it leaves the history alone.


# 5. The Database Tab (HomePatrol Database)

*Find systems in Uniden's radio database on your card — by county, by distance from a spot, or by name — and copy them into a favorites list.*

> **In a nutshell** — Open your card on the **Program** tab and pick the list you want to add to. On **Database**, choose **State / county**, **Location** or **Name**, then look at the **Results**. Click **Whole system** for everything in a system, or **Pick** for just one department or site. Click **Add to favorites list**. Then go back to **Program** and click **Save to card** — nothing is written to the card until you do.


## What the HomePatrol Database Is

Besides your own favorites lists, the SDS100 and SDS200 carry a large database of radio systems for the whole United States and Canada, kept in a folder called `HPDB` on the card. Uniden calls it the **HomePatrol database** (HPDB) and updates it through Sentinel. When the scanner scans by location, this is what it uses.

The Database tab lets you browse that same database and copy pieces of it into a favorites list, so you can customize them: rename channels, avoid the ones you do not want, set quick keys. SDS Studio only reads the database; it never changes it.


## Before You Start

- Open the card on the **Program** tab (Chapter 3), and click the favorites list you want to add to. The **Add to favorites list** box shows its name next to **Adds to:**.
- The card needs its `BCDx36HP/HPDB` folder. Cards that have been updated with Sentinel at least once have it.
- The first time the tab opens a card, it reads the database index. A moving bar and **Reading the database index (hpdb.cfg)…** show while it works. Big databases take a few seconds.

When it is ready, the top line says **HomePatrol database** followed by the database date and how many states and counties it covers, for example **Database dated October 1, 2026 · 2 states · 3 counties** (that is a small test card; a full card covers far more). Copies you make are as current as that date.


## The Layout of the Tab

![The Database tab: Find systems on the left (State / county search), Results in the middle with Whole system and Pick buttons, and Channels / talkgroups with the Add to favorites list box on the right.](../internal/screenshots/database.png)

*Figure: The Database tab: Find systems on the left (State / county search), Results in the middle with Whole system and Pick buttons, and Channels / talkgroups with the Add to favorites list box on the right.*

| Area | What it holds |
| --- | --- |
| **Find systems** (left) | Three small tabs — **State / county**, **Location**, **Name** — each with its own boxes, and a blue **Search** button at the bottom. |
| **Results** (middle) | A summary line, then every system found, with its departments and sites underneath. Each line has a pick button. At the bottom: **Pick search matches**, **Clear picks**, and a count of what is picked. |
| **Channels / talkgroups** (right) | The channels of whatever line you click in the results, with **Freq / TGID**, **Name** and **Service** columns. |
| **Add to favorites list** (bottom right) | Which list you are adding to, the **Merge same-name systems** toggle, the blue **Add to favorites list** button, and a report of what was added. |


## Search 1: State / County

| Control | What it does |
| --- | --- |
| **State** | Pick a state or province. |
| **County** | Pick a county. The first choice, **Whole state (every system)**, lists every system in the state; click **Search** for that one. |
| **Statewide systems: included / left out** | When it says **included**, systems that cover the whole state (for example the state police) are listed along with the county's own. Click to switch. |

Picking a county, or switching the statewide button, runs the search straight away — you do not need to click **Search**.


## Search 2: Location

![A Location search for a 20-mile radius, after Add to favorites list: the report under the button lists each system added.](../internal/screenshots/database-added.png)

*Figure: A Location search for a 20-mile radius, after Add to favorites list: the report under the button lists each system added.*

| Control | What to type or pick |
| --- | --- |
| **Latitude (decimal degrees, north +)** | Your latitude, for example `42.3148`. |
| **Longitude (decimal degrees, east +)** | Your longitude. West is negative in North America, for example `-88.4481`. |
| **Radius (miles)** | How far to look, for example `25`. SDS Studio finds departments and sites whose coverage reaches within this distance of the point. |
| **Search in** | Which state files to read. **All states (slower)** reads every state, which takes a while the first time on a full database; pick one state to be quicker. |
| **Use the scanner's saved location** | Fills in the location and range saved in the scanner's own settings (`profile.cfg`) on this card. If the card has one, it is filled in for you when the tab opens, and a note says **Filled in from the scanner's saved location (profile.cfg).** |

Click **Search**. Each system in the results shows how far away it is, for example **4.4 mi away**. Departments and sites that matched are marked **search match**.

> **Finding your latitude and longitude.** — Open a web map, right-click your home, and copy the two numbers it shows. Or set your location once on the **Map** tab or the scanner itself and use **Use the scanner's saved location**. Searching by U.S. ZIP code is not available on this tab.


## Search 3: Name

| Control | What to type or pick |
| --- | --- |
| **Name contains** | Part of a system, department or site name, for example `Sheriff`. Upper and lower case do not matter. Press **Enter** or click **Search**. |
| **Search in** | As above: one state, or **All states (slower)**. |


## Reading the Results

The line under **Results** sums up the search, for example **3 systems in Alpha County (with statewide systems).** Each system line shows its name in bold and, underneath, its type and counts, such as **Trunked (P25Standard) · 2 departments · 3 talkgroups · 2 sites**. Click the small arrow beside a system to open or close its list of departments and sites.

Click any line to see its channels on the right. The title above them names what you clicked, for example **Testland Regional P25 / Regional Law — Department · 2 talkgroups**. For a site, the right side lists the site's frequencies.


## Picking What to Copy

| Button | What it picks |
| --- | --- |
| **Whole system** → **Whole system ✓** | The whole system: every department, channel, talkgroup and site. |
| **Pick** → **Picked ✓** | Only that department or site. For a trunked system where you pick departments but no site, all its sites come along, because a trunked system cannot be scanned without one. |
| **Pick search matches** | Exactly what the search found: whole systems for a county or state search, or only the matching departments and sites for a location or name search. |
| **Clear picks** | Un-picks everything. |

The line beside these buttons keeps count, for example **Picked: 1 whole system, 2 departments/sites**.


## Add to Favorites List

1. Check the line **Adds to:** — it names the list open on the Program tab. To add to a different list, go to **Program**, click that list, and come back.
2. Choose **Merge same-name systems: ON** or **OFF**. ON: if the list already has a system with the same name and type, the picked departments and sites are added to it, skipping any it already has. OFF: a new system is always added.
3. Click **Add to favorites list**. A report appears under the button: **Added:**, **Merged into existing:** or **Skipped:** for each system. The status line sums it up, for example **3 systems added, 0 merged, 0 skipped. The list is now unsaved — click "Save to card" in the Program tab to write it.**
4. Your picks are cleared. Go to **Program**, look over the new systems, and click **Save to card**.

> **Not yet confirmed on a real radio.** — Parts of the database format are garbled or missing in Uniden's specification. SDS Studio reads both spellings where the document is unclear, treats a system listed for a state with no county as “statewide”, and searches a system that covers several states only in the state you search. Location matching uses circles; areas drawn as rectangles fall back to their circle. Check copied systems on the scanner.


## Troubleshooting

- **Open your scanner's SD card in the Program tab to browse its database.** — No card is open. Use **Open SD card…** on Program first.
- **This card has no database folder (BCDx36HP/HPDB). Use Sentinel's database update once, or open a card that has it.** — Run Uniden's Sentinel database update on this card once, or open your full backup copy.
- **Open or create a favorites list in the Program tab first.** — Click a list (or make one with **New list**) on Program.
- **Nothing is picked yet.** — Click **Whole system** or **Pick** on at least one line before **Add to favorites list**.
- **Nothing new was added — everything picked is already in the list.** — With merging on, everything you picked was already there.
- **Type a latitude (-90 to 90) and longitude (-180 to 180) in decimal degrees …** — Use numbers with a dot, no degree signs, for example `42.3148` and `-88.4481`.
- **Nothing matched. Try a bigger radius, another state, or part of a name.** — Widen the search.
- **Searching takes a long time.** — The first search in each state reads that state's file. Choose one state in **Search in** instead of **All states (slower)**.
- **The database is still loading.** — Wait for the moving bar to finish.


# 6. Import and Export: CHIRP, ICS 205 and RadioReference

*Bring channels in from a ham radio's CHIRP file, an emergency-management radio plan, or the RadioReference database — and write an ICS 205 plan back out.*

> **In a nutshell** — Open a card and a favorites list on the **Program** tab. Click **Import ▾** and choose **From CHIRP (CSV file)…**, **From an ICS 205 radio plan (CSV file)…** or **From RadioReference…**. Fill in the window, click **Import**, read the **Import report**, and click **Close**. Back on Program, check the new channels and click **Save to card**. To make a printable ICS 205 form, click **Export ▾** → **ICS 205 radio plan (CSV or printable form)…**.


## Where the Menus Are

Both menus are on the **Program** tab's toolbar and are faded until a card is open. Every import adds to the favorites list that is open on the Program tab; each window names it at the top, for example **Into favorites list: My Local**. Nothing is written to the card until you click **Save to card** on Program.

| Menu | Choice | Opens the window |
| --- | --- | --- |
| **Import ▾** | **From CHIRP (CSV file)…** | **Import from CHIRP** |
| **Import ▾** | **From an ICS 205 radio plan (CSV file)…** | **Import ICS 205** |
| **Import ▾** | **From RadioReference…** | **Import from RadioReference** |
| **Export ▾** | **ICS 205 radio plan (CSV or printable form)…** | **Export ICS 205** |

The plain **Import CSV…** and **Export CSV…** buttons are SDS Studio's own spreadsheet format, covered in Chapter 3.


## The Import Report

After every import, an **Import report** box sums up what happened, for example **3 channels/talkgroups added, 2 rows skipped, 0 warnings, 1 note — from chirp_sample.csv.** Below it, every row that needs your attention is listed, skipped rows first.

| Label | What it means |
| --- | --- |
| **Skipped** | That row was not imported, and the message says why — for example a frequency outside the scanner's range, or a frequency that could not be read. |
| **Warning** | The row came in, but check it — something was guessed or adjusted. |
| **Note** | Useful information, such as a CHIRP channel left open because its tone only applies when transmitting. |

The small gray **line 5** beside a message is the row number in the file. If nothing needed attention, the box says **Everything came across cleanly — nothing was skipped and there are no warnings.**


## From CHIRP

**CHIRP** is a free program for programming ham radios. It can save a radio's memory channels as a CSV file, which SDS Studio can read.

![The Import from CHIRP window after an import, with its options and the Import report.](../internal/screenshots/import-chirp.png)

*Figure: The Import from CHIRP window after an import, with its options and the Import report.*

1. In CHIRP, open your radio's file and use **File → Export** to save it as a `.csv` file.
2. In SDS Studio, click **Import ▾** → **From CHIRP (CSV file)…**.
3. Click **Browse…** and choose the file. Fill in or change the fields in the table below.
4. Set the two options, then click **Import**. When the report looks right, click **Close**.

| Field or option | What it means |
| --- | --- |
| **CHIRP file** | The `.csv` file you exported from CHIRP. |
| **System name** | The conventional system the channels go into. Starts as **CHIRP Import**. Created if it does not exist. |
| **Department name** | The department inside that system. Leave it empty to use the file's name. |
| **Service type** | Given to every imported channel. Starts as **Ham**. |
| **Use transmit tone to receive: ON/OFF** | CHIRP's **Tone** mode is a tone your radio sends when *you* transmit; most repeaters do not send it back, so by default those channels come in open (no tone squelch). Turn ON only if you know your repeaters re-send it. **TSQL**, **DTCS** and **Cross** channels always keep their receive tone. |
| **Skipped channels → Avoid: ON/OFF** | ON: channels marked **S** in CHIRP's **Skip** column come in set to Avoid. They are still imported; you can turn Avoid off later. |


## From an ICS 205 Radio Plan

The **ICS 205** is the **Incident Radio Communications Plan**, a standard form from the Incident Command System (ICS) used in emergency management. Its channel table lists each channel's zone or group, name, receive and transmit frequencies and tones.

![The Import ICS 205 window. One row was skipped because it is a trunked talkgroup with no frequency.](../internal/screenshots/import-ics205.png)

*Figure: The Import ICS 205 window. One row was skipped because it is a trunked talkgroup with no frequency.*

1. Save the plan's channel table as a `.csv` file with these columns: **Zone/Grp, Ch #, Function, Channel Name, Assignment, RX Freq, RX Tone/NAC, TX Freq, TX Tone/NAC, Mode, Remarks**.
2. Click **Import ▾** → **From an ICS 205 radio plan (CSV file)…**.
3. Click **Browse…** and choose the file. Set **System name** (for example the incident name, `River Flood`) and **Department if blank** — the department for rows whose **Zone/Grp** is empty (starts as **ICS 205**).
4. Click **Import**, read the report, and click **Close**.

Each Zone/Group becomes its own department. The scanner listens on the **RX** (receive) frequency and tone. Talkgroup rows with no frequency are listed as skipped, because they belong in a trunked system with sites.


## From RadioReference

**RadioReference.com** keeps the largest public database of scanner frequencies. SDS Studio can download a county's systems directly. RadioReference only allows this for accounts with an active **Premium Subscription**, and you also need a free **app key** from RadioReference.

![The Import from RadioReference window: 1. Sign in, 2. Find your county, and 3. Choose what to import.](../internal/screenshots/import-radioreference.png)

*Figure: The Import from RadioReference window: 1. Sign in, 2. Find your county, and 3. Choose what to import.*

1. Click **Import ▾** → **From RadioReference…**.
2. **1. Sign in to RadioReference.** Type your RadioReference **Username** (your user name, not your email address), **Password** and **App key**. No app key yet? Click **Get an app key…** to open radioreference.com/account/api in your browser and request one.
3. Choose **Remember on this computer: ON** to keep the password and app key in a private file on this computer (never in `settings.json`), or **OFF** to use them for this window only.
4. **2. Find your county.** Type a five-digit U.S. ZIP code (for example `60098`) and click **Look up**. While it works, a moving bar shows what it is doing and a **Cancel** button appears.
5. **3. Choose what to import.** The county's name appears, for example **Linn County (ZIP 52401, Cedar Rapids)**. On the left are **Trunked systems**; on the right, **Conventional frequencies** grouped by category. Click **Select** beside each one you want; it changes to **✓ Selected**.
6. Under **Conventional frequencies**, **Put them in system** names the conventional system the chosen categories go into; each category becomes a department.
7. Click **Import**. The window downloads each pick, then shows the report and **Done. Review the new systems on the Program tab, then Save to card.**

| Option | What it means |
| --- | --- |
| **Include encrypted: ON/OFF** | Encrypted talkgroups and frequencies cannot be heard on a scanner, so they are left out unless this is ON — then they come in set to Avoid. |
| **Copy locations: ON/OFF** | ON copies RadioReference's map position and range onto each department and site, so the scanner's location control can switch them on and off as you travel. ON by default. |

A trunked system type the SDS100/SDS200 cannot follow is still listed, with **— the SDS100/SDS200 can't follow this type** after its description, and its **Select** button cannot be clicked.

> **Not yet confirmed on a real radio.** — Some RadioReference details are mapped by best reading: its category tags are copied 1:1 to Uniden's service types, NAC tone text and LTR talkgroup numbers are converted by pattern, and a few system types (for example Hytera XPT, Capacity Max, NXDN Type D, LTR MultiNet/Passport) come in with a warning because it is not known whether the scanner follows them. Check imported systems on the scanner.


## Export: ICS 205 Radio Plan

![The Export ICS 205 window, with the form details filled in.](../internal/screenshots/export-ics205.png)

*Figure: The Export ICS 205 window, with the form details filled in.*

1. Click **Export ▾** → **ICS 205 radio plan (CSV or printable form)…**.
2. In **Which channels**, choose **All conventional systems** or one system. The number of channels is shown beside it. Only conventional channels are exported.
3. For a printable form, fill in the **Form details (printable form only)** fields below.
4. Click **Save CSV…** for a spreadsheet other programs can import, or **Save printable form…** for a web page laid out like the FEMA ICS 205 form. Open that page in your web browser and print it.
5. The status line confirms, for example **Saved the printable ICS 205 page (3 channels) to …**. Click **Close**.

| Field | What to type |
| --- | --- |
| **1. Incident name** | The incident's name, for example `Fox River Flood 2026`. |
| **2. Date / time prepared** and **Time** | Filled in with today's date and the current time; change if needed. |
| **3. Operational period from**, **Time from** | When the plan starts, for example `07:00`. |
| **Operational period to**, **Time to** | When it ends, for example `19:00`. |
| **5. Special instructions** | Any notes for the form (several lines allowed). |
| **6. Prepared by (name)** | Your name and call sign, for example `Jim Smith, KE4CON`. |

The numbers match the box numbers on the paper ICS 205 form, which is why **6** comes before **5** in the window.


## Troubleshooting

- **No favorites list is open. Open your SD card on the Program tab and pick a list (or make a new one) first.** — The **Import** button stays faded until a list is open. Close the window, pick a list on Program, and try again.
- **Choose the CHIRP .csv file first (Browse…). / Choose the ICS 205 .csv file first (Browse…).** — Click **Browse…** and pick the file.
- **Nothing was added — see the report below for why.** — Every row was skipped. Read each **Skipped** line; most often the file is not the expected kind, or the frequencies are outside the scanner's range.
- **RadioReference rejected the username or password — use your username, not your email.** — Also check the app key, and that your Premium Subscription is active.
- **Couldn't reach RadioReference — check your internet connection and try again.** — Check that this computer is online.
- **RadioReference didn't answer in time. Try again in a minute.** — The service is busy; try again.
- **Enter a five-digit U.S. ZIP code, for example 60098.** — Type five digits only.
- **Nothing is selected. Click Select beside each system or category you want.** — Pick at least one item under step 3.
- **A system's Select button cannot be clicked.** — The scanner cannot follow that system type.
- **The printable form shows no channels.** — Only conventional channels are exported. Check **Which channels**.


# 7. The Map Tab

*See every site and department of a favorites list on a street map with its coverage circle, and set its location and range by clicking and dragging.*

> **In a nutshell** — Open a list on the **Program** tab, then click **Map**. Pick a site or department on the left. To move it, click **Set location here**, then click the map where it belongs. To change how far it reaches, type miles in **Range (miles)** and click **Apply**, or drag the edge of its circle. Then go back to **Program** and click **Save to card**.


## Why Locations Matter

The SDS100 and SDS200 can use your position (from a GPS or the location you set) to turn systems on and off automatically: a department or site is scanned only when you are inside its coverage area. Each department and site can carry a **latitude**, a **longitude** and a **range** in miles. The Map tab shows those areas as circles, so you can see at a glance whether they make sense, and fix them without typing coordinates.


## The Layout of the Tab

![The Map tab: the Sites and departments list on the left with the selected item's controls underneath, and the map with range circles, a dashed rectangle, the zoom buttons at top right, the scale bar at bottom left, and the OpenStreetMap credit at bottom right.](../internal/map-preview.png)

*Figure: The Map tab: the Sites and departments list on the left with the selected item's controls underneath, and the map with range circles, a dashed rectangle, the zoom buttons at top right, the scale bar at bottom left, and the OpenStreetMap credit at bottom right.*

| Area | What it holds |
| --- | --- |
| **Sites and departments** (left) | Every site and department in the open list, one per line. |
| **Selected item box** (bottom left) | The selected item's name, **Set location here**, **Range (miles)** with **Apply**, and **Zoom to selected**. |
| **Map** (right) | A street map with each placed item drawn on it. |
| **Zoom buttons** (top right of map) | **+** zoom in, **−** zoom out, **⤢** show everything. |
| **Scale bar** (bottom left of map) | A bar with a distance such as **5 mi**. |
| **Credit line** (bottom right of map) | **© OpenStreetMap contributors**, or a note when map pictures are off. |
| **Status line** (very bottom) | For example **4 sites/departments, 3 with a location. Select one, then use Set location here or drag its circle edge.** |


## The Sites and Departments List

Each line has three rows of text:

| Row | Example | What it means |
| --- | --- | --- |
| Name | **Sample Site 1** | The site or department. |
| Kind and system | **Site · Sample P25** | **Site** or **Department**, then the system it belongs to. |
| Location | **42.3000, -88.4000 · 20.0 mi** | Latitude, longitude and range. It may say **1 rectangle** (an area drawn as boxes instead of a circle) or **No location set**. |

Click a line to select it. The selected item is drawn with a thick orange outline on the map and a bold label. You can also select an item by clicking its marker on the map.


## Moving Around the Map

| To do this | Mouse | Keyboard (click the map first) |
| --- | --- | --- |
| Zoom in | Roll the mouse wheel forward, or click **+** | **+** key |
| Zoom out | Roll the mouse wheel back, or click **−** | **−** key |
| Move the map | Hold the left button and drag | Arrow keys |
| Show every placed item | Click **⤢** | — |
| Center on the selected item | Click **Zoom to selected** | — |

When a list is first shown, the map zooms to fit everything that has a location.


## Colors and Shapes on the Map

| You see | What it is |
| --- | --- |
| A **blue** dot and circle | A site of a trunked system. |
| A **red** dot and circle | A department of a conventional system. |
| A **green** dot and circle | A department of a trunked system. |
| A **dashed** box | An area stored as rectangles instead of a circle. |
| A thick **orange** circle with a small handle and a label such as **20.0 mi** | The selected item's range. Drag the handle (or anywhere on the edge) to resize. |


## Setting a Location by Clicking

1. Select the site or department in the list.
2. Click **Set location here**. The button changes to **Click the map… (Cancel)** and the status line says, for example, **Click the map where Sample Site 1 is located.**
3. Zoom and drag until you can see the right spot, then click it once.
4. The marker moves there, the list line shows the new latitude and longitude, and the status line confirms **Sample Site 1: location set to …**
5. Changed your mind before clicking? Click **Click the map… (Cancel)** to stop.

Only the latitude and longitude are changed; the range and everything else stay as they were.


## Changing the Range


### By typing

1. Select the item.
2. Type the distance in miles in **Range (miles)**, for example `15.5`.
3. Click **Apply**. The circle redraws and the status line says, for example, **Sample Site 1: range 15.5 mi.**


### By dragging

1. Select the item so its circle turns orange.
2. Move the mouse pointer onto the edge of the circle; the pointer changes to a move arrow.
3. Hold the left button and drag in or out. The label shows the range as you drag, in steps of 0.1 mile.
4. Let go. The new range is kept.

Only the selected item's edge can be dragged, so a stray drag can never change the wrong item. Dragging stays between 0.1 and 999.9 miles.


## Saving Your Changes

Map edits change the list in memory. The list becomes unsaved on the **Program** tab. Go there and click **Save to card** to write it, with the usual backup first.

> **Not yet confirmed on a real radio.** — How the scanner itself uses areas stored as rectangles is not fully described in Uniden's specification, so SDS Studio shows them but edits only circles. Dragging and zooming were checked with automated tests of the map math, not yet on every kind of mouse and touchpad.


## Where Locations Come From

You rarely have to place everything by hand. Locations usually arrive with the systems you add:

| How the item got into the list | Its location |
| --- | --- |
| Copied from the **Database** tab | Uniden's own location and range for that department or site. |
| Imported **From RadioReference…** with **Copy locations: ON** | RadioReference's map position and range. |
| Added by hand on the **Program** tab, or from CHIRP, ICS 205 or a spreadsheet | None. The list line says **No location set** until you place it. |
| Already on the card from Sentinel | Whatever Sentinel stored. |

An item with **No location set** is not drawn on the map. How the scanner treats an item with no location depends on the scanner's own settings, so check the scanner's manual if location control matters to you.


## Worked Example: Placing a New Department

Say you added a conventional department called “County Fairgrounds” by hand, and you want the scanner to scan it only when you are within about 5 miles of the fairgrounds.

1. On **Program**, make sure the list holding the department is selected. Click **Map**.
2. In **Sites and departments**, click **County Fairgrounds**. Its location line says **No location set**.
3. Zoom the map to your area: roll the mouse wheel and drag until you can see the fairgrounds.
4. Click **Set location here**, then click on the fairgrounds. A red dot appears there with the department's name.
5. Type `5` in **Range (miles)** and click **Apply**. A red circle with a 5-mile radius appears; the list line shows the new coordinates and **5.0 mi**.
6. Click **Zoom to selected** to check the circle covers the area you expect. Drag its orange edge to fine-tune.
7. Go to **Program** and click **Save to card**.

> **Use the scanner's own location setting too.** — Location control only works if the scanner knows where you are — from a GPS receiver, or from the location you set on the scanner or on the **Scanner Settings** tab under **Location & clock** (Chapter 8).


## Map Pictures and Working Offline

The street map is made of small pictures called **tiles**, downloaded from OpenStreetMap, a free map made by volunteers. SDS Studio keeps a copy of every tile it downloads, follows OpenStreetMap's usage rules, and always shows the **© OpenStreetMap contributors** credit.

- **No internet?** Tiles you have seen before still show. Where there are none, the map shows a plain grid with latitude and longitude lines — everything still works.
- **Turned map downloads off?** The credit corner says **Offline — cached tiles and grid only**. Turn **Download map tiles** back on in **Preferences** (Chapter 14).
- **No tiles at all?** The corner says **No map tiles — grid only**.


## Troubleshooting

- **Open a favorites list to see its sites and departments. / No favorites list.** — Open a card and click a list on the **Program** tab.
- **An item is in the list but not on the map.** — Its location line says **No location set**. Select it and use **Set location here**.
- **Select a site or department first.** — Click an item in the list before **Set location here**.
- **Range must be a number of miles, for example 15.5.** — Type digits and at most one dot.
- **… has no location yet. Use Set location here.** — **Zoom to selected** needs a location first.
- **I cannot drag the circle.** — Select the item first; only the selected (orange) circle's edge can be dragged. Pan the map if the edge is off screen.
- **The map is just a grid.** — No internet, or map downloads are off in **Preferences**. Map changes in Preferences take effect the next time SDS Studio starts.
- **The scanner did not change after I moved a site.** — Save on the **Program** tab, eject the card, and restart the scanner.


# 8. The Scanner Settings Tab

*Change the scanner's own settings stored on the card — scanning, volume and squelch, searches, Close Call, fire tone-out, weather, location, display, battery, service types and Discovery — safely, with a backup first.*

> **In a nutshell** — Open a card on the **Program** tab, then click **Scanner Settings**. Pick a section on the left (**General**, **Close Call**, **Fire tone-out**…), change what you want, and click **Save to card**. SDS Studio backs up the old settings files first. **Revert** throws away unsaved changes. Settings that only one model has appear only for that model. Anything marked with a yellow **ⓘ** note is a best reading of Uniden's document — check it on the scanner after saving.


## What This Tab Edits

Besides favorites lists, the card holds two settings files: `profile.cfg` (the scanner's own settings) and `discvery.cfg` (Discovery sessions). The scanner writes `profile.cfg` the first time it starts with a card. This tab edits both. When you save, the old copies go into `SdsStudio_backups` with the date and time in their names, and `app_data.cfg` is deleted so the scanner rebuilds it. Every change touches only the one setting you changed.


## The Layout, Save to Card and Revert

![The Scanner Settings tab on the General section, with the section list on the left and a yellow note under Search with scan.](../internal/screenshots/scanner-settings.png)

*Figure: The Scanner Settings tab on the General section, with the section list on the left and a yellow note under Search with scan.*

| Control | What it does |
| --- | --- |
| **Save to card** | Writes the changed settings files, after a backup. Faded when nothing changed or when there are errors. |
| **Revert** | Throws away unsaved changes and reloads the settings from the card. |
| **Scanner model:** | **SDS100 (handheld)**, **SDS200 (base/mobile)**, or **Unknown — showing the settings for both models**. Read from the card. |
| **Settings** list (left) | The sections. Hover over one for a one-line description. |
| Section area (right) | The section's title, a short explanation, yellow **ⓘ** notes, then its settings as a form or a table. |
| Problem list and status line (bottom) | Errors and warnings, and messages such as **Unsaved changes.** |

A setting whose value is not allowed gets a red outline and a red line underneath saying why. Settings marked **SDS100 only** or **SDS200 only** under their name apply to one model.


## General

| Setting | What it means and the choices |
| --- | --- |
| **Scan full database** | On: scan the full HomePatrol database for your location. Off: scan only your favorites lists. |
| **Priority scan** | **Off**, **Priority** (keep checking priority channels and jump to them), or **DND** (Do Not Disturb: check only while nothing else is playing). |
| **Priority interval (seconds)** | How often priority channels are checked, 1–10. |
| **Priority max channels** | Most priority channels checked per pass, 1–100. |
| **Weather priority** | **Off** or **Priority** (check NOAA weather channels for an alert tone while scanning). |
| **Volume** | Speaker volume: 0–15 on the SDS100, 0–29 on the SDS200. |
| **Squelch** | 0–15 on the SDS100, 0–19 on the SDS200. Higher needs a stronger signal; 0 is always open. |
| **Key beep** | **Off**, **1–15**, or **Auto** (follows the volume). |
| **Key lock** | On: the keypad is locked. |
| **Search key 1**, **2**, **3** | What each search key starts: **Off**, **Custom0**–**Custom9** (your custom ranges), **ToneOut**, **CloseCall**, **Waterfall**. |
| **Search with scan list** | On: your search ranges are included while scanning. |
| **Search with scan: system avoid** | Whether the search-with-scan entry is skipped. |
| **Global attenuator** | On: weakens every incoming signal. Helps near strong transmitters. |
| **Global filter** | **Normal**, **Invert**, **Auto**, **Wide Normal**, **Wide Invert**, **Wide Auto**, **Off**. |
| **Site NAC operation** | **Ignore**, or **Compare** a P25 site's Network Access Code (NAC) with the database. |
| **Audio off time (ms)** | 0 (infinite), 100, 500, 1000 … 30000 milliseconds. Uniden does not explain it further. |

> **Not yet confirmed on a real radio.** — The names of the two **Search with scan** settings are garbled in Uniden's specification. Check them on the scanner after saving.


## Search & Close Call

Receive settings shared by Search and Close Call:

| Setting | What it means and the choices |
| --- | --- |
| **Repeater find** | On: when the scanner hears a repeater's input, it tries to switch to the repeater's output. |
| **Attenuator** | On: weakens signals while searching. |
| **Delay (seconds)** | 30, 10, 5, 4, 3, 2, 1, 0, -5, -10. Negative listens that long, then moves on. |
| **Modulation** | **Auto**, **AM** (aircraft), **NFM** (narrow FM), **FM**, **WFM** (wide FM), **FMB** (FM broadcast). |
| **Analog AGC**, **Digital AGC** | Automatic gain control (AGC): evens out loud and quiet audio. |
| **Digital waiting time (ms)** | 0–1000 milliseconds to wait for digital data before treating a signal as analog. |
| **Digital threshold mode** | **Auto**, **Manual** (uses the level below) or **Default**. |
| **Digital threshold level** | 5–13, used in Manual mode. |
| **Filter** | **Global** (use General's Global filter) or any of the filter choices. |


## Custom Search Ranges

![Custom search ranges: one row per range, with + Add range and the count underneath.](../internal/screenshots/scanner-settings-custom-search.png)

*Figure: Custom search ranges: one row per range, with + Add range and the count underneath.*

Your own frequency ranges for the scanner's Custom 0–9 search banks, as a table. Up to 10 ranges. **+ Add range** adds a copy of the last range (with **Bank** off) so every hidden setting stays valid; change its name and edges. **Remove** deletes a row when you save. The count shows, for example, **2 of 10 ranges**.

| Column | What it means |
| --- | --- |
| **#** | The range's number in the file. Read-only. |
| **Name** | Up to 64 characters. |
| **Lower MHz**, **Upper MHz** | The edges. Upper must not be below lower. |
| **Modulation** | Auto, AM, NFM, FM, WFM, FMB. |
| **Step** | Channel spacing in hertz (for example 12500 = 12.5 kHz), or **Auto**. |
| **Delay** | As above. |
| **Bank** | On: included when Custom Search runs. |
| **Atten.** | On: attenuator for this range. |
| **Avoid** | On: the range is skipped. |

> **Not yet confirmed on a real radio.** — Uniden's specification does not say whether the scanner numbers ranges from 0 or 1, so which Custom key a range lands on is not certain. If the card has no ranges yet, set one up on the scanner first; SDS Studio copies from an existing range rather than inventing one.


## Close Call

Close Call finds strong signals from transmitters close to you (a radio nearby) and tunes to them.

| Setting | What it means and the choices |
| --- | --- |
| **Close Call mode** | **Off**, **Priority** (check every few seconds while scanning) or **DND** (only when nothing else is playing). |
| **Bands to check** | On/Off for **VHF Low 1**, **VHF Low 2**, **Air**, **VHF High 1**, **VHF High 2**, **UHF**, **800 MHz**. |
| **Alert tone** | **Off** or tone **1–9**. |
| **Alert volume** | **Auto** or **1–15**. |
| **Alert light color** | **Off**, **Blue**, **Red**, **Magenta**, **Green**, **Cyan**, **Yellow**, **White**. |
| **Alert light pattern** | **On** (steady), **Slow Blink**, **Fast Blink**. |
| **Pause time (seconds)** | 3, 5, 10, 15, 30, 45, 60 or **Infinite**. |
| **Avoid** | On: Close Call is skipped during search with scan. |
| **Hold time (seconds)** | 0–255: how long Close Call runs each turn during search with scan. |


## Fire Tone-Out

![Fire tone-out channels. Scroll the table sideways to reach the last columns.](../internal/screenshots/scanner-settings-tone-out.png)

*Figure: Fire tone-out channels. Scroll the table sideways to reach the last columns.*

Tone-out watches a fire or EMS paging channel for a two-tone page (Tone A then Tone B) and alerts you when your station's tones are sent. Up to 32 channels; **+ Add channel** copies the last one with its tones cleared.

| Column | What it means |
| --- | --- |
| **#** | Number in the file. Read-only. |
| **Name** | The station or unit being paged. |
| **Freq MHz** | The paging channel. |
| **Mod.** | **AUTO**, **NFM** or **FM**. |
| **Tone A Hz**, **Tone B Hz** | The two tones, 250.0–3500.0 Hz. 0 means not used. |
| **Delay** | 0–5, 10, 30 seconds or **Infinite** after the page. |
| **Tone**, **Vol.**, **Light**, **Pattern** | The alert sound (Off/1–9), its volume (Auto/1–15), light color and blink pattern. |
| **Atten.**, **AGC** | Attenuator and analog AGC for this channel. |

> **Not yet confirmed on a real radio.** — The 32-channel limit is inferred from Uniden's specification, not stated for this file.


## Weather & SAME

**Weather scan**: **Delay (seconds)**, **Attenuator** and **Analog AGC** for NOAA weather channels. **SAME groups**: up to five groups of counties whose weather alerts you want to hear. SAME (Specific Area Message Encoding) is how weather radio targets alerts by county. Each group has a **Name** and up to eight **County** boxes holding six-digit county codes, for example `017111` for McHenry County, Illinois. Find your code in the NOAA Weather Radio SAME county list. **+ Add group** adds one.


## Location & Clock

| Setting | What it means |
| --- | --- |
| **Latitude**, **Longitude** | Your position in decimal degrees, up to six decimals, for example `42.314800` and `-88.448100` (west is negative). |
| **Range (miles)** | How far around you the scanner includes database systems: 0–50 in 0.5 steps. |
| **Time zone (hours from UTC)** | -14.0 to 14.0 in half-hour steps. US Central -6.0, Eastern -5.0, Mountain -7.0, Pacific -8.0. |
| **Daylight saving** | On: the clock adds an hour. |


## Display & Backlight

| Setting | What it means |
| --- | --- |
| **Motorola talkgroup format** | **DEC** (decimal) or **HEX**. |
| **EDACS talkgroup format** | **AFS** (agency-fleet-subfleet) or **DEC**. |
| **Simple mode** | On: the simpler 3-line display. |
| **Color mode** | **COLOR**, **BLACK** or **WHITE** background. |
| **Brightness**, **Key backlight**, **External power light** | SDS100 only: 10–100 percent; keypad lighting; stay lit on external power. |
| **Flash LED** | On: the alert light flashes while the backlight is off. |
| **Squelch light (seconds)** | Light up when squelch opens: **Off**, 5, 10, 15 or **OpenSquelch**. |
| **Key light (seconds)** | 15, 30, 60, 120 or **Infinite** after a key press. |
| **Dimmer mode**, **Auto polarity**, **Manual level**, **Dimmer low/middle/high (%)**, **Key backlight** | SDS200 only: dimmer follows the vehicle line (**Auto**, with **Auto+**/**Auto-**) or a **Manual** step (**Low**/**Middle**/**High**), each step's brightness, and keypad lighting. |

> **Not yet confirmed on a real radio.** — Uniden's specification for the display and backlight records is garbled, so SDS Studio's reading is a best one. This section carries the highest risk on the tab — check every change on the scanner.


## Battery (SDS100 Only)

**Battery save** (turn the receiver off briefly when nothing is heard), **Low-battery alert interval** (1–60; the unit is not given, probably seconds), **Low-battery alert tone** (640, 780, 920, 1060, 1200 — probably hertz) and **Low-battery alert volume** (Off, 1–15, Auto). The SDS200 ignores these. When the model is unknown, the section is called **Battery (SDS100 only)**.


## Service Types

Which kinds of channels the scanner plays. One **On**/**Off** button per service type, numbered as Uniden numbers them (for example **03 Fire Dispatch**), plus **Custom 1**–**Custom 8**, **Racing Officials** and **Racing Teams**. Off skips every channel with that type, in favorites and in the database.


## Avoid & IFX Lists

**Search / Close Call avoid list (up to 16)**: frequencies (MHz) that Search and Close Call skip — a constant carrier or a “birdie” the scanner makes itself. **IFX frequencies (up to 16)**: frequencies where the scanner shifts its internal frequency (IF exchange) to get rid of interference. Leave a **Slot** blank for none.

> **Not yet confirmed on a real radio.** — The specification does not say how an empty slot is written; SDS Studio writes an empty field.


## Broadcast Screen

Bands of strong broadcast signals that Search and Close Call ignore. **Preset bands**: **Pagers**, **FM broadcast**, **UHF TV**, **VHF TV**, **NOAA weather**. **Custom bands**: ten rows (**#** 0–9) with **Screen** on/off and **Lower MHz**/**Upper MHz** edges (0–1300 MHz).


## Discovery Sessions

Discovery listens to a range or a trunked system and logs what it hears. Stored in `discvery.cfg`; if the card has none yet, SDS Studio creates it when you save a new session.

| Column | What it means |
| --- | --- |
| **Name** | Up to 32 characters. |
| **Lower MHz**, **Upper MHz**, **Mod.**, **Step** | Conventional sessions only: the range to listen to. |
| **Delay** | 0–5 seconds. |
| **Logging** | **All** hits, or only **New** ones. |
| **Compare DB** | On: mark hits the database does not know. |
| **Record (s)** | Seconds of audio to record per hit: 0 (none), 30 … 600. |
| **Time-out** | Stop after 0 (never), 10, 30 or 60 minutes without new hits. |
| **Auto store** | On: store new hits automatically. |
| **System**, **Site**, **Favorites list** | Trunked sessions only. Chosen on the scanner; read-only here. |

**+ Add session** works in both tables. A new conventional session starts with no frequencies; a new trunked session is saved without a system and the scanner asks for one when you start it. Starting values are SDS Studio's own choices, not Uniden's.


## Troubleshooting

- **Open a card in the Program tab first.** — Open the card on **Program**.
- **This card has no profile.cfg …** — Turn the scanner on with the card in once so it writes one, then reopen the card.
- **A section says the card's profile.cfg has no record for it, so there is nothing to edit here.** — Set that feature up on the scanner once; SDS Studio does not invent records.
- **+ Add range (or + Add channel) is faded.** — The limit is reached, or there is no existing row to copy. Set one up on the scanner first.
- **Not saved — fix the errors listed below first.** — Fix every red-outlined field.
- **Save failed: …** — The card may be read-only or unplugged. Check the connection.
- **A setting looks different on the scanner.** — Restore the backup from `SdsStudio_backups` (copy the dated copy, for example `profile_20261018_143005.cfg`, into `BCDx36HP` and rename it `profile.cfg`) and report it.


# 9. The Live Tab: Connecting and Controlling

*Connect to the scanner over USB or (SDS200) the network, read its display, hold, avoid and skip, press its keys, and follow the list of recent hits.*

> **In a nutshell** — On the **Live** tab choose **USB serial** and pick the port, or choose **Network (SDS200)** and type the scanner's address (for example `192.168.1.50`). Click **Connect**. The green **Connected** badge appears and the dark card on the left shows what the scanner is doing. Use **Hold channel**, **Avoid (temporary)**, **Resume scan**, **◀ Previous** and **Next ▶** to control it. Every transmission appears under **Recent hits** and is saved to the **Activity** tab.


## Before You Connect

- **USB:** plug in the scanner's USB cable. When the scanner asks, choose **Serial** (not Mass Storage). If it does not ask, set it in the scanner's menu (**Settings → USB mode → Serial**).
- **Network (SDS200 only):** connect the SDS200's Ethernet port to your home network and find its address in the scanner's network settings menu (see your scanner's manual).
- **Close other scanner programs** such as Sentinel or ProScan. Only one program can use the serial port at a time.
- The Installation Guide, Chapter 6, covers cables, drivers and finding the port name in detail.


### Which Connection Should I Use?

|  | USB serial | Network (SDS200) |
| --- | --- | --- |
| Works with | SDS100 and SDS200 | SDS200 only |
| Distance | As long as the USB cable | Anywhere on your home network |
| Audio through the computer | No | Yes (Chapter 10) |
| Opening the card | Not while the cable is in Serial mode — switch to Mass Storage | Not over the network — use Mass Storage or a card reader |
| Good for | A handheld on your desk | A base scanner in another room |


## Connecting Over USB

1. Click the **Live** tab.
2. Click **USB serial** at the top left.
3. Pick the port in the list beside it. Usually SDS Studio picks the right one for you: on Linux and the Raspberry Pi it looks like `/dev/ttyACM0`, on a Mac like `/dev/cu.usbmodem…`, on Windows like `COM3`.
4. If the list says **No ports found** or the scanner was plugged in after SDS Studio started, click **↻** to refresh the list.
5. Click **Connect**. The badge says **Connecting…**, then **Connected**, and the status line says, for example, **Connected to the SDS100 (Serial /dev/ttyACM0).**

SDS Studio remembers your choice and the port for next time.


## Connecting an SDS200 Over the Network

1. Click **Network (SDS200)**.
2. Type the scanner's address in the box beside it, for example `192.168.1.50` — use the address your scanner shows, not this example.
3. Click **Connect**. The status line says **Connecting to the SDS200 at 192.168.1.50…** and then **Connected to the SDS200 (UDP …).**

Network control uses the SDS200's UDP port 50536. UDP (User Datagram Protocol) is a simple way of sending short messages over a network.

> **Keep it on your home network.** — The SDS200's control port has no password. Never forward it to the internet from your router. To control a scanner from away from home, use a VPN (virtual private network) or the station server's web remote on your home network (Chapter 16).


## The Connection Badge

| Badge says | What it means |
| --- | --- |
| **Not connected** | Nothing is connected. Click **Connect**. |
| **Connecting…** | SDS Studio is opening the connection and waiting for the scanner to answer. |
| **Connected** (green) | The scanner is answering. Everything works. |
| **No connection — trying again…** | The scanner stopped answering (cable pulled, scanner turned off, network hiccup). SDS Studio keeps trying by itself; the status line says **Lost contact with the scanner — trying again…** |

If something goes wrong while connecting, a red line under the connection bar explains it in plain words — see **Troubleshooting** below.


## The Status Card

![The Live tab, connected to an SDS200: the connection bar, the dark status card with Control and Scanner keys under it, Recent hits on the right, and the panel tabs (here Rig link) underneath.](../internal/screenshots/live-riglink.png)

*Figure: The Live tab, connected to an SDS200: the connection bar, the dark status card with Control and Scanner keys under it, Recent hits on the right, and the panel tabs (here Rig link) underneath.*

The dark card on the left mirrors the scanner, updated several times a second.

| Line | Example | What it means |
| --- | --- | --- |
| Model and firmware | **SDS200 Version 1.23.04** | Which scanner and its software version. |
| **● RX** | green, top right | Shown while a transmission is being received. |
| Mode | **Scan Mode** | What the scanner is doing (scanning, holding, searching…). |
| Favorites list | **My Local** | The list being scanned. |
| System | **Sample County** | The system (large white text). |
| Department | **Fire & EMS** | The department. |
| Site | **Site: North Site** | Trunked systems only. |
| Channel | **Sheriff Dispatch** | The channel or talkgroup (large gold text). |
| Frequency | **155.6100MHz** or **TGID 1201 851.2125MHz** | Frequency, with the talkgroup ID first for trunked systems. |
| Service type and unit | **Law Dispatch Unit ID 4103** | The category, and the radio ID of whoever is talking when the system sends one. |
| Signal bar, **Vol 12 Sql 3** |  | Signal strength (0–4 bars) and the scanner's volume and squelch. |
| Hold flags | **System HOLD**, **Dept HOLD**, **Channel HOLD** | Orange text showing what is held, and any temporary avoid. |
| Small gray lines | **F0:1**, **Scanning...** | Extra lines from the scanner's own display. |


## Control

First choose what the buttons act on with **Act on:** — **Channel**, **Department** or **System**. Then:

| Button | What it does |
| --- | --- |
| **Hold channel** / **Hold department** / **Hold system** | Stay on the current channel, department or system. When it is already held, the button reads **Release channel** (or department/system); clicking it releases the hold and the scanner goes back to scanning. |
| **Avoid (temporary)** | Skip it until the scanner is turned off. For a department or system, a yellow strip asks, for example, **Avoid the whole department "Fire & EMS" until the scanner is turned off?** — click **Yes, avoid it** or **Cancel**. |
| **Resume scan** | Release every hold and go back to scanning. |
| **◀ Previous**, **Next ▶** | Step to the previous or next channel, department or system. |

The status line reports the result of each command, or **Didn't work:** and the reason. These buttons are faded until you connect.


## Scanner Keys

These buttons press the scanner's own keys, exactly as if you pressed them on the radio: **Menu**, **Func**, **Avoid key** (the scanner's own Avoid key), **Replay**, **◀ Knob** (turn the scroll knob one click left), **Knob push**, **Knob ▶** (one click right).

> **Not yet confirmed on a real radio.** — Uniden's command document does not describe how key presses are encoded; SDS Studio uses the values other SDS control programs use. How often the scanner sends status updates, and large status replies over the network, are also still being checked on real radios.


## Recent Hits

Every transmission the scanner hears while connected is a **hit**. The newest is at the top; the list keeps the last 500.

| Column | What it shows |
| --- | --- |
| **Time** | When it started, for example **10:15:02**. |
| **Channel / department** | Channel name in bold, department under it, and the transcript in italics if speech-to-text is on (Chapter 10). |
| **Frequency / TGID** | Frequency or **TGID** number, with **Unit** and the radio ID under it when known. |
| **Length** | How long it lasted, for example **2s**. |
| **▶ Play** | Appears when a recording of that hit was saved (Chapter 10). Opens it in your computer's audio player. |
| **Tune rig** | Appears while the rig link is on (Chapter 11). |

**Clear list** empties this list only; every hit is still kept on the **Activity** tab.

A hit appears here when the transmission ends, so its length is known, and it is saved to the activity database at the same moment. Alerts, Home Assistant messages and recordings are extras: if one of them fails, the hit is still saved and scanning carries on. Hits are only logged while connected — when SDS Studio is closed, nothing is recorded. For round-the-clock logging, use the station server (Chapter 16) or `sds monitor` (Chapter 15).

To open SDS Studio straight onto this tab connected to an SDS200, start it with `--live` and the scanner's address (Chapter 2).


## The Panel Tabs Underneath

| Panel | What it is for | Chapter |
| --- | --- | --- |
| **Audio** | Hear an SDS200 over the network, and record each transmission. | 10 |
| **Rig link** | Tune a ham radio to what the scanner hears. | 11 |
| **Waterfall** | A moving picture of signals across a band. | 11 |
| **Site analysis** | Look inside a trunked radio site. | 11 |


## Disconnecting

Click **Disconnect**. Audio, the waterfall and the rig link stop with it, and the status line says **Disconnected.** Closing SDS Studio also disconnects.

Saving some settings on the **Alerts** or **Preferences** tabs restarts the live connection. The status line then says **Settings changed — the live session was restarted. Press Connect to reconnect.** Click **Connect** again.


## Troubleshooting

- **Pick a serial port (set the scanner's USB mode to Serial), or choose Network for an SDS200.** — Choose a port, or switch to Network.
- **Type the SDS200's IP address (for example 192.168.1.50) first.** — Fill in the box beside **Network (SDS200)**.
- **The serial port is in use by another program, or you don't have permission to open it.** — Close Sentinel, ProScan or other scanner software. On Linux, make sure you logged out and back in after installing (Installation Guide, Chapter 4).
- **The scanner did not answer. Check that it is turned on, the cable or IP address is right, and (USB) its USB mode is set to Serial.** — Check each of those, then click **Connect** again.
- **That serial port isn't there any more.** — Plug the scanner in, click **↻**, and pick the port again.
- **No ports found.** — The scanner is in Mass Storage mode, or the cable is unplugged or charge-only. Switch the scanner to Serial and click **↻**.
- **Connect is faded.** — You are already connected. Click **Disconnect** first.
- **The controls do nothing.** — Read the status line after each click; **Didn't work:** explains why. The scanner may be in a menu.
- **Lost contact with the scanner — trying again…** — It reconnects by itself when the scanner answers again.


# 10. Live Audio, Recordings and Transcription (SDS200)

*Hear an SDS200 through your computer's speakers over the network, save each transmission as a sound file, and turn recordings into text on your own computer.*

> **In a nutshell** — Connect the SDS200 on the **Live** tab over the network. Click the **Audio** panel under **Recent hits**, check **SDS200 address**, and click **Listen: OFF** so it reads **Listen: ON**. Use the **Volume** slider and **Mute** as you like. To save each transmission as a sound file, click **Record each transmission: OFF** to turn it ON. A **▶ Play** button then appears on each recorded hit. To turn recordings into text, switch **Transcription** ON on the **Preferences** tab and choose a Whisper model file.


## What Network Audio Is

The SDS200 can send what it is receiving over your home network, as a live audio stream. SDS Studio plays that stream on your computer, so you can listen from another room. The scanner uses a standard way of streaming called **RTSP** (Real Time Streaming Protocol) on network port 554, carrying telephone-quality sound.

The **SDS100 has no network port**, so this panel is for the SDS200 only. If you are connected to an SDS100, the panel says **The connected scanner is an SDS100 — it can't send audio over the network.** and the listen button is faded.


## Before You Start

- The SDS200 must be on your network, and you should know its address (shown in the scanner's network settings menu — see your scanner's manual).
- **Mac:** install the free **SoX** program first. **Linux and Raspberry Pi:** the `aplay` program must be installed. **Windows:** nothing extra. The Installation Guide covers each.
- **Only one program can listen at a time.** Close ProScan, Sentinel's audio, a web player, or another copy of SDS Studio first.
- For recording, also click **Connect** at the top of the Live tab, so SDS Studio knows when each transmission starts and ends.


## The Audio Panel

![The Audio panel on the Live tab, before listening: SDS200 address, Listen and Mute, the Volume slider, Record each transmission, and the recordings folder.](../internal/screenshots/live-audio.png)

*Figure: The Audio panel on the Live tab, before listening: SDS200 address, Listen and Mute, the Volume slider, Record each transmission, and the recordings folder.*

| Control | What it does |
| --- | --- |
| **SDS200 address** | The scanner's network address, for example `192.168.1.50`. Filled in from the connection bar when you connect over the network. |
| **Listen: OFF** / **Listen: ON** | Starts or stops the audio stream. |
| **Mute: OFF** / **Mute: ON** | Silences your speakers. Recording, if on, keeps going. |
| **Volume** | Your computer's playback volume, 0–200% (100% = as sent). The scanner's own volume knob is separate. |
| **Record each transmission: OFF / ON** | While listening, saves each transmission as its own sound file. |
| **Recordings folder:** | Where the files go. Change it on the **Preferences** tab. |
| Status (bold, at the bottom) | **Not listening.**, **Connecting to the scanner's audio…**, **Listening**, or **Audio lost — trying again…**, with any error after it. |

SDS Studio remembers the address, volume, mute and recording choice for next time.


## Listening

1. On the **Live** tab, connect to the SDS200 over **Network (SDS200)** (Chapter 9). Listening also works without connecting first, as long as **SDS200 address** is filled in.
2. Click the **Audio** panel tab under **Recent hits**.
3. Click **Listen: OFF**. It changes to **Listen: ON** and the status goes from **Connecting to the scanner's audio…** to **Listening**.
4. You hear the scanner. While nothing is being received, the scanner sends silence — that is normal.
5. To stop, click **Listen: ON** again.

If the stream drops, SDS Studio waits and tries again by itself, starting with a short pause and waiting longer (up to a minute) each time. The status shows **Audio lost — trying again…** meanwhile.


## Recording Each Transmission

1. Connect on the Live tab (**Connect**) and start listening.
2. Click **Record each transmission: OFF** so it reads **ON**. If you were already listening, the stream restarts briefly to begin recording.
3. Each transmission is saved when it ends. A **▶ Play** button appears on its row in **Recent hits**, and a **♪** appears beside it on the **Activity** tab.

If you turn recording on while only listening (not connected), the status line says **Recording needs a scanner connection (Connect first) — listening only.**


### How SDS Studio Knows Where a Transmission Starts and Ends

The audio stream itself is just sound — it does not say which channel is playing. SDS Studio learns that from the scanner's status, which it reads over the **Connect** connection several times a second. When the status says a transmission has started, SDS Studio starts a new file; when it ends, the file is closed and named after the channel. That is why recording needs both **Listening** and **Connect**, and why a recording carries the same channel, time and length as its hit on the Activity tab.


## Worked Example: Listening From Another Room

The SDS200 is in your radio room at `192.168.1.60` (use your scanner's real address); you want to hear it, and keep a copy of every fire call, from your laptop in the kitchen.

1. Make sure the laptop is on the same home network as the SDS200.
2. Start SDS Studio and click **Live**. Choose **Network (SDS200)**, type `192.168.1.60`, and click **Connect**. Wait for **Connected**.
3. Click the **Audio** panel. **SDS200 address** already shows `192.168.1.60`.
4. Click **Listen: OFF**. After a moment the status reads **Listening** and you hear the scanner.
5. Set the **Volume** slider to a comfortable level, for example 120%.
6. Click **Record each transmission: OFF** so it reads **ON**. From now on, each transmission gets a **▶ Play** button in **Recent hits**.
7. Later, on the **Activity** tab, type `Fire` in the search box to see only the fire calls, click one, and press **▶ Play**.
8. When you are done, click **Listen: ON** to stop, then **Disconnect**.

> **One listener at a time.** — If someone else in the house is already listening to the SDS200 with another program, SDS Studio will keep trying and show **Audio lost — trying again…** until that program stops. Close the other program rather than waiting.


## Where Recordings Go

Recordings are ordinary sound files (`.wav`), one folder per day, named by date, time and channel:

```
Recordings
└── 2026-10-18
    ├── 20261018-142233_Fire_Dispatch.wav
    └── 20261018-142233_Fire_Dispatch.txt   ← transcript, if transcription is on
```

| Computer | Standard recordings folder |
| --- | --- |
| Windows | `%LOCALAPPDATA%\SdsStudio\Recordings` (for user Jim: `C:\Users\Jim\AppData\Local\SdsStudio\Recordings`) |
| Mac | `~/Library/Application Support/SdsStudio/Recordings` |
| Linux and Raspberry Pi | `~/.local/share/SdsStudio/Recordings` |

On the **Preferences** tab (Chapter 14) you can choose another folder, a **Maximum size** (2048 MB to start; the oldest recordings are deleted past it; 0 = no limit) and **Keep for** (30 days to start; 0 = keep forever). These apply the next time listening starts.


## Playing Recordings Back

- **On the Live tab:** click **▶ Play** on a hit in **Recent hits**. The file opens in your computer's usual audio player.
- **On the Activity tab:** click a hit, then **▶ Play** in the details on the right; **■ Stop** stops it. This plays inside SDS Studio (Chapter 12).
- **Any time:** open the recordings folder (Preferences → **Open folder**) and double-click a file.


## Transcription: Speech to Text

SDS Studio can turn each recording into text using **Whisper**, a speech-recognition engine that runs entirely on your own computer — nothing is sent over the internet. You download a Whisper model file yourself; SDS Studio never downloads one.

1. Download a Whisper model file in the “ggml” format, for example `ggml-base.en.bin` (English). Bigger models are more accurate but slower.
2. On the **Preferences** tab, under **Recordings and transcription (SDS200 network audio)**, click **Transcription: OFF** so it reads **ON**.
3. Next to **Model file**, click **Browse…** and choose the `.bin` file.
4. In **Language**, type a two-letter code: `en` for English, `es` for Spanish.
5. Click **Save** at the bottom of Preferences. Then stop and start listening on the Live tab.

Transcripts appear in italics under the channel name in **Recent hits**, in the **Transcript** column and details panel on the **Activity** tab, and as a `.txt` file beside each recording. They are searchable on the Activity tab.


## Not Yet Checked on a Real Radio

> **Not yet confirmed on a real radio.** — Network audio follows Uniden's own published RTSP trace for the SDS200, but so far it has only been tested against a simulated scanner. Several behaviors come from other SDS200 owners' reports rather than Uniden: the scanner streams to only one listener at a time; after a listener disconnects abruptly it can take about a minute to accept a new one; the stream may stop after many quick reconnects; and it sends silence while squelched. Playback on Windows and Mac has not been run yet, and transcription has not yet been run with a real Whisper model. On Linux, if the `aplay` player crashes mid-stream it is not restarted automatically — stop and start listening.


## Troubleshooting

- **Type the SDS200's IP address first.** — Fill in **SDS200 address**.
- **The listen button is faded and the panel says the scanner is an SDS100.** — The SDS100 cannot send network audio.
- **Connecting to the scanner's audio… never changes to Listening.** — Another program is probably listening. Close it, wait about a minute, and try again. Check the address.
- **Listening, but silence.** — Normal while nothing is received. Check **Mute** and the **Volume** slider, and your computer's own volume.
- **Speaker problem: … in the status.** — The computer could not play sound. Mac: install SoX. Linux: install `alsa-utils`. Check your sound output device.
- **No ▶ Play buttons appear.** — Recording needs both **Listen: ON** and **Connect**. Check **Record each transmission: ON**.
- **The recording is gone (deleted by the size/age limit?).** — Old files were removed by **Maximum size** or **Keep for** on Preferences. Raise them.
- **Transcription is on but no Whisper model file is chosen.** — Choose the model file on Preferences, or turn transcription off.
- **No transcripts appear.** — Save Preferences, then stop and start listening. Transcripts arrive a few seconds after each recording.


# 11. Waterfall, Site Analysis and Rig Link

*See signals across a band, look inside a trunked radio site, and tune a ham radio to whatever the scanner hears.*

> **In a nutshell** — All three are panels under **Recent hits** on the **Live** tab, and all need **Connect** first (rig link needs Hamlib's `rigctld` too). **Waterfall:** click **Enter waterfall mode**, then **Start waterfall**. **Site analysis:** while the scanner scans a trunked site, click **Use current site**, choose a **Mode**, and click **Start**; press **Resume scan** to stop. **Rig link:** start `rigctld` for your ham radio, fill in **rigctld computer** and **Port**, click **Rig link: OFF** to turn it ON, then click **Tune rig** on any hit.


## The Waterfall Panel

A **waterfall** is a moving picture of radio activity: frequency runs left to right, time runs top to bottom, and color shows strength. The SDS100 and SDS200 can draw one on their own screen; SDS Studio can show it larger on your computer.

![The Waterfall panel running: the buttons along the top, the line count, and the band edges under the picture.](../internal/screenshots/live-waterfall.png)

*Figure: The Waterfall panel running: the buttons along the top, the line count, and the band edges under the picture.*

| Control | What it does |
| --- | --- |
| **Enter waterfall mode** | Switches the scanner to its waterfall (spectrum) screen, then reads the band edges. |
| **Start waterfall** / **Stop waterfall** | Asks the scanner to stream its waterfall lines to this computer, or stops the stream. |
| **Read band edges** | Reads the lower, center and upper frequencies from the scanner for the labels under the picture. |
| **Clear** | Wipes the picture and resets the count. |
| **527 lines** (for example) | How many lines have arrived. |
| Status line | For example **Waterfall running.**, **Waterfall mode.**, or a problem. |

1. Connect on the Live tab.
2. Click the **Waterfall** panel tab, then **Enter waterfall mode**. The status says **The scanner is on its waterfall screen.**
3. Click **Start waterfall**. New lines appear at the top and scroll down.
4. Click **Stop waterfall** when done. Disconnecting stops it too.


### Reading the Waterfall

- **Dark blue** is quiet. **Light blue, yellow and red** are stronger signals.
- A **steady vertical stripe** is a transmitter that stays on one frequency, such as a busy channel.
- A **broken stripe** is a channel that keys up and down.
- A **slanted line** is a signal changing frequency.
- The labels under the picture are the lower edge, the center, and the upper edge, for example **153.9750 MHz**, **154.4150 MHz**, **154.8550 MHz**. Change the band on the scanner itself; the picture shows the last 300 lines.


## The Site Analysis Panel

Site analysis looks inside one **trunked** site: which channels are busy, which talkgroups are talking, and what the control channel is saying. It uses the scanner's own analysis features.

![Site analysis running in Current Activity mode on site index 1.](../internal/screenshots/live-analysis.png)

*Figure: Site analysis running in Current Activity mode on site index 1.*

| Control | What it does |
| --- | --- |
| **Mode** | Which analysis to run (see the next table). |
| **Site index** | The scanner's internal number for the trunked site. |
| **Use current site** | Fills in the site the scanner is showing right now, and says, for example, **Site "North Site" (index 1).** |
| **Start** | Starts the analysis. |
| **Pause** / **Resume** | Pauses or resumes it. Not available for **LCN Finder**. |
| **Clear** | Clears the results. |

1. Connect, and let the scanner scan until it stops on the trunked site you want (it must be in **Scan** mode, and the site must be in a favorites list).
2. Click **Use current site** (or type the **Site index**).
3. Choose a **Mode** and click **Start**. The status says, for example, **Current Activity running. Press Resume scan (left) to stop.**


### The Five Analysis Modes

| Mode | What it shows |
| --- | --- |
| **Current Activity** | Every voice channel in use right now: **LCN**, **Frequency**, **TGID**, **Unit ID**, **Mode** and **Type / status**. The control channel is shown in bold. |
| **LCN Monitor** | Each logical channel number (LCN) of the site and whether it carries a signal (**Signal**) or not (**Quiet**). |
| **LCN Finder** | Works out which frequency is which LCN. Accuracy digits: 0 unknown, 1–4 confidence level, 5 found, 6 disabled. |
| **Activity Log** | Every control-channel message the scanner decodes, one line each, newest at the top (last 500). A quiet site sends nothing. |
| **System Status** | The site's own status report, as name: value lines. |

An **LCN** (logical channel number) is the number a trunked system uses for each of its frequencies. A **TGID** is a talkgroup ID.


### Which Mode to Use

| You want to know… | Use |
| --- | --- |
| Who is talking on the site right now, and on which frequency | **Current Activity** |
| Whether every frequency of the site is working, or which are busy | **LCN Monitor** |
| Which LCN number belongs to which frequency (EDACS and LTR systems list their frequencies by LCN) | **LCN Finder** |
| Everything the control channel says, for detailed study | **Activity Log** |
| The site's own identity and status | **System Status** |


### Stopping an Analysis

Click **Resume scan** in the **Control** area on the left. The scanner leaves analysis and goes back to scanning.


## The Rig Link Panel

The rig link tunes a **ham radio** (a “rig”) to the frequency the scanner hears, using **Hamlib**, a free program that controls hundreds of radio models. Hamlib's `rigctld` program runs in the background and listens for tuning commands on a network port.

| Control | What it does |
| --- | --- |
| **rigctld computer** | The computer running `rigctld`. `127.0.0.1` means this computer. |
| **Port** | `rigctld`'s port: 4532 unless you changed it with `-t`. |
| **Rig link: OFF / ON** | Turns the link to `rigctld` on or off. |
| **Follow scanner: OFF / ON** | ON: retune the rig every time the scanner hears a transmission on a new frequency (at most once a second). |
| **Tune rig to scanner now** | Tunes the rig to the scanner's current frequency once. |
| **Last result** | For example **Rig link on — rigctld at 127.0.0.1:4532. Nothing tuned yet.** or **14:22:33 Tuned to 146.9400 MHz**. |


### Setting Up rigctld

1. Install Hamlib for your computer.
2. Find your rig's model number with `rigctl -l`, and the rig's serial port.
3. Start `rigctld` with them, for example `rigctld -m 3073 -r /dev/ttyUSB0` (use your own model number and port).
4. Leave it running.


### Tuning the Rig

1. On the **Rig link** panel, check **rigctld computer** and **Port**.
2. Click **Rig link: OFF** so it reads **Rig link: ON**. **Last result** confirms the connection.
3. Each row in **Recent hits** now has a **Tune rig** button. Click it to tune the rig to that hit.
4. Or click **Tune rig to scanner now**, or turn **Follow scanner** ON to follow every new frequency automatically.

SDS Studio remembers the computer, port and follow setting. **Rig link** itself starts OFF each time; turn it on when you need it.


### Worked Example: Answering a Repeater You Hear

Your scanner is scanning local ham repeaters, and you want your ham radio ready on whichever one is active so you can answer.

1. Connect your ham radio to the computer and start `rigctld` for it (see **Setting Up rigctld**).
2. On the **Live** tab, connect to the scanner.
3. On the **Rig link** panel, leave **rigctld computer** as `127.0.0.1` and **Port** as `4532`, and click **Rig link: OFF** so it reads **ON**.
4. When a repeater you want comes up in **Recent hits**, click **Tune rig** on its row. **Last result** shows, for example, **14:22:33 Tuned to 146.9400 MHz**.
5. Or click **Follow scanner: OFF** so it reads **ON**, and the rig moves with the scanner by itself.
6. Set the transmit offset and tone on the rig itself; the rig link only sets the frequency and mode.

> **You are the control operator.** — The rig link only tunes your radio; it never transmits. Before you transmit, check the frequency, offset and tone yourself, and make sure you are licensed for that band.


## Not Yet Checked on a Real Radio

> **Not yet confirmed on a real radio.** — Several details of the waterfall and analysis commands are missing or garbled in Uniden's document: the units of the band edges, the range of the waterfall values, whether the scanner confirms start and stop, the frequency units of analysis, and what the LCN Finder accuracy digits refer to. Hamlib has no narrow-FM mode, so an NFM channel tunes the rig to FM with the rig's normal filter.


## Troubleshooting

- **Connect to the scanner first.** — Click **Connect** at the top of the Live tab.
- **The scanner is NOT in waterfall mode — press "Enter waterfall mode".** — Click it, then start again.
- **Started, but no waterfall data yet — is the scanner on its waterfall screen?** — Click **Enter waterfall mode**, then **Start waterfall** again.
- **The scanner is in a menu or direct entry — finish that on the scanner first.** — Exit the menu on the radio.
- **The scanner isn't showing a trunked site right now …** — Let it scan until it stops on a trunked site, or type the site index.
- **The scanner refused (…). It must be in Scan mode with that site in a favorites list.** — Press **Resume scan**, wait for the site, and try again.
- **Started, but nothing has arrived yet. Is the scanner in Scan mode and is site … right?** — Check the site index.
- **The scanner can't pause this mode.** — LCN Finder cannot pause.
- **Turn the rig link on first.** — Click **Rig link: OFF**.
- **The port must be a number from 1 to 65535 (rigctld's default is 4532).** — Fix **Port**.
- **Couldn't tune: …** — Check that `rigctld` is running and the computer and port are right.


# 12. The Activity Tab: History, Reports and Unit IDs

*Look back at everything the scanner heard, find a transmission, play it, see the busiest channels and times, and give names to the radios you hear.*

> **In a nutshell** — Every transmission heard while connected on the **Live** tab (or by the station server or the `sds monitor` command) is saved in the **activity database**. On **Activity**, choose a date range under **Show**, a **System**, or type in the search box. **Hits** lists each transmission; click one for details, its recording and transcript. **Reports** draws the busiest channels, hours and days. **Unit names** lets you name the radios you hear and copy those names into a favorites list.


## Where the History Comes From

Each time the scanner receives a transmission while SDS Studio is connected, SDS Studio records a **hit**: when it started, how long it lasted, the system, department, channel, frequency or talkgroup, unit ID (when known), service type and favorites list. Hits go into a small database file called `activity.db` on your computer. This file is SDS Studio's permanent record — alerts, Home Assistant and the web remote are extras that can fail without losing a hit.

The bottom line of the tab shows where the file is and how big it is, for example **Activity database: C:\Users\Jim\AppData\Roaming\SdsStudio\activity.db (88.0 KB)**. You can move it on the **Preferences** tab.


## The Filters at the Top

The controls along the top apply to all three inner tabs.

| Control | What it does |
| --- | --- |
| **Show** | **Today**, **Last 7 days**, **Last 30 days**, or **Custom range**. |
| **From** / **To** | Appear with **Custom range**: pick the first and last day. The **To** day is included. |
| **System** | **All systems**, or one system you have heard. |
| Search box | Shows **Search channel, talkgroup, frequency, transcript…** when empty. Finds hits whose system, department, channel, frequency, talkgroup ID, service type, favorites list, transcript, unit ID or unit name contains what you type. |
| **Refresh** | Reads the database again. It also refreshes by itself a couple of seconds after each new hit. |


## Hits

![The Hits list for the last 7 days, with one hit selected and its details, recording and transcript on the right.](../internal/screenshots/activity-hits.png)

*Figure: The Hits list for the last 7 days, with one hit selected and its details, recording and transcript on the right.*

| Column | What it shows |
| --- | --- |
| **Time** | Day and time it started, for example **Sun Oct 18 10:57:15**. |
| **System**, **Department**, **Channel** | Where it was heard. Hover over a cut-off name to see all of it. |
| **Freq / TGID** | The frequency, or **TGID** and the talkgroup number. |
| **Unit** | The radio ID of the talker, when the scanner reported one. |
| **Length** | How long it lasted, for example **14 s** or **2 min 05 s**. |
| **♪** | A recording of this hit is saved. |
| **Transcript** | The start of the transcript, in italics, when transcription is on. |

The newest hits are first, 100 per page. **◀ Newer** and **Older ▶** move between pages; the line beside them says, for example, **Page 1 of 3 · 220 hits**.


### Hit Details, Playback and Transcripts

Click a hit to see it on the right. Until you do, the panel says **Pick a hit on the left to see its details, its full transcript and to play its recording.**

| Part | What it shows |
| --- | --- |
| Title and date | The channel, and the full date and time, for example **Sunday, October 18, 2026 09:04:07**. |
| **System**, **Department**, **Frequency**, **Talkgroup ID**, **Unit ID**, **Service type**, **Length**, **Favorites list**, **Scanner** | Every detail recorded for the hit. |
| **Recording** | **▶ Play** and **■ Stop**, plus the file's location. Without a recording it says **No recording was saved for this hit. (Recordings need SDS200 network audio with recording turned on.)** |
| **Transcript** | The full text, which you can select and copy, or **No transcript for this hit.** |


### Worked Examples: Finding a Transmission

| You want | Do this |
| --- | --- |
| Every call on talkgroup 1201 this week | **Show**: **Last 7 days**. Type `1201` in the search box. |
| The fire call you heard around 2 PM yesterday | **Show**: **Custom range**, **From** and **To** both yesterday. Type `Fire`. Page with **Older ▶** to the afternoon. |
| Everything on one system today | **Show**: **Today**. Pick the system in **System**. |
| A call where someone said “Oak Street” | Turn on transcription first (Chapter 10). Then type `Oak Street` in the search box — transcripts are searched too. |
| How often a particular radio talks | Open **Unit names** and find its unit ID: **Hits**, **Airtime** and **Last heard** are on its row. To list its calls, type its unit ID or its name in the search box. |


## Reports

![Reports for the last 7 days, measured by number of transmissions.](../internal/screenshots/activity.png)

*Figure: Reports for the last 7 days, measured by number of transmissions.*

| Part | What it shows |
| --- | --- |
| **Measure by** | **Number of transmissions** counts each hit once; **Total airtime** adds up how long they lasted. The summary beside it reads, for example, **220 hits, 44 min 50 s of airtime, Oct 12 – Oct 18.** |
| **Busiest channels and talkgroups** | The top 15 channels or talkgroups as bars, with system, department and frequency or TGID under each name. |
| **By hour of day** | 24 bars, **00** to **23**: when the scanner is busiest. |
| **By day of week** | 7 bars, **Sun** to **Sat**. |
| **By system** | One row per system: **Hits**, **Airtime**, **Channels** (different channels heard), **Units** (different unit IDs heard) and **Last heard**. |

Hover over any bar to see its exact value. If nothing was heard, the charts say **Nothing heard in this date range.**


## Unit Names

On many digital trunked systems the scanner reports a **unit ID** — the number of the radio that is talking. The **Unit names** tab lists every unit ID heard in the date range, so you can give them names you recognize, such as “Engine 3”.

![Unit names, with the Export unit names box open.](../internal/screenshots/activity-units.png)

*Figure: Unit names, with the Export unit names box open.*

| Column | What it shows |
| --- | --- |
| **System** | The system the unit was heard on. Names are kept per system. |
| **Unit ID** | The radio's number. |
| **Name** | Type a name, up to 64 characters. Shows **(no name)** when empty. |
| **Save** | Saves this row's name. Lights up only after you change the name. Clear the box and click **Save** to remove a name. |
| **Hits**, **Airtime**, **Last heard** | How often and how long the unit talked, and when last. |

After saving, the status line says, for example, **Unit 4501 on Sample P25 is now "Engine 3".** If no unit IDs were heard, the tab says **No unit IDs were heard in this date range.**


### Exporting Unit Names to the Scanner

The scanner can show unit names too, if they are stored in a trunked system of a favorites list.

1. On the **Program** tab, open the card and click the list that holds the trunked system.
2. On **Activity → Unit names**, click **Export names to favorites list…**. The **Export unit names** box opens.
3. In **Names heard on system**, choose the system whose names you want.
4. In **Into trunked system**, choose the trunked system in the open list. The line under them confirms, for example, **Names go into the favorites list "My Local" (open on the Program tab).**
5. Click **Export**. The status line says, for example, **Added or renamed 4 unit IDs in "Sample P25". Go to the Program tab and click "Save to card" to write them to the SD card.** Unit IDs already in the system keep their alert settings and only get the new name.
6. Go to **Program** and click **Save to card**. Click **Cancel** to close the box without exporting.

> **Not yet confirmed on a real radio.** — Uniden's document lists unit IDs for conventional and search hits but not for talkgroup hits, so some systems may never report one. Where SDS Studio places exported unit names in the list file has not yet been compared with a Sentinel-written card.


## Backing Up and Sharing the History

1. Close SDS Studio (and stop `sds monitor` if it is running), so the database is not being written.
2. On **Preferences**, find **Activity database** and click **Open folder**.
3. Copy `activity.db` — and any files beside it whose names start with `activity.db` — to your backup drive.
4. To look at a history from another computer (for example a Raspberry Pi station), copy its `activity.db` here and point **Preferences → Activity database → Database file** at the copy.

The history keeps growing as long as hits are logged; SDS Studio does not delete old hits. The size is shown at the bottom of the tab.


## Troubleshooting

- **No hits match.** — Widen **Show**, choose **All systems**, or clear the search box.
- **The tab is empty even though the scanner was busy.** — Hits are only logged while SDS Studio (or the station server) is connected. Check **Live**.
- **Couldn't read the activity database: …** — The file may have been moved or is on a disconnected drive. Check **Preferences → Activity database**.
- **The recording file is missing: …** — It was deleted, often by the **Maximum size** or **Keep for** limits on Preferences.
- **Export is faded / (none available).** — No list is open on Program, or it has no trunked systems. The hint under the boxes says which.
- **The favorites list … has no trunked systems. Unit IDs can only be added to trunked systems.** — Add or open a list with the trunked system.
- **"…" already has every named unit from …; nothing changed.** — Every name was already there.
- **Unit IDs never appear.** — Not every system sends them, and the scanner usually knows the unit only when the talker stops.


# 13. The Alerts Tab: Rules, Phone Alerts and Home Assistant

*Get a notification on your phone, or a message in Home Assistant, when the scanner hears something you care about.*

> **In a nutshell** — First set up where alerts go: on **Phone alerts (ntfy)** turn **Phone alerts: ON**, click **Suggest a topic**, subscribe to that topic in the free ntfy phone app, click **Send test notification**, then **Save phone settings** — and/or fill in **Home Assistant (MQTT)** and click **Save Home Assistant settings**. Then on **Rules** click **Add rule**, fill in what to match (for example **Channel** `Fire*`), choose where to send it, and click **Save rules**. Alerts only fire while the scanner is connected.


## How Alerts Work

Every hit the scanner logs is checked against your **rules**. When a rule matches, SDS Studio sends a notification to the outputs that rule names: your phone through **ntfy**, Home Assistant through **MQTT**, or both. Alerts are extras: if your phone or broker cannot be reached, the hit is still saved on the Activity tab and scanning carries on.

The Alerts tab has three inner tabs: **Rules**, **Phone alerts (ntfy)** and **Home Assistant (MQTT)**. Rules are saved separately from the two connection settings.


## Rules

![The Rules tab: three rules on the left with their On/Off buttons, and the selected rule's editor on the right.](../internal/screenshots/alerts.png)

*Figure: The Rules tab: three rules on the left with their On/Off buttons, and the selected rule's editor on the right.*

| Control | What it does |
| --- | --- |
| Rule list (left) | Each rule's name in bold, and a summary such as **Starts talking · System Sample P25 · Channel Fire Dispatch|Fire Tac* → phone + Home Assistant**. |
| **On** / **Off** (beside each rule) | Turns that rule on or off. Then click **Save rules**. |
| **Add rule** | Adds a rule called **New rule 2** (or the next number) and selects it. |
| **Delete rule** | Removes the selected rule. Click **Save rules** to make it permanent. |
| **Save rules** | Writes the rules to disk and puts them into effect right away. |
| **Undo changes** | Throws away unsaved changes and reloads the saved rules. |
| **You have unsaved rule changes.** | Shown in orange until you save. |
| **Saved in …** | Where the rules file (`alert-rules.json`) lives. |


## What to Match

The left half of the editor holds **Rule name** (shown as the notification's title, for example `Structure fire`) and the **What to match** boxes. A rule matches a hit only if **every** box you filled in matches. Leave a box empty to match anything.

| Box | Matches | Example |
| --- | --- | --- |
| **System** | The system name. | `Sample P25` |
| **Department** | The department name. | `Fire*` |
| **Channel** | The channel or talkgroup name. | `Fire Dispatch|Fire Tac*` |
| **Talkgroup ID (TGID)** | The talkgroup number. Takes ranges. | `1201` or `1000-1099|2500` |
| **Frequency** | In MHz. `154.415` also matches **154.4150MHz**. | `154.415` |
| **Service type** | The channel's category. | `Fire Dispatch|EMS Dispatch` |
| **Unit ID** | The radio that is talking. Takes ranges. | `4512` or `4500-4599` |

| Pattern | Means | Example |
| --- | --- | --- |
| `*` | Any run of characters. | `Fire*` matches **Fire Dispatch** and **Fire Tac 2**. |
| `?` | Exactly one character. | `Tac ?` matches **Tac 1** and **Tac 2**. |
| `|` | Either choice. | `Fire*|EMS*` |
| `1000-1099` | Any number in the range (TGID and Unit ID only). | `4500-4599` |

Upper and lower case do not matter.


## When and How

The right half of the editor:

| Setting | What it means |
| --- | --- |
| **Trigger** | **When someone starts talking** alerts fastest. **When they stop talking** waits for the end, so it knows how long it lasted and who was talking. |
| **Minimum length (seconds)** | Only with **When they stop talking**: ignore shorter transmissions (0 = alert on all). Skips key-ups and data bursts. |
| **Quiet time after an alert (seconds)** | After alerting, the rule stays silent this long so a busy channel does not flood your phone. Starts at 60; 0 = every matching hit. |
| **Phone priority** | How loudly ntfy announces it: **1 — Min (no sound)**, **2 — Low**, **3 — Default**, **4 — High**, **5 — Urgent (long vibration)**. **3 — Default** uses the default set on the Phone alerts tab. |
| **Tags** | Optional, separated by commas. ntfy shows emoji names such as `fire`, `rotating_light` or `ambulance` as icons. |
| **Phone (ntfy): ON/OFF**, **Home Assistant (MQTT): ON/OFF** | Where this rule sends. Each output must also be set up and turned on in its own tab. |

> **Unit IDs need the stop trigger.** — The scanner usually learns the unit ID only when the person stops talking, so a rule with **Unit ID** filled in should use **When they stop talking**.


## Phone Alerts (ntfy)

**ntfy** (say “notify”) is a free app for Android and iPhone that shows push notifications sent to a **topic** — a name that works like a private channel.

![The Phone alerts (ntfy) tab, with a suggested topic and the Try it, then save box.](../internal/screenshots/alerts-ntfy.png)

*Figure: The Phone alerts (ntfy) tab, with a suggested topic and the Try it, then save box.*

1. Install the **ntfy** app on your phone.
2. In SDS Studio, open **Alerts → Phone alerts (ntfy)** and click **Phone alerts: OFF** so it reads **ON**.
3. Leave **Server address** as `https://ntfy.sh` for the free public server, or type your own ntfy server, for example `http://192.168.1.50:8080`.
4. Click **Suggest a topic**. A long random name appears, such as `sdsstudio-7kq2m9xw4hrt`. The hint under it should say **Looks good. Subscribe to this exact topic in the ntfy app on your phone.**
5. In the ntfy app, subscribe to that exact topic.
6. Choose a **Default priority** (used by rules left at **3 — Default**).
7. Click **Send test notification**. **Sent at 14:02:11. It should appear on your phone within a few seconds.** confirms it was sent.
8. When it arrives, click **Save phone settings**.

> **Make the topic hard to guess.** — On the public server there is no password: anyone who knows your topic name can read your alerts. Avoid your name, call sign or town; the random name from **Suggest a topic** is best.

**Sign-in (optional)** is only for ntfy servers that require it: an **Access token**, or a **Username** and **Password**. They are saved in a private file on this computer, never in `settings.json`. **Last error** shows the most recent delivery problem, or **None.**


## Home Assistant (MQTT)

**MQTT** is the messaging system Home Assistant uses to talk to devices. A program called a **broker** passes the messages — usually the Mosquitto add-on inside Home Assistant.

![The Home Assistant (MQTT) tab.](../internal/screenshots/alerts-mqtt.png)

*Figure: The Home Assistant (MQTT) tab.*

| Setting | What to enter |
| --- | --- |
| **Home Assistant: OFF / ON** | Turns the connection on or off. |
| **Broker address** | The computer running the broker, for example `192.168.1.20` or `homeassistant.local`. |
| **Port** | Usually 1883, or 8883 with encryption. |
| **Encrypted (TLS): OFF / ON** | Encrypt the connection (TLS, Transport Layer Security). Only if your broker is set up for it. |
| **Username**, **Password** | The broker login (in Home Assistant, often a user made for MQTT). Kept in a private file, never in `settings.json`. |
| **Scanner name** | What Home Assistant shows, for example `SDS200 Scanner`. |
| **Scanner ID** | A short code for topic names: letters, numbers, `-` and `_`, for example `sds200`. Give each scanner its own. |
| **Model** | **(not set)**, **SDS100** or **SDS200**, shown on the device page. |
| **Base topic**, **Discovery prefix** (under **Advanced**) | Start as `sdsstudio` and `homeassistant`. Leave the prefix alone unless you changed it in Home Assistant. |
| **Auto-create sensors: ON / OFF** | Home Assistant discovery: SDS Studio tells Home Assistant which sensors to create, so you write no YAML. |

Click **Test connection** to try the settings as typed (it can take up to 20 seconds if the broker does not answer). **Success: connected to …** confirms it. Then click **Save Home Assistant settings**.


### What Home Assistant Gets

A device named after **Scanner name**, with sensors for **Receiving**, **System**, **Department**, **Channel**, **Frequency**, **Talkgroup ID**, **Unit ID**, **Service type** and **Last hit**. Messages go to topics such as `sdsstudio/sds200/state`, `…/hit`, `…/alert` and `…/availability`, so automations can react to alerts.

> **Not yet confirmed on a real radio.** — Phone alerts and Home Assistant have been tested with simulated servers, not yet with a live ntfy server or MQTT broker. SDS Studio does not resend its sensor setup when Home Assistant restarts; it relies on the broker keeping the setup messages.


## Saving Connection Settings

Saving phone or Home Assistant settings restarts the alert connections. If the scanner is connected on the Live tab, it is disconnected. The first click of the save button then only warns: **The scanner is connected. Saving will disconnect it. Click Save again to continue, or change a field to cancel.** Click again to go ahead, then reconnect on **Live**.


## Troubleshooting

- **Rule "…" doesn't send anywhere.** — Turn on **Phone (ntfy)** or **Home Assistant (MQTT)** in that rule.
- **A rule never fires.** — Is it **On** and saved? Is the output turned on and saved in its own tab? Is the scanner connected? Check **Quiet time** and **Minimum length**.
- **Too many alerts.** — Raise **Quiet time after an alert**, or narrow the match boxes.
- **Can't send: Pick a topic (or click "Suggest a topic").** — Fill in **Topic**.
- **A topic can only use letters, numbers, - and _ (no spaces), up to 64 characters.** — Fix the topic.
- **That topic is short and easy to guess.** — Make it longer, or use **Suggest a topic**.
- **The test says Sent but nothing arrives.** — Check the ntfy app is subscribed to the exact topic and server.
- **Enter the broker's address first.** — Fill in **Broker address**.
- **Failed: no answer from … within 20 seconds.** — Check the address, port and firewall.
- **The scanner was disconnected — go to the Live tab and click Connect.** — Expected after saving connection settings.


# 14. The Preferences Tab and Updates

*Where SDS Studio keeps its history and recordings, speech-to-text, map downloads, update checks, your RadioReference user name, and where its own settings live.*

> **In a nutshell** — Change what you like in any section, then click **Save** at the bottom. **Undo changes** puts everything back; each section's **Reset to defaults** fills in the standard values (still click **Save**). Sections you changed show **• changed** beside their title. Leave the folder boxes empty to use the standard locations.


## How the Preferences Tab Saves

![The top of the Preferences tab: Activity database, Recordings and transcription, and Map tiles. When the folder boxes are left empty, they show the standard locations in faint text.](../internal/screenshots/preferences.png)

*Figure: The top of the Preferences tab: Activity database, Recordings and transcription, and Map tiles. When the folder boxes are left empty, they show the standard locations in faint text.*

| Control | What it does |
| --- | --- |
| **Save** | Saves every change on the tab. Faded until something changes. |
| **Undo changes** | Throws away unsaved changes. The status line says **Changes undone.** |
| **You have unsaved changes.** | Shown beside the buttons until you save or undo. |
| **Reset to defaults** (one per section) | Fills that section with its standard values. The status line says **Defaults filled in — click Save to keep them, or Undo changes.** |
| **• changed** | Beside a section title: that section has unsaved changes. |

Saving only touches the settings on this tab. Settings that belong to other tabs (alerts, the Live connection, audio volume) are left as they are.


## Activity Database

Every transmission the scanner receives while connected is logged to this file (a SQLite database — a single-file database). Leave it blank for the standard location.

| Control | What it does |
| --- | --- |
| **Database file** | The full path of the file to use. Empty means the standard location, shown faintly in the box. |
| **Browse…** | Choose a file location in a window. |
| **Open folder** | Opens the folder that holds the file. |
| **In use:** | The file actually being used right now. |

Changing the file restarts the live connection. If the scanner is connected, a yellow strip asks first: **Saving will disconnect the scanner (the live connection restarts with the new activity database).** Click **Save and disconnect** or **Don't save**. Afterwards, reconnect on the **Live** tab.


## Recordings and Transcription

Settings for SDS200 network audio recordings (Chapter 10). Recording itself is switched on from the Live tab. These settings apply the next time live audio starts.

| Control | What it does | Standard value |
| --- | --- | --- |
| **Recordings folder** | Where recordings are kept. **Browse…** to choose, **Open folder** to look. | Empty (standard folder) |
| **Maximum size** | MB — the oldest recordings are deleted past this (0 = no limit). | 2048 |
| **Keep for** | Days — older recordings are deleted (0 = keep forever). | 30 |
| **Transcription: OFF / ON** | Turns each recording into text on this computer with Whisper. Nothing is sent over the internet. | OFF |
| **Model file** | The Whisper `.bin` model file you downloaded, for example `ggml-base.en.bin`. **Browse…** to choose. | Empty |
| **Language** | Two-letter code, for example `en` for English or `es` for Spanish. | `en` |


## Map Tiles

| Control | What it does |
| --- | --- |
| **Download map tiles: ON / OFF** | ON: the Map tab downloads street-map pictures (tiles) and keeps a copy on this computer. OFF: only tiles already saved are shown, then a plain grid — use this with no internet. |
| **Tile server** | The web address tiles come from, with `{z}` (zoom), `{x}` and `{y}` (tile numbers) where the map fills them in. The standard is `https://tile.openstreetmap.org/{z}/{x}/{y}.png`. |
| **Saved tiles:** | The folder that holds downloaded tiles. Safe to delete. |

The standard server is OpenStreetMap's, run by volunteers. SDS Studio follows its usage policy (a few downloads at a time, each kept at least 7 days) and always shows **© OpenStreetMap contributors**. If you use another server, follow its terms. Map changes take effect the next time SDS Studio starts.


## Updates

![The lower half of Preferences: Map tiles, Updates, RadioReference, and Where SDS Studio keeps its settings.](../internal/screenshots/preferences-2.png)

*Figure: The lower half of Preferences: Map tiles, Updates, RadioReference, and Where SDS Studio keeps its settings.*

When SDS Studio starts it can ask GitHub whether a newer version has been released, and show a bar above the tabs if so. It only tells you — it never downloads or installs anything by itself.

| Control | What it does |
| --- | --- |
| **Check automatically: ON / OFF** | Whether to check at each start. ON to start. |
| **Check now** | Checks right away. The result appears beside it: **You have the latest version (1.0.0).**, **SDS Studio 1.2.0 is available (you have 1.0.0).**, or **Couldn't check for updates: …** |
| **This is SDS Studio version …** | The version you have. |

1. When the yellow bar or **Check now** reports a new version, click **Download** on the bar. The release page opens in your browser.
2. Download the installer for your computer and run it, exactly as when you first installed. Your settings, history, rules and recordings are kept.
3. The Installation Guide, Chapter 8, gives the exact steps for Windows, Mac, Linux and the Raspberry Pi station, and how to go back to an earlier version.

The command `sds check-update` does the same check from a terminal (Chapter 15).


## RadioReference

| Control | What it does |
| --- | --- |
| **Username** | Your RadioReference user name (not your email address), used by **Program → Import ▾ → From RadioReference**. The password and app key are entered in the import window. |
| **Forget saved password and app key** | Removes the RadioReference password and app key remembered on this computer. Takes effect right away. Faded when none are saved. |


## Where SDS Studio Keeps Its Settings

Settings are kept in your user profile, never next to the program. This section shows the full paths of the **Settings file** (`settings.json`) and the **Secrets file** (`secrets.json`, which holds only the passwords and keys you chose to remember, readable only by your user account). **Open settings folder** opens the folder.

| Computer | Settings folder |
| --- | --- |
| Windows | `%APPDATA%\SdsStudio` (for user Jim: `C:\Users\Jim\AppData\Roaming\SdsStudio`) |
| Mac | `~/Library/Application Support/SdsStudio` |
| Linux and Raspberry Pi | `~/.config/SdsStudio` |

| File or folder | What it holds |
| --- | --- |
| `settings.json` | Your preferences and connection choices. |
| `secrets.json` | Remembered passwords, tokens and keys. |
| `activity.db` | The activity history (unless you moved it). |
| `alert-rules.json` | Your alert rules. |
| `tiles` | Downloaded map pictures. Safe to delete. |


## Common Tasks, Step by Step


### Keep the History on Another Drive

1. On the **Live** tab, click **Disconnect**.
2. Close SDS Studio, open the current database folder (from **Open folder** next time, or the settings folder below), and copy `activity.db` and any files beside it starting with `activity.db` to the new place, for example `D:\Scanner\`.
3. Start SDS Studio. On **Preferences → Activity database**, click **Browse…** and choose the copied `activity.db` (for example `D:\Scanner\activity.db`).
4. Click **Save**. **In use:** now shows the new location. The status line says **Saved.** and where new hits will be logged.

If you choose a new, empty location instead of copying, SDS Studio starts a fresh history there; the old file stays where it was.


### Stop the Update Checks

1. Click **Check automatically: ON** so it reads **OFF**.
2. Click **Save**. The yellow bar no longer appears; **Check now** still works whenever you click it.


### Use the Map Without the Internet

1. While you still have internet, open the **Map** tab and look over the areas you will need, zooming in as far as you want to see. Each picture you view is saved.
2. On **Preferences → Map tiles**, click **Download map tiles: ON** so it reads **OFF**, and click **Save**.
3. Restart SDS Studio. The map now shows only saved pictures, with a grid elsewhere, and the corner says **Offline — cached tiles and grid only**.


### Choosing a Whisper Model

Whisper models come in sizes. Smaller ones transcribe faster on modest computers such as a Raspberry Pi; larger ones make fewer mistakes but need more memory and time. Models whose names end in `.en` are for English only. Start with a small English model such as `ggml-base.en.bin`, see how fast transcripts arrive after each call, and move up a size if your computer keeps up.


## Moving to a New Computer

1. Close SDS Studio on the old computer.
2. Copy the whole settings folder (above) and, if you want them, the recordings folder.
3. Install SDS Studio on the new computer and start it once, then close it.
4. Copy the folders into the same places on the new computer, replacing what is there.
5. Start SDS Studio. If you used custom folders in Preferences, check they exist on the new computer.


## Troubleshooting

- **Save is faded.** — Nothing has changed yet.
- **The activity database location must be a full path, for example …** — Type a full path, or click **Browse…**, or leave it empty.
- **Transcription is on but no Whisper model file is chosen. Click Browse… beside Model file, or turn transcription off.** — Choose the model file.
- **Maximum recordings size can't be negative (use 0 for no limit).** — Use 0 or more.
- **The tile server address must start with https:// …** or **… must contain {z}, {x} and {y} …** — Fix the address, or click **Reset to defaults** in **Map tiles**.
- **Couldn't check for updates: …** — The computer may be offline, or GitHub could not be reached. Try later.
- **Map changes did not apply.** — Restart SDS Studio.
- **Recording changes did not apply.** — Stop and start listening on the Live tab.
- **Couldn't open …** — The folder does not exist yet. It is created the first time something is saved there.


# 15. The Command-Line Tool: sds

*Every card, import, live-control and report command you can type in a terminal, with an example of each.*

> **In a nutshell** — Open a terminal and type `sds` followed by a command, for example `sds lists E:\` to list the favorites lists on a card, `sds validate E:\` to check them, or `sds status --serial COM3` to ask a connected scanner what it is doing. Type `sds help` for the full list. On Windows, type `& "C:\Program Files\SDS Studio\sds.exe"` in place of `sds`.


## Opening a Terminal and Running sds

| Computer | Open a terminal | How to type sds |
| --- | --- | --- |
| Windows | Click **Start**, type `PowerShell`, press **Enter**. | `& "C:\Program Files\SDS Studio\sds.exe" help` |
| Mac | Press **Command + Space**, type `Terminal`, press **Return**. | `sds help` (if you added the command-line tool during setup) |
| Linux / Raspberry Pi | Open **Terminal** from the applications menu. | `sds help` |

In the rest of this chapter, Windows users type `& "C:\Program Files\SDS Studio\sds.exe"` wherever a command starts with `sds`.


## Reading the Examples

- **Use your own values.** `E:\` is an example card drive; on a Mac it might be `"/Volumes/SDS CARD"`, on Linux `/media/pi/SDSCARD`. `COM3` and `/dev/ttyACM0` are example serial ports; `192.168.1.50` is an example SDS200 address.
- **Put quotes around anything with spaces**, such as a list name or a folder name.
- **A card** can be the top of the SD card, its `BCDx36HP` folder, or your backup copy.
- **A list file** is a `.hpd` file inside `BCDx36HP/favorites_lists`, for example `E:\BCDx36HP\favorites_lists\f_000001.hpd`.


## SD Card and Favorites List Commands

| Command | What it does | Example |
| --- | --- | --- |
| `lists` | Lists the card's favorites lists with quick key, name, file and counts. Prints the model and firmware first. | `sds lists E:\` |
| `show` | Prints a list as a tree: systems, sites, departments, channels. | `sds show f_000001.hpd` |
| `validate` | Checks one list file, or every list on a card. Prints each problem and a total. | `sds validate E:\` |
| `diff` | Shows what changed between two list files. | `sds diff old.hpd new.hpd` |
| `export` | Writes a list's channels and talkgroups to a CSV spreadsheet (same columns as Chapter 3). | `sds export f_000001.hpd channels.csv` |
| `import` | Adds CSV rows to a list file, then saves it with a backup. | `sds import channels.csv f_000001.hpd` |
| `new-list` | Creates an empty favorites list on a card. | `sds new-list E:\ "Fox River Trip"` |
| `profile` | Shows and checks the scanner's own settings (`profile.cfg`): volume, squelch, priority, Close Call, location, and counts of custom searches and tone-outs. | `sds profile E:\` |

**How saving works from the command line.** When the list file is on a card (inside `favorites_lists`), `import` and the import commands below use the same discipline as the app: back up `favorites_lists` to `SdsStudio_backups` first and delete `app_data.cfg`. For a list file anywhere else, the old file is kept beside it as `f_000001.hpd.bak`. If the file does not exist yet, a new list is created.


## Database Search

`sds db` searches the card's HomePatrol database. It is read-only; to copy systems into a list, use the desktop app's Database tab.

| To search | Type | Notes |
| --- | --- | --- |
| A whole state | `sds db E:\ --state IL` | State or province by name or abbreviation. |
| A county | `sds db E:\ --state IL --county McHenry` | Add `--statewide` to include statewide systems. |
| Near a point | `sds db E:\ --near 42.31,-88.45 --radius 20 --state IL` | Latitude,longitude with no space; radius in miles (25 if left out). `--state` is required. |
| By name | `sds db E:\ --name "Starcom" --state IL` | `--state` is required. |


## Import and Export Commands

| Command | What it does | Example |
| --- | --- | --- |
| `import-chirp` | Imports a CHIRP CSV into a list file. `--system` names the system (**CHIRP Import** if left out); `--dept` the department (the file's name if left out). | `sds import-chirp radio.csv f_000001.hpd --system "Ham Radio" --dept "Repeaters"` |
| `import-ics205` | Imports an ICS 205 CSV. `--system` names the system (**ICS 205** if left out). | `sds import-ics205 plan.csv f_000001.hpd --system "River Flood"` |
| `export-ics205` | Writes an ICS 205 plan. A name ending in `.html` makes the printable form (with today's date and `--incident` as the incident name); anything else makes a CSV. | `sds export-ics205 f_000001.hpd plan.html --incident "Fox River Flood"` |

Each import prints every skipped row, warning and note, then a one-line summary. The default system names are the same as in the desktop import windows.


## Live Control Commands

Every live command needs a connection: `--serial` and a port for USB (either model), or `--udp` and an address for an SDS200 on the network. Add `--udp-port` only if your SDS200 uses a port other than 50536. Close the desktop app's Live connection first if it is using the same serial port.

| Command | What it does | Example |
| --- | --- | --- |
| `ports` | Lists serial ports. | `sds ports` |
| `status` | Model, firmware, and what the scanner is doing: mode, list, system, department, channel, volume, squelch, signal. | `sds status --serial /dev/ttyACM0` |
| `monitor` | Live display of every hit until you press **Ctrl+C**. Hits are saved to the activity database and your saved alert and Home Assistant settings apply. `--log` also writes hits to a CSV file. | `sds monitor --udp 192.168.1.50 --log hits.csv` |
| `key` | Presses a scanner key. Add `press`, `long`, `hold` or `release` (press if left out). | `sds key --serial COM3 Avoid` |
| `hold` | Holds on a target by its index number: `SYS`, `DEPT`, `CFREQ` (conventional frequency) or `TGID`. | `sds hold --serial COM3 DEPT 12` |
| `scan` | Resumes scanning. | `sds scan --serial COM3` |
| `raw` | Sends any command from Uniden's remote command document and prints the reply. For experts. | `sds raw --serial COM3 "GLT,FL"` |

| Key names for sds key |  |
| --- | --- |
| Buttons | `Menu`, `Func`, `Avoid`, `Replay`, `System`, `Department`, `Channel`, `Zip`, `ServiceType`, `Range` |
| Number pad | `D0` to `D9`, `Dot`, `Enter` |
| Knobs | `KnobLeft`, `KnobRight`, `KnobPush`, `VolumePush`, `SquelchPush` |

> **Not yet confirmed on a real radio.** — How key presses (press, long, hold, release) are encoded is not in Uniden's document; SDS Studio uses the values other SDS programs use. `raw` sends exactly what you type — use it only if you know the command.


## Activity and Update Commands

| Command | What it does | Example |
| --- | --- | --- |
| `report` | Busiest channels and talkgroups (by talk time) and a by-hour bar chart from the activity database. `--days` sets how far back (7 if left out). | `sds report --days 30` |
| `check-update` | Says whether a newer SDS Studio release is available, with its link. Never downloads anything. | `sds check-update` |
| `help` | Prints the full list of commands. Also `-h` or `--help`. | `sds help` |


## Recipes


### Check a Card Before a Trip

```
sds lists E:\
sds validate E:\
sds profile E:\
```

The first shows every list and its size; the second checks them all (look for **0 error(s)** at the end); the third checks the scanner's own settings.


### Edit Many Channels in a Spreadsheet

1. Copy the list file off the card first, or work on your backup copy.
2. `sds export f_000001.hpd channels.csv` — then open `channels.csv` in your spreadsheet program.
3. Add new rows at the bottom (same columns). Save as CSV.
4. `sds import channels.csv f_000001.hpd` — new rows are added; the old file is kept as a backup.
5. `sds validate f_000001.hpd` to check the result.

Import *adds* rows; it does not change or remove existing channels. To change existing channels in bulk, use the desktop app's **Bulk Edit** (Chapter 4).


### See What Sentinel Changed

Copy a list file before programming with Sentinel, then compare: `sds diff before.hpd f_000001.hpd`. Each change is printed on its own line, with a count at the end.


### Log Hits Without the Desktop App

On a computer with no screen, `sds monitor --serial /dev/ttyACM0` (or `--udp` and your SDS200's address) logs every hit to the activity database and sends your saved alerts until you press **Ctrl+C**. It uses the alert rules and phone and Home Assistant settings you saved in the desktop app on the same user account. For a permanent, self-restarting setup with a phone remote, use the station server instead (Chapter 16).


### A Weekly Report

`sds report --days 7` prints the week's busiest channels by talk time and a by-hour chart. Schedule it with your computer's task scheduler and redirect it to a file, for example `sds report --days 7 > week.txt`.


## Exit Codes, for Scripts

| Code | Meaning |
| --- | --- |
| `0` | Success. |
| `1` | `validate` or `profile` found errors, or `raw` got an error reply. |
| `2` | The command could not run: unknown command, missing argument, file or port problem, or the scanner did not answer. The reason is printed. |


## Troubleshooting

- **sds is not recognized / command not found.** — On Windows use the full `& "C:\Program Files\SDS Studio\sds.exe"` form. On a Mac, re-run setup and answer yes to adding the command-line tool.
- **Unknown command '…'.** — Check the spelling; `sds help` lists them all.
- **Missing argument.** — The command needs more: compare with the examples above.
- **Give a connection: --serial <port> or --udp <SDS200 address>.** — Add `--serial` and your port, or `--udp` and your SDS200's address.
- **No serial ports found. Is the scanner's USB mode set to Serial?** — Switch the scanner from Mass Storage to Serial.
- **Unknown key '…'. Keys: …** — Use one of the names printed (or listed above).
- **Add --state with --near / Add --state with --name.** — Searching every state's file is slow, so a state is required.
- **No activity database yet at …** — Run `sds monitor` or connect on the desktop Live tab first.
- **Access denied or port busy.** — Another program (perhaps the desktop app) is using the port. Disconnect it first.


# 16. The Station Server and Web Remote

*Run one or more scanners from a Raspberry Pi (or any computer) with no screen, and control them from your phone or tablet's web browser.*

> **In a nutshell** — Set up the station with the one-command setup in the **Installation Guide, Chapter 5**. Then, on a phone on the same Wi-Fi, open the address the setup printed, for example `http://192.168.1.50:8536`. Type the access token once and tap **Connect**. Each scanner gets a card showing what it hears, with **Channel / Dept / System** and **Hold**, **Avoid**, **Scan**, **Next** buttons. **Recent hits** lists the last 50 transmissions.


## What the Station Server Does

The **station server** (`sdsstudio-server`) is a program with no window. It is designed for a Raspberry Pi left running near your scanners, but it works on any computer. It:

- connects to one or more SDS100 and SDS200 scanners, by USB serial or (SDS200) the network, and reconnects by itself if one drops;
- logs every hit to its activity database, exactly like the desktop app;
- serves a **web remote**: a single page you open in any phone, tablet or computer browser, with no app to install and no internet needed.

The web remote is deliberately simple — what is playing, and four buttons. Programming the card, the database, the map, settings, reports and alerts stay in the desktop app.


## Installing It

Installing, choosing scanners, making the access token, and keeping the service running are all covered step by step in the **SDS Studio Installation Guide, Chapter 5, Raspberry Pi Station**. This chapter covers using it once it is running.


## Opening the Web Remote

1. Make sure the phone or tablet is on the **same Wi-Fi network** as the station (not on cellular data).
2. Open the web browser (Safari, Chrome or similar).
3. Type the address the setup printed — for example `http://192.168.1.50:8536` — including `http://` and `:8536`. 8536 is the standard port.
4. A dark page titled **SDS Studio Station** opens. The first time, it asks for the access token (next section).
5. Within a second or two you see one card per scanner and a **Recent hits** list. Add the page to your home screen or bookmarks for one-tap access.

![The web remote on a phone: two scanner cards (the first is receiving and held on its channel), and the start of Recent hits with a confirmation message at the bottom.](../internal/web-remote-preview.png)

*Figure: The web remote on a phone: two scanner cards (the first is receiving and held on its channel), and the start of Recent hits with a confirmation message at the bottom.*


## The Access Token

The station only answers people who know its **access token**, a long random password made during setup. The first time, a box headed **Access token needed** appears.

1. Tap the **Access token** box and type the token exactly (it is case-sensitive).
2. Tap **Connect**. The box disappears and the scanners load.
3. The browser remembers the token, so next time the page opens straight to your scanners.

If the box returns with **That token wasn't accepted. Check it and try again.**, the token was mistyped or has been changed on the station. To see it again on the Pi, type `sudo cat /etc/sdsstudio/server.json`.

> **Avoid typing a long token on a phone.** — Add `/?token=` and the token to the end of the address once, for example `http://192.168.1.50:8536/?token=` followed by your whole real token. The page saves it and removes it from the address bar. Delete any message you used to send yourself that link afterward — anyone with it can control your station.


## Reading a Scanner Card

| Part | Example | What it means |
| --- | --- | --- |
| Name | **Shack SDS200** | The scanner's name from the station settings. |
| **RX** badge | amber and pulsing | Receiving right now. The card also gets an amber stripe on the left. |
| Mode and list | **Trunk Scan Hold · Home** | What the scanner is doing, and the favorites list. |
| Channel | **District 2 Patrol** | The channel or talkgroup (large; amber while receiving). Shows **No connection** if the scanner is not answering. |
| System › department | **Illinois StarCom21 › ISP District 2** | Where it is. |
| Frequency, **TG**, service | **851.2125 MHz**, **TG 4410**, **Law Tac** | Frequency, talkgroup number, and category. |
| Signal bars | four bars, green when lit | Signal strength, 0 to 4. |
| Footer | **Connected UDP 192.168.1.60:50536 SDS200 v1.23.04 Vol 12 · Sql 3** | Connection status, how it is connected, model and firmware, volume and squelch. A red line shows the last error when disconnected. |


## Hold, Avoid, Scan and Next

First tap **Channel**, **Dept** or **System** to choose what the buttons act on. Then:

| Button | What it does |
| --- | --- |
| **Hold** | Stay on the current channel, department or system. While held, the button is amber and reads **Release**; tap it to go back to scanning. |
| **Avoid** | Skip it until the scanner is turned off. For a department or system, the browser asks **Avoid this whole department until the scanner is turned off?** first. |
| **Scan** | Release every hold and resume scanning. |
| **Next** | Step to the next channel, department or system. |

A short message slides up at the bottom confirming each command, for example **Holding channel 'Fire Dispatch 1'.**, or explaining what went wrong. The buttons are faded while a scanner is not connected.

> **Not yet confirmed on a real radio.** — Hold and Next on a talkgroup while the scanner is in ID Search mode, and the exact reconnect behavior after some USB errors, are still to be checked on real radios. Volume and squelch are shown but cannot be changed from the web remote: Uniden's command document has no command to set them.


## Recent Hits

Under the cards, **Recent hits** lists the last 50 transmissions from all scanners, newest first: the time, the channel, how long it lasted, and a line with the system, department and frequency or talkgroup (and the scanner's name when there is more than one). Before the first one it says **Nothing heard yet.** The full history is in the activity database.


## Several Scanners at Once

One station can run several scanners — for example an SDS200 on the network and an SDS100 on USB. Each gets its own card, in the order of the settings file, with its own **Channel / Dept / System** choice and buttons, so a tap on one card never affects another. **Recent hits** mixes all of them, newest first, and adds each scanner's name to the second line so you can tell them apart. Every scanner's hits go into the same activity database.


## The Connection Badge

| Badge (top right) | What it means |
| --- | --- |
| **Live** (green dot) | Connected to the station; cards update instantly. |
| **Connecting…** / **Reconnecting…** (amber) | Reaching the station. It retries by itself, waiting up to 10 seconds between tries. |
| **Station unreachable** (red) | The station did not answer. Check Wi-Fi and the address. |
| **Token needed** / **Token rejected** | Type the access token. |

Phones pause background tabs to save battery. When you return to the page, it reconnects straight away.


## Where the Station Keeps Its History

The station logs every hit to its own activity database — on a Pi set up with the one-command setup, `/var/lib/sdsstudio/activity.db`. You can copy that file to your desktop computer and point **Preferences → Activity database** at the copy to browse it on the **Activity** tab.


## Options and the Settings File

The setup writes the settings file `/etc/sdsstudio/server.json` for you. These options exist if you need them:

| Option | What it does |
| --- | --- |
| `--config` | The settings file: scanners, and optionally port, bind address, HTTPS, token and activity database. |
| `--port` | The web port (8536 to start). |
| `--bind` | Which network address to listen on: `0.0.0.0` (every network connection, the default) or `127.0.0.1` (this computer only). |
| `--token` | The access token. Also read from the `SDSSTUDIO_TOKEN` environment variable or the settings file. **Required** — the server refuses to start without one. |
| `--https` | Serve HTTPS with a self-signed certificate made at start-up. The browser warns once; choose to continue. |
| `--generate-token` | Prints a new random token and exits. |
| `--help` | Prints the options. |

Each scanner in the settings file has an `id`, a `name`, and either `serial` (for example `/dev/ttyACM0`) or `udp` (for example `192.168.1.50`), plus optional `udpPort`, `pollIntervalMs` and `hitsCsv`. A typo in a setting name is reported rather than ignored. After editing by hand, restart the service with `sudo systemctl restart sdsstudio-server`.


## Keeping It Safe

- **Keep the station on your home network or a VPN.** Never forward its port to the internet from your router.
- **Use a long token.** The station warns at start-up if it is short; `--generate-token` makes a strong one.
- **Keep the token out of shared files.** The setup stores it in `/etc/sdsstudio/server.json`, readable only by administrators.


## Troubleshooting

- **The page does not load.** — Is the phone on the same Wi-Fi? Did you type `http://` and `:8536`? Is the station running (`systemctl status sdsstudio-server` on the Pi)?
- **Station unreachable.** — The Pi's address may have changed after a power cut. Give it a fixed address in your router (DHCP reservation), or try `http://raspberrypi.local:8536`.
- **That token wasn't accepted.** — Re-type the token exactly; check it on the Pi.
- **No scanners are configured on this station.** — Run the setup again and add scanners (Installation Guide, Chapter 5).
- **A card says No connection.** — The scanner is off, unplugged, or its address changed. The footer's red line gives the reason; the station keeps retrying.
- **Couldn't reach the station.** after tapping a button — The phone lost Wi-Fi briefly; try again.
- **The browser warns about the certificate (HTTPS).** — Expected with `--https`; choose to continue once.
- **The station will not start: No access token. Refusing to start an open web remote.** — Make a token with `sdsstudio-server --generate-token` and add it (Installation Guide, Chapter 5).


# 17. Troubleshooting and FAQ

*The most common problems in one place, sorted by what you were doing, and answers to the questions people ask most.*

> **In a nutshell** — First read the **status line** at the bottom of the tab — it usually names the problem. Then find what you were doing below. Each feature chapter also ends with its own Troubleshooting section. If your programming ever looks wrong, restore the dated backup from `SdsStudio_backups` on the card (Chapter 3) or your own copy.


## Three Quick Checks

| Question | How to check |
| --- | --- |
| Is the card really the card? | **Program → Open SD card…** and pick the card or `BCDx36HP`. The status line should name the model and count the lists. |
| Can the computer see the scanner's port? | On **Live**, click **↻** and look in the port list. Or type `sds ports`. |
| Does the scanner answer? | On **Live**, click **Connect** and watch for the green **Connected** badge. Or type `sds status --serial` and your port (for example `/dev/ttyACM0`), or `sds status --udp` and your SDS200's address. |


## Opening and Saving the Card

| Symptom | Fix |
| --- | --- |
| **No BCDx36HP data in …** | You picked the wrong folder. Pick the top of the card or `BCDx36HP`. |
| The card does not show in the folder window | The scanner is in Serial mode, the card is out, or the cable only charges. Choose **Mass Storage** on the scanner. |
| **… is listed in f_list.cfg but missing.** | Do not save. Compare with your backup and restore. |
| **Save to card** is faded | Nothing has changed, or no card is open. |
| **Not saved — fix the errors listed below first.** | Fix each **Error**; warnings may stay. A line starting with **[list name]** is in another list you changed — click that list to fix it. |
| My edits vanished | **Don't save** was chosen in the **Unsaved changes** window when a card was opened or SDS Studio was closed; that cannot be undone. Switching lists never loses edits. If it just happened inside a list, try **Undo**. |
| A window asks **Save your changes?** when I open a card or close SDS Studio | Normal: a favorites list (or `f_list.cfg`) has unsaved changes, and the window names them. **Save** saves them like **Save to card** and carries on; **Don't save** drops them; **Cancel** stays put with nothing lost (Chapter 3). |
| It asks about changes I never made | Another tab changed the open list — the **Map** tab moved a site, the **Database** tab added systems, an import added channels, or **Activity** named a unit. **Save** keeps that change; **Don't save** drops it. |
| **Not saved** … **so SDS Studio did not close** (or **did not open the other card**) | An error in a changed list, or a card that could not be written, blocked the save. Click **OK**, fix the **Error** lines on the Program tab, click **Save to card**, and try again — or choose **Don't save** to drop the changes. |
| Scanner Settings changes were lost when I closed | The unsaved-changes question covers favorites lists only. Click **Save to card** on the **Scanner Settings** tab before closing. |
| A frequency I typed reverted | It could not be read. Type digits and one dot, such as `154.4150`, then press **Tab**. |
| The scanner still shows old programming | Eject the card before unplugging, then restart the scanner. |
| The scanner rebuilt something on start-up | Normal: SDS Studio deletes `app_data.cfg` after saving, as Uniden requires. |


## Editing Tools on the Program Tab

| Symptom | Fix |
| --- | --- |
| **Undo**, **Cut**, **Paste** and the rest of the editing row are faded | Open a card and click a favorites list. **Cut** and **Copy** also need something selected; **Undo** needs an edit to undo. |
| **Bulk Edit** does not appear | Select two or more channels or talkgroups with **Ctrl-click** or **Shift-click** (or **Ctrl+A** in the channel list). |
| Bulk Edit says **… is not allowed for …; use one of: …** | Nothing was changed. Pick a value from the list in the **New value** box. |
| Bulk Edit lists items as **Skipped** | Normal: that kind of item has no such setting (for example **Modulation** on a talkgroup). |
| **Can't paste here.** followed by a reason | Select a destination that can hold what you copied: a department for channels, a system for departments and sites, a system or nothing for systems (Chapter 4). |
| **The clipboard doesn't hold favorites items that can be pasted.** | Your computer's clipboard holds other text. Copy the items again in SDS Studio. |
| **Ctrl+Z** undid typing instead of my edit | The cursor was in a text box. Click the tree or channel list first. |
| Undo stopped working after I used the Map, Database or an import | That cleared the list's Undo history on purpose; the status line says so. Fix mistakes by hand, or reopen the card to start over from what is saved. |
| The Quick Keys grid shows a red cell | Two items share that key. Click it, pick one item under **Used by the selected key**, and click **Next free key**. |
| No key is ever faded in **Favorites lists (f_list.cfg)** | The card has no `profile.cfg` yet, which is where the scanner records which list keys are switched off. Turn the scanner on with the card in once, then reopen the card. |
| **Numbering … would reach …; the highest number tag is 999.** | Use a smaller **First number** or **Step**. |


## Database, Map and Imports

| Symptom | Fix |
| --- | --- |
| **This card has no database folder (BCDx36HP/HPDB) …** | Update the card's database once with Sentinel, or open a full copy. |
| Database search is slow | Choose one state in **Search in** instead of **All states (slower)**. |
| Systems added on Database or Map did not reach the scanner | Click **Save to card** on **Program**. |
| The map is only a grid | No internet, or **Download map tiles** is OFF in Preferences (takes effect after restarting). |
| An import added nothing | Read each **Skipped** line in the **Import report**. Nothing in the list changed (no empty system is left behind), so its **Undo** history is kept and nothing needs saving. |
| RadioReference rejects the sign-in | Use your user name (not email), check the app key, and confirm your Premium Subscription is active. |


## Scanner Settings

| Symptom | Fix |
| --- | --- |
| **This card has no profile.cfg …** | Turn the scanner on with the card in once, then reopen the card. |
| A section has nothing to edit | That record is not on the card yet. Set the feature up on the scanner first. |
| **+ Add …** is faded | The limit is reached, or there is nothing to copy from. |
| A setting acts differently on the scanner | Restore the dated `profile_….cfg` from `SdsStudio_backups` and report it. Display and backlight settings are the least certain. |


## Live Connection and Control

| Symptom | Fix |
| --- | --- |
| **No ports found** | Switch the scanner to **Serial** and click **↻**. |
| **The serial port is in use by another program …** | Close Sentinel, ProScan, or the station server using that port. On Linux, log out and back in after installing. |
| **The scanner did not answer …** | Check power, cable or address, and that USB mode is Serial. |
| **No connection — trying again…** | SDS Studio reconnects by itself when the scanner answers. |
| **Settings changed — the live session was restarted. Press Connect to reconnect.** | Normal after saving some Alerts or Preferences settings. Click **Connect**. |
| Buttons do nothing | Read the status line (**Didn't work:** gives the reason). Leave any menu on the scanner. |


## Audio, Recordings and Transcription

| Symptom | Fix |
| --- | --- |
| Audio never starts | Close any other listener, wait about a minute, and try again. Check **SDS200 address**. |
| Silence while listening | Normal while nothing is received. Check **Mute**, **Volume**, and the computer's volume. |
| **Speaker problem:** in the status | Mac: install SoX. Linux: install `alsa-utils`. |
| No **▶ Play** buttons | Recording needs **Listen: ON**, **Record each transmission: ON**, and **Connect**. |
| Recordings disappear | **Maximum size** or **Keep for** on Preferences removed old ones. |
| No transcripts | Choose a Whisper model file, **Save** Preferences, then restart listening. |


## Activity and Alerts

| Symptom | Fix |
| --- | --- |
| No hits on Activity | Hits are logged only while connected. Widen **Show** and clear the search box. |
| A rule never fires | Rule **On** and saved; output ON and saved in its own tab; scanner connected; check **Quiet time** and **Minimum length**. |
| Phone gets nothing | Subscribe to the exact topic and server; try **Send test notification**. |
| Home Assistant shows nothing | **Test connection**; check **Auto-create sensors: ON** and the discovery prefix. |


## Station Server and Web Remote

| Symptom | Fix |
| --- | --- |
| The page does not load | Same Wi-Fi? `http://` and `:8536` typed? Service running? |
| **That token wasn't accepted.** | Re-type the token; see it on the Pi with `sudo cat /etc/sdsstudio/server.json`. |
| The station will not start | Read `sudo journalctl -u sdsstudio-server -n 50`. A missing token or a settings-file typo is reported there. |


## Frequently Asked Questions


### Does SDS Studio work with the SDS150, BCD436HP or BCD536HP?

No. Only the SDS100 and SDS200 are supported, because only those have been available for testing.


### Will SDS Studio damage my card?

It is built not to: it backs up before saving, only rewrites what you changed, and checks for errors first. Keep your own full copy anyway, especially while real-radio checks are being finished.


### Do I still need Sentinel?

For updating the scanner's firmware and its HomePatrol database, yes. SDS Studio reads the database Sentinel puts on the card but does not download it.


### Can I use SDS Studio and Sentinel on the same card?

Yes, but not at the same time. Close one before opening the card in the other.


### Does it need the internet?

No. Only map pictures, update checks, RadioReference imports and phone alerts on the public ntfy server use it.


### Can I listen to my SDS100 through the computer?

No. The SDS100 has no network port; network audio is SDS200 only.


### Can I use the Live tab and the station server at the same time?

Not on the same serial port. Over the network, avoid it too: commands from two programs can confuse each other, and the SDS200 sends audio to only one listener.


### Where is my history kept, and how do I back it up?

In `activity.db` in your settings folder (Chapter 14). Close SDS Studio and copy the whole settings folder.


### Why do some features say “Not yet confirmed on a real radio”?

Uniden's documents leave some details out or garble them. SDS Studio makes a careful best reading, tests it with simulated scanners, and labels it honestly until it has been checked against real SDS100 and SDS200 radios.


## Getting Help

- Write down the exact words in the status line or error, what you clicked, your SDS Studio version (**Preferences → Updates**), and your scanner model and firmware (**Live** status card or `sds status`).
- Report problems on the project's GitHub page, https://github.com/KE4CON/SdsStudio — the releases page is https://github.com/KE4CON/SdsStudio/releases.
- Never post your access token, ntfy topic, MQTT password or RadioReference password.


# 18. Glossary

*Every term and abbreviation used in this manual, in plain words.*

> **In a nutshell** — Terms are grouped into four tables and sorted alphabetically inside each. Abbreviations are spelled out in full.


## Scanner and Radio Terms

| Term | Meaning |
| --- | --- |
| **AGC** | Automatic Gain Control. Evens out loud and quiet audio. |
| **AM** | Amplitude Modulation. Used mainly by aircraft. |
| **Attenuator** | A setting that weakens incoming signals, to help near very strong transmitters. |
| **Avoid** | Tell the scanner to skip a channel, department, system or range. *Temporary* avoid lasts until the scanner is turned off. |
| **Channel** | One frequency (conventional) or one talkgroup (trunked) the scanner can stop on. |
| **Close Call** | A scanner feature that finds strong signals from transmitters very close to you. |
| **Control channel** | The frequency a trunked site uses to tell radios which frequency to use for each conversation. |
| **Conventional system** | Radios that talk on fixed frequencies. |
| **CTCSS** | Continuous Tone-Coded Squelch System: a low tone sent with a transmission; the scanner plays the channel only when it hears it. |
| **DCS** | Digital-Coded Squelch: a digital code that works like CTCSS, written like `D023`. |
| **Delay** | Seconds the scanner waits after a transmission ends before moving on. |
| **Department** | A group of channels or talkgroups inside a system, such as “Fire” or “Sheriff”. |
| **Discovery** | A scanner feature that listens to a range or system and logs what it hears. |
| **DMR** | Digital Mobile Radio, a digital radio standard. MOTOTRBO is Motorola's version. |
| **DND** | Do Not Disturb: check priority or Close Call only when nothing else is playing. |
| **EDACS** | Enhanced Digital Access Communications System, a trunking standard. |
| **FM / NFM / WFM / FMB** | Frequency Modulation; Narrow FM (most two-way radio); Wide FM; FM Broadcast. |
| **Hit** | One transmission the scanner received. |
| **Hold** | Make the scanner stay on the current channel, department or system. |
| **IFX** | IF exchange: the scanner shifts its internal (intermediate) frequency to avoid interference it causes itself. |
| **LCN** | Logical Channel Number: the number a trunked system gives each of its frequencies. |
| **LTR** | Logic Trunked Radio, an older trunking standard. |
| **MHz** | Megahertz: millions of cycles per second. Scanner frequencies are given in MHz, such as `154.4150`. |
| **NAC** | Network Access Code: a code on P25 transmissions, like a digital CTCSS. |
| **NXDN** | A digital radio standard. |
| **Number tag** | A number (0–99 for systems, 0–999 for channels and talkgroups) you type on the scanner to jump straight to that item. |
| **P25** | Project 25, the most common digital public-safety radio standard. Phase I and Phase II (TDMA) versions exist. |
| **Priority channel** | A channel the scanner checks often, even while listening to another. |
| **Quick key** | A number (0–99) on the scanner's keypad that turns a list, system or department on or off. |
| **Range (location)** | How far, in miles, a department or site is heard; the scanner uses it with your location. |
| **Rig** | A ham radio transceiver. |
| **SAME** | Specific Area Message Encoding: how NOAA weather radio targets alerts by county code. |
| **Service type** | A channel's category, such as Law Dispatch or Fire-Tac. The scanner can mute whole types. |
| **Site** | One tower or group of towers of a trunked system, with its own frequencies. |
| **Squelch** | The level a signal must reach before audio plays. |
| **System** | One radio system in a favorites list: conventional or trunked. |
| **TDMA** | Time-Division Multiple Access: two voice paths sharing one frequency (P25 Phase II, DMR). |
| **TGID** | Talkgroup ID: the number a trunked system uses for a talkgroup. |
| **Tone-out** | A two-tone page used to alert fire and EMS stations. |
| **Trunked system** | A system where conversations (talkgroups) are given a free frequency for each transmission by a control channel. |
| **Unit ID** | The number of the individual radio that is talking, when the system sends it. |
| **Waterfall** | A moving picture of signals: frequency across, time down, color for strength. |


## Card and File Terms

| Term | Meaning |
| --- | --- |
| **app_data.cfg** | A file the scanner builds from your programming. SDS Studio deletes it after saving, as Uniden requires; the scanner rebuilds it. |
| **BCDx36HP** | The folder on the card that holds all of the scanner's data. |
| **CSV** | Comma-Separated Values: a plain spreadsheet file. |
| **discvery.cfg** | The card file holding Discovery sessions (spelled this way by Uniden). |
| **f_list.cfg** | The card's index of favorites lists. |
| **Favorites list** | A named collection of systems you want to scan. Stored as a `.hpd` file in `favorites_lists`. |
| **FIPS code** | A six-digit county code used by SAME weather alerts, such as `017111`. |
| **HPDB** | HomePatrol Database: Uniden's database of radio systems on the card, in the `HPDB` folder. |
| **.hpd** | The file type for favorites lists and database files. |
| **Mass Storage** | The scanner's USB mode that makes its card appear on your computer like a USB drive. |
| **microSD card** | The small memory card inside the scanner that holds all its programming. |
| **profile.cfg** | The card file holding the scanner's own settings. |
| **SdsStudio_backups** | The folder SDS Studio creates beside `BCDx36HP` for its automatic backups. |
| **Sentinel** | Uniden's own programming software for these scanners. |


## Computer and Network Terms

| Term | Meaning |
| --- | --- |
| **Access token** | The long password the station server's web remote asks for. |
| **Broker** | The program that passes MQTT messages, usually Mosquitto in Home Assistant. |
| **GitHub** | The website where SDS Studio's code and releases are published. |
| **Hamlib / rigctld** | Free software that controls ham radios; `rigctld` is the part that accepts tuning commands over the network. |
| **Home Assistant** | A popular home-automation system. |
| **HTTPS / TLS** | Encrypted web and network connections. TLS is Transport Layer Security. |
| **IP address** | A device's address on a network, such as `192.168.1.50`. |
| **MQTT** | A lightweight messaging system used by Home Assistant and many smart-home devices. |
| **ntfy** | A free phone app and service for push notifications, organized by topic. |
| **OSM / OpenStreetMap** | A free world map made by volunteers; SDS Studio's map pictures come from it. |
| **Port (network)** | A numbered door on a computer for one service, such as 8536 for the web remote or 50536 for SDS200 control. |
| **Port (serial)** | The name of a USB serial connection, such as `COM3` or `/dev/ttyACM0`. |
| **RTSP / RTP** | Real Time Streaming Protocol and Real-time Transport Protocol: how the SDS200 streams audio. |
| **Serial (USB mode)** | The scanner's USB mode for live control. |
| **SQLite** | A database kept in a single file; used for the activity history. |
| **Terminal** | A window where you type commands (PowerShell on Windows, Terminal on Mac and Linux). |
| **UDP** | User Datagram Protocol: a simple way of sending short network messages, used for SDS200 control. |
| **VPN** | Virtual Private Network: a secure way to reach your home network from elsewhere. |
| **Whisper** | A speech-recognition engine that runs on your own computer. |


## SDS Studio Terms

| Term | Meaning |
| --- | --- |
| **Activity database** | The `activity.db` file where every hit is logged. |
| **Bulk Edit** | The Program-tab box that changes one setting on many channels and talkgroups at once. |
| **Clipboard** | Where **Cut** and **Copy** keep items until you **Paste** them. SDS Studio also puts a copy on your computer's clipboard. |
| **Import report** | The summary shown after an import, listing skipped rows, warnings and notes. |
| **Quick-key space** | A set of quick keys that must not clash: the favorites lists, the systems of one list, or the departments and sites of one system. |
| **Rule** | An alert setting: what to match, when, and where to send it. |
| **sds** | SDS Studio's command-line tool. |
| **Station server** | `sdsstudio-server`, the no-window program that runs scanners and the web remote. |
| **Status line** | The sentence at the bottom of each tab describing the last thing that happened. |
| **Toggle button** | A button that switches ON and OFF and says which on its face. |
| **Undo history** | The list of edits **Undo** can take back: up to 100 per favorites list, cleared when another tab changes that list. |
| **Validate** | SDS Studio's check of a list against Uniden's rules before saving. |
| **Web remote** | The phone and tablet page served by the station server. |


# 19. Keyboard Shortcuts

*Every key that does something special in SDS Studio, plus the standard keys that work everywhere.*

> **In a nutshell** — SDS Studio is mostly clicked, so it has only a few special keys. On the Program tab, **Ctrl+Z** undoes a list edit, **Ctrl+Y** redoes it, **Ctrl+X**, **Ctrl+C** and **Ctrl+V** cut, copy and paste channels and departments, and **Delete** deletes the selection. **Enter** runs a Database name search, the **+**, **−** and arrow keys zoom and move the Map (click the map first), and **Ctrl+C** stops `sds monitor`. The standard keys — **Tab** to move between boxes, **Space** to press the focused button — work everywhere. There are no menu-bar shortcuts such as Ctrl+S in this version.


## Keys That Work Everywhere

| Key | What it does |
| --- | --- |
| **Tab** / **Shift+Tab** | Move to the next or previous box or button. Also *commits* the Program tab's frequency, tone and number-tag boxes, which take effect when you leave them. |
| **Space** or **Enter** | Press the focused button, or switch the focused toggle button. |
| **Enter** / **Esc** in the **Unsaved changes** window | **Enter** chooses **Save** (unless you moved to another button with **Tab**); **Esc** chooses **Cancel**, which keeps everything as it was. |
| **Up** / **Down** arrows | Move through a list, or change the choice in a focused drop-down list. |
| **Ctrl+C**, **Ctrl+V**, **Ctrl+X**, **Ctrl+A** (Command on a Mac) | Copy, paste, cut and select all inside a text box. On the Program tab, outside a text box, they act on list items (see below). |
| **Ctrl+Z** (Command+Z on a Mac) | Inside a text box: undo typing. On the Program tab, outside a text box: undo the last list edit (see below). |


## Program Tab

These keys work anywhere on the Program tab **except while the cursor is in a text box** — there they edit the text instead, so typing can never undo, cut or delete list items by accident. Click the tree or the channel list first. On a Mac, use **Command** instead of **Ctrl**. The editing tools themselves are explained in Chapter 4.

| Key | Where | What it does |
| --- | --- | --- |
| **Ctrl+Z** | Program tab | **Undo**: takes back the last edit to the list on screen. Same as the **Undo** button. |
| **Ctrl+Y** or **Ctrl+Shift+Z** | Program tab | **Redo**: puts back what you undid. |
| **Ctrl+X** | Program tab | **Cut** the selected items (channels, or departments, sites and systems — whichever list you clicked last). |
| **Ctrl+C** | Program tab | **Copy** the selected items. |
| **Ctrl+V** | Program tab | **Paste** into the selected department, system or list. |
| **Delete** | The **Systems and departments** tree or the channel list, after clicking in it | Deletes every selected item. **Undo** brings them back. |
| **Ctrl+A** | The channel list | Selects every channel or talkgroup shown, which opens **Bulk Edit**. |
| **Ctrl-click** / **Shift-click** | Tree and channel list | Select several items, or a run of items. |

Use **Tab** to leave the **Freq / TGID**, **Tone / NAC** and **Number tag** boxes so your change takes effect. There is no keyboard shortcut for **Save to card**; click the button.


## Database Tab

| Key | Where | What it does |
| --- | --- | --- |
| **Enter** | In the **Name contains** box | Runs the search, the same as clicking **Search**. |


## Map Tab

Click once on the map so it has the keyboard focus, then:

| Key | What it does |
| --- | --- |
| **+** (either the main keyboard or the number pad) | Zoom in. |
| **−** (either the main keyboard or the number pad) | Zoom out. |
| **Left**, **Right**, **Up**, **Down** arrows | Move the map a little in that direction. |


## Command-Line Tool and Station Server

| Key | Where | What it does |
| --- | --- | --- |
| **Ctrl+C** | `sds monitor` | Stops monitoring, disconnects, and prints **Stopped.** |
| **Ctrl+C** | `sdsstudio-server` run by hand in a terminal | Stops the server cleanly. (When it runs as a service, use `sudo systemctl stop sdsstudio-server` instead.) |
| **Up** arrow | Any terminal | Brings back the last command so you can run it again. |


## Mouse Actions Worth Knowing

| Action | Where | What it does |
| --- | --- | --- |
| Mouse wheel | Map | Zoom in and out around the pointer. |
| Drag | Map | Move the map. |
| Drag the edge of the orange circle | Map | Change the selected item's range. |
| Click | Map, in **Set location here** mode | Places the selected item. |
| Drag the gap between columns | Program, Database, Map, Scanner Settings, Activity (Hits) | Makes one column wider. |
| Drag the gap above the panel tabs | Live | Gives more room to **Recent hits** or to the panels. |
| Hover | Everywhere | Shows a short tip for buttons and many labels; shows exact values on Activity charts. |
| Click the arrow beside a system | Database results | Opens or closes its departments and sites. |


# 20. Menu and Navigation Reference

*Every tab, inner tab, toolbar button, menu and window in SDS Studio, and where in this manual each is explained.*

> **In a nutshell** — SDS Studio has no menu bar. Everything is reached from the eight tabs across the top, their inner tabs, the toolbar of each tab, and four drop-down buttons on the Program tab: **Import ▾**, **Export ▾**, **Sort ▾** and **Number tags ▾**. Use this chapter to find any control by name.


## The Main Window

| Item | Where | Chapter |
| --- | --- | --- |
| Window title **SDS Studio — SDS100 / SDS200** | Title bar | 2 |
| Update bar: **Download**, **Dismiss** | Top, only when an update exists | 2, 14 |
| Tabs: **Program**, **Database**, **Map**, **Scanner Settings**, **Live**, **Activity**, **Alerts**, **Preferences** | Top row | 2 |


## Program

| Area | Controls | Chapter |
| --- | --- | --- |
| Toolbar | **Open SD card…**, **Validate**, **Save to card**, **Import CSV…**, **Export CSV…**, **Import ▾**, **Export ▾**, card path | 3, 6 |
| **Import ▾** menu | **From CHIRP (CSV file)…**, **From an ICS 205 radio plan (CSV file)…**, **From RadioReference…** | 6 |
| **Export ▾** menu | **ICS 205 radio plan (CSV or printable form)…** | 6 |
| Editing toolbar (second row) | **Undo**, **Redo**, **Cut**, **Copy**, **Paste**, **Sort ▾**, **Number tags ▾**, **Avoid**, **Unavoid**, **Selected: …**, **Clipboard: …** | 4 |
| **Sort ▾** menu | **By name (A to Z)**, **By name (Z to A)**, **By frequency (low to high)**, **By frequency (high to low)**, **By TGID (low to high)**, **By TGID (high to low)** | 4 |
| **Number tags ▾** box | **Renumber channels and talkgroups**: **First number**, **Step**, **Renumber**; **Duplicate number tags** | 4 |
| **Favorites lists** | List of lists, **Name for new item**, **New list** | 3 |
| **Systems and departments** | Tree, **+ Conventional**, **+ Trunked**, system-type list, **+ Department**, **+ Site**, **Delete** | 3 |
| Right-hand inner tabs | **Channels**, **Quick Keys** | 3, 4 |
| **Channels** → **Channels / talkgroups** | Channel list (multi-select), **Frequency (MHz) or TGID**, **+ Add**, **Delete** | 3, 4 |
| Channel editor (one channel selected) | **Name**, **Freq / TGID**, **Mode**, **Tone / NAC**, **Service**, **Delay**, **Avoid: ON/OFF**, **Priority: ON/OFF**, **Number tag** | 3 |
| **Bulk Edit** (two or more selected) | **Setting**, **New value**, **Apply to selection**, allowed values, result list | 4 |
| **Quick Keys** | **Quick-key space** (**Favorites lists (f_list.cfg)**, **Systems in this favorites list**, **Departments and sites in the selected system**), 0–99 grid, **Move '…' to key …**, **Next free key**, **Turn key off**, **Used by the selected key**, **Everything in this space**; **Items selected in the tree:** **Turn their keys off**, **Give each a free key** | 4 |
| Bottom | Problem list, status line | 3 |


## Database

| Area | Controls | Chapter |
| --- | --- | --- |
| Header | **HomePatrol database**, database date and counts, progress bar | 5 |
| **Find systems** → **State / county** | **State**, **County**, **Statewide systems: included / left out** | 5 |
| **Find systems** → **Location** | **Latitude (decimal degrees, north +)**, **Longitude (decimal degrees, east +)**, **Radius (miles)**, **Search in**, **Use the scanner's saved location** | 5 |
| **Find systems** → **Name** | **Name contains**, **Search in** | 5 |
| **Find systems** | **Search** | 5 |
| **Results** | Tree with **Whole system** / **Whole system ✓** and **Pick** / **Picked ✓**; **Pick search matches**, **Clear picks** | 5 |
| **Channels / talkgroups** | **Freq / TGID**, **Name**, **Service** columns | 5 |
| **Add to favorites list** | **Adds to:**, **Merge same-name systems: ON/OFF**, **Add to favorites list**, copy report | 5 |


## Map

| Area | Controls | Chapter |
| --- | --- | --- |
| **Sites and departments** | List of items | 7 |
| Selected item | **Set location here** / **Click the map… (Cancel)**, **Range (miles)**, **Apply**, **Zoom to selected** | 7 |
| Map | **+**, **−**, **⤢**, scale bar, credit | 7 |


## Scanner Settings

| Area | Controls | Chapter |
| --- | --- | --- |
| Toolbar | **Save to card**, **Revert**, **Scanner model:**, card path | 8 |
| **Settings** list | **General**, **Search & Close Call**, **Custom search ranges**, **Close Call**, **Fire tone-out**, **Weather & SAME**, **Location & clock**, **Display & backlight**, **Battery** (SDS100), **Service types**, **Avoid & IFX lists**, **Broadcast screen**, **Discovery sessions** | 8 |
| Tables | **+ Add range**, **+ Add channel**, **+ Add group**, **+ Add session**, **Remove**, row count | 8 |


## Live

| Area | Controls | Chapter |
| --- | --- | --- |
| Connection bar | **USB serial**, port list, **↻**, **Network (SDS200)**, address, **Connect**, **Disconnect**, connection badge | 9 |
| Status card | Model, **● RX**, mode, list, system, department, site, channel, frequency, service type, unit ID, signal, volume/squelch, hold flags | 9 |
| **Control** | **Act on:** **Channel** / **Department** / **System**; **Hold …** / **Release …**, **Avoid (temporary)**, **Resume scan**, **◀ Previous**, **Next ▶**; **Yes, avoid it** / **Cancel** | 9 |
| **Scanner keys** | **Menu**, **Func**, **Avoid key**, **Replay**, **◀ Knob**, **Knob push**, **Knob ▶** | 9 |
| **Recent hits** | **Clear list**; per row **▶ Play**, **Tune rig** | 9, 10, 11 |
| Panel **Audio** | **SDS200 address**, **Listen: OFF** / **Listen: ON**, **Mute: OFF** / **Mute: ON**, **Volume**, **Record each transmission: ON/OFF**, **Recordings folder:** | 10 |
| Panel **Rig link** | **rigctld computer**, **Port**, **Rig link: ON/OFF**, **Follow scanner: ON/OFF**, **Tune rig to scanner now**, **Last result** | 11 |
| Panel **Waterfall** | **Enter waterfall mode**, **Start waterfall** / **Stop waterfall**, **Read band edges**, **Clear**, line count | 11 |
| Panel **Site analysis** | **Mode**, **Site index**, **Use current site**, **Start**, **Pause** / **Resume**, **Clear** | 11 |


## Activity

| Area | Controls | Chapter |
| --- | --- | --- |
| Filters | **Show** (**Today**, **Last 7 days**, **Last 30 days**, **Custom range**), **From**, **To**, **System**, search box, **Refresh** | 12 |
| **Hits** | Hit list, **◀ Newer**, **Older ▶**, details panel with **▶ Play** and **■ Stop** | 12 |
| **Reports** | **Measure by** (**Number of transmissions**, **Total airtime**), charts, **By system** | 12 |
| **Unit names** | **Export names to favorites list…**; **Export unit names** box with **Names heard on system**, **Into trunked system**, **Export**, **Cancel**; per row **Name** and **Save** | 12 |


## Alerts

| Area | Controls | Chapter |
| --- | --- | --- |
| **Rules** | Rule list with **On** / **Off**; **Add rule**, **Delete rule**, **Save rules**, **Undo changes**; editor: **Rule name**, **System**, **Department**, **Channel**, **Talkgroup ID (TGID)**, **Frequency**, **Service type**, **Unit ID**, **Trigger**, **Minimum length (seconds)**, **Quiet time after an alert (seconds)**, **Phone priority**, **Tags**, **Phone (ntfy): ON/OFF**, **Home Assistant (MQTT): ON/OFF** | 13 |
| **Phone alerts (ntfy)** | **Phone alerts: ON/OFF**, **Server address**, **Topic**, **Suggest a topic**, **Default priority**, **Access token**, **Username**, **Password**, **Send test notification**, **Save phone settings**, **Last error** | 13 |
| **Home Assistant (MQTT)** | **Home Assistant: ON/OFF**, **Broker address**, **Port**, **Encrypted (TLS): ON/OFF**, **Username**, **Password**, **Scanner name**, **Scanner ID**, **Model**, **Test connection**, **Save Home Assistant settings**, **Last error**, **Base topic**, **Discovery prefix**, **Auto-create sensors: ON/OFF** | 13 |


## Preferences

| Section | Controls | Chapter |
| --- | --- | --- |
| **Activity database** | **Database file**, **Browse…**, **Open folder**, **Reset to defaults** | 14 |
| **Recordings and transcription (SDS200 network audio)** | **Recordings folder**, **Browse…**, **Open folder**, **Maximum size**, **Keep for**, **Transcription: ON/OFF**, **Model file**, **Browse…**, **Language**, **Reset to defaults** | 10, 14 |
| **Map tiles** | **Download map tiles: ON/OFF**, **Tile server**, **Reset to defaults** | 14 |
| **Updates** | **Check automatically: ON/OFF**, **Check now**, **Reset to defaults** | 14 |
| **RadioReference** | **Username**, **Forget saved password and app key**, **Reset to defaults** | 14 |
| **Where SDS Studio keeps its settings** | **Settings file**, **Secrets file**, **Open settings folder** | 14 |
| Bottom | **Save**, **Undo changes**, **Save and disconnect** / **Don't save** | 14 |


## Windows That Open From the Program Tab

| Window title | Controls | Chapter |
| --- | --- | --- |
| **Select the scanner's SD card (or its BCDx36HP folder)** | Your computer's folder picker | 3 |
| **Unsaved changes** (also appears when you close SDS Studio) | Heading **Save your changes?**, the names of the unsaved favorites lists, **Save**, **Don't save**, **Cancel** | 3 |
| **Not saved** (after **Save** in that window was blocked) | The reason, **OK** | 3 |
| **Import channels from CSV** / **Export channels to CSV** | Your computer's file picker | 3 |
| **Import from CHIRP** | **CHIRP file**, **Browse…**, **System name**, **Department name**, **Service type**, **Use transmit tone to receive: ON/OFF**, **Skipped channels → Avoid: ON/OFF**, **Import**, **Close**, **Import report** | 6 |
| **Import ICS 205** | **ICS 205 file**, **Browse…**, **System name**, **Department if blank**, **Import**, **Close**, **Import report** | 6 |
| **Import from RadioReference** | **Username**, **Password**, **App key**, **Remember on this computer: ON/OFF**, **Get an app key…**, **ZIP code**, **Look up**, **Cancel**, **Include encrypted: ON/OFF**, **Copy locations: ON/OFF**, **Select** / **✓ Selected**, **Put them in system**, **Import**, **Close**, **Import report** | 6 |
| **Export ICS 205** | **Which channels**, form fields 1–6, **Save CSV…**, **Save printable form…**, **Close** | 6 |


## The Web Remote

| Area | Controls | Chapter |
| --- | --- | --- |
| Header | **SDS Studio Station**, connection badge | 16 |
| **Access token needed** | **Access token**, **Connect** | 16 |
| Scanner card | **Channel** / **Dept** / **System**, **Hold** / **Release**, **Avoid**, **Scan**, **Next** | 16 |
| **Recent hits** | The last 50 hits | 16 |


# 21. Licenses and Credits

*SDS Studio's own license, the free software it is built on, the data and services it uses, and the people and documents behind it.*

> **In a nutshell** — SDS Studio is free, open-source software under the **GNU General Public License version 3**. Copyright © 2026 James Rospopo, KE4CON. It is built on other free software, each under its own license (listed below). The street map is © OpenStreetMap contributors. Uniden's database on your card belongs to Uniden and is never copied into SDS Studio.


## SDS Studio's License

SDS Studio is released under the **GNU General Public License, version 3** (GPL v3). In plain words: you may use it for any purpose, study and change its source code, and share copies, changed or not. If you share a changed version, you must share it under the same license and make its source code available. SDS Studio comes with **no warranty**. The full license text is in the `LICENSE` file that comes with the source code.

Copyright © 2026 James Rospopo, KE4CON.


## Software SDS Studio Is Built On

These packages are included in SDS Studio. Their licenses were read from each package's own published information.

| Software | What it does in SDS Studio | License |
| --- | --- | --- |
| **.NET** and **ASP.NET Core** (Microsoft) | The platform the app, the `sds` tool and the station server run on; the station server's web server. | MIT |
| **Avalonia** | The windows, buttons and lists of the desktop app, on every operating system. | MIT |
| **Avalonia.Fonts.Inter** | The Inter typeface used in the app. | MIT (package) |
| **CommunityToolkit.Mvvm** | Connects the app's screens to its logic. | MIT |
| **System.IO.Ports** | USB serial connections to the scanner. | MIT |
| **Microsoft.Data.Sqlite** | Reads and writes the activity database. | MIT |
| **SQLitePCLRaw** (with SQLite) | The SQLite database engine itself. | Apache-2.0 |
| **MQTTnet** | Talks to your MQTT broker for Home Assistant. | MIT |
| **NAudio** and **NAudio.Wasapi** | Plays SDS200 audio on Windows. | MIT |
| **Whisper.net** | Runs the Whisper speech-recognition engine for transcription. | MIT |

SDS Studio also works with programs you install yourself, under their own licenses: **SoX** (audio on a Mac), **aplay** from ALSA (audio on Linux), **Hamlib** and its `rigctld` (rig link), and the **ntfy** phone app. Whisper model files you download are covered by their publishers' terms.


## Map Data

Map pictures come from **OpenStreetMap**, © OpenStreetMap contributors, and are shown with that credit on the map at all times. SDS Studio follows the OpenStreetMap tile usage policy: it identifies itself, keeps a local copy of each tile for at least seven days, and never downloads ahead of what you look at. If you choose another tile server on the Preferences tab, follow that server's terms.


## Uniden Documents and Data

- SDS Studio's card and remote-control features follow Uniden's published **SDS100/SDS150/SDS200 File Specification** (version 2.00) and **SDS100/SDS200 Remote Command Specification** (version 1.02), and Uniden's published RTSP audio trace for the SDS200.
- The **HomePatrol database** on your card is Uniden's. SDS Studio reads it from your card only; it is never included in SDS Studio, its installers or its source code.
- **Sentinel** is Uniden's own programming software and is not part of SDS Studio.


## Outside Services

| Service | Used for | Note |
| --- | --- | --- |
| **RadioReference.com** | The **From RadioReference…** import. | Requires your own Premium Subscription and app key; follow RadioReference's terms. |
| **ntfy.sh** | Phone alerts on the public server. | Free public service; you can run your own ntfy server instead. |
| **GitHub** | Update checks and downloads. | SDS Studio only asks whether a newer release exists. |
| **OpenStreetMap tile servers** | Map pictures. | See **Map Data** above. |

Some of SDS Studio's automated tests use small sample files adapted from the **dsd-neo** project, which is licensed under the GPL version 3 or later and is credited in those test files. They are not part of the installed program.


## Trademarks

Product and company names in this manual — including Uniden, SDS100, SDS200, HomePatrol, Sentinel, RadioReference, Home Assistant, Motorola, MOTOTRBO and Hytera — may be trademarks of their respective owners. SDS Studio is an independent project and is not made, endorsed or supported by Uniden or any of these companies.


## Author

SDS Studio is written and maintained by **Jim, KE4CON**. Feedback, bug reports and contributions are welcome on the project's GitHub page, https://github.com/KE4CON/SdsStudio.

73 de KE4CON.
