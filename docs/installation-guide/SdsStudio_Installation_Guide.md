# SDS Studio Installation Guide

*Install the app, connect your SDS100 or SDS200, and set up every option — step by step, in plain language.*

*Generated December 27, 2026 · Markdown is the living source of truth.*


---


# 1. Before You Start

*What SDS Studio is, which scanners and computers it works with, what you need, and the one safety rule.*

> **In a nutshell** — Open one window on your computer (**PowerShell** on Windows, **Terminal** on a Mac, Linux, or Raspberry Pi), paste **one command**, and press **Enter** at every question to accept the answer already filled in. The command downloads SDS Studio, checks the download, and installs it. Then plug your scanner in with its USB cable, choose **Mass Storage** on the scanner's screen, and click **Open SD card…** in SDS Studio. Before you change anything, copy the whole SD card to your computer. That is the whole job. Every step is spelled out below, click by click.

> **Which computers can install it today.** — The first **test release**, 0.9.0-beta.1, is for **Raspberry Pi and Linux only**. The Windows and Mac installers are not published yet: they will be added in a later release, once they are signed. Until then the Windows and Mac commands in this guide find nothing to download and stop. The Linux and Raspberry Pi command below ends with the test release's number, so copy the whole line.


## The Whole Install on One Page

If you only read one part of this guide, read this one. Find your computer below, open the window named, paste the command underneath it, and press **Enter** (on a Mac, **Return**). Each chapter that follows explains that command in full, shows you exactly what you will see, and tells you what to do if something goes wrong.

**Windows 10 or 11** — open **PowerShell** and paste:

```
irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1 | iex
```

**Mac (macOS 12 or newer)** — open **Terminal** and paste:

```
curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash
```

**Linux PC or Raspberry Pi** — open **Terminal** and paste:

```
curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 0.9.0-beta.1
```

> **Prefer to click through an installer instead?** — That works too. Every chapter also has a clearly marked **by hand** section: you download one file from the releases page and double-click it. The one-command way is recommended because it picks the right file for you and checks that the download is not damaged.


## What SDS Studio Is

SDS Studio is a free program for your computer that programs and controls a Uniden SDS100 or SDS200 scanner. It does two jobs that used to take two different programs:

- **Programming.** It opens the scanner's **microSD card** (the small memory card inside the scanner that holds all your favorites lists) and lets you add, change, and delete systems, departments, channels, and talkgroups. Before it saves anything, it checks your work for mistakes and makes a backup copy.
- **Live control.** While the scanner is running, SDS Studio shows what it is hearing, lets you hold or skip a channel, press the scanner's keys from your computer, and keeps a log of every transmission it hears.

There is also an optional **station server** for a Raspberry Pi. It sits next to the scanner with no screen or keyboard, and lets you watch and control the scanner from the web browser on your phone or tablet. Chapter 5 covers it.

> **Jargon, in plain words.** — A **favorites list** is a named group of the things you want your scanner to listen to. The scanner's own word for one group of radio users (a police department, a fire department) is a **department**. A **channel** is one frequency; a **talkgroup** is one group of users on a digital trunked radio system. You do not need to understand any of this to install SDS Studio.


## The Two Scanners It Supports

SDS Studio supports exactly two scanners, and only these two. This is on purpose: these are the scanners that can be properly tested against real hardware, so what the program does to them is trustworthy.

| Scanner | What it is | How SDS Studio can reach it |
| --- | --- | --- |
| Uniden **SDS100** | The handheld model, with a built-in battery. | SD card (programming) and USB cable (live control). |
| Uniden **SDS200** | The desktop or mobile model, with a network (Ethernet) jack on the back. | SD card (programming), USB cable (live control), and your home network (live control and audio). |

> **Other Uniden scanners are not supported.** — Some other Uniden scanners (for example the SDS150, BCD436HP, and BCD536HP) use similar files, but SDS Studio has **not** been tested with them and does not claim to support them. Please do not use it on those scanners.


## The Three Ways It Talks to Your Scanner

You will hear about these three connections all through this guide. Chapter 6 covers each one in detail.

| Connection | What it is for | Which scanners |
| --- | --- | --- |
| **SD card** (USB cable in **Mass Storage** mode, or a card reader) | Programming: opening and saving your favorites lists. The card shows up on your computer like a USB thumb drive. | SDS100 and SDS200 |
| **USB serial** (USB cable in **Serial Port** mode) | Live control: seeing what the scanner hears, holding channels, pressing keys. | SDS100 and SDS200 |
| **Network** (an Ethernet cable from the scanner to your router) | Live control from anywhere in the house, plus listening to the scanner's audio. | SDS200 only |

> **One cable, two jobs, one at a time.** — Each time you plug in the USB cable, the scanner asks whether you want **Mass Storage** or **Serial Port**. Mass Storage is for programming the card; Serial Port is for live control. You cannot do both at the same moment over the USB cable. To switch, unplug the cable and plug it back in, and answer the question the other way.


## What You Need

Gather these before you begin. This is the shopping list; every item is explained in the chapters that follow.

- **An SDS100 or SDS200 scanner**, with its microSD card inside (both scanners ship with one installed).
- **The USB cable that came with the scanner.** The scanner end is a small **USB Mini-B** plug; the computer end is the standard flat **USB-A** plug. If your computer only has the small oval **USB-C** sockets, use a USB-C-to-USB-A adapter or a USB-C-to-Mini-B cable. Make sure it is a **data** cable — some cheap cables only charge.
- **A computer** running Windows, macOS, or Linux, or a Raspberry Pi (see the next table).
- **Free disk space.** The program carries its own copy of Microsoft's .NET runtime, so allow a few hundred megabytes for it, plus room for a full copy of your SD card (the card's size is the most it can take) and any audio recordings.
- **An internet connection** while you install. After that, programming and live control work with no internet at all. (The **Map** tab downloads map pictures when you use it, and the RadioReference and RepeaterBook imports need it.)
- **For PDF copies of an ICS 214 Activity Log (optional):** the free **LibreOffice** office suite. Without it, SDS Studio still saves the printable form, and your web browser can print it to PDF.
- **For an SDS200 on your network (optional):** an Ethernet cable from the back of the SDS200 to your router or network switch.
- **For the phone/tablet station (optional):** a Raspberry Pi 4 or Pi 5 with at least 2 GB of memory and a 32 GB or larger microSD card (an **A2**-rated card is faster).


## Which Computers It Runs On

SDS Studio is a 64-bit program. It does not run on 32-bit systems. Here is exactly what it supports.

| Computer | Minimum version | Notes |
| --- | --- | --- |
| Windows | Windows 10 or Windows 11, 64-bit | Built for regular Intel/AMD PCs. Windows-on-ARM PCs run it through Windows' built-in x64 emulation. |
| Mac | macOS 12 (Monterey) or newer | Separate downloads for **Apple Silicon** (M1, M2, M3, M4) and **Intel** Macs. The one-command setup picks the right one. |
| Linux | 64-bit Debian, Ubuntu, Linux Mint, Fedora, RHEL, or openSUSE | Intel/AMD (x86_64) or 64-bit ARM (aarch64). |
| Raspberry Pi | Raspberry Pi OS **(64-bit)** | Pi 4 or Pi 5. 2 GB of memory is the minimum; a Pi 5 with 8 GB is recommended if you will use speech-to-text transcripts. |

> **Raspberry Pi: it must be the 64-bit system.** — The 32-bit version of Raspberry Pi OS will not run SDS Studio, even on a Pi 4 or Pi 5. The setup command checks this and stops with a clear message if it finds the 32-bit system. Chapter 5 shows how to install the 64-bit one.


## The One Safety Rule: Keep a Copy of Your SD Card

Your scanner's microSD card may hold hours of careful programming. It is your only working copy. SDS Studio is built around protecting it:

- **It never changes a file you have not edited.** Anything it does not understand is kept exactly as it was.
- **It checks your work before saving.** If it finds an error, it refuses to save until you fix it.
- **It backs up automatically before every save.** The first time you save after opening a card, it copies the whole `favorites_lists` folder into a new folder named `SdsStudio_backups` on the card, right beside the scanner's own `BCDx36HP` folder. Each backup gets the date and time in its name, for example `SdsStudio_backups/favorites_lists_20261018_143005`.

> **The automatic backup lives on the same card.** — If the card itself is lost, damaged, or accidentally erased, the automatic backup goes with it. So before you change anything the first time, **copy the entire SD card to a folder on your computer** (Chapter 6 shows how). Do it again every so often. That copy is the backup that saves you if anything goes wrong.


## How to Use This Guide

Read Chapter 1 (this one), then go straight to the chapter for your computer: **Chapter 2** for Windows, **Chapter 3** for a Mac, **Chapter 4** for a Linux PC, or **Chapter 5** for a Raspberry Pi station. Then read **Chapter 6** to connect your scanner and **Chapter 7** to open your SD card for the first time. **Chapter 8** covers updating and removing SDS Studio, and **Chapter 9** is the troubleshooting chapter: if anything goes wrong, look there first.

Along the way you will see four kinds of colored boxes:

> **IMPORTANT** — Something you must not skip — usually a setting that has to match on both sides.

> **NOTE** — A helpful clarification, or a plain-words explanation of a technical term.

> **TIP** — A shortcut, or a faster way once you are comfortable.

> **WARNING** — Something that can lose your programming or expose your scanner to the internet if you get it wrong.

Shaded boxes marked **SCREENSHOT** show where a picture of the screen will appear in the finished guide; each one describes exactly what it shows, so you can follow along before the pictures are added.

> **About the version numbers in this guide.** — File names and messages in this guide use **1.0.0** (or **v1.0.0**) as the example version. Your copy will show whatever version is current when you download it — for example `SdsStudio-v1.2.0-windows-x64-Setup.exe` instead of `SdsStudio-v1.0.0-windows-x64-Setup.exe`. That is expected. The one-command setups fetch the newest finished version for you, unless the command names a version.


# 2. Installing on Windows

*One command in PowerShell, or a Setup program you double-click — Windows 10 and Windows 11.*

> **Not available yet.** — There is no Windows installer on the releases page yet. The first test release, 0.9.0-beta.1, is for Raspberry Pi and Linux only; the Windows one will follow once it is signed. This chapter describes how it will work. Look at https://github.com/KE4CON/SdsStudio/releases first: when a release there lists a Windows file, these steps apply.

> **In a nutshell** — Open **PowerShell**, paste `irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1 | iex`, and press **Enter**. Press **Enter** again at each question to accept the default. When Windows asks **Do you want to allow this app to make changes to your device?**, click **Yes**. SDS Studio is installed in `C:\Program Files\SDS Studio`, with a shortcut on your Desktop and in the Start menu.


## Step 1: Open PowerShell

**PowerShell** is a window built into every copy of Windows 10 and 11 where you can type commands. You do not need to know anything about it — you will paste one line into it.

1. Click the **Start** button (the Windows logo at the bottom-left or bottom-center of the screen).
2. Type `PowerShell` on your keyboard. You do not need to click anywhere first; the search box fills in by itself.
3. In the list that appears, click **Windows PowerShell**. (If you see **Terminal** or **PowerShell 7** instead, either one works just as well.)
4. A window opens with a dark background and a line that ends in something like `PS C:\Users\Jim>` — with your own user name instead of Jim. This is the **prompt**: it means PowerShell is waiting for you to type.

> _[Figure: The Windows Start menu with 'PowerShell' typed in the search box and 'Windows PowerShell' highlighted at the top of the results, next to a freshly opened PowerShell window showing the PS C:\Users\Jim> prompt]_

> **You do not need 'Run as administrator'.** — Open PowerShell the normal way. The setup asks Windows for permission itself at the one moment it needs it, and Windows shows you a Yes/No box at that point.


## Step 2: Paste the Setup Command

Copy this whole line exactly as shown. The easiest way is to select it in this guide and press **Ctrl+C**.

```
irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1 | iex
```

1. Click once inside the PowerShell window.
2. **Right-click** inside the window — in PowerShell, a right-click pastes. (Pressing **Ctrl+V** also works in newer versions.) The command appears after the prompt.
3. Press **Enter**.

You will see the setup introduce itself and check your computer:

```
SDS Studio setup for Windows - Uniden SDS100 / SDS200 programming and control

==> Checking this PC
  OK: 64-bit Windows (AMD64)

==> Finding the latest SDS Studio
  OK: SDS Studio v1.0.0 (SdsStudio-v1.0.0-windows-x64-Setup.exe)
```

> **Jargon, in plain words.** — `irm` is short for **Invoke-RestMethod**: it downloads the setup script from GitHub. `iex` is short for **Invoke-Expression**: it runs what was downloaded. GitHub is the website where SDS Studio's code and releases are published. The script is plain text you can read first at the same address if you like.


## Step 3: Answer the Questions

The setup asks three questions. Each one shows its default answer in capitals inside square brackets — `[Y/n]` means the default is **Yes**. **Just press Enter** to accept the default for each one.

| The question you see | Default | What it means |
| --- | --- | --- |
| `Download and install SDS Studio v1.0.0? [Y/n]` | Yes | Go ahead and download the installer. Type `n` and press Enter to stop without changing anything. |
| `Install with the recommended settings, without the installer screens? [Y/n]` | Yes | Install quietly into `C:\Program Files\SDS Studio` without clicking through the installer's pages. Type `n` if you want to see the pages (for example, to choose a different folder). |
| `Open SDS Studio now? [Y/n]` | Yes | Start SDS Studio as soon as it is installed. (Only asked when you chose the quiet install.) |

Between the first and second questions the setup downloads the installer and checks it:

```
==> Downloading
  OK: Downloaded 85 MB
  OK: Download checked (SHA-256)
```

The size you see will differ. **Download checked (SHA-256)** means the file matched the fingerprint published with the release, so it arrived complete and undamaged.

After the second question you will see `Windows will ask 'Do you want to allow this app to make changes to your device?' - click Yes.` and Windows dims the screen and shows a **User Account Control** box.

1. Read the box. It names the installer, `SdsStudio-v1.0.0-windows-x64-Setup.exe`. If the build is signed it shows a verified publisher; if it is unsigned it says **Publisher: Unknown** and asks about an app **from an unknown publisher**. Both are expected — see 'The One-Time Security Warnings' below.
2. Click **Yes**.
3. Wait. A quiet install shows nothing while it works; this usually takes under a minute. Then PowerShell continues:

```
  OK: SDS Studio is installed in C:\Program Files\SDS Studio
  The command-line tool is C:\Program Files\SDS Studio\sds.exe

==> All done
  Start SDS Studio from the Start menu or the desktop shortcut.
  If Windows shows 'Windows protected your PC', click 'More info' and then 'Run anyway' (one time only).
  Installation Guide and help: https://github.com/KE4CON/SdsStudio
```

> _[Figure: The User Account Control box for SdsStudio-v1.0.0-windows-x64-Setup.exe with the Yes and No buttons, the Yes button highlighted]_

If you answered Yes to **Open SDS Studio now?**, the SDS Studio window opens. You can close PowerShell now — type `exit` and press **Enter**, or click the **X** at the top-right.


## What the Setup Did

So you know what is on your computer now:

| What | Where |
| --- | --- |
| The program | `C:\Program Files\SDS Studio\SdsStudio.exe` |
| The command-line tool `sds` | `C:\Program Files\SDS Studio\sds.exe` |
| Start menu entries | A folder named **SDS Studio** containing **SDS Studio** and **Uninstall** |
| Desktop shortcut | **SDS Studio** |
| An entry in Windows' app list | **Settings → Apps → Installed apps → SDS Studio**, used to uninstall |
| Your settings (created the first time you run it) | `%APPDATA%\SdsStudio` — for a user named Jim, `C:\Users\Jim\AppData\Roaming\SdsStudio` |

The setup removes the temporary download folder when it finishes. Nothing else on your computer is changed.


## By Hand: the Setup Program

Use this if you would rather not paste a command, or if the command cannot reach the internet from your computer. It installs exactly the same thing.

1. In your web browser, go to **https://github.com/KE4CON/SdsStudio/releases**.
2. The newest release is at the top. Scroll down to the section headed **Assets** (click **Assets** to open it if the list is folded shut).
3. Click **`SdsStudio-v1.0.0-windows-x64-Setup.exe`** (your version number may be newer). Your browser downloads it, usually into your **Downloads** folder.
4. Open **File Explorer**, go to **Downloads**, and double-click **`SdsStudio-v1.0.0-windows-x64-Setup.exe`**.
5. If a blue box says **Windows protected your PC**, click **More info**, then click **Run anyway**. (Explained in the next section.)
6. When the **User Account Control** box asks whether to allow the app to make changes to your device, click **Yes**.
7. The **Welcome to SDS Studio 1.0.0 Setup** page appears. Click **Next**.
8. The **License Agreement** page shows the GNU General Public License. Click **I Agree**.
9. The **Choose Install Location** page shows `C:\Program Files\SDS Studio`. Leave it as is and click **Install**.
10. A progress bar runs for a few moments. When the **Completing SDS Studio 1.0.0 Setup** page appears, leave **Start SDS Studio now** ticked if you want it to open, and click **Finish**.

> _[Figure: The SDS Studio Setup wizard's final page, 'Completing SDS Studio 1.0.0 Setup', with the 'Start SDS Studio now' box ticked and the Finish button]_


## By Hand: the Portable .zip (No Installation)

The portable version runs from a folder without installing anything — handy on a USB stick or a computer where you cannot install programs. It has no Start-menu entry and no uninstaller; to remove it, delete the folder.

1. On the releases page under **Assets**, click **`SdsStudio-v1.0.0-windows-x64.zip`**.
2. In **Downloads**, right-click the `.zip` file and choose **Extract All…**.
3. In the box that appears, the destination is filled in for you (a new folder next to the `.zip` with the same name). Click **Extract**.
4. Open the new folder and double-click **`SdsStudio.exe`**. If **Windows protected your PC** appears, click **More info** then **Run anyway**.


## The One-Time Security Warnings (Unsigned Builds)

**Code signing** is a digital seal that tells Windows who made a program. SDS Studio's Windows builds are set up to be signed automatically once the project's signing account is active. Until then, a download may be **unsigned**. It is the identical program either way — Windows simply cannot confirm the author by itself, so it asks you once.

| What you see | What to do |
| --- | --- |
| A blue box: **Windows protected your PC** — 'Microsoft Defender SmartScreen prevented an unrecognized app from starting.' | Click **More info** (small text under the message). A **Run anyway** button appears. Click **Run anyway**. One time only. |
| A User Account Control box that says **Publisher: Unknown** | Click **Yes**. This is the normal permission box for an unsigned installer. |
| A User Account Control box that shows a verified publisher | Click **Yes**. This is a signed build. |

> **Why you may not see SmartScreen at all.** — SmartScreen mainly checks files that a web browser downloaded. If you used the one-command setup, you may never see the blue box. Either way is fine.

> _[Figure: The 'Windows protected your PC' box before and after clicking More info, with the Run anyway button visible in the second view]_


## Options for the Setup Command

Most people never need these. To pass an option, use this longer form of the command, with the option at the end:

```
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1))) -Yes
```

| Option | What it does |
| --- | --- |
| `-Yes` | Accept every default without asking (a fully quiet install). |
| `-DryRun` | Show what the setup would do, but change nothing. Good for a look before you commit. |
| `-Version 1.2.0` | Install that particular release instead of the newest one. Use the real version number you want. |


## Troubleshooting

- **"ERROR: Could not reach GitHub"** — Your computer could not reach the internet, or a firewall or proxy blocked it. Check that a web page opens in your browser, then run the command again. If it still fails, use **By Hand: the Setup Program** above.
- **"ERROR: SDS Studio needs 64-bit Windows 10 or 11. This PC runs 32-bit Windows."** — SDS Studio cannot run on this computer.
- **"ERROR: The download is damaged (checksum mismatch)."** — The file did not arrive intact. Run the command again; it downloads a fresh copy.
- **"ERROR: The installer stopped (code 2)."** (or any other code) or **"The installer did not start"** — Most often you clicked **No** on the Windows permission box. Run the command again and click **Yes**.
- **Red text mentioning 'irm' or 'Invoke-RestMethod' is not recognized** — You may have typed the command into the old **Command Prompt** (a window whose prompt looks like `C:\Users\Jim>` with no `PS` in front). Close it and open **Windows PowerShell** as in Step 1.
- **The command seems to do nothing for a long time** — The download can take a minute or two on a slow connection. Wait until you see `OK: Downloaded`.
- **"This is a Windows on ARM PC"** — This is only a note, not an error. SDS Studio runs through Windows' built-in emulation.

With SDS Studio installed, go to **Chapter 6** to connect your scanner.


# 3. Installing on macOS

*One command in Terminal, or a disk image you drag into Applications — Apple Silicon and Intel Macs, macOS 12 or newer.*

> **Not available yet.** — There is no Mac installer on the releases page yet. The first test release, 0.9.0-beta.1, is for Raspberry Pi and Linux only; the Mac one will follow once it is signed. This chapter describes how it will work. Look at https://github.com/KE4CON/SdsStudio/releases first: when a release there lists a Mac file, these steps apply.

> **In a nutshell** — Open **Terminal**, paste `curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash`, and press **Return**. Do **not** put `sudo` in front. Press **Return** at each question to accept the default. SDS Studio lands in your **Applications** folder and opens. If macOS says it cannot be opened, approve it once (this chapter shows exactly how) and it opens normally from then on.


## Apple Silicon or Intel?

There are two Mac downloads. The one-command setup works out which one you need by itself, so you only need this if you install by hand.

1. Click the **Apple menu** (the apple at the top-left of the screen).
2. Choose **About This Mac**.
3. If the window says **Chip: Apple M1** (or M2, M3, M4…), you have **Apple Silicon** — use the file ending in **`macos-arm64.dmg`**.
4. If it says **Processor:** followed by an **Intel** model, you have an **Intel** Mac — use the file ending in **`macos-x64.dmg`**.
5. While you are there, check the **macOS** version line. SDS Studio needs **macOS 12 (Monterey) or newer**.


## Step 1: Open Terminal

**Terminal** is a built-in Mac app where you can type commands. You will paste one line into it.

1. Press **Command (⌘) + Space** together. The **Spotlight** search bar appears in the middle of the screen.
2. Type `Terminal`.
3. Press **Return**. A window opens with a line ending in `%` or `$` — for example `jim@Jims-MacBook ~ %`. This is the **prompt**: Terminal is waiting for you to type.

> _[Figure: Spotlight search with 'Terminal' typed and the Terminal app highlighted, next to a new Terminal window showing the jim@Jims-MacBook ~ % prompt]_


## Step 2: Paste the Setup Command

Copy this whole line exactly as shown (select it and press **Command + C**):

```
curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash
```

1. Click inside the Terminal window.
2. Press **Command + V** to paste. The command appears after the prompt.
3. Press **Return**.

> **Do not add sudo.** — The Mac setup must run as you, not as the administrator. If you type `sudo` in front, it stops with **Please run this WITHOUT sudo**. It asks for your Mac password by itself only if it needs it (for the optional command-line tool).

You will see it check your Mac and find the newest release:

```
SDS Studio setup for macOS — Uniden SDS100 / SDS200 programming and control

==> Checking this Mac
  OK: macOS 15.1 on Apple Silicon

==> Finding the latest SDS Studio
  OK: SDS Studio v1.0.0 (SdsStudio-v1.0.0-macos-arm64.dmg)
```

Your own macOS version and chip will show instead of the example above.


## Step 3: Answer the Questions

Each question shows its default in capitals in square brackets: `[Y/n]` means **Yes**, `[y/N]` means **No**. **Press Return** to accept each default.

| The question you see | Default | What it means |
| --- | --- | --- |
| `Install SDS Studio v1.0.0 into /Applications? [Y/n]` | Yes | Put SDS Studio in your Applications folder. If you are not allowed to write there, it uses your personal Applications folder instead and tells you so. |
| `SDS Studio is already installed. Replace it with v1.0.0? (your settings are kept) [Y/n]` | Yes | Shown instead of the question above when SDS Studio is already there — this is how you update. Your settings are not touched. |
| `Also add the "sds" command-line tool to Terminal? (asks for your Mac password) [y/N]` | No | Optional. Type `y` and press Return if you want to type `sds` commands in Terminal. It asks for your Mac login password; as you type it, nothing appears on the screen — that is normal. Press Return when done. |
| `Open SDS Studio now? [Y/n]` | Yes | Start SDS Studio as soon as it is installed. |

In between, the setup downloads, checks, and installs:

```
==> Downloading
  OK: Download checked (SHA-256)

==> Installing
  OK: SDS Studio is in /Applications

==> All done
  Find SDS Studio in Launchpad or your Applications folder.
  Installation Guide and help: https://github.com/KE4CON/SdsStudio
```

**Download checked (SHA-256)** means the file matched the fingerprint published with the release. If SDS Studio was running, the setup closes it before replacing it. You can close Terminal when you see **All done**.


## The First Time You Open SDS Studio (Unsigned Builds)

Apple **signing and notarization** is a seal that tells your Mac who made a program. SDS Studio's Mac builds are set up to be signed automatically once the project's Apple Developer account is active; until then, the Mac downloads are **unsigned**. It is the identical program either way. macOS just asks you to approve it once.

If SDS Studio opens normally, skip this section. If macOS shows a message that **SDS Studio** cannot be opened because Apple cannot check it for malicious software, do this:


### On macOS 12, 13, or 14

1. Click **OK** (or **Done**) to close the message.
2. Open **Finder** and click **Applications** in the left sidebar.
3. Find **SDS Studio**. **Right-click** it (or hold **Control** and click it) and choose **Open**.
4. The message appears again, this time with an **Open** button. Click **Open**.
5. SDS Studio starts. macOS remembers your choice; from now on it opens with a normal double-click.


### On macOS 15 (Sequoia) or newer

Apple removed the right-click shortcut in macOS 15. Use System Settings instead:

1. Click **Done** to close the message. (Do not click **Move to Trash**.)
2. Click the **Apple menu** → **System Settings**.
3. Click **Privacy & Security** in the left sidebar.
4. Scroll down to the **Security** section. You will see a line saying **SDS Studio** was blocked, with an **Open Anyway** button. Click **Open Anyway**.
5. macOS asks you to confirm and may ask for your Mac password. Confirm.
6. SDS Studio starts. From now on it opens with a normal double-click.

> _[Figure: System Settings > Privacy & Security, scrolled to the Security section, showing the message that SDS Studio was blocked and the Open Anyway button]_

> **The Open Anyway button only appears after you try once.** — If you do not see **Open Anyway** in Privacy & Security, double-click SDS Studio in Applications first (so macOS blocks it and records that), then go back to **Privacy & Security**.

> **If you used the one-command setup.** — Because the setup downloads the file itself rather than through a web browser, you may never see this message at all. Either way is fine.


## By Hand: the .dmg Disk Image

Use this if you would rather not paste a command.

1. In your web browser, go to **https://github.com/KE4CON/SdsStudio/releases**.
2. Under the newest release, open **Assets**.
3. Click **`SdsStudio-v1.0.0-macos-arm64.dmg`** for an Apple Silicon Mac, or **`SdsStudio-v1.0.0-macos-x64.dmg`** for an Intel Mac (see 'Apple Silicon or Intel?' above). It downloads to your **Downloads** folder.
4. Open **Downloads** and double-click the `.dmg` file. A window named **SDS Studio** opens, showing the **SDS Studio** app and an **Applications** folder shortcut.
5. Drag **SDS Studio** onto the **Applications** shortcut. Wait for the copy to finish.
6. Close the window. In Finder's sidebar, click the eject arrow next to **SDS Studio** to put the disk image away.
7. Open **Applications** and double-click **SDS Studio**. The first time, follow 'The First Time You Open SDS Studio' above.

> _[Figure: The SDS Studio disk image window with the SDS Studio app icon on the left and the Applications folder shortcut on the right, and an arrow showing the drag]_

> **Run it from Applications, not from the disk image.** — Always drag SDS Studio into Applications first. Running it straight from the disk image window works poorly and disappears when the disk image is ejected.


## By Hand: the Portable .zip

The Mac `.zip` downloads (`SdsStudio-v1.0.0-macos-arm64.zip` and `SdsStudio-v1.0.0-macos-x64.zip`) hold the bare program files rather than a ready-made app, and are meant for people who are comfortable in Terminal. **Most people should use the setup command or the `.dmg` instead.** If you do use one: double-click the `.zip` in Downloads to unpack it into a folder named `osx-arm64` (or `osx-x64`), then in Terminal clear the download flag and start the program with these two commands (shown for Apple Silicon; use `osx-x64` on an Intel Mac):

```
xattr -dr com.apple.quarantine ~/Downloads/osx-arm64
~/Downloads/osx-arm64/SdsStudio
```


## Audio on a Mac: Installing SoX

SDS Studio can play an SDS200's audio over your network (Chapter 6). On a Mac it plays sound through a small free program called **SoX**. You only need it for audio; programming and live control work without it.

1. If you do not already have **Homebrew** (a free tool that installs programs like SoX), follow the one-line instructions at **https://brew.sh** first.
2. In Terminal, type `brew install sox` and press **Return**.
3. Wait for it to finish. Nothing else is needed; SDS Studio finds SoX by itself.

If audio is needed and SoX is missing, SDS Studio says: **Could not start SoX 'play' for macOS audio output. Install SoX with 'brew install sox'.**


## Options for the Setup Command

To pass an option, add `-s --` after `bash` and then the option. For example, to accept every default without asking:

```
curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash -s -- --yes
```

| Option | What it does |
| --- | --- |
| `--yes` | Accept every default without asking. |
| `--dry-run` | Show what would be done; change nothing. |
| `--version 1.2.0` | Install that release instead of the newest. Use the real version number you want. |
| `--help` | Show the help text and stop. |


## Troubleshooting

- **"Please run this WITHOUT sudo."** — Paste the command again exactly as shown, without `sudo` in front.
- **"SDS Studio needs macOS 12 (Monterey) or newer. This Mac has macOS 11.7."** — Update macOS through **System Settings → General → Software Update** (or **System Preferences → Software Update** on older systems) if your Mac allows it.
- **"Could not reach GitHub."** — Check that a web page opens in your browser, then try again. If it keeps failing, use the `.dmg` by hand.
- **"The download is damaged (checksum mismatch)."** — Run the command again for a fresh download.
- **"Release v1.0.0 has no macOS arm64 disk image."** — The newest release is missing the Mac file. Check the releases page, or install an earlier release with `--version`.
- **"cannot be opened because Apple cannot check it"** — This is the unsigned-build message. Follow 'The First Time You Open SDS Studio' above.
- **"SDS Studio is damaged and can't be opened. You should move it to the Trash."** — Do not move it to the Trash. Click **Cancel**. This message can appear for an unsigned app that was downloaded through a web browser. Open **Terminal** and paste this line, which removes the 'downloaded from the internet' flag from SDS Studio only: `xattr -dr com.apple.quarantine "/Applications/SDS Studio.app"` — press **Return**, then open SDS Studio again. (Installing with the one-command setup avoids this.)
- **(macOS 15 or newer) When connecting to an SDS200, macOS asks to let SDS Studio find and connect to devices on your local network.** — Click **Allow**. If you clicked **Don't Allow** by mistake, turn it on in **System Settings → Privacy & Security → Local Network** (switch **SDS Studio** on).
- **The password prompt shows nothing as I type.** — That is normal in Terminal. Type your Mac password and press Return.

With SDS Studio installed, go to **Chapter 6** to connect your scanner.


# 4. Installing on Linux

*One command in a terminal, or a .deb / .rpm package — Debian, Ubuntu, Mint, Fedora, RHEL, and openSUSE.*

> **In a nutshell** — Open a terminal, paste `curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 0.9.0-beta.1`, press **Enter**, and type your password when asked. Press **Enter** at every question to accept the default. When it says **All done**, **log out and log back in** once so you are allowed to use the scanner's USB cable. Then find **SDS Studio** in your applications menu.

> **Setting up a Raspberry Pi?** — The same command installs SDS Studio on a Raspberry Pi. Chapter 5 walks through it for a Pi, including the phone/tablet **station server**, which this chapter only touches on. On a regular desktop PC you can skip the station server.


## Step 1: Open a Terminal

A **terminal** is a window where you type commands. On most Linux desktops, press **Ctrl + Alt + T**. If nothing happens, open your applications menu and search for **Terminal**. A window opens with a line ending in `$` — for example `jim@shack-pc:~$`. That is the **prompt**.


## Step 2: Paste the Setup Command

```
curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 0.9.0-beta.1
```

> **Copy the whole line, including the end.** — The ending `-s -- --version 0.9.0-beta.1` asks for the first **test release**, the only one published so far. Without it the setup looks for a finished release, finds none, and stops with **Could not reach GitHub**. Once a finished release is on the releases page (https://github.com/KE4CON/SdsStudio/releases), leave that ending off to get the newest one.

1. Copy the line above.
2. In the terminal, paste it with **Ctrl + Shift + V** (plain Ctrl + V does not paste in most terminals), or right-click and choose **Paste**.
3. Press **Enter**.
4. Type your own login password when it asks `[sudo] password for jim:`. **Nothing appears as you type** — that is normal. Press **Enter**.

> **Jargon, in plain words.** — `curl` downloads the setup script; `sudo` runs it with administrator rights, which it needs to install a program for the whole computer. If your system says `curl: command not found`, install it first with `sudo apt install curl` (Debian, Ubuntu, Mint) or `sudo dnf install curl` (Fedora, RHEL), then paste the setup command again.

The setup introduces itself and checks your computer:

```
SDS Studio setup — Uniden SDS100 / SDS200 programming and control

==> Checking this computer
  OK: Processor: x86_64 (amd64), packages: .deb

==> Downloading SDS Studio
  Release v1.0.0: sdsstudio_1.0.0_amd64.deb
  OK: Download checked (SHA-256)
  OK: Downloaded sdsstudio_1.0.0_amd64.deb
```

On Fedora, RHEL, or openSUSE it says `packages: .rpm` and downloads a file like `sdsstudio-1.0.0-1.x86_64.rpm` instead. **Download checked (SHA-256)** means the file matched the fingerprint published with the release.

Then it installs the package. You will see your system's own package tool (`apt`, `dnf`, `zypper`, or `yum`) print a page of messages as it also installs the few system libraries SDS Studio needs. When it is done:

```
==> Installing SDS Studio
  ...
  OK: SDS Studio installed in /opt/sdsstudio  (commands: sdsstudio, sds)

==> Allowing USB scanner access
  OK: Added jim to the dialout group — log out and back in (or restart) for this to take effect
```


## Step 3: Answer the Questions

On a desktop PC there is usually just one question:

```
==> Station server (phone/tablet web remote)
  The station server lets a phone or tablet on your network see and control the scanner.
  Set up the station server on this computer? [y/N]:
```

`[y/N]` means the default is **No**. **Press Enter** to skip it. You will see `Skipped. Run this setup again any time to add it.` If you do want a phone/tablet station on this PC, type `y`, press **Enter**, and follow the prompts exactly as described in **Chapter 5, Step 4** — they are the same on any Linux computer.

Finally:

```
==> All done
  Desktop app:  find "SDS Studio" in your applications menu, or type:  sdsstudio
  Command line: type  sds --help
  Installation Guide and help: https://github.com/KE4CON/SdsStudio
```


## Step 4: Log Out and Back In

The setup added your account to a group called **dialout**. Only members of that group may use serial ports — which is how SDS Studio talks to the scanner over USB. Linux only applies a new group when you log in, so:

1. Save any open work.
2. Log out of your desktop (or restart the computer).
3. Log back in.

> **Skipping this causes "permission denied".** — If you try live control before logging out and back in, connecting fails with a message about **permission denied** on a port like `/dev/ttyACM0`. Logging out and back in once fixes it for good. To check, type `groups` in a terminal and press Enter: the list should include `dialout`.


## What the Setup Installed

| What | Where |
| --- | --- |
| The program files | `/opt/sdsstudio/` |
| The desktop app command | `sdsstudio` (in `/usr/bin`) |
| The command-line tool | `sds` (in `/usr/bin`) |
| The station server command (on releases that include it) | `sdsstudio-server` (in `/usr/bin`) |
| Applications-menu entry | **SDS Studio** |
| USB access rule for Uniden scanners | `/usr/lib/udev/rules.d/60-sdsstudio-uniden.rules` |
| Station server service (switched **off** until you set it up) | `sdsstudio-server` (systemd) |
| Example station-server settings | `/usr/share/doc/sdsstudio/server.example.json` |
| Your desktop-app settings (created the first time you run it) | `~/.config/SdsStudio/` — for a user named jim, `/home/jim/.config/SdsStudio/` |

The package also creates a background user account named `sdsstudio` that can log in nowhere and is used only to run the station server. It is harmless if you never use the server.


## By Hand: the .deb or .rpm Package

Use this if the setup command cannot reach the internet from this computer, or you prefer to install the package yourself.

1. In your web browser, go to **https://github.com/KE4CON/SdsStudio/releases** and open **Assets** under the newest release.
2. Download the package for your system from the table below. It goes to your **Downloads** folder.
3. Open a terminal and type `cd ~/Downloads`, then press **Enter**.
4. Run the install command from the table, using the **exact name of the file you downloaded**. Tip: type the first few letters, such as `sdsstudio`, and press **Tab** — the terminal fills in the rest.
5. Add yourself to the dialout group: `sudo usermod -aG dialout $USER` (type it exactly like that; `$USER` fills in your own user name automatically).
6. Log out and back in, as in Step 4.

| Your system | Download | Install command (example version 1.0.0) |
| --- | --- | --- |
| Debian / Ubuntu / Mint, Intel or AMD PC | `sdsstudio_1.0.0_amd64.deb` | `sudo apt install ./sdsstudio_1.0.0_amd64.deb` |
| Debian / Ubuntu, 64-bit ARM | `sdsstudio_1.0.0_arm64.deb` | `sudo apt install ./sdsstudio_1.0.0_arm64.deb` |
| Fedora / RHEL, Intel or AMD PC | `sdsstudio-1.0.0-1.x86_64.rpm` | `sudo dnf install ./sdsstudio-1.0.0-1.x86_64.rpm` |
| Fedora / RHEL, 64-bit ARM | `sdsstudio-1.0.0-1.aarch64.rpm` | `sudo dnf install ./sdsstudio-1.0.0-1.aarch64.rpm` |
| openSUSE | the `.rpm` above for your processor | `sudo zypper install --allow-unsigned-rpm ./sdsstudio-1.0.0-1.x86_64.rpm` |

> **Keep the ./ in front of the file name.** — The `./` tells `apt` and `dnf` that you mean a file in this folder, not a package to look up online. Without it they say they cannot find the package. Using `apt install` (rather than `dpkg -i`) also installs the libraries SDS Studio needs automatically.

> **Or let the setup script install a file you already have.** — Save the setup script itself as a file — in a browser, open **https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh** and use **File → Save Page As…**, saving it as `sdsstudio-setup.sh` in the same folder as your package — then, in a terminal in that folder, run `sudo bash sdsstudio-setup.sh ./sdsstudio_1.0.0_amd64.deb`. It skips the download and does everything else — including the dialout group and the station-server questions.


## By Hand: the Portable .zip

The portable archives (`SdsStudio-v1.0.0-linux-x64.zip` and `SdsStudio-v1.0.0-linux-arm64.zip`) run without installing anything. They do not add a menu entry, the USB rule, or the dialout group, so you must add yourself to dialout by hand. Unpack and run (shown for an Intel/AMD PC):

```
cd ~/Downloads
unzip SdsStudio-v1.0.0-linux-x64.zip
sudo usermod -aG dialout $USER
./linux-x64/SdsStudio
```

Log out and back in after the `usermod` line before using the USB cable for live control. On a 64-bit ARM computer the folder is `linux-arm64` instead of `linux-x64`.


## Audio on Linux

To play an SDS200's network audio (Chapter 6), SDS Studio on Linux uses `aplay`, part of the standard **ALSA utilities**. Most desktops already have it. If audio is needed and it is missing, SDS Studio says **Could not start 'aplay' for audio output. Install ALSA utilities (for example 'sudo apt install alsa-utils').** — run that command (on Fedora: `sudo dnf install alsa-utils`).


## Options for the Setup Command

Add `-s --` after `bash` and then the option, for example:

```
curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 0.9.0-beta.1 --dry-run
```

| Option | What it does |
| --- | --- |
| `--yes` | Accept every default without asking (unattended install). |
| `--dry-run` | Show every step it would take, change nothing. It does not need your password in this mode. |
| `--version 1.2.0` | Install that release instead of the newest. Use the real version number you want. |
| `--help` | Show the help text and stop. |


## Troubleshooting

- **"ERROR: This setup needs administrator rights."** — You left out `sudo`. Paste the command again exactly as shown in Step 2 — it must end with the words `sudo bash`.
- **"ERROR: This is a 32-bit system (armv7l)."** or **"Your Raspberry Pi OS is the 32-bit version"** — SDS Studio needs a 64-bit system. See Chapter 5 for installing 64-bit Raspberry Pi OS.
- **"ERROR: Could not find apt, dnf, yum or zypper."** — Your Linux family is not one of the supported ones. Try the portable `.zip`.
- **"ERROR: Could not reach GitHub"** — Check your internet connection. Or download the package by hand and install it as in 'By Hand: the .deb or .rpm Package' above. (The error message suggests `sudo bash sdsstudio-setup.sh` followed by the downloaded file's name — for example `sudo bash sdsstudio-setup.sh ./sdsstudio_1.0.0_amd64.deb` — which works too once you have saved the script as described in the tip above.)
- **"ERROR: The download is damaged (checksum mismatch)."** — Run the command again.
- **"NOTE: apt-get update reported a problem; trying the install anyway."** — Usually harmless. If the install then fails, fix your system's software sources (run `sudo apt update` and read its message) and try again.
- **"Unable to locate package" when installing by hand** — You forgot the `./` before the file name, or you are not in the folder that holds the file (`cd ~/Downloads` first).
- **SDS Studio does not appear in the applications menu** — Log out and back in, or start it by typing `sdsstudio` in a terminal.
- **"Permission denied" when connecting over USB** — You have not logged out and back in since being added to dialout. See Step 4.

With SDS Studio installed, go to **Chapter 6** to connect your scanner.


# 5. Raspberry Pi Station

*Turn a Raspberry Pi into a quiet station beside your scanner, and watch and control it from your phone or tablet.*

> **In a nutshell** — Put **Raspberry Pi OS (64-bit)** on the Pi. Plug the scanner into the Pi's USB port and choose **Serial Port** on the scanner's screen (or connect an SDS200 to your network). On the Pi, run `curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 0.9.0-beta.1` and press **Enter** at every question. At the end it prints an address such as `http://192.168.1.50:8536` and an **access token**. Open that address on your phone, type the token, tap **Connect**. Done — and it starts again by itself every time the Pi restarts.


## What the Station Is

The **station server** is a small program that runs on a Raspberry Pi with no screen, keyboard, or mouse. It stays connected to one or more scanners and serves a simple web page. Any phone, tablet, or computer **on the same home network** can open that page in its web browser to see what each scanner is hearing, see recent hits, and control the scanner. Nothing needs to be installed on the phone.

Every transmission the station hears is also saved on the Pi in a small database (`/var/lib/sdsstudio/activity.db`), so you have a record even when no phone is looking.

![The station's web page on a phone: the SDS Studio Station header with the green Live pill, one card per scanner showing what it is hearing, and the start of the Recent hits list.](../internal/screenshots/web-remote-preview.png)

*Figure: The station's web page on a phone: the SDS Studio Station header with the green Live pill, one card per scanner showing what it is hearing, and the start of the Recent hits list.*

> **Jargon, in plain words.** — A **server** is just a program that waits for other devices to connect to it. An **access token** is a long password made of random letters and numbers; the station refuses anyone who does not know it. A **port** (here **8536**) is a numbered door on the Pi that the web page comes through.


## What You Need

- **A Raspberry Pi 4 or Pi 5** with at least **2 GB** of memory (4 GB is comfortable; a Pi 5 with 8 GB if you plan to use speech-to-text transcripts), and its proper power supply.
- **A 32 GB or larger microSD card** for the Pi (an **A2**-rated card is faster), or an SSD.
- **Your scanner**: an SDS100 or SDS200 on the Pi's USB port with its USB cable, and/or an SDS200 on your network with an Ethernet cable.
- **Your home network**: the Pi connected by Ethernet cable or Wi-Fi, and your phone on the same network.
- **Another computer** to prepare the Pi's microSD card (once).


## Step 1: Put 64-bit Raspberry Pi OS on the Pi

If your Pi already runs **Raspberry Pi OS (64-bit)**, skip to Step 2. To check, type `uname -m` in a terminal on the Pi: `aarch64` means 64-bit is running. (If the Pi was set up long ago, Step 3's setup also double-checks this and tells you plainly if the system is the 32-bit kind.)

1. On your other computer, download and install **Raspberry Pi Imager** from **https://www.raspberrypi.com/software/**.
2. Put the Pi's microSD card in the computer (a USB card reader works).
3. Open Raspberry Pi Imager. Choose your Pi model, then for the operating system choose **Raspberry Pi OS (64-bit)** — or **Raspberry Pi OS Lite (64-bit)** if the Pi will never have a screen. Then choose your microSD card.
4. When Imager offers to customize the system, use it: set the **hostname** (the Pi's name on your network — this guide uses `raspberrypi`), create a **username and password** (this guide uses the username `pi`), enter your **Wi-Fi** name and password if you are not using a network cable, and turn on **SSH** so you can type commands on the Pi from your other computer.
5. Write the card, put it in the Pi, and power the Pi on. Give it a few minutes the first time.

> **It must be a 64-bit system.** — The 32-bit Raspberry Pi OS will not work, even on a Pi 4 or Pi 5. Look for **(64-bit)** in the name when you choose it in Imager.


### Typing commands on the Pi

If the Pi has a screen and keyboard, open **Terminal** from its menu. If it has no screen, use **SSH** from your other computer: open PowerShell (Windows) or Terminal (Mac or Linux) and type the following, using **your own** username and hostname from Imager (shown here with `pi` and `raspberrypi`):

```
ssh pi@raspberrypi.local
```

The first time, it asks `Are you sure you want to continue connecting (yes/no/[fingerprint])?` — type `yes` and press **Enter**. Then type the Pi password you set in Imager (nothing shows as you type) and press **Enter**. The prompt changes to something like `pi@raspberrypi:~ $`. Every command from here on is typed there.


## Step 2: Connect the Scanner to the Pi

Do this **before** Step 3, so the setup finds the scanner by itself.

- **SDS100 or SDS200 over USB:** turn the scanner on and plug its USB cable into one of the Pi's USB ports. On the SDS200, the other end goes in the USB port on the **front** of the radio, not the one on the back. The scanner's screen shows **USB Cable Detected — Select USB mode — Mass Storage="E" / Serial Port="."**. Press the scanner's **. / no** key to choose **Serial Port**. (If you press **E / yes** by mistake you get Mass Storage instead — unplug the cable, plug it back in, and press **. / no** this time.)
- **SDS200 over your network:** connect the SDS200's Ethernet jack to your router or network switch, and find its IP address (Chapter 6, 'Finding the SDS200's address'). Write it down — for example `192.168.1.60`.
- **SDS200 cabled straight to the Pi:** if your router is too far away for a cable, the scanner can plug into the Pi's own network socket while the Pi uses Wi-Fi. This needs a few extra steps; see 'An SDS200 Cabled Straight to the Pi' below.

You can do both: the station runs several scanners at once.


## An SDS200 Cabled Straight to the Pi (Optional)

Skip this section if your SDS200 plugs into your router, or if you use USB. It is for a Pi that sits beside the scanner, with an Ethernet cable between the two and the Pi on your home **Wi-Fi**.

> **Not yet tried on real hardware.** — These steps come from the documentation of NetworkManager (the program that runs the Pi's network connections) and from a report by an SDS200 owner who did the same with a Windows computer. Nobody has yet tried them with SDS Studio, a Raspberry Pi and an SDS200. If something here does not match what you see, use USB or the router instead.

The Pi gives the cable its own tiny network, separate from your home network. The Pi is `10.42.0.1` on it and the scanner is `10.42.0.5`. Use these two addresses exactly as written; they are not examples.

1. Make sure the Pi is on **Wi-Fi** and that you can type commands on it over Wi-Fi. Unplug any network cable between the Pi and your router first: these steps change how the Pi's network socket works, so a connection through that socket would be cut off.
2. Turn the SDS200 on, and plug the Ethernet cable into the SDS200's network jack and the Pi's network socket. An ordinary network cable is fine.
3. On the Pi, paste the four commands below **one at a time**, pressing **Enter** after each. The first answers with a line that ends in **successfully added**. The second and third answer nothing, which is normal. The last answers with a line that starts with **Connection successfully activated**.
4. On the scanner, open its network settings and set the address by hand: IP address `10.42.0.5`, subnet mask `255.255.255.0`, gateway `10.42.0.1`. The menu names depend on the scanner's firmware (Chapter 6, 'Finding the SDS200's Address').
5. On the Pi, type `ping -c 3 10.42.0.5` and press **Enter**. Lines that say **64 bytes from 10.42.0.5** mean the scanner answers. **Destination Host Unreachable** means it does not: check the cable and the scanner's network settings.

```
sudo nmcli con add type ethernet ifname eth0 con-name scanner
```

```
sudo nmcli con modify scanner ipv4.method shared ipv4.addresses 10.42.0.1/24
```

```
sudo nmcli con modify scanner connection.autoconnect-priority 10
```

```
sudo nmcli con up scanner
```

Then carry on with Step 3. When the setup asks for the SDS200's network IP address, type `10.42.0.5`. The Pi sets this connection up again by itself every time it starts.

> **Other computers use the station, not the scanner.** — With this cabling only the Pi can reach the scanner. On your phone, open the station's web page. In SDS Studio on another computer, choose **Station** on the **Live** tab and type the **Pi's** Wi-Fi address (User Manual, Chapter 11). **Network (SDS200)** with `10.42.0.5` will not work from another computer, and neither will ProScan. Sound comes through the station too.

To undo it, type `sudo nmcli con delete scanner` on the Pi and press **Enter**. The Pi's network socket then works in the ordinary way again. Set the scanner's network settings back to automatic before you plug it into your router.


## Step 3: Run the One-Command Setup

On the Pi, paste this line and press **Enter**:

```
curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 0.9.0-beta.1
```

> **Copy the whole line, including the end.** — The ending `-s -- --version 0.9.0-beta.1` asks for the first **test release**, the only one published so far. Without it the setup looks for a finished release, finds none, and stops with **Could not reach GitHub**. Once a finished release is on the releases page (https://github.com/KE4CON/SdsStudio/releases), leave that ending off to get the newest one.

If it asks for a password, type the Pi password (nothing shows as you type) and press **Enter**. The first part runs by itself:

```
SDS Studio setup — Uniden SDS100 / SDS200 programming and control

==> Checking this computer
  OK: Processor: aarch64 (arm64), packages: .deb, model: Raspberry Pi 5 Model B Rev 1.0

==> Downloading SDS Studio
  Release v1.0.0: sdsstudio_1.0.0_arm64.deb
  OK: Download checked (SHA-256)
  OK: Downloaded sdsstudio_1.0.0_arm64.deb

==> Installing SDS Studio
  ...
  OK: SDS Studio installed in /opt/sdsstudio  (commands: sdsstudio, sds)

==> Allowing USB scanner access
  OK: Added pi to the dialout group — log out and back in (or restart) for this to take effect
```

The install step prints a page of messages from the Pi's package tool and can take a few minutes on a Pi. Your model line will match your own Pi.


## Step 4: Every Question, Explained

Now the setup asks about the station. Each question shows its default in square brackets; capital letter = default. **Pressing Enter at every question gives a working station.** Here is each one in the order you will see it.


### 1. Set up the station server?

```
==> Station server (phone/tablet web remote)
  The station server lets a phone or tablet on your network see and control the scanner.
  Set up the station server on this computer? [Y/n]:
```

Press **Enter** (Yes). On a Raspberry Pi, or any computer without a desktop, the default is Yes; on a desktop PC it is No.


### 2. Keep the existing settings? (only when running the setup a second time)

```
  Settings already exist in /etc/sdsstudio/server.json. Keep them (and the same access token)? [Y/n]:
```

Press **Enter** to keep everything as it was, including the token your phone already knows — the setup restarts the station and prints the address again. Type `n` to start the questions over (for example, to add a scanner). A new token is made, so your phone will ask for it again.


### 3. Web remote port

```
  Web remote port [8536]:
```

Press **Enter** to use **8536**. Only change it if another program on the Pi already uses 8536; any number from 1024 to 65535 is accepted.


### 4. Create a random access token?

```
  Create a random access token (the password your phone uses)? [Y/n]:
```

Press **Enter**. The setup makes a strong random token (about 43 letters, numbers, `-` and `_`). If you type `n`, it asks `Type the access token to use (at least 12 characters, no spaces)` — choose something long; 16 characters or more avoids a 'short token' warning from the station.


### 5. Scanners on USB

```
  Scanners — the server can run one or more SDS100/SDS200 scanners.
  (USB: set the scanner's USB mode to "Serial Port" when it asks after plugging in.)
  Use the USB scanner on /dev/serial/by-id/usb-…-if00 ? [Y/n]:
    Name for this scanner [SDS100]:
```

The setup lists every USB serial device it finds. The long name after `/dev/serial/by-id/` comes from the device itself, so yours will look different; this kind of name stays the same when the Pi restarts. For a device made by Uniden the default is **Yes** — press **Enter**. For anything else (a GPS receiver, a radio) the default is **No**. Then it asks for a friendly name to show on your phone: press **Enter** to accept the suggestion, or type your own, such as `Kitchen SDS100`.

If nothing is plugged in (or the scanner is in Mass Storage mode) you will see `NOTE: No USB scanner found right now. Plug it in (Serial Port mode) and run this setup again to add it`.


### 6. An SDS200 on your network

```
  Add an SDS200 by its network IP address? Type the address, e.g. 192.168.1.60 (Enter = no more) []:
    Name for this scanner [SDS200]:
```

If you have an SDS200 on the network, type **its real address** (the one you wrote down in Step 2 — for example `192.168.1.60`) and press **Enter**, then press **Enter** again to accept the name **SDS200** or type your own. The question repeats so you can add another; when you have no more, just press **Enter** on an empty line. If you have no network scanner, press **Enter** straight away.

Afterward it reports how many it added, for example `OK: 2 scanner(s) added`, and `OK: Settings saved to /etc/sdsstudio/server.json (only the server can read it)`.

> **Add at least one scanner.** — The station will not start with no scanners, so the setup will not switch it on without one. If you see `NOTE: The station server needs at least one scanner.`, the setup asks **Go back and add a scanner now? [Y/n]**. Plug in your USB scanner (set to **Serial Port**) or have the SDS200's address ready, then press **Enter** to try again. If you type `n`, the setup says `The station server was NOT set up` and changes nothing for the station; connect a scanner (Step 2) and run the setup again whenever you are ready.


### 7. The firewall (only if one is switched on)

```
  The ufw firewall is on. Allow port 8536 so phones on your network can connect? [Y/n]:
```

Press **Enter**. Raspberry Pi OS does not switch on a firewall by default, so most people never see this question.


### 8. The result: your phone address and token

```
  OK: Station server is running and will start automatically after every restart

  On your phone or tablet (on the same Wi-Fi/network), open:
      http://192.168.1.50:8536
      http://raspberrypi.local:8536   (also works on most phones)

  Access token: q3Jx…(about 43 characters)…
  Enter it when the page asks. Write it down — it is also stored in /etc/sdsstudio/server.json
  (see it again with:  sudo cat /etc/sdsstudio/server.json).

  Keep the station server on your home network or VPN — do not forward this port on your router.

==> All done
```

Your own Pi's address and your own token appear here. **Write both down** (or copy them into a note). The address `http://192.168.1.50:8536` above is only an example; use the one your setup printed.


## Step 5: Open the Station on Your Phone

1. Make sure the phone is on the **same Wi-Fi network** as the Pi (not on cellular data).
2. Open the phone's web browser (Safari, Chrome, or similar).
3. Type the address your setup printed into the address bar — for example `http://192.168.1.50:8536` — and go to it. Type the `http://` and the `:8536` too.
4. A dark page titled **SDS Studio Station** appears with a box headed **Access token needed**.
5. Tap the **Access token** box, type the token exactly (it is case-sensitive), and tap **Connect**.
6. The box disappears. Within a second or two you see one card per scanner and a **Recent hits** list (it says **Nothing heard yet.** until the first transmission).

> _[Figure: The 'Access token needed' box on a phone, with the Access token field and the amber Connect button]_

The phone remembers the token, so next time the page opens straight to your scanners. Add it to your home screen or bookmarks for one-tap access.

> **Avoid typing a 43-character token on a phone.** — You can put the token in the address once: add `/?token=` and then the token to the end of the address, for example `http://192.168.1.50:8536/?token=q3Jx…` with your whole real token. The page saves the token and removes it from the address bar. A handy way is to email or message that full link to yourself from the computer you used for SSH. Delete the message afterward — anyone with that link can control your station.

> **Lost the token?** — The **Access token needed** box tells you where the token came from: the one-command setup made it (or used the one you typed) and printed it at the end. To see it again, type `sudo cat /etc/sdsstudio/server.json` on the Pi and copy the long text after `"token":` (without the quotes).


## Keeping the Station Running

The station is a normal Linux **service**: it starts by itself every time the Pi powers up, and restarts itself if it ever stops unexpectedly. These commands manage it (type them on the Pi):

| To do this | Type this |
| --- | --- |
| See whether it is running | `systemctl status sdsstudio-server` (look for **active (running)**; press **q** to get the prompt back) |
| See its latest messages (including errors and the addresses it is serving) | `sudo journalctl -u sdsstudio-server -n 50` |
| Restart it (after changing settings) | `sudo systemctl restart sdsstudio-server` |
| Stop it until the next restart | `sudo systemctl stop sdsstudio-server` |
| Turn it off permanently | `sudo systemctl disable --now sdsstudio-server` |
| Turn it back on | `sudo systemctl enable --now sdsstudio-server` |
| See the token again | `sudo cat /etc/sdsstudio/server.json` |
| Add or change scanners, or make a new token | Run the one-command setup again and answer `n` to 'Keep them?' |

When it starts, the station writes lines like these to its messages, which you can see with the `journalctl` command above:

```
Activity database: /var/lib/sdsstudio/activity.db
SDS Studio station: 2 scanner(s): SDS100 (Serial /dev/serial/by-id/usb-…), SDS200 (UDP 192.168.1.60:50536)
Open the web remote on your phone or tablet at:
  http://192.168.1.50:8536/
The page asks for the access token the first time.
```

> **Give the Pi a fixed address.** — Your router may give the Pi a different address after a power cut, and then the bookmark stops working. Most routers have a setting called **DHCP reservation** (or **static lease**) that always gives the Pi the same address — check your router's instructions. The `http://raspberrypi.local:8536` form keeps working either way on most phones.


## Changing the Settings by Hand (Fallback)

The setup writes everything for you, so most people never open this file. It is `/etc/sdsstudio/server.json`. An example of the same layout is installed at `/usr/share/doc/sdsstudio/server.example.json`. To edit it:

1. Type `sudo nano /etc/sdsstudio/server.json` and press **Enter**. The file opens in the **nano** text editor.
2. Make your change. Use the arrow keys to move; type normally to edit.
3. Press **Ctrl + O**, then **Enter** to save. Press **Ctrl + X** to leave nano.
4. Restart the station: `sudo systemctl restart sdsstudio-server`.
5. Check it started: `sudo journalctl -u sdsstudio-server -n 50`. If the file has a mistake, the message says exactly which line or setting is wrong.

A file written by the setup looks like this (your token and scanners will differ):

```
{
  "port": 8536,
  "bind": "0.0.0.0",
  "token": "q3Jx…your token…",
  "activityDb": "/var/lib/sdsstudio/activity.db",
  "scanners": [
    { "id": "usb1", "name": "SDS100", "serial": "/dev/serial/by-id/usb-…" },
    { "id": "net2", "name": "SDS200", "udp": "192.168.1.60", "udpPort": 50536 }
  ]
}
```

| Setting | What it means |
| --- | --- |
| `port` | The web page's port number. Default **8536**. |
| `bind` | Which network the station listens on. `0.0.0.0` means every network the Pi is on (needed for phones). `127.0.0.1` means only the Pi itself. |
| `https` | Optional. Add `"https": true,` to serve the page over an encrypted connection with a certificate the station makes itself. The phone's browser shows a one-time warning about it; choose to continue. Your address then starts with `https://`. |
| `token` | The access token. **Required** — the station refuses to start without one. Shorter than 16 characters works but logs a warning. |
| `activityDb` | Where every hit is recorded. |
| `scanners` | One entry per scanner, inside the square brackets, separated by commas. |
| `id` | A short label used in web addresses: 1 to 32 letters, digits, `-` or `_`, and different for every scanner. |
| `name` | The friendly name shown on your phone. |
| `serial` | For a USB scanner: its port, such as `/dev/ttyACM0` or a `/dev/serial/by-id/…` name. Give **either** `serial` **or** `udp`, never both. |
| `udp` and `udpPort` | For an SDS200 on the network: its IP address, and the port **50536** (the SDS200's network-control port). |
| `pollIntervalMs` | Optional. How often the station asks the scanner what it is doing, in thousandths of a second. Default **250** (four times a second). |
| `hitsCsv` | Optional. A file to also write this scanner's hits to as a spreadsheet-friendly CSV, for example `/var/lib/sdsstudio/sds100-hits.csv`. |
| `audio` | Optional. `false` switches the **Listen** button off for this scanner. Normally on for an SDS200 on the network. |
| `audioHost` and `audioPort` | Optional. The network address of an SDS200 that is controlled over USB but is **also** plugged into the network, so people can listen to it. Not needed with `udp`. The port is normally **554** and can be left out. |

> **Spelling counts.** — The station rejects any setting name it does not know (for example `udpport` instead of `udpPort`) instead of silently ignoring it, and tells you which one in its messages. That is deliberate: a typo should never leave a scanner quietly unconnected.

To make a fresh token by hand, type `sdsstudio-server --generate-token`. It prints a new random token; paste it between the quotes after `"token":` in the file, save, and restart the station.


## Keeping It Safe

> **Never open the station to the internet.** — Keep the station on your home network, or reach it from outside only through a **VPN** (a private, encrypted tunnel into your home network). Do **not** set up **port forwarding** on your router for port 8536, and never forward the SDS200's network port 50536 — the scanner's own network control has no password at all.

- Treat the access token like a password. Anyone who has it can control your scanners from your network.
- The settings file is readable only by the station itself and the administrator; leave it that way.
- If you think someone else has your token, run the setup again, answer `n` to 'Keep them?', and let it make a new one.


## Troubleshooting

- **"WARNING: The station server did not start."** — Type `sudo journalctl -u sdsstudio-server -n 50` and read the last lines. The most common messages are below.
- **"No scanners are configured."** — You did not add a scanner. Connect one (Step 2) and run the setup again, answering `n` to 'Keep them?'.
- **"can't listen on 0.0.0.0:8536 — Is another copy already running? Pick another port with --port."** — Another program uses port 8536. Run the setup again and choose a different port, such as `8537`.
- **"Problems in /etc/sdsstudio/server.json"** or **"Couldn't read the config file"** — A hand edit broke the file. The lines below the message say what is wrong (a missing comma, a misspelled setting, a scanner with both `serial` and `udp`). Fix it, or run the setup again to rewrite it.
- **"NOTE: This SDS Studio release does not include the station server yet — skipping this part."** — The release you installed has no station server. Install a newer release later and run the setup again.
- **The phone says the site cannot be reached.** — Check the phone is on the same Wi-Fi (not cellular), that you typed `http://` and `:8536`, and that the station is running (`systemctl status sdsstudio-server`). If `raspberrypi.local` does not work on your phone, use the number address instead.
- **"That token wasn't accepted. Check it and try again."** — The token is wrong; it is case-sensitive. See it with `sudo cat /etc/sdsstudio/server.json`. If you re-ran the setup and answered `n` to 'Keep them?', the token changed.
- **A scanner's card on the phone shows an error, or never shows any activity.** — For USB: check the scanner is on and in **Serial Port** mode (unplug and replug the cable, and press **. / no**). For a network SDS200: check its address has not changed (see Chapter 6). For an SDS200 cabled straight to the Pi: type `ping -c 3 10.42.0.5` on the Pi; if nothing answers, check the cable, then type `sudo nmcli con up scanner`.
- **The setup stops with "Could not reach GitHub", but the internet works.** — The command was pasted without its ending, so it looked for a finished release and there is none yet. Paste the whole line from Step 3, including `--version 0.9.0-beta.1`.
- **The USB scanner was not offered during setup.** — It was probably in Mass Storage mode, or off. Fix that and run the setup again.
- **"ERROR: Your Raspberry Pi OS is the 32-bit version"** — Reinstall the Pi with **Raspberry Pi OS (64-bit)** (Step 1).

Chapter 9 has more fixes, plus how to back up the station's hit log.


# 6. Connecting Your Scanner

*The USB cable in Mass Storage mode for programming, in Serial Port mode for live control, and the SDS200 over your network.*

> **In a nutshell** — Plug the scanner's USB cable into your computer. The scanner asks **Select USB mode**: press **E / yes** for **Mass Storage** (to program the card — it shows up like a USB thumb drive) or **. / no** for **Serial Port** (for live control in the **Live** tab). Before you change anything, copy the whole card to your computer. An SDS200 can also be controlled over your home network: connect its Ethernet jack to your router, find its IP address, and type that address in the **Live** tab.


## The USB Cable and the Question the Scanner Asks

Use the USB cable that came with your scanner. Its small end is a **USB Mini-B** plug, which goes into the scanner's **USB mini port**; the flat end goes into your computer. (Uniden's owner's manuals for both the SDS100 and SDS200 call it the scanner's 'USB mini port'.)

> **SDS200: use the FRONT USB socket.** — The SDS200 has a USB socket on the front and another on the back. Plug the cable into the **front** one. The back socket is wired to a helper chip inside the radio, not to the scanner itself. Your computer still shows a serial port for it, but SDS Studio cannot control the scanner through it and says **This USB port reaches the scanner's helper chip … move the USB cable from the back port to the FRONT USB port**. (Found on a real SDS200 with firmware 1.27.00 in November 2026.)

Every time the scanner detects the cable, it stops and shows this question on its screen:

```
USB Cable Detected
Select USB mode
Mass Storage="E" / Serial Port="."
```

| Press this key on the scanner | You get | Use it for |
| --- | --- | --- |
| **E / yes** | **Mass Storage** | Programming. The scanner's microSD card appears on your computer as a drive, and SDS Studio's **Program** tab opens it. |
| **. / no** (the period key) | **Serial Port** | Live control. SDS Studio's **Live** tab (and the Raspberry Pi station) talk to the scanner while it scans. |

> _[Figure: The scanner's display showing 'USB Cable Detected / Select USB mode / Mass Storage="E" / Serial Port="."' with the E (Yes) and . (No) choices]_

> **To switch modes, unplug and replug.** — The scanner only asks when the cable is plugged in. To change from Mass Storage to Serial Port (or back), **eject** the card on your computer if it is in Mass Storage mode (see below), unplug the cable, plug it back in, and answer the question the other way.

> **Where this comes from.** — The wording of the question is taken from Uniden's own *SDS100/SDS200 Remote Command Specification* (version 1.02), and the owner's manuals for both scanners say 'When prompted, select Mass Storage mode' for computer programming. The USB cable is a data cable; a charge-only cable will not make the question appear.


## Mass Storage: Opening the SD Card

1. Turn the scanner on and plug in the USB cable.
2. When the scanner asks **Select USB mode**, press **E / yes** (Mass Storage).
3. Wait a few seconds. Your computer shows the card as a new drive (see the table below).
4. Open the drive. You should see a folder named **`BCDx36HP`**. That folder holds everything the scanner needs — including `favorites_lists`, where your favorites lists live. If you see it, the connection works.

| Computer | Where the card appears |
| --- | --- |
| Windows | A new drive with its own letter (for example **E:** or **F:**) under **This PC** in **File Explorer**. Windows may also pop up a box asking what to do with it — you can close that. |
| Mac | A new disk on your desktop and under **Locations** in the **Finder** sidebar. |
| Linux / Raspberry Pi | A new drive in your file manager's sidebar. Behind the scenes it is mounted in a folder under `/media/` followed by your user name — for a user named pi, something like `/media/pi/` and then the card's name. |

> **Always eject before unplugging.** — Before you unplug the cable or answer the mode question again, **eject** the card so the computer finishes writing. Windows: in File Explorer, right-click the scanner's drive and choose **Eject**. Mac: click the eject arrow next to it in the Finder sidebar (or drag it to the Trash, which turns into an eject symbol). Linux: click the eject arrow next to it in the file manager. Wait until it disappears, then unplug. Pulling the cable during a save can damage your programming.


## Make Your Backup Copy of the Card (Do This First)

SDS Studio backs up your favorites lists on the card itself every time it saves, but that does not help if the card is lost or fails. So before you change anything, copy **the whole card** to your computer. It takes a few minutes and is the best protection you can have.


### Windows

1. With the card showing in **File Explorer** (Mass Storage mode), open **Documents** in a second File Explorer window.
2. Right-click an empty area in Documents and choose **New → Folder**. Name it with the scanner and today's date, for example `SDS100 card backup 2026-10-18`, and press **Enter**.
3. Go back to the scanner's drive. Click inside it and press **Ctrl + A** to select everything, then **Ctrl + C** to copy.
4. Open your new backup folder and press **Ctrl + V** to paste. Wait for the copy to finish completely.
5. Check that the backup folder now contains a **`BCDx36HP`** folder.


### Mac

1. With the card showing in Finder, open your **Documents** folder in a new Finder window (**File → New Finder Window**, then click **Documents**).
2. Choose **File → New Folder** and name it, for example `SDS200 card backup 2026-10-18`.
3. Click the scanner's disk in the sidebar, press **Command + A** to select everything, and drag the selection into your new folder. Wait for the copy to finish.
4. Check that your backup folder now contains a **`BCDx36HP`** folder.


### Linux / Raspberry Pi

In your file manager, make a new folder in your home folder (for example `SDS100 card backup 2026-10-18`), select everything on the card, and copy it in. Check that the backup contains **`BCDx36HP`**.

> **You can program a copy, too.** — SDS Studio can open your backup folder exactly like the real card. That is a safe way to practice: open the copy, make changes, and see what happens, without touching the scanner at all.


## Using a Card Reader Instead

You can also take the microSD card out of the scanner and put it in a USB card reader or your computer's card slot. It then appears as a drive exactly as described above, and everything in this guide works the same way. **Turn the scanner off before removing or inserting the card**, and follow your scanner's owner's manual for where the card sits and how to remove it.


## Serial Port: Live Control Over USB

1. Turn the scanner on and plug in the USB cable.
2. When the scanner asks **Select USB mode**, press **. / no** (Serial Port).
3. The scanner carries on scanning normally. Your computer now sees it as a **serial port** — a numbered or named connection that programs use to send commands to a device.

> **Linux and Raspberry Pi: one extra step.** — Your account must be in the **dialout** group to use serial ports. The setup command does this for you, but it only takes effect after you **log out and back in** (or restart). If you installed by hand, run `sudo usermod -aG dialout $USER` first, then log out and back in.


## Finding the Serial Port's Name

SDS Studio's **Live** tab lists the ports it can see and usually picks the scanner for you, so you may not need this. It helps when there are several ports to choose from.

| Computer | What the scanner's port looks like | How to see it |
| --- | --- | --- |
| Windows | `COM` and a number, for example `COM5` | Open **Device Manager** (press the **Windows key**, type `Device Manager`, press **Enter**) and expand **Ports (COM & LPT)**. |
| Mac | `/dev/cu.usbmodem` followed by a number | In Terminal: `ls /dev/cu.usbmodem*` |
| Linux / Raspberry Pi | `/dev/ttyACM0` (or `ttyACM1`…) | In a terminal: `ls /dev/ttyACM*` — or `ls /dev/serial/by-id/` for names that never change |

> **Which one is the scanner?** — Unplug the scanner and look at the list, then plug it back in (choosing Serial Port) and look again. The entry that appears is the scanner. On Windows the exact wording next to the COM number varies with your system; the COM number that comes and goes is the one you want.

The command-line tool can list the ports too, and then ask the scanner who it is — a quick test that the connection works. Use your own port name instead of the examples:

| Computer | List ports | Test the scanner |
| --- | --- | --- |
| Windows (PowerShell) | `& "C:\Program Files\SDS Studio\sds.exe" ports` | `& "C:\Program Files\SDS Studio\sds.exe" status --serial COM5` |
| Mac (if you added `sds` during setup) | `sds ports` | `sds status --serial /dev/cu.usbmodem1101` |
| Linux / Raspberry Pi | `sds ports` | `sds status --serial /dev/ttyACM0` |

`status` prints the scanner's model, firmware, and what it is doing right now. If `ports` says **No serial ports found. Is the scanner's USB mode set to Serial?**, the scanner is in Mass Storage mode or not plugged in.


## Connecting in the Live Tab

1. Open SDS Studio and click the **Live** tab at the top of the window.
2. Click the round **USB serial** button at the top-left.
3. Look at the box next to it: it shows a port name. If it is not the scanner's port, click the box and pick the right one. If the scanner's port is missing, click the **↻** (refresh) button to look again.
4. Click **Connect**.
5. The status line at the bottom says **Connecting on …** (with your port, for example **Connecting on COM5…**) and then **Connected to the SDS100 (…)** with your own model. The round badge beside **Disconnect** turns green and says **Connected**. The dark panel on the left fills in with the scanner's model and firmware, and then the system, department, and channel it is on. Hits appear in **Recent hits** on the right, and every hit is also saved to the **Activity** tab's history.
6. When you are done, click **Disconnect**.

> _[Figure: The Live tab, connected over USB serial: the connection bar with 'USB serial' selected and the port box showing the scanner's port, the dark scanner-display panel on the left, the Control buttons below it, and the Recent hits list on the right]_

> **One program at a time on the USB cable.** — Only connect one program to the scanner's USB serial port at a time. Close Uniden Sentinel, ProScan, or a Raspberry Pi station that uses the same scanner before you click **Connect**.


## The SDS200 on Your Network

The SDS200 has an **Ethernet** jack (a network socket, like the one on a home router). Connected to your home network, it can be controlled from any computer in the house — no USB cable needed. The SDS100 has no network jack.

1. Connect an Ethernet cable from the SDS200's network jack to a free port on your router or network switch.
2. Turn the SDS200 on.
3. Find the SDS200's IP address (next section).
4. In SDS Studio, click the **Live** tab, then the round **Network (SDS200)** button.
5. Click in the address box next to it. When empty it shows a faint **e.g. 192.168.1.50** — that is only a hint. Type **your scanner's real address**, for example `192.168.1.60`.
6. Click **Connect**. The status line shows **Connecting to the SDS200 at 192.168.1.60…** (with your address), then **Connected to the SDS200 (…)**; the badge turns green and the scanner panel fills in.

> **Jargon, in plain words.** — An **IP address** is the number your network uses to find a device, written as four numbers with dots, such as `192.168.1.60`. SDS Studio sends commands to the SDS200's network-control **port 50536** using **UDP**, a simple kind of network message. Uniden's *SDS200 Virtual Serial on Network* specification documents this port.

To test from the command line, use the real address: `sds status --udp 192.168.1.60` (on Windows, `& "C:\Program Files\SDS Studio\sds.exe" status --udp 192.168.1.60`).


## Finding the SDS200's Address

There are two ways. Use whichever is easier for you.

- **From your router.** Log in to your router's web page or app and look for its list of connected devices (often called **Connected Devices**, **Attached Devices**, or **DHCP Clients**). Find the scanner's entry and note its address. Most home routers hand out these addresses automatically.
- **From the scanner itself.** The SDS200 shows its network settings, including its IP address, in its own menu. The exact menu names depend on your firmware version and are not listed in Uniden's printed owner's manual, so look through the scanner's **Menu → Settings** area for its network options, or check Uniden's online help for your firmware.

> **Keep the address from changing.** — If the router gives the SDS200 a new address later, SDS Studio can no longer find it. Use your router's **DHCP reservation** (or **static lease**) setting to give the scanner the same address every time.

> **Never expose the SDS200 to the internet.** — The SDS200's network control has **no password**: anyone who can reach port 50536 can control the scanner. Keep it on your home network, or reach it from outside only through a VPN. **Never** set up port forwarding for it on your router.

> **Firewalls.** — If Windows shows a **Windows Defender Firewall** box for SDS Studio, tick **Private networks** and click **Allow access**. On a Mac running macOS 15 or newer, allow SDS Studio to find devices on your local network when asked (Chapter 3, Troubleshooting).


## Listening to SDS200 Audio Over the Network

Besides control, the SDS200 can send its received audio over the network, and SDS Studio plays it on your computer from the **Audio** panel at the bottom of the **Live** tab: type the **SDS200 address**, click **Listen: OFF** so it says **Listen: ON**, and use **Mute** and **Volume**; **Record each transmission** saves each one as a sound file (User Manual, Chapter 12). This section covers only what to install so audio can work. The SDS200 serves audio using **RTSP** (Real Time Streaming Protocol) on network **port 554**, as shown in Uniden's own RTSP audio trace for the SDS200. A few things to know:

- **Mac:** install **SoX** first (`brew install sox`; see Chapter 3).
- **Linux / Raspberry Pi:** the `aplay` program must be present (`sudo apt install alsa-utils`; see Chapter 4).
- **Windows:** nothing extra to install.
- **One listener at a time.** SDS200 owners report that the scanner streams audio to only one listener at a time. If another program (or another copy of SDS Studio) is already listening, close it first. After a listener disconnects abruptly, owners report it can take about a minute before the scanner accepts a new one — SDS Studio waits and retries by itself.
- **Silence is normal while squelched.** When nothing is being received, the scanner sends silence.

> **Still being confirmed on real radios.** — SDS Studio's audio follows Uniden's own published trace, but the 'one listener' and 'about a minute' behaviors come from other SDS200 owners' reports, not from Uniden's documents, and are still being confirmed against real hardware.


## Troubleshooting

- **SDS Studio says "This USB port reaches the scanner's helper chip …"** — You are using the SDS200's **back** USB socket. Move the cable to the **front** socket and press **. / no** (Serial Port). The radio comes up as a different port (for example **COM3** instead of **COM4**), so click **↻**, pick the new port, and click **Connect**.
- **The scanner never asks 'Select USB mode'.** — Try another USB cable (some cheap cables only charge) and another USB socket on the computer. Make sure the scanner is turned on.
- **The card does not appear on the computer.** — You chose Serial Port. Unplug, replug, and press **E / yes**. On Windows, also look in **File Explorer → This PC**.
- **I see the drive but no `BCDx36HP` folder.** — You may be looking at a different drive, or the card may have been formatted. Do not save anything to it; check your backup copy.
- **The Live tab's port box is empty (it says No ports found), or the status line says "Pick a serial port (set the scanner's USB mode to Serial), or choose Network for an SDS200."** — The scanner is in Mass Storage mode or unplugged. Replug, press **. / no**, then click **↻**.
- **"Could not connect: …" with 'access denied' or 'permission denied' (Linux / Pi).** — You are not yet in the dialout group, or have not logged out and back in since being added. See 'Serial Port' above.
- **"Could not connect: …" with 'access denied' or 'in use' (Windows or Mac).** — Another program has the port open. Close Sentinel, ProScan, or other scanner programs and try again.
- **Windows shows the scanner with a yellow warning triangle in Device Manager.** — Windows did not set up the serial port. Try another USB socket and cable; if it persists, check Uniden's support page for your scanner for a USB driver.
- **The network connection says "Lost contact" or never connects.** — Check the SDS200's address has not changed (look again in your router), that the Ethernet cable's lights are on, and that your computer is on the same network. Test with `sds status --udp` and the address.
- **macOS never asked about the local network and the SDS200 does not answer (macOS 15+).** — Open **System Settings → Privacy & Security → Local Network** and switch **SDS Studio** on.

With the scanner connected, go to **Chapter 7** to open your card in SDS Studio for the first time.


# 7. First Launch

*Start SDS Studio, open your SD card, check it, and get to know the tabs.*

> **In a nutshell** — Start **SDS Studio**. On the **Program** tab, click **Open SD card…**, pick the scanner's card (or your backup copy), and click the button that confirms the folder. Your favorites lists appear on the left. Click **Validate** to check them. When you change something, **Save to card** lights up; clicking it backs up the old lists on the card first, then saves. Eject the card before unplugging.


## Starting SDS Studio

| Computer | How to start it |
| --- | --- |
| Windows | Double-click **SDS Studio** on the Desktop, or click **Start**, type `SDS Studio`, and press **Enter**. |
| Mac | Open **Applications** in Finder and double-click **SDS Studio**, or press **Command + Space**, type `SDS Studio`, and press **Return**. (The first time, see Chapter 3 if macOS says it cannot be opened.) |
| Linux / Raspberry Pi with a desktop | Open your applications menu and click **SDS Studio**, or type `sdsstudio` in a terminal and press **Enter**. |

A window titled **SDS Studio — SDS100 / SDS200** opens on the **Program** tab. The bottom of the window says **Open your scanner's SD card (or a copy of it) to begin.**

> _[Figure: The SDS Studio window on first launch: the row of tabs (Program, Database, Map, Scanner Settings, Live, Activity, Alerts, Preferences) with Program selected, the toolbar with 'Open SD card…', 'Validate', 'Save to card', 'Import CSV…', 'Export CSV…', 'Import ▾', 'Export ▾', 'Copy to another card…', 'Backups…', 'Check against database…' and 'Discovery…', the faded editing row ('Undo', 'Redo', 'Cut', 'Copy', 'Paste' and more) under it, three empty columns, and the status line 'Open your scanner's SD card (or a copy of it) to begin.']_


## Opening Your SD Card

First connect the card as described in Chapter 6 (USB cable in **Mass Storage** mode, or a card reader). If you are trying SDS Studio for the first time, consider opening your **backup copy** instead of the real card — it behaves exactly the same and nothing you do can affect the scanner.

1. On the **Program** tab, click **Open SD card…** at the top-left.
2. A folder-picking window opens, titled **Select the scanner's SD card (or its BCDx36HP folder)**.
3. Choose the card. **Windows:** click **This PC** on the left, then click the scanner's drive (for example **E:**). **Mac:** click the scanner's disk under **Locations** on the left. **Linux:** click the scanner's drive in the sidebar. To open a backup copy instead, go to the backup folder you made in Chapter 6 (for example `SDS100 card backup 2026-10-18` in Documents).
4. Click the button that confirms the folder (**Select Folder** on Windows, **Open** on a Mac; on Linux the wording depends on your desktop). You can choose either the top of the card or the **`BCDx36HP`** folder inside it — both work.

> **Choose the folder; don't open it.** — In the folder picker, single-click the card (or the `BCDx36HP` folder) so it is highlighted, and then click the confirm button. You do not need to go inside `favorites_lists` or pick a file.


## What You Should See

The bottom of the window now names your scanner and counts your lists — for example **SDS100 (firmware 1.23.06) — 12 favorites lists.** (your own model, firmware, and count). The window fills in from left to right:

| Column | What it shows |
| --- | --- |
| **Favorites lists** (left) | Every favorites list on the card, by name, with its file name underneath in small gray text. The first list is selected for you. |
| **Systems and departments** (middle) | The selected list's systems, with their departments (and sites, for trunked systems) underneath. |
| **Channels / talkgroups** (right) | On the **Channels** tab: the channels or talkgroups of whatever you click in the middle. Click one to see and edit its details in the box below. The **Quick Keys** tab beside it plans the scanner's quick keys. |

The path of the card's `BCDx36HP` folder is shown at the top, beside the buttons. SDS Studio also **remembers this card**: next time you start it with the same card connected, it opens it by itself.

![The Program tab with a card open: Favorites lists on the left, the Systems and departments tree in the middle, and the Channels / talkgroups list with the channel editor (Name, Freq / TGID, Mode, Tone / NAC, Service, Delay, Avoid, Priority, Number tag) on the right. The second row of buttons holds the editing tools.](../internal/screenshots/program-editing.png)

*Figure: The Program tab with a card open: Favorites lists on the left, the Systems and departments tree in the middle, and the Channels / talkgroups list with the channel editor (Name, Freq / TGID, Mode, Tone / NAC, Service, Delay, Avoid, Priority, Number tag) on the right. The second row of buttons holds the editing tools.*


## Checking and Saving: Validate and Save to Card

Programming itself is covered in the **User Manual**. For the install, you only need to know what the two key buttons do, so you can confirm everything works:

- **Validate** checks your lists for mistakes the scanner would trip over. The result appears at the bottom: **No problems found.**, or a count such as **2 error(s), 1 warning(s).** with a list of each problem above it.
- **Save to card** is grayed out until you change something. When you click it, SDS Studio checks your lists first. If there are **errors**, it refuses to save and says **Not saved — fix the errors listed below first.** **Warnings** never stop a save.
- When a save succeeds, the bottom of the window says **Saved** followed by the file name of every list you changed, and then **Backup of the previous lists:** followed by exactly where the backup went. (You can edit several lists and save them all at once; switching lists keeps your unsaved changes.)

After saving, **eject the card** (Chapter 6), unplug the cable, and let the scanner use the new lists. As Uniden's file specification requires, SDS Studio removes the scanner's `app_data.cfg` file whenever it saves program data, so the scanner reads your changes fresh.


## Where the Automatic Backups Go

The first time you save after opening a card, SDS Studio copies the whole `favorites_lists` folder into a new folder on the card, beside `BCDx36HP`:

```
(the card)
├── BCDx36HP
│   └── favorites_lists          ← the scanner's lists
└── SdsStudio_backups
    └── favorites_lists_20261018_143005   ← copy made before the save
```

The numbers are the date and time of the backup (here, October 18, 2026 at 2:30:05 PM). It is kept outside `favorites_lists` on purpose, so the scanner never sees stray files. One backup is made each time you open a card and save; close and reopen the card to start a new one. If SDS Studio later changes the scanner's own settings files (`profile.cfg`, `discvery.cfg`), it copies those into `SdsStudio_backups` too, with the date and time in the name.

> **Restoring a backup.** — Once the card is open, click **Backups…** on the Program tab: it lists every backup, shows what restoring one would change, and puts back the whole backup or a single list — after first backing up the card as it is, so a restore can be undone (User Manual, Chapter 5). If SDS Studio cannot open the card, do it by hand: close SDS Studio, connect the card in Mass Storage mode, open `BCDx36HP`, rename `favorites_lists` to something like `favorites_lists_broken`, copy the backup folder into `BCDx36HP` and rename the copy to `favorites_lists`. Eject the card and unplug. (Your full-card copy from Chapter 6 works the same way.)


## What Each Tab Is For

One line each, so you know where things are. The **User Manual** explains every tab in full.

| Tab | What it is for |
| --- | --- |
| **Program** | Open the SD card; edit favorites lists, systems, departments, channels and talkgroups (several at once with Bulk Edit, with cut, copy, paste and undo); plan quick keys; validate and save; import or export CSV spreadsheets, CHIRP files, ICS 205 radio plans, RadioReference listings and RepeaterBook ham repeaters; copy your lists to your other radio's card (**Copy to another card…**); restore a backup (**Backups…**); add what the scanner's Discovery mode found (**Discovery…**); and see what changed in Uniden's database (**Check against database…**). |
| **Database** | Browse the scanner's built-in radio database on the card — by county, by distance from a spot or a ZIP code, or by name — and copy systems from it into a favorites list. A line at the top shows the scanner's firmware and how old the database is. |
| **Map** | See sites and departments on a map with their coverage circles, and set locations visually. Its **Trip** panel finds every system along a drive and makes a travel list. Map pictures come from OpenStreetMap over the internet; without it you see a plain grid, and everything else still works. |
| **Scanner Settings** | Edit the scanner's own settings stored on the card, such as custom searches, Close Call, fire tone-outs, weather alerts, display and backlight. It has its own **Save to card** button. |
| **Live** | Connect over USB serial or (SDS200) the network; see what the scanner hears, hold or avoid, press keys, and watch recent hits. Its panels add SDS200 **Audio** (listen, mute, volume, and recording each transmission), a ham **Rig link**, a **Waterfall**, and **Site analysis**. |
| **Activity** | History of everything the scanner has heard while connected — plus the radio's own logs and recordings brought in with **Import from card…** — with recordings, reports such as busiest channels and busiest times of day, names for radio unit IDs, and an ICS 214 Activity Log export. |
| **Alerts** | Send a notification (to your phone, or to Home Assistant) when chosen channels or talkgroups become active. |
| **Preferences** | SDS Studio's own options: where the activity history and recordings are kept, transcription, map pictures, update checks, when to warn that the card's database is old, and your RadioReference sign-in. |

> **A tab that says what it needs.** — All eight tabs work in this release. A tab with nothing to show yet tells you what it is waiting for — for example, **Database** and **Scanner Settings** need a card opened on **Program** first, **Live** needs **Connect**, and **Activity** fills up only after the scanner has been connected for a while. That is expected, not an installation problem.


## Starting Straight Into a Card or the Live Tab

Optional, for convenience. You can start SDS Studio with a card already open, or connected straight to an SDS200 on the **Live** tab, by adding to the command that starts it. Use your own card location and scanner address in place of the examples.

| Computer | Open a card at start-up | Go straight to Live with an SDS200 |
| --- | --- | --- |
| Windows (PowerShell) | `& "C:\Program Files\SDS Studio\SdsStudio.exe" E:\` | `& "C:\Program Files\SDS Studio\SdsStudio.exe" --live 192.168.1.60` |
| Mac (Terminal) | `open -a "SDS Studio" --args "/Volumes/SDS CARD"` (use your card's real name) | `open -a "SDS Studio" --args --live 192.168.1.60` |
| Linux / Raspberry Pi | `sdsstudio /media/pi/SDSCARD` (use your card's real folder) | `sdsstudio --live 192.168.1.60` |

`--live` connects over the network at once — handy for a Raspberry Pi with a screen used as a dedicated scanner display.


## Where SDS Studio Keeps Its Own Files

SDS Studio keeps your preferences and its activity history in your own user folder, separate from the program. Uninstalling the program leaves these in place, so reinstalling keeps your settings.

| Computer | Settings, activity history, alert rules, map pictures | Audio recordings |
| --- | --- | --- |
| Windows | `%APPDATA%\SdsStudio` (for user Jim: `C:\Users\Jim\AppData\Roaming\SdsStudio`) | `%LOCALAPPDATA%\SdsStudio\Recordings` |
| Mac | `~/Library/Application Support/SdsStudio` | `~/Library/Application Support/SdsStudio/Recordings` |
| Linux / Raspberry Pi | `~/.config/SdsStudio` | `~/.local/share/SdsStudio/Recordings` |

Inside the settings folder: `settings.json` (your preferences), `secrets.json` (passwords, keys and tokens you chose to remember — MQTT and ntfy sign-ins, the RadioReference password and app key, and your RepeaterBook token — keep it private), `activity.db` (the history of every hit — the activity record), `alert-rules.json` (your alert rules), and `tiles` (downloaded map pictures, safe to delete). The `~` means your home folder. On a Mac, the `Library` folder is hidden; in Finder choose **Go → Go to Folder…** and type `~/Library/Application Support/SdsStudio`.


## Troubleshooting

- **"No BCDx36HP data in E:\. Pick the SD card root or its BCDx36HP folder."** — You picked a folder that is not the card (or not the backup copy). Click **Open SD card…** again and pick the top of the card or its `BCDx36HP` folder.
- **The card is not in the folder picker.** — The scanner is in Serial Port mode or the card is not inserted. See Chapter 6.
- **"… is listed in f_list.cfg but missing."** — The card's list index names a list file that is not there. Do not save; check your backup copy, and see the User Manual's troubleshooting chapter.
- **Save to card stays gray.** — You have not changed anything yet. It lights up after the first change.
- **"Not saved — fix the errors listed below first."** — Read the list at the bottom; each line names the problem. Fix those, then save again.
- **The window is blank or the program closes at once on Linux.** — Make sure you are on a desktop session (not a text-only Raspberry Pi OS Lite). On a Pi without a screen, use the station server instead (Chapter 5).
- **A different card opened by itself.** — SDS Studio reopens the last card you used if it is connected. Click **Open SD card…** to choose another.


# 8. Updating and Uninstalling

*Find out when a new version is out, install it over the old one, go back to an older version, or remove SDS Studio completely.*

> **In a nutshell** — To update, **run the same one-command setup again** — it always fetches the newest release and installs it over the old one. Your settings, activity history, and (on a Pi) your station's access token are kept. To remove SDS Studio, use the normal way for your computer: **Settings → Apps** on Windows, drag to the **Trash** on a Mac, `sudo apt remove sdsstudio` on Debian/Ubuntu/Raspberry Pi OS. Your SD card is never touched by updating or uninstalling.


## Is There a New Version?

New versions are published on the releases page, **https://github.com/KE4CON/SdsStudio/releases**. The newest is at the top, with notes on what changed. You can also ask the command-line tool, which checks for you (it only tells you; it never downloads or installs anything by itself):

| Computer | Type this |
| --- | --- |
| Windows (PowerShell) | `& "C:\Program Files\SDS Studio\sds.exe" check-update` |
| Mac (if you added `sds`) | `sds check-update` |
| Mac (if you did not) | `"/Applications/SDS Studio.app/Contents/MacOS/sds" check-update` |
| Linux / Raspberry Pi | `sds check-update` |

It answers either **SDS Studio 1.0.0 — no newer release found (or GitHub couldn't be reached).** (with your current version number), or **SDS Studio 1.1.0 is available:** followed by the release page's address.


## Updating on Windows

1. Close SDS Studio if it is open.
2. Open **PowerShell** and paste the same command you used to install (Chapter 2): `irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1 | iex`
3. Press **Enter** at each question, and click **Yes** when Windows asks for permission.
4. When you see **All done**, the new version is installed in the same place. Your shortcuts and settings are unchanged.

By hand: download the newer `SdsStudio-v…-windows-x64-Setup.exe` from the releases page and run it exactly as in Chapter 2. It installs over the old version.


## Updating on a Mac

1. Open **Terminal** and paste the same command as before (Chapter 3): `curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash`
2. It asks **SDS Studio is already installed. Replace it with v1.1.0? (your settings are kept) [Y/n]** (with the new version number). Press **Return**.
3. If SDS Studio is open, the setup closes it before replacing it. Answer the remaining questions with **Return**.
4. If the new version is unsigned, macOS may ask you to approve it again the first time; follow Chapter 3's 'The First Time You Open SDS Studio'.

By hand: download the new `.dmg`, open it, and drag **SDS Studio** onto **Applications**. When Finder asks whether to replace the existing item, click **Replace**.


## Updating on Linux and the Raspberry Pi Station

1. Close the SDS Studio desktop app if it is open.
2. In a terminal, paste: `curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash`. This gets the newest **finished** release. To move to a newer **test** release instead, add ` -s -- --version ` and its number to the end, for example `-s -- --version 0.9.0-beta.1`.
3. It downloads and installs the newest package over the old one.
4. **Station server only:** when it asks **Settings already exist in /etc/sdsstudio/server.json. Keep them (and the same access token)? [Y/n]**, press **Enter**. Your scanners and token stay the same, so phones keep working without retyping anything. The station restarts on the new version and the setup prints its address again.

By hand: download the newer `.deb` or `.rpm` and install it with the same command as in Chapter 4 (for example `sudo apt install ./sdsstudio_1.1.0_arm64.deb`). If the station server was running, installing the new package restarts it for you.


## Going Back to an Earlier Version

If a new version gives you trouble, every setup command can install a particular older release. Use the real version number you want from the releases page — shown here with 1.0.0:

**Windows** (PowerShell):

```
& ([scriptblock]::Create((irm https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-windows.ps1))) -Version 1.0.0
```

**Mac** (Terminal):

```
curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash -s -- --version 1.0.0
```

**Linux or Raspberry Pi** (terminal):

```
curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --version 1.0.0
```

> **Linux: installing an older package.** — If your package tool refuses because a newer version is already installed, remove SDS Studio first (`sudo apt remove sdsstudio`, which keeps your station settings), then run the command again.


## Uninstalling on Windows

1. Close SDS Studio.
2. Click **Start → Settings → Apps → Installed apps** (on Windows 10: **Start → Settings → Apps → Apps & features**).
3. Find **SDS Studio** in the list. On Windows 11, click the **…** button at its right; on Windows 10, click the entry. Click **Uninstall**, then **Uninstall** again to confirm.
4. Click **Yes** when Windows asks for permission.
5. The SDS Studio uninstaller opens. Click **Uninstall**, wait a moment, then click **Close**.

Or: click **Start**, open the **SDS Studio** folder, and click **Uninstall**. The uninstaller removes `C:\Program Files\SDS Studio`, the Start-menu folder, and the Desktop shortcut.

Your settings and history are **kept** on purpose, so a reinstall picks up where you left off. To remove them too, open **File Explorer**, type `%APPDATA%` in the address bar, press **Enter**, and delete the **SdsStudio** folder; then do the same with `%LOCALAPPDATA%` (recordings). Back them up first if you might want them.


## Uninstalling on a Mac

1. Quit SDS Studio (**SDS Studio → Quit SDS Studio**, or **Command + Q**).
2. Open **Finder → Applications**, drag **SDS Studio** to the **Trash**, and empty the Trash.
3. If you added the `sds` command during setup, remove it in Terminal: `sudo rm /usr/local/bin/sds` (type your Mac password when asked).

To remove your settings and history too: in Finder choose **Go → Go to Folder…**, type `~/Library/Application Support`, press **Return**, and drag the **SdsStudio** folder to the Trash.


## Uninstalling on Linux and the Raspberry Pi

| To do this | Debian / Ubuntu / Raspberry Pi OS | Fedora / RHEL | openSUSE |
| --- | --- | --- | --- |
| Remove the program, keep the station settings in `/etc/sdsstudio` | `sudo apt remove sdsstudio` | `sudo dnf remove sdsstudio` | `sudo zypper remove sdsstudio` |
| Remove the program **and** the station settings | `sudo apt purge sdsstudio` | `sudo dnf remove sdsstudio`, then `sudo rm -r /etc/sdsstudio` | `sudo zypper remove sdsstudio`, then `sudo rm -r /etc/sdsstudio` |

Removing the package stops the station server and switches it off first. It never deletes your station settings (`/etc/sdsstudio/server.json`, which holds your scanners and the access token), so if you install SDS Studio again later your phones keep working. Only `sudo apt purge sdsstudio` deletes them on Debian, Ubuntu, and Raspberry Pi OS; Fedora, RHEL, and openSUSE have no purge, so delete the folder yourself with `sudo rm -r /etc/sdsstudio` if you want it gone.

> **Your station's hit history is kept.** — Removing the package never deletes the station's activity history in `/var/lib/sdsstudio`. If you want it gone, back it up first (Chapter 9), then delete it with `sudo rm -r /var/lib/sdsstudio`. Your own desktop-app settings in `~/.config/SdsStudio` are also kept; delete that folder if you want a completely clean slate.

If you used a portable `.zip` on any computer, just delete the folder you unpacked.


## Troubleshooting

- **The setup says it installed, but SDS Studio still shows the old version.** — Close every SDS Studio window and start it again. On Windows, make sure you are not running a portable copy from another folder.
- **Windows: "The installer stopped (code …)" while updating.** — SDS Studio was probably still running. Close it and run the setup again; click **Yes** at the Windows permission box.
- **Mac: the updated app will not open.** — Approve it once more as in Chapter 3.
- **Pi: my phone asks for the token again after updating.** — You answered `n` to 'Keep them?', which makes a new token. See the new one with `sudo cat /etc/sdsstudio/server.json`.
- **Pi: the station did not come back after updating.** — Check `sudo journalctl -u sdsstudio-server -n 50` and Chapter 5's troubleshooting.
- **`sds check-update` says no newer release, but the releases page shows one.** — It cannot see releases marked 'pre-release' or still being prepared, and it reports 'no newer release' when it cannot reach GitHub. Check the releases page directly.


# 9. Troubleshooting and Keeping It Running

*Symptom-by-symptom fixes for every computer, quick health checks, backups, and keeping a Raspberry Pi station healthy for years.*

> **In a nutshell** — Most problems are one of five things: the scanner is in the wrong USB mode (unplug, replug, choose again), a Linux account was just added to **dialout** but has not logged out and back in, a one-time security approval on Windows or Mac, a wrong access token, or an SDS200 whose network address changed. Find your symptom in the tables below. And keep three backups: a **full copy of the SD card**, your **SDS Studio settings folder**, and (on a Pi) the **station's settings and hit history**.


## Three Quick Health Checks

These tell you in seconds which part is at fault. Use your own port name or address instead of the examples. On Windows, type `& "C:\Program Files\SDS Studio\sds.exe"` in place of `sds`.

| Check | Type this | Good result |
| --- | --- | --- |
| Can the computer see the scanner's serial port? | `sds ports` | A list that includes the scanner's port, e.g. `/dev/ttyACM0` or `COM5`. |
| Does the scanner answer over USB? | `sds status --serial /dev/ttyACM0` | The model, firmware, and what it is doing now. |
| Does an SDS200 answer over the network? | `sds status --udp 192.168.1.60` | The same, over the network. |

If the checks work but the desktop app does not, the problem is in the app's settings (for example the wrong port picked in the **Live** tab). If the checks fail too, the problem is the cable, the scanner's mode, permissions, or the network — see the tables below.


## Installing: Symptom → Fix

| Symptom | Fix |
| --- | --- |
| **Windows: "Windows protected your PC"** (blue box) | Normal for an unsigned build. Click **More info**, then **Run anyway**. One time only. (Chapter 2) |
| **Windows: User Account Control says "Publisher: Unknown"** | Normal for an unsigned build. Click **Yes**. |
| **Windows: 'irm' is not recognized** | You are in the old Command Prompt. Open **Windows PowerShell** instead. (Chapter 2) |
| **Windows: "The installer stopped (code …)"** | You clicked **No** at the permission box, or SDS Studio was still open. Close it and run the setup again, clicking **Yes**. |
| **Mac: "SDS Studio" cannot be opened because Apple cannot check it** (Gatekeeper) | macOS 12–14: **right-click** SDS Studio in Applications → **Open** → **Open**. macOS 15 or newer: **System Settings → Privacy & Security → Open Anyway**. One time only. (Chapter 3) |
| **Mac: "Please run this WITHOUT sudo."** | Paste the Mac command again with no `sudo` in front. |
| **Mac: "SDS Studio needs macOS 12 (Monterey) or newer."** | Update macOS if your Mac allows it; otherwise SDS Studio cannot run on it. |
| **Linux: "This setup needs administrator rights."** | Paste the command again exactly as shown in Chapter 4 — it must end with the words `sudo bash`. |
| **Linux / Pi: "This is a 32-bit system"** or **"Your Raspberry Pi OS is the 32-bit version"** | Install **Raspberry Pi OS (64-bit)** with Raspberry Pi Imager, then run the setup again. (Chapter 5) |
| **Any: "Could not reach GitHub"** | Check the internet connection (open any web page). Then try again, or install by hand from the releases page. If the internet works, there may be no finished release yet: on Linux or a Pi, use the command in Chapter 4 or 5 with its `--version` ending. |
| **Any: "The download is damaged (checksum mismatch)."** | Run the setup again for a fresh download. |
| **Any: "Release … has no … package / installer / disk image"** | That release is missing your file. Check the releases page, or install an earlier release with the version option. (Chapter 8) |
| **Linux: "Unable to locate package" installing by hand** | Put `./` before the file name and run the command from the folder holding the file (`cd ~/Downloads`). |


## Connecting the Scanner: Symptom → Fix

| Symptom | Fix |
| --- | --- |
| **The scanner never asks "Select USB mode"** | On the SDS200, use the USB port on the **front** of the radio, not the one on the back. Then try a different USB cable (charge-only cables have no data wires) and a different USB socket on the computer. Make sure the scanner is on. |
| **The SD card does not appear as a drive** | The scanner is in Serial Port mode. Unplug, replug, press **E / yes** (Mass Storage). |
| **Serial port not found** — the **Live** tab's port box is empty, or `sds ports` says "No serial ports found. Is the scanner's USB mode set to Serial?" | The scanner is in Mass Storage mode or unplugged. Eject the card, unplug, replug, press **. / no** (Serial Port), then click **↻** in the Live tab. |
| **Linux / Pi: "permission denied" on /dev/ttyACM0** (or similar) | Your account is not in the **dialout** group yet, or you have not logged out since being added. Run `sudo usermod -aG dialout $USER`, then **log out and back in** (or restart). Check with `groups` — it should list `dialout`. |
| **Windows / Mac: the port is "in use" or "access denied"** | Another program has the scanner open. Close Uniden Sentinel, ProScan, or any other scanner program — and stop a Raspberry Pi station that uses the same scanner. |
| **Windows: the scanner shows with a yellow triangle in Device Manager** | Windows did not set up the serial port. Try another cable and socket; if it persists, check Uniden's support page for your scanner for a USB driver. |
| **"No BCDx36HP data in …" when opening the card** | Pick the top of the card or its `BCDx36HP` folder in the folder picker. (Chapter 7) |
| **SDS200 on the network: never connects, or "Lost contact"** | The scanner's address may have changed — check your router's connected-devices list and type the new address in the Live tab. Make sure the Ethernet lights are on and the computer is on the same network. |
| **SDS200 on the network: a firewall is blocking the replies (UDP)** | SDS Studio talks to the SDS200 on **UDP port 50536**. On Windows, if a **Windows Defender Firewall** box appeared and you clicked **Cancel**, allow SDS Studio on **Private networks** in **Windows Security → Firewall & network protection → Allow an app through firewall**. Third-party firewalls: allow SDS Studio, or UDP port 50536 to the scanner's address. Make sure your network is set to **Private**, not **Public**. |
| **Mac (macOS 15+): the SDS200 never answers** | Allow local network access: **System Settings → Privacy & Security → Local Network** → switch **SDS Studio** on. |


## The Raspberry Pi Station: Symptom → Fix

| Symptom | Fix |
| --- | --- |
| **The station server won't start** ("WARNING: The station server did not start.") | Read why: `sudo journalctl -u sdsstudio-server -n 50`. The last lines name the problem. |
| **journalctl says "No scanners are configured."** | Connect a scanner and run the setup again, answering `n` to 'Keep them?' so it asks about scanners. (Chapter 5) |
| **journalctl says "No access token. Refusing to start an open web remote."** | The settings file lost its token. Run the setup again and let it make one, or add one by hand (`sdsstudio-server --generate-token`). (Chapter 5) |
| **journalctl says "can't listen on 0.0.0.0:8536"** | Something else uses that port. Run the setup again and pick another port, such as 8537. |
| **journalctl says "Problems in /etc/sdsstudio/server.json" or "Couldn't read the config file"** | A hand edit has a mistake (missing comma, misspelled setting name, a scanner with both `serial` and `udp`). Fix it with `sudo nano /etc/sdsstudio/server.json`, or rerun the setup. |
| **Token rejected** — the phone says "That token wasn't accepted. Check it and try again." | Type it again exactly — it is case-sensitive. See the real token with `sudo cat /etc/sdsstudio/server.json`. If you reran the setup and answered `n` to 'Keep them?', the token changed. |
| **The phone cannot reach the page at all** | Phone on the same Wi-Fi (not cellular)? Typed `http://` and `:8536`? Station running (`systemctl status sdsstudio-server`)? If the `.local` name fails, use the number address. If a firewall is on, allow TCP port 8536 (`sudo ufw allow 8536/tcp`). |
| **The bookmark stopped working after a power cut** | The Pi got a new address from the router. Find it with `hostname -I` on the Pi, and set a **DHCP reservation** in your router so it never changes. |
| **The USB scanner on the Pi stopped responding after it was unplugged** | Plug it back in and choose **Serial Port** again. Then `sudo systemctl restart sdsstudio-server`. |


## Audio: Symptom → Fix

| Symptom | Fix |
| --- | --- |
| **No audio on macOS** — "Could not start SoX 'play' for macOS audio output. Install SoX with 'brew install sox'." | Install SoX: `brew install sox` (install Homebrew first from https://brew.sh if needed). Then try again. |
| **No audio on Linux / Pi** — "Could not start 'aplay' for audio output." | Install the ALSA utilities: `sudo apt install alsa-utils` (Fedora: `sudo dnf install alsa-utils`). |
| **No audio, and another program is listening to the SDS200** | The SDS200 is reported to stream to one listener at a time. Close the other listener. If one just disconnected, wait about a minute — SDS Studio retries by itself. |
| **Audio is silent but connected** | The scanner sends silence while nothing is being received. Wait for a transmission. |


## Backups: What to Copy, and When

SDS Studio already protects your card by backing up your lists on the card before every save (Chapter 7). These extra copies protect you if the card, the computer, or the Pi itself fails.

| What | Where it is | When to copy it |
| --- | --- | --- |
| **The whole SD card** | The scanner's microSD card (Mass Storage mode or a card reader) | Before your first change, then after every programming session — into a new dated folder each time. (Chapter 6) |
| **SDS Studio's settings and hit history (desktop)** | Windows `%APPDATA%\SdsStudio`; Mac `~/Library/Application Support/SdsStudio`; Linux `~/.config/SdsStudio` | Every few months, or before reinstalling. Close SDS Studio first so `activity.db` is copied cleanly. |
| **Audio recordings** | Windows `%LOCALAPPDATA%\SdsStudio\Recordings`; Mac `~/Library/Application Support/SdsStudio/Recordings`; Linux `~/.local/share/SdsStudio/Recordings` | Whenever you want to keep them. |
| **The Pi station's settings and token** | `/etc/sdsstudio/server.json` | After setup, and after any change. |
| **The Pi station's hit history** | `/var/lib/sdsstudio/` (mainly `activity.db`) | Every month or so. |


### Backing up a Raspberry Pi station

On the Pi, these commands pause the station for a moment (so the database is copied cleanly), copy both files into a dated folder in your home folder, and start it again. Change the date to today's:

```
mkdir -p ~/sdsstudio-backup-2026-10-18
sudo systemctl stop sdsstudio-server
sudo cp -a /etc/sdsstudio/server.json /var/lib/sdsstudio ~/sdsstudio-backup-2026-10-18/
sudo systemctl start sdsstudio-server
sudo chown -R $USER ~/sdsstudio-backup-2026-10-18
```

Then copy that folder off the Pi — for example to a USB stick, or to your computer with `scp -r pi@raspberrypi.local:sdsstudio-backup-2026-10-18 .` run on the computer (with your own username and hostname). A backup that stays on the Pi's own card does not protect you from that card failing.

> **The settings file contains your token.** — Keep the backup of `server.json` somewhere private. Anyone who has the token can control your scanners from your network.


### Restoring a Pi station on a new card

1. Set up the new Pi card and run the one-command setup as in Chapter 5 (any answers will do — they are about to be replaced).
2. Copy your backup folder onto the Pi.
3. Stop the station: `sudo systemctl stop sdsstudio-server`.
4. Put the files back (with your own backup folder's name): `sudo cp ~/sdsstudio-backup-2026-10-18/server.json /etc/sdsstudio/server.json` and `sudo cp -a ~/sdsstudio-backup-2026-10-18/sdsstudio/. /var/lib/sdsstudio/`.
5. Give them back to the station's own account: `sudo chown sdsstudio:sdsstudio /etc/sdsstudio/server.json` and `sudo chown -R sdsstudio:sdsstudio /var/lib/sdsstudio`, then `sudo chmod 600 /etc/sdsstudio/server.json`.
6. Start it: `sudo systemctl start sdsstudio-server`. Your phone's saved token works again.


## Keeping a Raspberry Pi Station Running

- **Use the official power supply.** Most strange Pi problems — random restarts, USB devices dropping off — come from a weak power supply or a long, thin cable.
- **Use a good card, and keep space free.** A 32 GB or larger A2-rated microSD card, or an SSD for heavy recording. Check free space now and then with `df -h /` (the **Use%** column).
- **Keep the Pi's own software up to date** every month or so: `sudo apt update` and then `sudo apt full-upgrade`, then restart with `sudo reboot`. The station starts again by itself.
- **Update SDS Studio** by running the one-command setup again and keeping your settings (Chapter 8).
- **After any restart, check it once**: open the station on your phone, or run `systemctl status sdsstudio-server` and look for **active (running)**.
- **Shut down properly** with `sudo shutdown -h now` before unplugging the Pi's power. Pulling the plug while it is writing can damage its card.
- **Give the Pi a fixed address** with a DHCP reservation in your router, so phones always find it.
- **Keep it private**: home network or VPN only, never port forwarding (Chapter 5, 'Keeping It Safe').


## Getting Help

If nothing here fixes it, report the problem on the project's GitHub page, **https://github.com/KE4CON/SdsStudio** (use its **Issues** tab). Include:

- Your computer and system version (for example 'Windows 11', 'macOS 15.1 on Apple Silicon', 'Raspberry Pi 5, Raspberry Pi OS 64-bit').
- Your scanner model (SDS100 or SDS200) and how it is connected (SD card, USB serial, or network).
- Your SDS Studio version (the setup prints it, for example `v1.0.0`).
- The **exact** message you saw — copy and paste it rather than retyping.
- For a Pi station, the output of `sudo journalctl -u sdsstudio-server -n 50`.

> **Never post your access token.** — Before you paste a settings file or log into a public report, remove the token. Post `"token": "(removed)"` instead.
