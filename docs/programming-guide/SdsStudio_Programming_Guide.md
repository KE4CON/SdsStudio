# SDS Studio Programming Guide

*How SDS Studio works inside, and why it was built that way — the maintainer's book.*

*Generated December 27, 2026 · Markdown is the living source of truth.*


---


# 1. Introduction

*What SDS Studio is, how the repository is laid out, and the house rules that shape every file.*


## What This Is / What It Is For

This is the maintainer's book for **SDS Studio**, the open-source program that programs and controls the Uniden **SDS100** and **SDS200** scanners. The User Manual tells a person which buttons to press. This book tells the next programmer — or a curious ham who wants to know what is going on inside — how each part of the code works and, just as important, **why it was built the way it was**.

Every chapter follows the same pattern. It opens with what the part is for and a one-sentence summary. Each section then answers three questions in order: **What it does**, **Why it was built this way**, and **How it works**, with real excerpts copied out of the source files. Each chapter closes with the design takeaways and a **Maintainer's rule** — the one thing you must not break when you change that part.

> **The one-sentence version** — SDS Studio is a stack of small, separately tested C# libraries — file formats, scanner protocol, and services — with three thin programs (desktop app, command line, station server) sitting on top, all built around one promise: never damage the user's SD card and never lose a logged hit.

> **Jargon, in plain words** — **Scanner** — a radio receiver that steps through many channels and stops on the one that is active. **SD card** (Secure Digital memory card) — the removable memory card inside the scanner that holds all of its programming. **Favorites list** — the scanner's word for a user-made collection of systems and channels. **Hit** — one transmission the scanner heard, from the moment the audio opened until it closed.


## What SDS Studio Does

**What it does.** SDS Studio replaces and extends Uniden's own Sentinel software. It reads and writes the scanner's microSD card offline (favorites lists, the scanner's own settings, and the built-in HomePatrol database), checks the programming for mistakes before it goes on the card, imports channels from CHIRP, ICS-205 radio plans and RadioReference, draws systems on a map, controls a connected scanner live over USB or the SDS200's network port, logs every hit to a local database, raises phone and Home Assistant alerts, plays and records the SDS200's network audio, and can run headless on a Raspberry Pi with a phone-friendly web remote.

**Why it was built this way.** The project's rules (in `CLAUDE.md` at the repository root) lock the scope to the two scanners the author owns, so every feature can be tested on real hardware. Uniden's file specification also covers the SDS150, and the BCD436HP/BCD536HP share the same file format; the code stays tolerant of those files, but no document, label or release note may claim support for them.

**How it works.** The code is split into libraries by concern, and the programs are thin. The rest of this chapter walks the repository, the layer rule that keeps it tidy, how to build and test it, and the house standards you will see repeated in every later chapter.


## The Repository Layout

**What it does.** The solution file lists every project. It uses the newer XML solution format (`.slnx`), which is short enough to read in full:

```
<Solution>
  <Project Path="SdsStudio.Cli/SdsStudio.Cli.csproj" />
  <Project Path="SdsStudio.Core/SdsStudio.Core.csproj" />
  <Project Path="SdsStudio.Desktop/SdsStudio.Desktop.csproj" />
  <Project Path="SdsStudio.Protocol/SdsStudio.Protocol.csproj" />
  <Project Path="SdsStudio.Server/SdsStudio.Server.csproj" />
  <Project Path="SdsStudio.Services/SdsStudio.Services.csproj" />
  <Project Path="SdsStudio.Tests/SdsStudio.Tests.csproj" />
</Solution>
```

The table below says what each project is for and which chapters cover it.

| Project | Layer | What lives there | Chapters |
| --- | --- | --- | --- |
| `SdsStudio.Core` | 1a | SD-card file formats (`.hpd`/`.cfg`), the favorites tree, the HomePatrol database reader, validation, CSV/CHIRP/ICS-205, diff, geography math, the editing tools (undo, copy/paste, bulk edit, quick keys), card-to-card sync, backups, the card's own folders, the ICS 214 form, database-change checks, the trip planner, the ZIP table and the RepeaterBook mapper. No radio, no network, no UI. | 2–7, 14–17 |
| `SdsStudio.Protocol` | 1b | The Uniden remote-command protocol: transports, response framing, `ScannerClient`, GSI/waterfall/analyze parsing, and the RTSP/RTP/G.711 audio framing. | 8, 9 |
| `SdsStudio.Services` | 2 | Everything with a lifetime or a network: hit logging, the SQLite activity store, alerts (ntfy, MQTT), audio playback/recording/transcription, RadioReference and RepeaterBook clients, card activity import, the ICS 214 hit reader and PDF maker, map tiles, rig link, settings, update check, the station host and the desktop `LiveSession`. | 4, 7, 9–12, 15–17 |
| `SdsStudio.Desktop` | 3 | The Avalonia desktop app (`SdsStudio` executable): the `AppServices` composition root, one view-model per tab, the import windows, and the Program tab's editing UI. | 13–17 |
| `SdsStudio.Cli` | 3 | The `sds` command-line tool. | 1, 11, 15–17 |
| `SdsStudio.Server` | 3 | The headless station server and phone web remote (`sdsstudio-server`). | 11 |
| `SdsStudio.Tests` | — | xUnit tests for every layer, with fakes for transports, scanners, audio servers and web services. | 18 |

Outside the projects you will find `docs/` (these guides and their generator), `scripts/` (packaging and the one-command setup scripts), `build/` (Linux package files, macOS entitlements, the Windows signing shim), `samples/` (an example favorites list, a CSV template and an example station config) and `.github/workflows/` (continuous integration and the release pipeline).


## The Layer Rule

**What it does.** `CLAUDE.md` defines four layers and forbids mixing concerns across them. Core (1a) and Protocol (1b) are pure libraries. Services (2) consumes only Core and Protocol. The three hosts (3) consume Services and the Core/Protocol models, and **never speak the wire protocol or parse files themselves**.

**Why it was built this way.** Two reasons. First, testing: a class that only turns text into objects can be tested with a string, and a class that only talks through an interface can be tested with a fake. Second, sharing: the desktop app, the command line and the Raspberry Pi server all need the same polling, hit logging and alerting. If that logic lived in a view-model, the server would have to copy it — and copies drift. Putting it in Services means there is exactly one implementation.

**How it works.** The rule is enforced by the project references themselves: a project simply cannot call code it does not reference. The Services project file references only the two layer-1 libraries:

```
<ItemGroup>
  <ProjectReference Include="..\SdsStudio.Core\SdsStudio.Core.csproj" />
  <ProjectReference Include="..\SdsStudio.Protocol\SdsStudio.Protocol.csproj" />
</ItemGroup>
```

The station server shows the other half of the rule. Its source files import only the Services namespace for station work; every scanner command goes through `StationHost`, never through `ScannerClient` directly. Its class comment says so in as many words:

```
/// The web side of the station: ASP.NET Core minimal APIs + WebSockets over a <see cref="StationHost"/>.
/// Serves the self-contained phone page, a small JSON API and a live WebSocket feed. Every API and
/// WebSocket request must carry the access token (<c>?token=</c> or <c>Authorization: Bearer</c>);
/// the page itself holds no data and is served to anyone so it can ask for the token.
/// This class never speaks the scanner protocol — commands go through <see cref="StationHost"/>.
```

> **Two libraries at the bottom** — `SdsStudio.Protocol.csproj` references no other SDS Studio project — only the `System.IO.Ports` package. Core and Protocol are side by side at the bottom (layers 1a and 1b), so file-format code and wire-protocol code cannot reach each other even by accident. An older, unused Protocol → Core reference was removed when Phase 3 was closed.

> **Jargon, in plain words** — **Layer** — a group of code that is only allowed to call the groups beneath it. **Project reference** — a line in a `.csproj` file that lets one library use another; without it the compiler refuses. **Host** — a program that starts things up and owns the window, console or web server; the real work happens in the libraries it hosts.


## Building and Testing

**What it does.** SDS Studio targets **.NET 10** and builds with the standard `dotnet` command-line tools on Windows, macOS and Linux (including a Raspberry Pi). The session checklist in `CLAUDE.md` asks you to build and run the tests before changing anything:

```
dotnet build SdsStudio.slnx
dotnet test SdsStudio.slnx
```

**Why it was built this way.** Building the whole solution at once means a change in Core that breaks the server is caught immediately, not when someone packages a release. The shared `Directory.Build.props` turns on the same compiler settings for every project — latest C# language version, nullable reference types and implicit `using` directives (warnings are reported but do not fail the build):

```
<PropertyGroup>
  <LangVersion>latest</LangVersion>
  <Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings>
  <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
</PropertyGroup>
```

The same file also sets the assembly metadata once for every project — `Product`, `Company`, `Authors`, `Copyright` and `RepositoryUrl` — so the desktop app, `sds` and the station server cannot drift apart. Its partner, `Directory.Build.targets`, is read *after* each project file (so the project's `OutputType` is already known) and copies the `LICENSE` file beside every program: the GNU GPL v3 asks that the license travel with each copy, and this puts it in every build folder, publish folder and installer without a step in each packaging script. The wording users see — name, version, copyright and the no-warranty notice — lives in one class, `AppInfo` in `SdsStudio.Services`, which the Preferences tab's **About SDS Studio** section, `sds --version` and `sdsstudio-server --version` all print. A test (`AppInfoTests`) checks that `AppInfo.Copyright` matches the assembly's `Copyright` attribute and that `LICENSE` reaches the build output.

**How it works.** The continuous-integration workflow (Chapter 18) runs the same restore, build and test commands on Ubuntu, Windows and macOS for every push and pull request. The test project copies its fixture files (sample `.hpd` and `.cfg` files, a small fake HomePatrol database, RadioReference captures) next to the test assembly so tests can open them by path.

> **Running one program** — To try the command-line tool while developing, run it through the project: `dotnet run --project SdsStudio.Cli -- validate samples/sample_favorites.hpd`. The two dashes separate `dotnet` options from the tool's own arguments.


## The House Standards That Shape the Code

Several rules in `CLAUDE.md` show up in almost every file. Knowing them in advance makes the code much easier to read.


### Lossless edits

The scanner's files must survive a load and save **byte for byte** when nothing was changed. Unknown records and columns are kept verbatim and in position, and typed properties read and write a single column by index — they never rebuild a line from scratch. Chapter 2 shows how `HpdRecord` and the node classes achieve this; Chapters 5 and 6 reuse the same idea for the HomePatrol database and the scanner settings.


### Backup-of-record

Two things in SDS Studio are treated as the user's irreplaceable record. On the card, every save first copies `favorites_lists` to an `SdsStudio_backups` folder beside `BCDx36HP`, then deletes `app_data.cfg` as Uniden's specification requires (Chapter 2). For live activity, the local SQLite hit log is the record: MQTT, ntfy, the web remote and every other integration are one-way, best-effort extras that may fail without stopping a hit from being logged and without ever throwing back into the scanner polling loop (Chapter 10).


### Spec-sourced values and "Unverified on hardware"

Every protocol command, file keyword, column index and range comes from Uniden's published specifications, cited in comments. Where the specification is silent or garbled, the code says so in a comment **and** the item is listed under "Unverified on hardware" in `CLAUDE.md` until it is confirmed against a real radio. You will see warning callouts with that label throughout this book; Chapter 19 collects them all.


### No magic strings or numbers

Command codes, ports and file keywords are named constants: `ScannerCommands.GetScannerInfo` rather than `"GSI"`, `UdpScannerTransport.DefaultPort` rather than `50536`, `ConventionalChannel.Keyword` rather than `"C-Freq"`. If you need a new one, add a constant next to its siblings and cite where it came from.


### No CheckBox, and other UI rules

Avalonia 12's `CheckBox` control has a confirmed rendering bug (AvaloniaUI/Avalonia#20726; see the KE4CON Engineering Standard's `STACK-DOTNET.md`), so the desktop app uses `ToggleButton` with a full three-selector style set instead. The same section of `CLAUDE.md` has rules for tabular lists, evenly spaced items and per-row lookups. They matter only to the desktop app, which Chapter 13 covers, with examples of each rule.


### Never throw into someone else's loop

Network-calling services catch their own failures, record them in a `LastError`-style property or an event, and return normally. The pattern recurs in the update checker, the tile store, the alert sinks, the rig link, the RadioReference client and the audio player. When you read a `catch (Exception ex)` that "just" records a message, that is deliberate — and it is never silent, because the message is always surfaced somewhere a user can see it.


### Test timing

Tests that relay through background tasks or real sockets use generous timeouts (5–10 seconds) or poll for a condition with a clear failure message — never a single tight fixed delay. This rule was learned the hard way: a 500 ms fake-transport timeout flaked under full-suite load. Chapter 18 shows the polling helpers.


## How to Read the Rest of This Book

Chapters 2 through 7 cover the offline side: the card's files, validation, imports, the HomePatrol database, the scanner's own settings and the map math. Chapters 8 through 12 cover the live side: the remote-command protocol, network audio, hit logging and alerts, the station server, and the rig link and update check. Chapter 13 covers the desktop shell: start-up and shutdown, the `AppServices` composition root, each tab's view-model, how tabs stay in sync, the import windows and the house UI rules. Chapter 14 covers the Phase 6 editing tools — undo, copy and paste, bulk edit, the quick-key planner, sorting and number tags — and how the Program tab uses them. Chapters 15 to 17 cover the newer card and report features: card-to-card sync, the backup browser and the folders the scanner writes itself (15); the ICS 214 export, the database-changes report and the trip planner (16); and the RepeaterBook import, the scanner's ZIP table and the database's multi-state file (17). Chapter 18 covers tests, CI and packaging, and Chapter 19 is a reference: a glossary, keyword and command tables, and the full "Unverified on hardware" list.

Excerpts are copied from the source files exactly; a line containing only **…** means lines were left out at that point. Indentation common to every line of an excerpt has been removed so it fits the page.


## Why It Matters / Design Takeaways

- The scanner card holds hours of a user's work. Every design choice in the file layer starts from "what if this goes wrong on their only copy?"
- The layer rule is what lets three different programs share one implementation of polling, logging and alerting.
- Spec citations and the "Unverified on hardware" list keep guesses from quietly becoming facts.
- Best-effort integrations never get to break the things that matter: the card and the hit log.

> **Maintainer's rule** — Put new logic in the lowest layer that can hold it, cite the specification for every protocol or file value, and if you cannot cite it, add it to "Unverified on hardware" in `CLAUDE.md` in the same commit.


# 2. The SD Card and Uniden's File Format

*How .hpd and .cfg files are read, kept lossless, turned into a tree, edited in place, and saved with a backup.*


## What This Is / What It Is For

Everything the scanner knows lives on its microSD card in plain-text files that Uniden calls the **HomePatrol format**: favorites lists (`.hpd`), the list index and settings (`.cfg`), and the built-in database. This chapter covers the bottom of the stack — the classes that read and write those files — and the card object that wraps every save in a backup.

> **The one-sentence version** — A Uniden file is a list of tab-separated lines; SDS Studio keeps every line as a list of raw text columns, builds a tree view on top by line order, edits single columns in place, and so writes back exactly what it read except for the cells you changed.

> **Jargon, in plain words** — **Record** or **sentence** — one line of a Uniden file: a keyword such as `C-Freq` followed by its values, separated by TAB characters. **Column** or **field** — one of those values. **Round trip** — loading a file and saving it again; a lossless round trip produces identical bytes. **Latin-1** — a text encoding in which every one of the 256 possible byte values maps to exactly one character.


## What the Files Look Like

Here are the first lines of `samples/sample_favorites.hpd`, the example favorites list in the repository. The gaps are TAB characters; the empty columns between tabs are real, meaningful positions:

```
TargetModel	BCDx36HP
FormatVersion	1.00
Conventional			Sample County	Off		Conventional	1	1	0	Off	Off	400	Manual	8
C-Group			Fire	Off	42.315000	-88.448000	15.0	Circle	Off	Global
C-Freq			Fire Dispatch	Off	154415000	NFM	Tone=C100.0	3	Off	2	0	Off	Auto	Off	On	1	Off
```

The first word on each line is the **keyword**. `TargetModel` and `FormatVersion` are a header. `Conventional` starts a conventional system, `C-Group` starts a department inside it, and `C-Freq` is a channel in that department. Notice that nothing on the `C-Freq` line says which department it belongs to — the hierarchy is implied purely by the **order of lines**. The two empty columns right after each keyword are `MyId` and `ParentId`, which favorites lists leave blank (the HomePatrol database fills them in; see Chapter 5).


## HpdRecord: One Line, Kept Raw

**What it does.** `HpdRecord` (in `SdsStudio.Core/Hpd/HpdRecord.cs`) holds one line as a keyword plus a list of field strings, and can turn itself back into a line.

**Why it was built this way.** Uniden's specification lists the columns for every record, but real files contain reserved columns, columns added in later firmware, and records SDS Studio has never heard of. If the code parsed lines into typed objects and rebuilt them on save, anything it did not model would be lost. Keeping the raw strings means an unknown column is simply carried along untouched.

**How it works.** Reading past the end of a short line returns an empty string, and writing past the end pads with empty fields so the column lands at the right index:

```
public string Get(int index) => index < Fields.Count ? Fields[index] : string.Empty;

public void Set(int index, string value)
{
    while (Fields.Count <= index) Fields.Add(string.Empty);
    Fields[index] = value;
}

public static HpdRecord Parse(string line)
{
    if (line.Length == 0) return new HpdRecord(string.Empty);
    var parts = line.Split('\t');
    return new HpdRecord(parts[0], parts.Skip(1));
}

public string ToLine() => Fields.Count == 0 ? Keyword : Keyword + "\t" + string.Join('\t', Fields);
```

`Split('\t')` keeps empty fields, including trailing ones, so a line that ends with two tabs comes back with two tabs. `ToLine` joins the same fields with the same separator.


## HpdFile: The Whole File, Byte for Byte

**What it does.** `HpdFile` is an ordered list of `HpdRecord` objects plus the two facts needed to write the file back exactly: which line ending it used, and whether the last line had one.

**Why it was built this way.** The specification says the files are ASCII, but a lossless tool cannot assume the specification is always obeyed. Reading as UTF-8 would turn an unexpected byte into a replacement character and change the file on save. Latin-1 maps each byte to exactly one character and back again, so even a stray byte survives:

```
// The spec says files are ASCII. Latin-1 maps every byte 1:1 to a char,
// so even unexpected bytes survive a load/save cycle unchanged.
public static readonly Encoding FileEncoding = Encoding.Latin1;

public List<HpdRecord> Records { get; } = new();
public string NewLine { get; set; } = "\r\n";
public bool EndsWithNewLine { get; set; } = true;
```

**How it works.** `Parse` hands the text to `Read`, which reads it line by line through a 64 KB buffer (so a large HomePatrol state file is never split in one go) and takes the line-ending style from the **first** line terminator. In a CRLF file a stray bare LF stays inside its line as content; in an LF file a CR stays at the end of the line's last field. `ToString` writes the records back with the detected ending, adding the final newline only if the original had one — so every mix of endings round-trips exactly:

```
public static HpdFile Parse(string text) => Read(new StringReader(text));
…
            if (ch != '\n') { line.Append(ch); lastWasTerminator = false; continue; }

            crlf ??= line.Length > 0 && line[^1] == '\r';
            if (crlf == true)
            {
                if (line.Length > 0 && line[^1] == '\r')
                {
                    line.Length--;
                    file.Records.Add(HpdRecord.Parse(line.ToString()));
                    line.Clear();
                    lastWasTerminator = true;
                }
                else
                {
                    line.Append(ch); // bare LF inside a CRLF file: content, not a terminator
                    lastWasTerminator = false;
                }
            }
            else
            {
                file.Records.Add(HpdRecord.Parse(line.ToString()));
                line.Clear();
                lastWasTerminator = true;
            }
        }
    }

    file.NewLine = crlf == false ? "\n" : "\r\n";
    // Text after the last terminator is a final line with no newline after it.
    file.EndsWithNewLine = lastWasTerminator;
    if (line.Length > 0) file.Records.Add(HpdRecord.Parse(line.ToString()));
    return file;
}
…
public override string ToString()
{
    var sb = new StringBuilder();
    for (int i = 0; i < Records.Count; i++)
    {
        sb.Append(Records[i].ToLine());
        if (i < Records.Count - 1 || EndsWithNewLine) sb.Append(NewLine);
    }
    return sb.ToString();
}
```

The test `Unmodified_file_round_trips_byte_for_byte` reads the sample file's bytes, parses them, writes them back and asserts the byte arrays are equal. A second theory covers CRLF with trailing empty fields, LF with no final newline, an empty file, and a blank line in the middle.

> **Known limitation: mixed line endings** — `HpdFile.Parse` picks one line ending for the whole file. A file that uses CRLF everywhere but ends its **last** line with a bare LF loses that last line: the code strips two characters (the length of CRLF) from a one-character ending. The streaming reader used for the HomePatrol database (`HpdStreamReader`, Chapter 5) handles this case correctly because it decides per line. Real Uniden files are consistently CRLF, so this has not been seen in practice, but if you touch `Parse`, add a test for it.


## FavoritesList: A Tree Built from Line Order

**What it does.** `FavoritesList` turns the flat record list into a tree: systems contain departments (and, for trunked systems, sites); departments contain channels or talkgroups; sites contain their frequencies.

**Why it was built this way.** Editors, validators and importers all want to ask questions like "which channels are in this department?" A tree answers those directly. But because the file itself has no nesting, the tree must be **derived** from line order and must write back in the same order — so the tree holds the original record objects, not copies.

**How it works.** `FromHpdFile` walks the records once, remembering the current system and the deepest node that can own children. Each keyword is attached only where it is legal (a `C-Group` only under a conventional system, a `TGID` only under a `T-Group`, and so on). Anything else — an unknown keyword, or a known one in a surprising place — is attached as a raw record at the current position, so it is written back exactly where it was found:

```
foreach (var r in file.Records)
{
    switch (r.Keyword)
    {
        case ConventionalSystem.Keyword:
            system = new ConventionalSystem(r); container = system; list.Items.Add(system);
            break;
…
        case ConventionalChannel.Keyword when container is ChannelGroup g:
            g.Children.Add(new ConventionalChannel(r));
            break;
        case Talkgroup.Keyword when container is TalkgroupGroup g2:
            g2.Children.Add(new Talkgroup(r));
            break;
        case SiteFrequency.Keyword when container is Site s:
            s.Children.Add(new SiteFrequency(r));
            break;
        default:
            AddRaw(r); // unknown or out-of-place: kept verbatim, in position
            break;
    }
}
```

Writing back is the reverse. Every node can **flatten** itself: its own record first, then each child in order, recursing into child nodes and emitting raw records as-is:

```
public IEnumerable<HpdRecord> Flatten()
{
    yield return Record;
    foreach (var child in Children)
    {
        if (child is HpdNode n) foreach (var r in n.Flatten()) yield return r;
        else if (child is HpdRecord r) yield return r;
    }
}
```

This is why records such as `Rectangle`, `BandPlan_P25`, `DQKs_Status` and `AvoidTgids` survive without SDS Studio having a class for each: they are children in the tree, in their original position.


## Typed Node Views: Editing Columns in Place

**What it does.** Each node class (`ConventionalSystem`, `TrunkSystem`, `Site`, `SiteFrequency`, `ChannelGroup`, `TalkgroupGroup`, `ConventionalChannel`, `Talkgroup` in `Nodes.cs`) is a **typed view** over its one `HpdRecord`. Its properties read and write a single column by index.

**Why it was built this way.** A property setter that changes only its own column cannot disturb any other column, known or unknown. `CLAUDE.md` makes this a hard rule: "Do not rebuild an `.hpd` line from typed fields — edit columns in place."

**How it works.** The columns shared by every node — `MyId`, `ParentId`, `Name Tag` and `Avoid` — live on the base class. Note how `Avoid` turns the file's `On`/`Off` text into a `bool` only at the property boundary; the record still holds the text:

```
// Columns shared by every node type: MyId, ParentId, Name Tag, Avoid.
public string MyId { get => Record.Get(0); set => Record.Set(0, value); }
public string ParentId { get => Record.Get(1); set => Record.Set(1, value); }
public virtual string Name { get => Record.Get(2); set => Record.Set(2, value); }
public bool Avoid { get => OnOff(Record.Get(3)); set => Record.Set(3, value ? "On" : "Off"); }
```

Where two record types store the same idea in different columns, the base class asks the subclass for the index. A conventional channel and a talkgroup both have a service type, a delay, a number tag and a priority, but at different positions, so `ChannelNode` declares abstract column numbers and each subclass fills them in. Here is the conventional channel's column map — frequency in column 4, modulation in 5, the audio option (tone, NAC, color code) in 6:

```
public sealed class ConventionalChannel : ChannelNode
{
    public const string Keyword = "C-Freq";
    public ConventionalChannel(HpdRecord record) : base(record) { }
    protected override int FuncTagColumn => 7;
    protected override int DelayColumn => 9;

    public long FrequencyHz
    {
        get => Frequency.TryParseHz(Record.Get(4), out var hz) ? hz : 0;
        set => Record.Set(4, value.ToString());
    }
    public string FrequencyMHz => Frequency.FormatMHz(FrequencyHz);
    public string Modulation { get => Record.Get(5); set => Record.Set(5, value); }
    /// <summary>Blank = all; otherwise "Tone=C100.0", "Tone=D023", "NAC=293", "ColorCode=1", "RAN=0", "Area=0".</summary>
    public string AudioOption { get => Record.Get(6); set => Record.Set(6, value); }
    public bool Attenuator { get => OnOff(Record.Get(8)); set => Record.Set(8, value ? "On" : "Off"); }
    public string VolumeOffset { get => Record.Get(10); set => Record.Set(10, value); }
    public string AlertTone { get => Record.Get(11); set => Record.Set(11, value); }
    /// <summary>Auto/1-15.</summary>
    public string AlertVolume { get => Record.Get(12); set => Record.Set(12, value); }
    /// <summary>Alert Light Color: Off/Blue/Red/Magenta/Green/Cyan/Yellow/White.</summary>
    public string AlertColor { get => Record.Get(13); set => Record.Set(13, value); }
    /// <summary>Alert Light Pattern: On/Slow Blink/Fast Blink.</summary>
    public string AlertPattern { get => Record.Get(14); set => Record.Set(14, value); }
    public override string NumberTag { get => Record.Get(15); set => Record.Set(15, value); }
    public override bool Priority { get => OnOff(Record.Get(16)); set => Record.Set(16, value ? "On" : "Off"); }
```

Frequencies are stored in the file as whole hertz (851.0125 MHz is `851012500`). `Frequency.FormatMHz` and `Frequency.TryParseHz` in `SdsStudio.Core/Frequency.cs` convert between that and the four-decimal MHz text users expect, always with invariant culture so a PC set to use commas as decimal separators still writes a valid file.


### Creating new nodes

New nodes start from a full row of default values (each one a value the specification allows), for example `ConventionalChannel.Create`. Adding a site to a trunked system places it before the first talkgroup department, because Uniden's own files put sites first:

```
public Site AddSite(string name)
{
    var s = Site.Create(name);
    // Sites conventionally precede T-Groups in Uniden files.
    var firstGroup = Children.FindIndex(c => c is TalkgroupGroup);
    if (firstGroup < 0) Children.Add(s); else Children.Insert(firstGroup, s);
    return s;
}
```


## SdCard: Backups and the app_data.cfg Rule

**What it does.** `SdCard` (in `SdsStudio.Core/SdCard.cs`) represents the card, or a copy of it on disk. You can point it at the card root or at the `BCDx36HP` folder; `TryOpen` accepts either. It knows the paths of every file the spec defines and performs every save.

**Why it was built this way.** The core design principle in `CLAUDE.md` is "Never Damage the Card." Two mechanics enforce it on every write: a backup is taken first, and `app_data.cfg` is deleted afterwards. Uniden's specification says a PC application **must** delete `app_data.cfg` when it writes program data, because that file holds the scanner's resume state (which channel, bank or tone-out it was on) and a stale copy could point into programming that has changed.

**How it works.** The backup folder sits **beside** `BCDx36HP`, never inside `favorites_lists`, where the scanner would see stray files:

```
public string BackupRoot => Path.Combine(Path.GetDirectoryName(DataRoot) ?? DataRoot, BackupFolderName);
public const string BackupFolderName = "SdsStudio_backups";
```

Saving a list is three lines — back up, write, invalidate — and every other save method on the class (`SaveIndex`, `SaveProfile`, `SaveDiscovery`) follows the same shape:

```
public void SaveList(FavoritesListEntry entry, FavoritesList list)
{
    BackupOnce();
    list.Save(Path.Combine(FavoritesFolder, entry.FileName));
    InvalidateResumeState();
}
```

The ordinary save backs up **once per `SdCard` object**, so a session that saves ten times produces one snapshot of the card as it was before the session began — which is the copy a user would want back. `TakeBackup` always makes a **new** backup; a restore or a card-to-card sync calls it so that the operation itself can be undone (Chapter 15). A second backup in the same second gets a `_2` suffix instead of overwriting the first:

```
private void BackupOnce()
{
    if (LastBackupPath is not null) return;
    TakeBackup();
}
…
public string? TakeBackup()
{
    if (!Directory.Exists(FavoritesFolder)) return null;
    var dest = UniquePath(Path.Combine(BackupRoot, $"{FavoritesBackupPrefix}{DateTime.Now.ToString(BackupStampFormat, System.Globalization.CultureInfo.InvariantCulture)}"), "");
    Directory.CreateDirectory(dest);
    foreach (var f in Directory.GetFiles(FavoritesFolder))
        File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), overwrite: false);
    LastBackupPath = dest;
    return dest;
}
…
private static string UniquePath(string basePath, string extension)
{
    var candidate = basePath + extension;
    for (int n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++)
        candidate = $"{basePath}_{n}{extension}";
    return candidate;
}
…
internal void InvalidateResumeState()
{
    if (File.Exists(AppDataPath)) File.Delete(AppDataPath);
}
```

Settings files (`profile.cfg`, `discvery.cfg`) also get their own one-time copy, `profile_<stamp>.cfg` and so on, in the same backup folder (Chapter 6).

> **Watch for** — `SdCard.CreateList` writes a new list file and saves `f_list.cfg`, then deletes `app_data.cfg`, but it does **not** call `BackupOnce` first. The new list file cannot overwrite anything, but `f_list.cfg` is rewritten without a prior snapshot. If you touch this method, consider adding the backup call so every write path matches.

> **Jargon, in plain words** — **`BCDx36HP`** — the folder name Uniden uses on the card for all scanner data (it comes from the older BCD436HP/BCD536HP models that share the format). **`app_data.cfg`** — the scanner's resume-state file; deleting it simply makes the scanner start fresh. **Snapshot** — a copy of files taken at one moment, kept so you can go back.


## FavoritesIndex and f_list.cfg

**What it does.** `favorites_lists/f_list.cfg` is the index of favorites lists: one `F-List` record per list giving its display name, file name, location-control and monitor switches, quick key, number tag, and a long run of startup and system quick-key switches. `FavoritesIndex` and `FavoritesListEntry` (in `SdsStudio.Core/Favorites/FavoritesIndex.cs`) are typed views over it, built exactly like the node classes.

**Why it was built this way.** The index is just another HomePatrol-format file, so it reuses `HpdFile` and keeps everything it does not model.

**How it works.** Creating an entry writes six named columns, ten startup keys (`Off`) and one hundred system quick keys (`On`) — 116 columns in all:

```
public static FavoritesListEntry Create(string userName, string fileName, string quickKey = "Off")
{
    var fields = new List<string> { userName, fileName, "Off", "On", quickKey, "Off" };
    fields.AddRange(Enumerable.Repeat("Off", 10));   // Startup keys 0-9
    fields.AddRange(Enumerable.Repeat("On", 100));   // System quick keys S-Qkey_00..99
    return new FavoritesListEntry(new HpdRecord(Keyword, fields));
}
```

`SdCard.NextListFileName` picks the first free `f_000001.hpd`-style name, also skipping the older `favorites_000001.hpd` spelling so it never collides with a list written by other software.


## Why It Matters / Design Takeaways

- Raw strings plus column-index views give you typed convenience without ever losing data you did not model.
- The tree is a view over the original records, so writing it back reproduces line order exactly.
- Latin-1 is chosen for losslessness, not because the scanner uses it.
- Every write goes through `SdCard`, which always backs up first and always deletes `app_data.cfg` afterwards.
- Round-trip tests are the guard rail: if you change parsing, the byte-for-byte test must still pass.

> **Maintainer's rule** — Never write a card file except through `SdCard`, never build an `.hpd` line from scratch for an existing record, and never add a property that writes more than its own column.


# 3. Validation

*Checking a favorites list against Uniden's rules before it reaches the card.*


## What This Is / What It Is For

Sentinel, Uniden's own programming software, accepts many values the scanner will quietly skip or mis-scan: a talkgroup ID that is out of range for its system type, a tone the radio cannot decode, a trunked system with no sites. SDS Studio checks a favorites list **before** it goes on the card and tells the user exactly what is wrong and where. This chapter covers that checker, the small rule classes it uses, and how each rule maps back to Uniden's file specification.

> **The one-sentence version** — `Validator.Validate` walks the favorites tree and returns a list of issues, each with a severity, a human-readable path and a message; errors stop the desktop app from saving, warnings and information never do.

> **Jargon, in plain words** — **Validation** — checking data against rules before using it. **Severity** — how serious an issue is: an **Error** means the scanner will not handle the value correctly; a **Warning** means it will work but probably not as the user intended; **Info** is just worth knowing. **Regular expression** (regex) — a compact pattern language for matching text, such as "`D` followed by exactly three digits".


## The Shape of an Issue

**What it does.** Every finding is a `ValidationIssue` record: a severity, a path like `Sample County / Fire / Fire Dispatch`, a message, and (optionally) the node it refers to so a user interface can jump straight to it.

```
public enum Severity { Info, Warning, Error }

public sealed record ValidationIssue(Severity Severity, string Path, string Message, HpdNode? Node = null)
{
    public override string ToString() => $"{Severity,-7} {Path}: {Message}";
}
```

**Why it was built this way.** A record with a `ToString` makes the same issues printable by the command line (`sds validate`) and bindable in the desktop app without either host knowing anything about the rules. The settings validator in Chapter 6 reuses this exact record, so both kinds of checks look the same to the user.

**How it works.** `Validate` collects issues into a list through a small local function `Add`, so each rule is one readable line. The method never throws for bad data — a bad value is an issue, not an exception.


## Walking the Tree

**What it does.** `Validator.Validate(FavoritesList)` visits every system, department, channel, site and talkgroup in file order. For each it checks the name, the quick key and number tag, and the values specific to that record type.

**Why it was built this way.** Running the checks on the typed tree (Chapter 2) means each rule reads a property such as `c.Modulation` instead of counting tabs, and the path string is built from names the user recognizes.

**How it works.** Here is the conventional-channel part of the walk. Notice the duplicate check: two channels in the same system with the same frequency **and** the same tone are reported once, pointing back at the first one, because the scanner would simply stop on the same signal twice:

```
foreach (var c in g.Channels)
{
    var cp = $"{gp} / {c.Name}";
    CheckName(c, cp, Add);
    CheckChannelCommon(c, cp, Add);
    if (c.FrequencyHz <= 0) Add(Severity.Error, cp, $"Invalid frequency '{c.Record.Get(4)}'.", c);
    else if (!Frequency.InSdsCoverage(c.FrequencyHz))
        Add(Severity.Warning, cp, $"{c.FrequencyMHz} MHz is outside SDS100/SDS200 coverage.", c);
    if (c.Modulation.Length > 0 && !ConvModulations.Contains(c.Modulation))
        Add(Severity.Error, cp, $"Modulation '{c.Modulation}' must be AUTO, AM, NFM or FM.", c);
    if (!AudioOption.IsValid(c.AudioOption))
        Add(Severity.Error, cp, $"Audio option '{c.AudioOption}' is not a valid tone/NAC/color code.", c);
    var key = (c.FrequencyHz, c.AudioOption.ToUpperInvariant());
    if (c.FrequencyHz > 0 && seen.TryGetValue(key, out var first))
        Add(Severity.Warning, cp, $"Duplicate of '{first}' (same frequency and tone) in this system.", c);
    else seen[key] = cp;
}
```

Trunked systems get their own checks. A trunked system with no sites is an **Error** — the scanner cannot follow a trunked system without a control channel to listen to — and so is a site with no frequencies:

```
if (!ts.Sites.Any()) Add(Severity.Error, sp, "Trunked system has no sites — the scanner cannot scan it.", ts);
foreach (var site in ts.Sites)
{
    var p = $"{sp} / site {site.Name}";
    CheckName(site, p, Add);
    if (!site.Frequencies.Any()) Add(Severity.Error, p, "Site has no frequencies.", site);
    CheckLatLon(site.Latitude, site.Longitude, p, site, Add);
    foreach (var f in site.Frequencies.Where(f => f.FrequencyHz > 0 && !Frequency.InSdsCoverage(f.FrequencyHz)))
        Add(Severity.Warning, p, $"Site frequency {Frequency.FormatMHz(f.FrequencyHz)} MHz is outside coverage.", f);
```


### Checks shared by every record

Names, keys, service types and delays appear on many record types, so they are small helper methods. The name rule reflects what the scanner's display can show: at most 64 characters, printable ASCII only:

```
private static void CheckChannelCommon(ChannelNode c, string path, Action<Severity, string, string, HpdNode?> add)
{
    if (c.FuncTagId.Length > 0 && !ServiceTypes.IsValidId(c.FuncTagId))
        add(Severity.Error, path, $"Service type id '{c.FuncTagId}' must be 1-37 or 208-218.", c);
    if (c.Delay.Length > 0 && !Delays.Contains(c.Delay))
        add(Severity.Error, path, $"Delay '{c.Delay}' must be one of 30,10,5,4,3,2,1,0,-5,-10.", c);
    CheckKey(c.NumberTag, 999, "Number Tag", path, c, add);
}
…
private static void CheckName(HpdNode n, string path, Action<Severity, string, string, HpdNode?> add)
{
    if (string.IsNullOrWhiteSpace(n.Name)) add(Severity.Warning, path, "Name is empty.", n);
    if (n.Name.Length > MaxNameLength) add(Severity.Error, path, $"Name is {n.Name.Length} characters; max is {MaxNameLength}.", n);
    if (n.Name.Any(ch => ch < 0x20 || ch > 0x7E)) add(Severity.Error, path, "Name has characters the scanner can't display (ASCII 0x20-0x7E only).", n);
}
```

A quick key or number tag may be blank or `Off`; otherwise it must be a number from 0 to 99 (systems and departments) or 0 to 999 (channel number tags). Latitude and longitude, where present, must parse as decimal degrees within ±90 and ±180.


## Mapping Rules to the Specification

Each rule traces back to a value in Uniden's **SDS Series File Specification v2.00** (the class comments name the sheets for the trickier ones). The table below lists every rule and where its limit comes from.

| Rule | Severity | Where the limit comes from |
| --- | --- | --- |
| Name length ≤ 64, ASCII 0x20–0x7E | Error | "Name Tag" is an ASCII character string; 64 is the scanner's name limit (`Validator.MaxNameLength`). |
| Empty name | Warning | Allowed by the file, but the scanner shows nothing. |
| Quick Key / Number Tag: Off or 0–99 (0–999 for channels) | Error | System, department and channel record formats. |
| Modulation AUTO / AM / NFM / FM | Error | `C-Freq` "Modulation" values. |
| Audio option (tone / NAC / color code / RAN / Area) | Error | "Sub Audio" sheet; see `AudioOption` below. |
| Frequency inside SDS100/SDS200 coverage | Warning | Uniden's published receive coverage (`Frequency.SdsCoverageHz`). |
| Service type 1–37 or 208–218 | Error | "Service Type" sheet (`ServiceTypes`). |
| Delay one of 30, 10, 5, 4, 3, 2, 1, 0, −5, −10 | Error | `C-Freq`/`TGID` "Delay" values. |
| TGID format for the system type | Error | "TGID" sheet; see `TgidFormat` below. |
| Audio type ALL / ANALOG / DIGITAL | Error | `TGID` "Audio Type" values. |
| Trunked system with no site; site with no frequency | Error | The scanner needs a control channel. |
| Duplicate frequency+tone or duplicate TGID in one system | Warning | Not forbidden by the file; almost always a mistake. |


## AudioOption: Tones, NACs and Color Codes

**What it does.** The `C-Freq` record's sixth column holds the channel's receive filter, written as `Tone=C100.0` (a CTCSS tone), `Tone=D023` (a DCS code), `NAC=293` (a P25 network access code), `ColorCode=1` (DMR), `RAN=0` (NXDN) or `Area=0`, or blank for "hear everything". `AudioOption.IsValid` checks the syntax and the numeric ranges.

**Why it was built this way.** A single regular expression documents every legal form in one place. Ranges that a pattern cannot express cleanly (color code 0–15, RAN 0–63) are checked numerically afterwards. Each form also allows `Srch`, which tells the scanner to search for the code itself.

**How it works.** The pattern is generated at compile time (`[GeneratedRegex]`), which is faster than building it at run time and catches typos in the pattern when the project builds:

```
public static partial class AudioOption
{
    [GeneratedRegex(@"^(Tone=(Srch|C\d{2,3}\.\d|D\d{3})|NAC=(Srch|[0-9A-Fa-f]{1,3})|ColorCode=(Srch|\d{1,2})|RAN=(Srch|\d{1,2})|Area=(Srch|[01]))$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();
…
    public static bool IsValid(string value)
    {
        if (value.Length == 0) return true;
        if (!Pattern().IsMatch(value)) return false;
        var parts = value.Split('=');
        if (parts[1].Equals("Srch", StringComparison.OrdinalIgnoreCase)) return true;
        return parts[0].ToUpperInvariant() switch
        {
            "COLORCODE" => int.Parse(parts[1]) <= 15,
            "RAN" => int.Parse(parts[1]) <= 63,
            _ => true,
        };
    }
```

`AudioOption.FromUserInput` goes the other way: it turns the friendly forms people type — `100`, `CTCSS 100`, `D023`, `DCS 23`, `NAC 293`, `All`, `CSQ` — into the file form. The CSV importer (Chapter 4) uses it for its Tone column. The stricter tone tables used by the CHIRP and ICS-205 importers live in `SubAudio`, also in Chapter 4.

> **Jargon, in plain words** — **CTCSS** (Continuous Tone-Coded Squelch System) — a sub-audible tone that opens the squelch only for one user group on a shared frequency. **DCS** (Digital-Coded Squelch) — the digital equivalent, a three-digit octal code. **NAC** (Network Access Code) — a three-digit hexadecimal code that does the same job on P25 digital radio. **Color code** and **RAN** (Radio Access Number) — the same idea for DMR and NXDN.


## TgidFormat: Talkgroup IDs by System Type

**What it does.** A talkgroup ID means different things on different trunking systems. `TgidFormat.IsValid(systemType, tgid)` applies the specification's per-type rules, including the `i` prefix the file uses for individual (private) calls.

**Why it was built this way.** A P25 talkgroup of 70000 or an EDACS talkgroup written in the wrong format is accepted by the file but never matches traffic on the air, so the user hears nothing and does not know why. Catching it at validation time saves a frustrating trip to the scanner.

**How it works.** The method strips an optional `i`, then switches on the system type. Numeric types use a range check; EDACS accepts either a plain number or the agency-fleet-subfleet (AFS) form; LTR requires its `A-RR-NNN` form; Motorola Type I fleet-map forms are deliberately not checked because the specification says "no check" for them:

```
public static bool IsValid(string systemType, string tgid)
{
    if (string.IsNullOrWhiteSpace(tgid)) return false;
    var icall = tgid.StartsWith('i');
    var num = icall ? tgid[1..] : tgid;
    bool InRange(long lo, long hi) => long.TryParse(num, out var v) && v >= lo && v <= hi && num.All(char.IsDigit);

    switch (systemType)
    {
        case "P25Standard" or "P25OneFrequency" or "P25X2_TDMA":
            return icall ? InRange(0, 16_777_215) : InRange(1, 65_535);
        case "MotoTrbo" or "DmrOneFrequency":
            return icall ? InRange(0, 16_777_215) : InRange(1, 16_777_215);
        case "Nxdn" or "NxdnOneFrequency":
            return InRange(0, 65_535);
        case "Edacs":
            return icall ? InRange(0, 1_048_575) : EdacsAfs().IsMatch(tgid) || InRange(1, 65_535);
        case "Ltr":
            return !icall && Ltr().IsMatch(tgid);
        case "Motorola":
            // Type II numeric IDs are checked; Type I fleet-map formats are "no check" per the spec.
            if (icall) return InRange(0, 65_535);
            return tgid.Contains('-') || InRange(1, 65_535);
        default:
            return true;
    }
}
```

Unknown system types return `true`. That is a deliberate choice: the validator only flags what it can prove is wrong, so a system type added in future firmware is not reported as an error.


## Service Types and Coverage

**What it does.** `ServiceTypes` (in `SdsStudio.Core/ServiceTypes.cs`) maps the numeric `FuncTagId` stored in the file to names such as "Fire Dispatch", and `Frequency.SdsCoverageHz` lists the bands the SDS100 and SDS200 can receive.

**How it works.** The validity check accepts the two ranges the specification reserves for standard and custom service types:

```
public static string NameOf(string funcTagId) =>
    int.TryParse(funcTagId, out var id) && All.TryGetValue(id, out var n) ? n : funcTagId;

public static bool IsValidId(string funcTagId) =>
    int.TryParse(funcTagId, out var id) && ((id >= 1 && id <= 37) || (id >= 208 && id <= 218));
```

> **Small mismatch to know about** — `IsValidId` accepts every number from 1 to 37 and 208 to 218, but the name table only has entries for the ids printed on the specification's sheet (for example there is no 5, 10 or 218). A file with one of those ids passes validation and displays as its raw number. If a real Sentinel file ever shows names for those ids, add them to `ServiceTypes.All`.

Coverage is a list of inclusive ranges in hertz. A channel outside them is only a **Warning**: the radio simply will not hear it, but the file is still valid:

```
/// <summary>
/// SDS100/SDS200 receive coverage (MHz), from Uniden's published specifications.
/// Used for validation warnings only; never blocks saving.
/// </summary>
public static readonly (long Low, long High)[] SdsCoverageHz =
{
    (25_000_000, 512_000_000),
    (758_000_000, 824_000_000),
    (849_000_000, 869_000_000),
    (894_000_000, 960_000_000),
    (1_240_000_000, 1_300_000_000),
};

public static bool InSdsCoverage(long hz) => SdsCoverageHz.Any(b => hz >= b.Low && hz <= b.High);
```


## Errors Block Saving, Warnings Never Do

**What it does.** `CLAUDE.md` states the policy in one line: "Validation errors block saving in the UI. Warnings never block." The desktop Program tab runs the validator before every save and refuses to write if there is any error.

**Why it was built this way.** An error means the scanner will mishandle the value, so writing it to the user's only working card would be doing harm. A warning is advice: a duplicate channel or an out-of-coverage frequency might be intentional, and blocking it would make the tool fight the user.

**How it works.** The Program tab's one save path, `SaveCore` (used by **Save to card** and by the unsaved-changes prompt), shows the pattern. It saves every favorites list changed in the session (Chapter 14), so it validates all of them first: errors in the list on screen, or in any other changed list (labelled with that list's name in brackets), stop the whole save before a byte is written:

```
private bool SaveCore()
{
    if (_card is null) return true;
    Validate();
    foreach (var s in _sessions.Values) s.Recheck();
    var currentBlocks = _session is { Dirty: true } && Issues.Any(i => i.Severity == Severity.Error);
    var others = _sessions.Values.Where(s => s.Dirty && s != _session)
        .SelectMany(s => Validator.Validate(s.List).Where(i => i.Severity == Severity.Error)
            .Select(i => i with { Path = $"[{s.Entry.UserName}] {i.Path}" }))
        .ToList();
    if (currentBlocks || others.Count > 0)
    {
        foreach (var i in others) Issues.Add(i);
        Status = "Not saved — fix the errors listed below first."
                 + (others.Count > 0 ? " Lines starting with [list name] are in other favorites lists you changed; open that list to fix them." : "");
        return false;
    }
    var saved = new List<string>();
    try
    {
        foreach (var s in _sessions.Values.Where(s => s.Dirty))
        {
            _card.SaveList(s.Entry, s.List);
            s.MarkSaved();
            saved.Add(s.Entry.FileName);
        }
        if (_indexDirty && _index is not null)
        {
            _card.SaveIndex(_index);
            _indexDirty = false;
            saved.Add("f_list.cfg");
        }
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        RefreshDirty();
        Status = $"Not saved — couldn't write to the card: {ex.Message}"
                 + (saved.Count > 0 ? $" ({string.Join(", ", saved)} did save.)" : "");
        return false;
    }
    RefreshDirty();
    Status = saved.Count == 0
        ? "Nothing to save — no changes."
        : $"Saved {string.Join(", ", saved)}. Backup of the previous lists: {_card.LastBackupPath}";
    return !IsDirty;
}
```

The command-line importers (`sds import`, `sds import-chirp`, `sds import-ics205`) are a deliberate exception: they save and then print the validation summary with a suggestion to run `sds validate`, because a scripted import should finish and report rather than stop half-way. `sds validate` itself returns exit code 1 when any error is found, so scripts can test for it.


## Why It Matters / Design Takeaways

- One issue record serves both validators and every host; rules stay in Core, presentation stays in the hosts.
- Each rule traces back to a value in the specification; when the spec says "no check", the code does not invent one.
- Only provable problems are errors. Anything that might be intentional is a warning, and unknown types pass.
- Validation never throws; bad data is reported, not crashed on.

> **Maintainer's rule** — Every new rule needs a specification citation in its comment and a test with one valid and one invalid value; if the rule cannot be proven from the spec, make it a Warning, never an Error.


# 4. CSV, Diff, and Importers

*Moving channels in and out: spreadsheets, list comparison, CHIRP, ICS-205 and RadioReference.*


## What This Is / What It Is For

Programming a scanner by hand is slow. This chapter covers every way SDS Studio moves channels in and out of a favorites list without typing them: a spreadsheet-friendly CSV, a human-readable diff of two lists, and importers for CHIRP (the popular ham-radio programming tool), the FEMA ICS-205 incident radio plan, and the RadioReference.com database web service.

> **The one-sentence version** — Each importer reads its source format by header name, converts every value to the scanner's file form using the specification's own tables, adds nodes through the same typed tree as everything else, and reports every row it skipped, changed or was unsure about instead of throwing.

> **Jargon, in plain words** — **CSV** (comma-separated values) — a plain-text table that spreadsheets can open. **RFC 4180** — the document that defines CSV quoting rules (fields containing commas or quotes are wrapped in double quotes, and a quote inside is doubled). **SOAP** (Simple Object Access Protocol) — an older XML-based way to call a web service; RadioReference uses it. **Diff** — a list of what changed between two versions.


## ChannelCsv: Spreadsheet Export and Import

**What it does.** `ChannelCsv` (in `SdsStudio.Core/Csv/ChannelCsv.cs`) writes every conventional channel and talkgroup to one row each and reads such a file back, recreating systems and departments by name. `samples/channels_template.csv` is a starting file.

**Why it was built this way.** A flat table is the easiest thing for a non-programmer to edit in Excel or LibreOffice. The System and Department columns carry the hierarchy, so no nesting is needed in the file. Columns are found by header name (case-insensitive), so a user can reorder or delete columns they do not need.

**How it works.** The header is a named constant, so export and import cannot disagree:

```
public static readonly string[] Header =
{
    "Type", "System", "SystemType", "Department", "Name", "Frequency", "TGID", "Modulation",
    "Tone", "ServiceType", "Delay", "Avoid", "NumberTag", "Priority",
};
```

On import, a row is a talkgroup if its Type says so, or if Type is blank and it has a TGID. Talkgroups can only be added to trunked systems that **already exist** in the list, because a trunked system needs sites and site frequencies that a one-row-per-channel table cannot describe:

```
if (type.Equals("Talkgroup", StringComparison.OrdinalIgnoreCase) || (type.Length == 0 && Get(r, "TGID").Length > 0))
{
    var ts = list.TrunkSystems.FirstOrDefault(s => s.Name == sysName);
    if (ts is null) { errors.Add($"Line {line}: trunked system '{sysName}' must already exist in the list."); continue; }
    var g = ts.Groups.FirstOrDefault(x => x.Name == deptName) ?? ts.AddGroup(deptName);
    var t = g.AddTalkgroup(Get(r, "Name"), Get(r, "TGID"));
    var at = Get(r, "Modulation");
    if (at.Length > 0) t.AudioType = at.ToUpperInvariant();
    node = t;
```

For talkgroups the Modulation column carries the audio type (`ALL`/`ANALOG`/`DIGITAL`) — the export writes it there too, so the round trip is consistent. The parser is a small hand-written RFC 4180 reader that handles quoted fields, doubled quotes and line breaks inside quotes; the CHIRP and ICS-205 importers reuse it rather than each writing their own.

Every problem becomes a line in `ImportResult.Errors` ("Line 7: bad frequency 'abc'."), and the import carries on with the next row.


## ListDiff: What Changed Between Two Lists

**What it does.** `ListDiff.Compare(before, after)` produces a sorted list of changes: `+` for an added item, `-` for a removed one, `~` for a changed one with each changed column named, for example `~ Sample County / Fire / Fire Dispatch  Tone: 'Tone=C100.0' → 'Tone=C103.5'`. The command `sds diff before.hpd after.hpd` prints it.

**Why it was built this way.** The main use is comparing a card before and after a Sentinel update, or two versions of a list kept in git. Uniden files carry no stable ids in favorites lists, so items are matched by their **path** — system, department and name — which is what a person would use to recognize them.

**How it works.** Each list is flattened into a dictionary keyed by path. If two items share a path, the second gets a `#2` suffix so neither is lost. Matching keys are compared column by column using the raw records, so even a change to an unmodeled column shows up (as `col12`):

```
foreach (var (key, oldNode) in a.Where(kv => b.ContainsKey(kv.Key)))
{
    var newNode = b[key];
    var cols = Math.Max(oldNode.Record.Fields.Count, newNode.Record.Fields.Count);
    var diffs = new List<string>();
    for (int i = 0; i < cols; i++)
    {
        var o = oldNode.Record.Get(i);
        var n = newNode.Record.Get(i);
        if (o != n) diffs.Add($"{ColumnName(oldNode, i)}: '{o}' → '{n}'");
    }
    if (diffs.Count > 0) changes.Add(new(ChangeKind.Changed, key, string.Join("; ", diffs)));
}
```

Site frequencies are left out of the per-item comparison (a site is described as "N freqs"), because they have no names to match by.


## ImportReport: Never Throw, Always Explain

**What it does.** The CHIRP, ICS-205 and RadioReference importers all return an `ImportReport` (in `SdsStudio.Core/Import/ImportReport.cs`): a count of rows added and a list of issues, each marked Skipped (not added), Warning (added, but check it) or Info (added; here is a conversion choice that was made).

**Why it was built this way.** An import that stops at row 40 of 200 leaves the user guessing. An import that silently drops rows is worse. Recording every decision lets the user interface show exactly what came across and what did not, and lets a test assert the exact message for each tricky row.

```
public sealed class ImportReport
{
    private readonly List<ImportIssue> _issues = new();

    public int Added { get; private set; }
    public IReadOnlyList<ImportIssue> Issues => _issues;
    public IEnumerable<ImportIssue> Skipped => _issues.Where(i => i.Kind == ImportIssueKind.Skipped);
    public IEnumerable<ImportIssue> Warnings => _issues.Where(i => i.Kind == ImportIssueKind.Warning);

    public void CountAdded(int n = 1) => Added += n;
    public void Skip(int? line, string message) => _issues.Add(new(ImportIssueKind.Skipped, line, message));
    public void Warn(int? line, string message) => _issues.Add(new(ImportIssueKind.Warning, line, message));
    public void Note(int? line, string message) => _issues.Add(new(ImportIssueKind.Info, line, message));

    public override string ToString() =>
        $"{Added} added, {Skipped.Count()} skipped, {Warnings.Count()} warnings";
}
```

Two helpers are shared by every importer. `ImportText.CleanName` turns any incoming name into one the scanner can display — accents folded to plain letters, a few special letters spelled out (`Ø` → `O`, `ß` → `ss`), curly quotes and dashes straightened, anything else replaced by `?`, cut to 64 characters. `ImportTargets.GetOrCreateDepartment` finds or creates the conventional system and department an import writes into.


## SubAudio: The Specification's Tone Tables

**What it does.** `SubAudio` (in `SdsStudio.Core/Import/SubAudio.cs`) builds the `Audio Option` text for a C-Freq record, but only for values on the specification's "Sub Audio" sheet: the 50 standard CTCSS tones, the listed DCS codes, NACs 000–FFF, color codes 0–15 and RANs 0–63.

**Why it was built this way.** The validator (Chapter 3) checks syntax. Importers need more: they must know whether a value from a foreign file is one the scanner actually supports, and report it if not. Each builder returns `null` for an unsupported value, so the caller can leave the channel open and warn rather than write a bad file.

```
public static string? Ctcss(decimal hz)
{
    foreach (var t in CtcssTones)
        if (Math.Abs(t - hz) < 0.05m) return "Tone=C" + t.ToString("0.0", CultureInfo.InvariantCulture);
    return null;
}
…
public static string? Nac(string hex)
{
    var h = hex.Trim().TrimStart('$');
    if (h.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) h = h[2..];
    if (h.EndsWith('h') || h.EndsWith('H')) h = h[..^1];
    if (h.Length is 0 or > 3 || !int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) || v > MaxNac)
        return null;
    return "NAC=" + v.ToString("X", CultureInfo.InvariantCulture);
}
```

Note that NACs are written without leading zeros (`034` becomes `NAC=34`), exactly as the specification's own example shows.


## CHIRP CSV Import

**What it does.** `ChirpCsvImporter` imports CHIRP's generic CSV export into one conventional department, with Ham (service type 13) as the default service type.

**Why it was built this way.** The format source is CHIRP's own code, cited at the top of the class (`chirp_common.py` and `drivers/generic_csv.py`). The biggest trap is CHIRP's **tone mode**. In CHIRP, mode `Tone` is **encode-only**: the radio sends a tone when transmitting but receives with plain carrier squelch. Most repeaters that require an input tone do not send one on their output, so copying `rToneFreq` as the scanner's receive tone would mute the repeater. The importer therefore leaves those channels open by default and records an Info note; an option exists for the rare repeater that does pass the tone:

```
/// <summary>
/// CHIRP tone mode "Tone" is ENCODE-ONLY: the radio sends rToneFreq on transmit and receives
/// with carrier squelch. Most repeaters that require an input tone do not send one on their
/// output, so by default the scanner channel is left open (no squelch tone). Set this to
/// treat rToneFreq as the receive tone as well (only right for repeaters known to pass it).
/// </summary>
public bool TreatEncodeToneAsSquelch { get; init; }
```

**How it works.** `ReceiveSquelch` takes only the **receive** half of CHIRP's own tone logic (`split_tone_encode`). `TSQL` becomes CTCSS on `cToneFreq`; `DTCS` becomes DCS on `DtcsCode`; `Cross` is split on `->` and only the receive side is used; the reverse-squelch modes have no scanner equivalent and are left open with a warning:

```
switch (tmode.Trim())
{
    case "":
        return new("");
    case "Tone":
        return encodeToneAsSquelch
            ? Ctcss(rtone, "Tone (encode-only) treated as the receive tone by request.")
            : new("", Info: $"Tone mode is transmit-only ({rtone} Hz); the repeater output usually carries no tone, so the channel is left open.");
    case "TSQL":
        return Ctcss(ctone);
    case "DTCS":
        return Dcs(dtcs, RxPolarity(polarity));
    case "TSQL-R":
    case "DTCS-R":
        return new("", Warning: $"{tmode} (reverse squelch: mute when the tone is present) has no scanner equivalent; channel left open.");
    case "Cross":
        var parts = crossMode.Split("->", 2);
        if (parts.Length != 2) return new("", Warning: $"Cross mode '{crossMode}' is not a CHIRP cross mode; channel left open.");
        return parts[1] switch
        {
            "" => new(""),
            "Tone" => Ctcss(ctone),
            "DTCS" => Dcs(rxDtcs, RxPolarity(polarity)),
            _ => new("", Warning: $"Cross mode '{crossMode}' is not a CHIRP cross mode; channel left open."),
        };
    default:
        return new("", Warning: $"Tone mode '{tmode}' is not a CHIRP tone mode; channel left open.");
}
```

Modes are mapped to the four the file allows (AUTO, AM, NFM, FM). Narrow AM becomes AM, wide FM and digital modes become AUTO with a note, and modes the SDS100/SDS200 cannot receive at all (SSB, CW, D-STAR, Fusion, packet) are skipped with a reason. Frequencies are parsed with CHIRP's own rules, including `"146.52 MHz"`, `"500 kHz"` and whole-MHz values, and rows with frequency 0 are ignored exactly as CHIRP ignores them. Duplex and Offset are ignored entirely: they describe the transmit side, and a scanner never transmits.


## ICS-205 Import and Export

**What it does.** `Ics205` (in `SdsStudio.Core/Import/Ics205.cs`) reads block 4 ("Basic Radio Channel Use") of a FEMA ICS-205 Incident Radio Communications Plan from CSV, adds each row as a conventional channel (department = Zone/Group), and exports any list back to an ICS-205 CSV or a self-contained printable HTML page laid out like the FEMA form.

**Why it was built this way.** Emergency communicators receive these plans as spreadsheets in many shapes. The class comment quotes the form's own instructions — RX frequency is what a subscriber radio listens on, `N` or `W` after the frequency means narrow or wide, Mode is A (analog), D (digital) or M (mixed) — and each import rule follows from them. This is a file-format exchange only; `CLAUDE.md` is explicit that it is not an integration with the author's FieldCommand IMS.

**How it works.** The header row is found **by content**, not position: the reader looks through the first 30 rows for one with an RX frequency column, so title rows and incident details above the table are fine, and many header spellings are accepted (`Zone Grp.`, `Ch#`, `RX Freq`, a separate `N/W` column, `Notes`):

```
for (int i = 0; i < Math.Min(rows.Count, MaxHeaderSearchRows) && headerIndex < 0; i++)
{
    var m = MapHeader(rows[i]);
    if (m.Contains(Field.RxFreq)) { headerIndex = i; map = m; }
}
```

Mode M (mixed analog and digital) is deliberately left open even when a tone or NAC is listed, because a tone would mute the digital traffic and a NAC would mute the analog traffic:

```
if (mode == 'M')
    return new("", Info: $"mixed analog/digital channel; '{text.Trim()}' not applied so both kinds of traffic are heard.");
```

Rows with a name but no readable RX frequency are trunked talkgroups (the form lets planners write the trunked system's name across the frequency columns). They are reported as skipped with an explanation, because an ICS-205 does not carry the sites a trunked system needs. TX columns are always ignored. The HTML export encodes every value with `WebUtility.HtmlEncode`, so a channel name can never inject markup into the printed page.


## RadioReference: The Database Web Service

**What it does.** Three classes in `SdsStudio.Services/RadioReference/` import from RadioReference.com: `RadioReferenceClient` speaks the SOAP web service, `RadioReferenceMapper` turns its data into favorites nodes, and `RadioReferenceImporter` fetches everything first and only then changes the list.

**Why it was built this way.** The client lives in Services because it uses the network; the mapping rules, the part most likely to need correcting, are kept separate so they can be tested without a network. RadioReference requires the user's own Premium Subscription and an application key, so the credentials are a class (not a record, so the compiler does not generate a `ToString` that prints the password) and are never logged, saved by the client, or included in any result message.


### The SOAP client

The contract is the live WSDL, fetched and cited in the class comment: RPC/encoded style, API version pinned to 18 (an unspecified version means version 1, which lacks fields the importer needs). Two observed behaviors shaped the code: every declared parameter must be sent (a missing one returns HTTP 500 with an **empty** body), and a bad login comes back as a SOAP fault with code `AUTH`. The request body is built with LINQ to XML, and the client posts to HTTPS even though the WSDL says `http:`, because the body carries the password:

```
private string BuildEnvelope(string operation, IReadOnlyList<(string Name, int Value)> parts)
{
    var call = new XElement(Tns + operation);
    foreach (var (name, value) in parts)
        call.Add(new XElement(name, new XAttribute(Xsi + "type", "xsd:int"), value.ToString(CultureInfo.InvariantCulture)));
    XElement S(string name, string value) => new(name, new XAttribute(Xsi + "type", "xsd:string"), value);
    call.Add(new XElement("authInfo", new XAttribute(Xsi + "type", "ns1:authInfo"),
        S("username", _credentials.Username.Trim()), S("password", _credentials.Password), S("appKey", _credentials.AppKey.Trim()),
        S("version", ApiVersion), S("style", ApiStyle)));
    var env = new XElement(Soap + "Envelope",
        new XAttribute(XNamespace.Xmlns + "SOAP-ENV", Soap.NamespaceName),
        new XAttribute(XNamespace.Xmlns + "ns1", ServiceNamespace),
        new XAttribute(XNamespace.Xmlns + "xsd", Xsd.NamespaceName),
        new XAttribute(XNamespace.Xmlns + "xsi", Xsi.NamespaceName),
        new XAttribute(Soap + "encodingStyle", SoapEncoding),
        new XElement(Soap + "Body", call));
    return new XDeclaration("1.0", "UTF-8", null) + "\n" + env.ToString(SaveOptions.DisableFormatting);
}
```

Every call returns an `RrResult<T>` with an error kind (`Authentication`, `Fault`, `Http`, `Network`, `Timeout`, `Cancelled`, `Parse`) and a plain-language message. Replies are loaded from bytes so the XML declaration's encoding wins over the HTTP header (RadioReference sends UTF-8 replies but ISO-8859-1 faults), and DTD processing is prohibited.


### Mapping system types

`RrSystemTypes.Map` translates RadioReference's system type and flavor ids into the Uniden `[Trunk]` System Type, decides that a "Conventional Networked" DMR/NXDN/P25 system is really a set of conventional repeaters, and refuses types the scanner cannot follow, always with a reason:

```
public static RrSystemMapping Map(int type, int flavor) => type switch
{
    Motorola when flavor is MotoTypeI or MotoTypeIIiHybrid => new(RrSystemKind.Unsupported, "", "Motorola Type I / IIi Hybrid",
        "Type I and Hybrid systems need a fleet map that RadioReference does not supply in Uniden form; program this system by hand."),
    Motorola => new(RrSystemKind.Trunked, UMotorola, "Motorola Type II"),
    Edacs when flavor == EdacsScat => new(RrSystemKind.Unsupported, "", "EDACS SCAT",
        "EDACS SCAT is listed as a reserved system type in Uniden's file specification."),
    Edacs => new(RrSystemKind.Trunked, UEdacs, flavor is EdacsEa or EdacsEaEsk ? "EDACS Extended Addressing" : "EDACS"),
    Ltr => new(RrSystemKind.Trunked, ULtr, "LTR", flavor == LtrStandard ? null :
        "LTR MultiNet/Passport/Net is imported as plain LTR; the scanner may not follow it. (Unverified.)"),
    Project25 when flavor == P25ConvNetworked => new(RrSystemKind.ConventionalNetworked, "", "P25 Conventional Networked"),
    Project25 when flavor == P25X2Tdma => new(RrSystemKind.Trunked, UP25X2, "Motorola X2-TDMA"),
    Project25 => new(RrSystemKind.Trunked, UP25, "Project 25"),
```

Talkgroup ids are converted to the file's per-type text. EDACS uses the agency-fleet-subfleet form, computed from the 4/4/3-bit split implied by the specification's ranges, and every result is passed back through `TgidFormat.IsValid` from Chapter 3 so the importer cannot write something the validator would reject:

```
public static string? Tgid(string unidenType, int flavor, long dec)
{
    string? text = unidenType switch
    {
        RrSystemTypes.UEdacs when flavor is not (RrSystemTypes.EdacsEa or RrSystemTypes.EdacsEaEsk) && dec is >= 1 and <= EdacsMaxAfsDecimal =>
            $"{dec >> 7:00}-{(dec >> 3) & 0xF:00}{dec & 0x7}",
        RrSystemTypes.ULtr => $"{dec / 100_000}-{dec / 1000 % 100:00}-{dec % 1000:000}",
        _ => dec.ToString(CultureInfo.InvariantCulture),
    };
    return TgidFormat.IsValid(unidenType, text) ? text : null;
}
```


### Fetch everything, then change the list

`RadioReferenceImporter.FetchTrunkedSystemAsync` downloads the system details, sites, talkgroup categories and talkgroups, returning early on the first failure, and touches no list at all: it returns an `RrPreparedImport` that holds the mapping step. Only `ApplyTo` changes a list, and only after every download has succeeded, so a failed or cancelled download leaves the user's list untouched. The split also lets the desktop window download on a background thread and apply on the UI thread (Chapter 13); `ImportTrunkedSystemAsync` simply fetches and applies in one call, for the command line:

```
public async Task<RrResult<RrPreparedImport>> FetchTrunkedSystemAsync(int systemId, RrImportOptions? options = null,
    CancellationToken ct = default)
{
    var details = await _client.GetTrunkedSystemAsync(systemId, ct).ConfigureAwait(false);
    if (!details.Success) return details.As<RrPreparedImport>();
    var mapping = RrSystemTypes.Map(details.Value!.Type, details.Value.Flavor);

    var sites = await _client.GetSitesAsync(systemId, ct).ConfigureAwait(false);
    if (!sites.Success) return sites.As<RrPreparedImport>();

    IReadOnlyList<RrTalkgroupCategory> cats = Array.Empty<RrTalkgroupCategory>();
    IReadOnlyList<RrTalkgroup> tgs = Array.Empty<RrTalkgroup>();
    if (mapping.Kind == RrSystemKind.Trunked)
    {
        var c = await _client.GetTalkgroupCategoriesAsync(systemId, ct).ConfigureAwait(false);
        if (!c.Success) return c.As<RrPreparedImport>();
        var t = await _client.GetTalkgroupsAsync(systemId, ct: ct).ConfigureAwait(false);
        if (!t.Success) return t.As<RrPreparedImport>();
        cats = c.Value!;
        tgs = t.Value!;
    }
    var system = details.Value;
    var siteList = sites.Value!;
    return RrResult<RrPreparedImport>.Ok(new RrPreparedImport(
        list => RadioReferenceMapper.AddTrunkedSystem(list, system, siteList, cats, tgs, options)));
}
```

> **Unverified on hardware** — RadioReference tag ids are used 1:1 as Uniden service-type ids (two live samples agree, but it is not proven); RadioReference's NAC tone text form (`293 NAC`) is assumed; the LTR talkgroup layout, the NXDN RAN meaning, and whether the scanner follows Hytera XPT, Capacity Max, NXDN Type D and LTR MultiNet/Passport are all unconfirmed (those are imported with a warning). Writing the `Sprinter`/`Narrow` band types and reverse DCS polarity (which has no file column) are also unverified.


## Why It Matters / Design Takeaways

- Every importer cites its format's authoritative source (CHIRP's code, FEMA's form, the live WSDL) at the top of the class.
- Values are converted only through the specification's own tables (`SubAudio`, `TgidFormat`); anything outside them is reported, never guessed.
- Importers return reports instead of throwing, so a bad row costs one line of explanation, not the whole import.
- Network imports fetch first and modify last, so failure never leaves a half-imported list.
- Credentials are kept in a type that cannot print them, and never appear in messages.

> **Maintainer's rule** — An importer may skip, warn or note — but it must never write a value the validator would reject, and it must never fail silently. Every new conversion needs a report message and a test that asserts it.


# 5. The HomePatrol Database (HPDB)

*Reading the card's built-in database quickly and safely, finding systems by place, and copying them into favorites.*


## What This Is / What It Is For

Every SDS100 and SDS200 card carries Uniden's built-in database of radio systems in a folder called `HPDB` — the **HomePatrol database** (built from RadioReference data, as Chapter 4 notes). It holds systems, departments, sites, channels and talkgroups, one file per state. SDS Studio reads it so a user can pick systems by state, county, name or distance from a point on the map and copy them into a favorites list.

> **The one-sentence version** — The HPDB reader opens a small index file (`hpdb.cfg`) up front, streams each large state file only when it is first needed and caches it, answers state/county/name/location questions over the same lossless tree used for favorites lists, and copies a selection into a favorites list by cloning lines and blanking database ids — never modifying the database.

> **Jargon, in plain words** — **HPDB** — HomePatrol Database, Uniden's name for the built-in database (it began on the HomePatrol scanner). **Index file** — a small file that says what the big files contain. **Lazy loading** — reading something only when it is first asked for. **Streaming** — reading a file a chunk at a time instead of all at once. **Cache** — a copy kept in memory so the second request is instant.

> **Never redistribute the data** — The HPDB files are Uniden's data. `CLAUDE.md` forbids redistributing them or bundling them in the repository or installers. SDS Studio only reads the copy already on the user's own card. The test fixtures under `SdsStudio.Tests/Fixtures/Hpdb/` are small hand-made files, not Uniden data.


## The Folder and Its Ids

**What it does.** The `HPDB` folder holds `hpdb.cfg` (the list of states and counties, the database date, and "Locate Me" data) plus one `s_xxxxxx.hpd` system file and possibly one `s_xxxxxx.avd` avoid file per state. Unlike favorites lists, database records fill in their `MyId` and `ParentId` columns with ids written as `Kind=Number`, for example `CountyId=101` or `TrunkId=1001`.

**Why it was built this way.** The ids are how the database links a channel to its department, a department to its system and a system to its county. `HpdbId` parses them without guessing: the specification writes the value as "xx" and every example is a decimal integer, so anything else is treated as "not an id".

**How it works.** Every id kind ends in `Id` except the talkgroup's, which the specification spells `Tid` — so the suffix check is case-insensitive:

```
public static bool TryParse(string? text, out HpdbId id)
{
    id = default;
    if (string.IsNullOrEmpty(text)) return false;
    var eq = text.IndexOf('=');
    if (eq <= 0 || eq == text.Length - 1) return false;
    var kind = text[..eq];
    // Every kind ends in "Id" except the talkgroup's, which the spec spells "Tid".
    if (!kind.EndsWith("id", StringComparison.OrdinalIgnoreCase)) return false;
    if (!int.TryParse(text.AsSpan(eq + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return false;
    id = new HpdbId(kind, value);
    return true;
}
```

Some columns are documented only by name (the `StateId` column of an `[AreaState]` record, for instance), and the specification never shows whether they hold `StateId=7` or just `7`. `HpdbId.ValueOf` accepts both forms, and `CLAUDE.md` lists the question under "Unverified on hardware".


## HpdbCatalog: Open Small, Load Big Files on Demand

**What it does.** `HpdbCatalog.Load` (reached through `SdCard.OpenHpdb`) reads `hpdb.cfg` and builds the lists of states and counties. State system files are read later, one at a time, the first time something asks for that state.

**Why it was built this way.** A state file can be tens of megabytes (the class comment's own estimate). Reading every state at start-up would cost time and a great deal of memory, on a Raspberry Pi as well as a desktop, while most users only ever look at one or two states.

**How it works.** Loading the index is a single pass over its records. The specification's heading says `CountyInfo` but its format line shows `County`, so both keywords are accepted until a real card settles it. The "Locate Me" records are kept raw because the specification's layout for `LM_Frequency` is garbled:

```
public static HpdbCatalog Load(string folder, CancellationToken cancellationToken = default)
{
    var path = Path.Combine(folder, ConfigFileName);
    if (!File.Exists(path)) throw new FileNotFoundException($"No {ConfigFileName} in '{folder}' — this card has no HomePatrol database.", path);
    var config = HpdStreamReader.Load(path, cancellationToken);

    var states = new List<HpdbState>();
    var counties = new List<HpdbCounty>();
    var locateMe = new List<HpdRecord>();
    foreach (var r in config.Records)
    {
        switch (r.Keyword)
        {
            case StateInfoKeyword:
                if (HpdbId.ValueOf(r.Get(0), HpdbId.State) is int sid)
                    states.Add(new HpdbState(sid, HpdbId.ValueOf(r.Get(1), HpdbId.Country), r.Get(2), r.Get(3)));
                break;
            case CountyInfoKeyword or CountyInfoAltKeyword:
                if (HpdbId.ValueOf(r.Get(0), HpdbId.County) is int cid && HpdbId.ValueOf(r.Get(1), HpdbId.State) is int csid)
                    counties.Add(new HpdbCounty(cid, csid, r.Get(2)));
                break;
            case LocateMeKeyword or LocateMeFrequencyKeyword:
                locateMe.Add(r);
                break;
        }
    }
    return new HpdbCatalog(folder, config, states, counties, locateMe);
}
```

Which file belongs to which state was an assumption until a real card settled it; the comment records both:

```
/// <summary>
/// The system file for a state: the six digits in s_xxxxxx.hpd are the state's StateId,
/// zero-padded. The spec is silent on the mapping; confirmed on a real SDS200 card 2026-10-18
/// (s_000017.hpd holds the StateId=17 Illinois systems).
/// </summary>
public static string StateFileName(int stateId) => string.Create(CultureInfo.InvariantCulture, $"s_{stateId:000000}.hpd");
```


### Thread-safe lazy loading

Each state is held as a `Lazy<Task<…>>` inside a `ConcurrentDictionary`. If two callers ask for the same state at the same moment, `ExecutionAndPublication` guarantees the file is read only once, on a thread-pool thread, and both await the same task. A caller that cancels stops **waiting** but does not cancel the shared read, which carries on for anyone else. A read that fails is **removed** from the cache, so the next request tries again instead of returning the same failure forever:

```
public HpdbStateFile? LoadState(int stateId, CancellationToken cancellationToken = default)
{
    // A caller that is already cancelled always gets its cancellation, even when the shared load has
    // already finished (WaitAsync on a completed task would return the result instead — a test flake).
    cancellationToken.ThrowIfCancellationRequested();
    var lazy = SharedLoad(stateId);
    try
    {
        return lazy.Value.WaitAsync(cancellationToken).GetAwaiter().GetResult();
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        throw; // this caller gave up; the shared load carries on for anyone else waiting
    }
    catch
    {
        // Do not cache a failed read; the next call retries.
        _stateFiles.TryRemove(new KeyValuePair<int, Lazy<Task<HpdbStateFile?>>>(stateId, lazy));
        throw;
    }
}
…
private Lazy<Task<HpdbStateFile?>> SharedLoad(int stateId) =>
    _stateFiles.GetOrAdd(stateId, id => new Lazy<Task<HpdbStateFile?>>(
        () => Task.Run(() => HasStateFile(id) ? HpdbStateFile.Load(StateFilePath(id), id, CancellationToken.None) : null),
        LazyThreadSafetyMode.ExecutionAndPublication));
```

`Unload(stateId)` drops a cached state to free memory, and `LoadStateAsync` awaits the same shared task, so a user interface never blocks while a big file is read.


## HpdStreamReader: Reading Big Files Without Doubling Memory

**What it does.** `HpdStreamReader` builds the same `HpdFile` object as `HpdFile.Load` (Chapter 2), but reads the file through a 64 KB buffer instead of loading the whole text into one string first.

**Why it was built this way.** `HpdFile.Load` reads the entire file as a string and then splits it, so for a moment both the text and the parsed records are in memory. For a state file of tens of megabytes that roughly doubles the peak memory. Streaming avoids it while staying lossless.

**How it works.** The reader decides the line-ending style at the first newline it sees. In a CRLF file, a bare LF that is not preceded by CR is **content**, not a line break, and stays inside the line — which is exactly what lets `ToString` reproduce the original bytes. Byte-order-mark detection is turned off so every byte maps 1:1 through Latin-1:

```
for (int i = 0; i < read; i++)
{
    var ch = buffer[i];
    if (ch != '\n') { line.Append(ch); lastWasTerminator = false; continue; }

    crlf ??= line.Length > 0 && line[^1] == '\r';
    if (crlf == true)
    {
        if (line.Length > 0 && line[^1] == '\r')
        {
            line.Length--;
            file.Records.Add(HpdRecord.Parse(line.ToString()));
            line.Clear();
            lastWasTerminator = true;
        }
        else
        {
            line.Append(ch); // bare LF inside a CRLF file: content, not a terminator
            lastWasTerminator = false;
        }
    }
    else
    {
        file.Records.Add(HpdRecord.Parse(line.ToString()));
        line.Clear();
        lastWasTerminator = true;
    }
}
```

Because it decides per line, this reader also handles the mixed-ending case that trips up `HpdFile.Parse` (see the note in Chapter 2).


## HpdbStateFile and HpdbSystem: The Same Tree, Read-Only

**What it does.** A state file uses the same record grammar as a favorites list, so `HpdbStateFile` simply parses it with `FavoritesList.FromHpdFile` and wraps each system in an `HpdbSystem` that knows its coverage area.

**Why it was built this way.** Reusing the favorites parser means the database gets the same lossless behavior for free, and code that knows how to show a system, department or site from a favorites list can show one from the database too. `ToString` on a state file reproduces it exactly — a useful self-check.

**How it works.** A system's coverage is given by `[AreaState]` and `[AreaCounty]` records. The specification describes them as system-level, but the code collects them from the whole subtree in case one appears after a department:

```
internal HpdbSystem(SystemNode node, int stateFileId)
{
    Node = node;
    StateFileId = stateFileId;
    // Area records are documented as system-level ("State/County of System"); collect them from the
    // whole subtree so a record placed after a department is still counted.
    var all = node.Flatten().ToList();
    StateIds = all.Where(r => r.Keyword == AreaStateKeyword)
        .Select(r => HpdbId.ValueOf(r.Get(AreaValueColumn), HpdbId.State)).OfType<int>().Distinct().ToList();
    CountyIds = all.Where(r => r.Keyword == AreaCountyKeyword)
        .Select(r => HpdbId.ValueOf(r.Get(AreaValueColumn), HpdbId.County)).OfType<int>().Distinct().ToList();
}
```

A system covers a county if it names it in `[AreaCounty]`, or if it is a county-level conventional system whose own `MyId` is that county. A real SDS200 card showed how Uniden marks a statewide system — an `[AreaCounty]` record with `CountyId=0`, which no real county has — so that id never counts as "this county", and statewide systems are included only when the caller asks for them. A state-listed system with no `[AreaCounty]` at all is still treated as statewide, an inference the specification does not state (Chapter 17 covers the multi-state file):

```
/// <summary>
/// "[AreaCounty] CountyId=0" marks a statewide system (no real county has id 0). Seen on a real
/// card 2026-10-18 on STARCOM21 and 98 other systems; the spec does not describe it.
/// </summary>
public const int StatewideCountyId = 0;
…
public bool CoversCounty(int countyId) =>
    countyId != StatewideCountyId && CountyIds.Contains(countyId) || Id is { Kind: HpdbId.County } id && id.Value == countyId;
…
/// <summary>
/// Lists the state (ParentId or [AreaState]) and either has an "[AreaCounty] CountyId=0" record or
/// no [AreaCounty] record at all.
/// </summary>
public bool IsStatewide(int stateId) =>
    (CountyIds.Count == 0 || CountyIds.Contains(StatewideCountyId)) && Id is not { Kind: HpdbId.County } &&
    (StateIds.Contains(stateId) || ParentId is { Kind: HpdbId.State } p && p.Value == stateId);
```

`HpdbStateFile.SearchByName` does a case-insensitive substring search: a system whose own name matches is returned whole, otherwise only its matching departments and sites are returned.


## Location Matching: "What Is Near Me?"

**What it does.** `HpdbLocationMatcher` answers whether a department or site overlaps a search circle of a given radius around a point. `HpdbCatalog.FindNear` runs it over the requested states and returns matches nearest first.

**Why it was built this way.** Departments and sites carry a center, a range in miles and a location type ("Circle" or "Rectangles"), but the specification does not say how the radio decides "in range". The class comment therefore lists SDS Studio's **own** documented rules, and each is in the "Unverified on hardware" list:

- "Rectangles" with at least one valid `[Rectangle]` record uses the rectangles and ignores the circle; with none it falls back to the circle.
- Range 0, blank or unreadable is treated as a single point.
- Latitude/longitude 0,0 or blank means "no location" (Uniden's default for a new record); such items never match a location search.
- Overlap is great-circle distance between centers ≤ search radius + item range, on a spherical Earth (Chapter 7).
- Rectangles that cross the 180° meridian are not handled.

**How it works.** For a rectangle, the search center is clamped into the box and the distance to that nearest point is compared with the search radius (zero when the center is inside). For a circle, the distances add:

```
public static double? DistanceIfOverlapping(NodeLocation item, GeoPoint center, double radiusMiles)
{
    var rects = item.IsRectangles ? item.Rectangles : Array.Empty<GeoRect>();
    if (rects.Count > 0)
    {
        double? best = null;
        foreach (var r in rects)
        {
            var d = DistanceToRect(r, center);
            if (d <= radiusMiles) best = Math.Min(best ?? double.MaxValue, d);
        }
        return best;
    }

    if (item.Center is not { } c) return null;
    var dist = Geodesy.DistanceMiles(center, c);
    return dist <= radiusMiles + item.RangeMiles ? dist : null;
}
```

The matcher reuses `NodeLocation` (Chapter 7), the same class the map uses to read and edit a site's or department's location columns, so the map and the database search can never disagree about where something is.


## Copying to a Favorites List

**What it does.** `HpdbFavorites.CopyToFavorites` copies one or more selections — a whole system, or chosen departments and sites — into a favorites list. Options decide whether a copy merges into an existing system of the same name and type, and whether a trunked selection with no sites gets all the system's sites (on by default, because a trunked system cannot be scanned without one).

**Why it was built this way.** The specification states what a favorites list does not need: "The hpd file which is Favorites List doesn't need MyId/ParentId. just space" and "Favorites List doesn't need AreaState / AreaCounty sentence". Everything else — rectangles, band plans, fleet maps, unknown records — is copied verbatim and in order. Lines are **cloned and edited by column**, never rebuilt, so the copy keeps the database's exact values. The database itself is never modified.

**How it works.** Every copied line goes through `Clean`. Node records have `MyId` and `ParentId` blanked. `T-Freq` is special: its first column is documented as "Reserve(MyId) … always TFreqId=0", so it is kept and only the parent id is blanked. Attached records such as `Rectangle` have a database id in their first column blanked:

```
private static HpdRecord Clean(HpdRecord source)
{
    var r = source.Clone();
    CleanInPlace(r);
    return r;
}
…
private static void CleanInPlace(HpdRecord r)
{
    if (r.Keyword == SiteFrequency.Keyword)
    {
        // "Reserve(MyId) is always TFreqId=0" — kept; ParentId (the HPDB SiteId) is not needed.
        if (r.Fields.Count > ParentIdColumn) r.Set(ParentIdColumn, string.Empty);
    }
    else if (NodeKeywords.Contains(r.Keyword))
    {
        if (r.Fields.Count > MyIdColumn) r.Set(MyIdColumn, string.Empty);
        if (r.Fields.Count > ParentIdColumn) r.Set(ParentIdColumn, string.Empty);
    }
    else if (HpdbId.LooksLikeId(r.Get(MyIdColumn)))
    {
        r.Set(MyIdColumn, string.Empty);
    }
}
```

After cleaning, the lines are re-parsed with the normal favorites parser, so the copy is a proper typed tree and can be validated, edited and saved like anything else. When merging, a department or site whose name already exists in the target system is skipped and listed in the result, so copying the same thing twice never duplicates it.


## Avoids in the Database

**What it does.** In the HPDB, every record's Avoid column is always Off; avoids live in per-state `.avd` files instead. `HpdbAvoidList` reads them so a browser can show what the user has avoided on the radio.

**How it works.** The specification lists four `[Avoid]` formats by column count — system, department, site and channel. Departments and sites have the same column count, so a third value of the form `SiteId=xx` is read as a site and anything else as a department. Trailing empty columns do not make a longer format:

```
// Trailing empty columns do not make a longer format.
var n = r.Fields.Count;
while (n > 0 && r.Fields[n - 1].Length == 0) n--;
HpdbAvoid? e = n switch
{
    >= 4 => new(HpdbAvoidLevel.Channel, r.Get(0), r.Get(1), r.Get(2), r.Get(3), r),
    3 => new(LevelFor(r.Get(2)), r.Get(0), r.Get(1), r.Get(2), null, r),
    2 => new(HpdbAvoidLevel.System, r.Get(0), r.Get(1), null, null, r),
    _ => null,
};
```

Copying to a favorites list does not carry avoids across; they belong to the database view.

> **Unverified on hardware** — The `LM`/`LM_Frequency` layout (kept raw); `.avd` vs `*.avoid` naming and department-vs-site avoid rows; the location rules above (range 0 = point, 0/blank coordinates = no location, rectangles fall back to the circle, no antimeridian boxes); a state-listed system with **no** `[AreaCounty]` treated as statewide (`CountyId=0` is the real marker); and the meaning of the two digits after a Canadian FSA in the ZIP table. Settled on a real SDS200 card (2026-10-18): `s_xxxxxx.hpd` numbering, `CountyInfo`, the `StateId=17` form, the multi-state file `s_000000.hpd`, the statewide marker, and the ZIP table layout (Chapter 17).


## Why It Matters / Design Takeaways

- Open the small index eagerly, the big files lazily, and cache them thread-safely — the database feels instant without costing memory up front.
- Reusing the favorites parser gives the database the same lossless guarantees and lets the copy be a normal favorites tree.
- Every rule the specification does not state is written down where it is made and listed as unverified.
- The database is read-only; copying clones and edits lines by column, exactly as the specification describes.

> **Maintainer's rule** — Never write into the `HPDB` folder, never bundle Uniden's data, and treat every location or id rule that the specification does not state as an assumption: comment it, test it, and list it in "Unverified on hardware".


# 6. Scanner Settings

*profile.cfg and discvery.cfg: typed views, table-driven validation, and SDS100/SDS200 differences.*


## What This Is / What It Is For

Besides favorites lists, the card holds the scanner's own settings: `profile.cfg` (volume and squelch, priority scan, Close Call, custom search ranges, fire tone-out channels, weather alert counties, the current location, display and backlight options, which service types to scan) and `discvery.cfg` (Conventional and Trunking Discovery sessions — the spelling is Uniden's). This chapter covers how SDS Studio reads and edits them, checks them, and handles the differences between the SDS100 handheld and the SDS200 base/mobile model.

> **The one-sentence version** — `ProfileConfig` and `DiscoveryConfig` are thin typed layers over the same lossless `HpdFile`, each setting a property that reads or writes one column of one record, checked by a table-driven `SettingsValidator` whose limits depend on the scanner model.

> **Jargon, in plain words** — **Profile** — Uniden's name for the scanner's settings file. **Close Call** — a scanner feature that detects strong nearby transmitters. **Tone-out** — the two-tone sequential paging used to alert fire departments. **SAME** (Specific Area Message Encoding) / **FIPS code** — the six-digit county codes weather radios use to decide which alerts apply. **Handheld vs. mobile** — Uniden's specification calls the SDS100 the "Handy" model and the SDS200 the "Mobile" model.


## ProfileConfig: A Thin Layer Over HpdFile

**What it does.** `ProfileConfig` (in `SdsStudio.Core/Settings/ProfileConfig.cs`) loads `profile.cfg` as an `HpdFile` and offers one typed view per record type — `Global`, `SearchCommon`, `CloseCall`, `Weather`, `CurrentLocation`, `Clock`, `Display`, `Backlight`, `Battery`, the frequency lists — plus lists for the repeating records (custom search ranges, tone-outs, SAME groups).

**Why it was built this way.** This is the same pattern as the favorites nodes in Chapter 2, for the same reason: the file has many reserved and unknown columns, and a settings editor must not disturb any of them. Each view wraps the file's **own** record object, so an edit lands directly in the file that will be saved.

**How it works.** A view property simply finds the record by keyword and wraps it, returning `null` if the file has no such record:

```
public GlobalSettings? Global => Wrap(GlobalSettings.Keyword, r => new GlobalSettings(r));
public SearchCommonSettings? SearchCommon => Wrap(SearchCommonSettings.Keyword, r => new SearchCommonSettings(r));
public CloseCallSettings? CloseCall => Wrap(CloseCallSettings.Keyword, r => new CloseCallSettings(r));
public WeatherSettings? Weather => Wrap(WeatherSettings.Keyword, r => new WeatherSettings(r));
public CurrentLocation? CurrentLocation => Wrap(Settings.CurrentLocation.Keyword, r => new CurrentLocation(r));
…
private T? Wrap<T>(string keyword, Func<HpdRecord, T> make) where T : class =>
    File.Find(keyword) is { } r ? make(r) : null;
```

Every view derives from `SettingsRecord`, which provides the column helpers. Like the favorites nodes, `On`/`Off` text becomes a `bool` only at the property boundary, and frequencies are whole hertz:

```
public abstract class SettingsRecord
{
    protected SettingsRecord(HpdRecord record) => Record = record;

    public HpdRecord Record { get; }

    protected string Get(int column) => Record.Get(column);
    protected void Set(int column, string value) => Record.Set(column, value);

    protected bool GetOnOff(int column) => string.Equals(Get(column), SettingsValues.On, StringComparison.OrdinalIgnoreCase);
    protected void SetOnOff(int column, bool value) => Set(column, value ? SettingsValues.On : SettingsValues.Off);

    /// <summary>Frequency column (1 = 1 Hz). 0 when empty or unparseable.</summary>
    protected long GetHz(int column) => Frequency.TryParseHz(Get(column), out var hz) ? hz : 0;
    protected void SetHz(int column, long hz) => Set(column, hz.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public override string ToString() => Record.ToString();
}
```


## Column Maps, and Saying So When the Spec Is Garbled

**What it does.** Each view class declares its column numbers as named constants and documents the full layout in a `<remarks>` block, so a maintainer can compare it with the specification's "Profile.config" sheet line by line.

**Why it was built this way.** The specification's tables were converted from a spreadsheet, and some came through mangled. Rather than quietly pick an interpretation, each class says which reading it chose and why. `GlobalSettings` is a mild example:

```
/// <summary>[GlobalSetting] — scanner-wide settings.</summary>
/// <remarks>
/// Column layout as read from the spec's four-row format table:
/// 0 ScanHpdb, 1 G-Attenuator, 2 Reserve, 3 Priority Scan mode, 4 Close Call mode,
/// 5 WX Priority mode, 6 Priority Interval, 7 Priority Max Channels, 8-10 Srch Key 1-3,
/// 11 Key Lock, 12 Key Beep, 13 Volume, 14 Squelch, 15 SearchWithScanList,
/// 16 SearchWithScan System Avoid, 17 Site NAC Operation, 18 Global Auto Filter, 19 Audio Off Time.
/// AMBIGUITY: the text conversion wraps the column-15 header as "Scan / SearchWithScan / List" and
/// the column-16 header as "Search With / Scan / System Avoid"; the parameter list names them
/// "SearchWithScanList" and "SearchWithScan System Avoid", which is the reading used here.
/// </remarks>
```

`DisplayOptions` is the worst case, and its comment says so plainly — the class still works, but every column position is flagged as unverified:

```
/// <summary>[DisplayOption].</summary>
/// <remarks>
/// AMBIGUITY (significant): the format table is badly mangled by text conversion. Read as:
/// 0-4 Reserve, 5 MotTgidFormat, 6-7 Reserve, 8 Reserve (Upside_down), 9 Reserve,
/// 10 Simple mode (3 Line mode), 11 EdacTgidFormat, 12 Color Mode.
/// The parameter list also names "ScnDisp Mode (Mode 1/Mode 2)", which does not appear in the
/// format table at all, so it is not exposed. Treat these column positions as unverified.
/// </remarks>
```

Some records are not one row but many columns of one row. `ServiceTypeFilter` maps a service-type id to a column of either `[ServiceType]` (ids 1–37) or `[CustomServiceType]` (208–217); `BroadcastScreen` stores ten custom bands at columns 3n, 3n+1 and 3n+2; `FrequencyList` holds 16 frequency slots. Each exposes small index helpers (`SlotColumn`, `EnableColumn`, `FipsColumn`) that throw for an out-of-range slot, so a bug shows up immediately instead of writing to the wrong column.

Units are converted at the edge too. Tone-out tones are stored in tenths of a hertz ("0, 2500–35000"), so the class offers both the raw text and a decimal-hertz property:

```
private static decimal? TenthsToHz(string raw) =>
    int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) ? t / 10m : null;

private static string HzToTenths(decimal? hz) =>
    hz is null ? string.Empty : ((int)Math.Round(hz.Value * 10m, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);
```


## DiscoveryConfig: Sessions and a Keyword Mystery

**What it does.** `DiscoveryConfig` reads and edits `discvery.cfg`: a list of Conventional Discovery sessions (search a frequency range and log what is found) and Trunking Discovery sessions (log the talkgroups heard on a trunked site).

**Why it was built this way.** The specification's section heading calls the trunking record `DiscoveryTrunk`, but its format line uses `TrunkDiscovery`. SDS Studio reads both and writes the format-line spelling for new sessions. Several trunking columns are documented as "set by HomePatrol only. PC-App doesn't modify", so those properties are read-only in the class:

```
public const string Keyword = "TrunkDiscovery";
public const string HeadingKeyword = "DiscoveryTrunk";
public const int NameColumn = 1, DelayColumn = 2, LoggingColumn = 3, CompareDbColumn = 4, DurationColumn = 5,
    FavoritesListNameColumn = 6, SystemNameColumn = 7, TrunkIdColumn = 8, SystemTypeColumn = 9,
    SiteIdColumn = 10, SiteNameColumn = 11, TimeOutColumn = 12, AutoStoreColumn = 13, ColumnCount = 14;

public TrunkDiscoverySession(HpdRecord record) : base(record) { }

public static bool IsKeyword(string keyword) => keyword == Keyword || keyword == HeadingKeyword;
```

**How it works.** New sessions follow the specification's instruction that a PC application leaves the scanner-filled columns empty. The defaults for delay, logging, duration and time-out are the app's own choices from the allowed values, and are labeled as such:

```
public TrunkDiscoverySession AddTrunk(string name)
{
    var s = new TrunkDiscoverySession(new HpdRecord(TrunkDiscoverySession.Keyword, new[]
    {
        "", name, DefaultDelay, DefaultLogging, SettingsValues.Off, DefaultDuration,
        "", "", "", "", "", "", DefaultTimeOut, SettingsValues.Off,
    }));
    Insert(s.Record);
    return s;
}
```

`Insert` keeps a trailing blank line last, so adding a session to a file that ends with an empty line does not move that line.


## ScannerModel: SDS100 vs. SDS200

**What it does.** Some limits differ by model: volume is 0–15 on the SDS100 but 0–29 on the SDS200; squelch is 0–15 vs. 0–19; battery settings apply only to the handheld; several backlight columns apply only to one model. `ScannerModels.Parse` turns the `ProductName` in `profile.cfg` (or the model in `scanner.inf`) into an enum.

**Why it was built this way.** The project supports exactly two scanners, so an enum with `Unknown` for everything else is the honest representation. The specification only spells out the SDS100's product name; the SDS200's is assumed by analogy and documented as unverified:

```
public static ScannerModel Parse(string? productName) => productName?.Trim().ToUpperInvariant() switch
{
    Sds100Name => ScannerModel.SDS100,
    Sds200Name => ScannerModel.SDS200,
    _ => ScannerModel.Unknown,
};

/// <summary>The spec's "Handy" (handheld) model. Battery settings only apply to it.</summary>
public static bool IsHandheld(this ScannerModel model) => model == ScannerModel.SDS100;

/// <summary>The spec's "Mobile" (base/mobile) model.</summary>
public static bool IsMobile(this ScannerModel model) => model == ScannerModel.SDS200;
```

`SdCard.ReadScannerModel` tries `profile.cfg` first and falls back to `scanner.inf`.


## SettingsValidator: Rules as a Table

**What it does.** `SettingsValidator.Validate` checks `profile.cfg` and `discvery.cfg` against the ranges and enumerations in the specification and returns the same `ValidationIssue` records as the favorites validator (Chapter 3).

**Why it was built this way.** There are well over a hundred settings columns. Writing an `if` statement for each would bury the actual limits in code. Instead, each record keyword maps to an array of `FieldRule`s — a column, a label and a check function — built from a handful of small rule builders (`OnOff`, `OneOf`, `Int`, `ModelInt`, `Dec`, `Hz`, `Name`, `Id`, `Fips`). The table reads almost like the specification:

```
public sealed record FieldRule(int Column, string Label, Func<string, ScannerModel, (Severity Severity, string Message)?> Check);
```

```
[GlobalSettings.Keyword] = new[]
{
    OnOff(GlobalSettings.ScanHpdbColumn, "ScanHpdb"),
    OnOff(GlobalSettings.GlobalAttenuatorColumn, "Global Attenuator"),
    OneOf(GlobalSettings.PriorityScanModeColumn, "Priority Scan mode", V.PriorityModes),
    OneOf(GlobalSettings.CloseCallModeColumn, "Close Call mode", V.PriorityModes),
    OneOf(GlobalSettings.WxPriorityModeColumn, "WX Priority mode", V.WxPriorityModes),
    Int(GlobalSettings.PriorityIntervalColumn, "Priority Interval", V.PriorityIntervalMin, V.PriorityIntervalMax),
    Int(GlobalSettings.PriorityMaxChannelsColumn, "Priority Max Channels", V.PriorityMaxChannelsMin, V.PriorityMaxChannelsMax),
    OneOf(GlobalSettings.SearchKeyColumn(1), "Search Key 1", V.SearchKeys),
    OneOf(GlobalSettings.SearchKeyColumn(2), "Search Key 2", V.SearchKeys),
    OneOf(GlobalSettings.SearchKeyColumn(3), "Search Key 3", V.SearchKeys),
    OnOff(GlobalSettings.KeyLockColumn, "Key Lock"),
    Int(GlobalSettings.KeyBeepColumn, "Key Beep", 1, V.KeyBeepMax, V.Off, V.Auto),
    ModelInt(GlobalSettings.VolumeColumn, "Volume", VolumeMax),
    ModelInt(GlobalSettings.SquelchColumn, "Squelch", SquelchMax),
```

**How it works.** One loop applies the rules. Empty fields are skipped, because the specification does not say which columns may be empty, and flagging blanks would bury real problems:

```
private static void Apply(HpdRecord rec, string path, IReadOnlyList<FieldRule> rules, ScannerModel model, List<ValidationIssue> issues)
{
    foreach (var rule in rules)
    {
        var v = rec.Get(rule.Column);
        if (v.Length == 0) continue;
        if (rule.Check(v, model) is { } bad) issues.Add(new(bad.Severity, path, bad.Message));
    }
}
```

Model-dependent limits are passed the model at check time, so the same rule table serves both radios. An unknown model is checked against the wider SDS200 limits, with an Info issue explaining why:

```
public static int VolumeMax(ScannerModel model) => model.IsHandheld() ? V.VolumeMaxHandheld : V.VolumeMaxMobile;
public static int SquelchMax(ScannerModel model) => model.IsHandheld() ? V.SquelchMaxHandheld : V.SquelchMaxMobile;
…
private static FieldRule ModelInt(int col, string label, Func<ScannerModel, int> max) => new(col, label, (v, m) =>
    TryInt(v, out var n) && n >= 0 && n <= max(m) ? null
    : Err(label, v, $"0-{max(m)}" + (m == ScannerModel.Unknown ? "" : $" on the {m}")));
```

Beyond per-column rules, the validator checks a few whole-file conditions: a range's lower edge must not exceed its upper edge, ids such as `SrchId=` and `ToneOutId=` must be unique, and more than ten custom search ranges or 32 tone-out channels produce a Warning (both limits are inferred — ten from the `Custom0`–`Custom9` search keys, 32 from `app_data.cfg` — so they are not Errors). Enumerations are compared case-insensitively, because the specification itself spells the same value differently in different tables (`Auto` vs. `AUTO`).


## Saving Settings Safely

**What it does.** `SdCard.SaveProfile` and `SdCard.SaveDiscovery` write the settings files with the same discipline as favorites lists.

**Why it was built this way.** `app_data.cfg` stores resume state that points into `profile.cfg` — for example which custom search bank or tone-out channel the scanner was on — so after changing the profile it must go, exactly as after changing a list.

**How it works.** Each save backs up `favorites_lists` once, copies the settings file itself once (to `SdsStudio_backups/profile_<stamp>.cfg`), writes, then deletes `app_data.cfg`:

```
public void SaveProfile(ProfileConfig profile)
{
    BackupOnce();
    BackupSettingsFileOnce(ProfilePath);
    profile.Save(ProfilePath);
    InvalidateResumeState();
}
```

> **Unverified on hardware** — The `DisplayOption` column map (highest risk); the `Backlight` reserve-column count; `GlobalSetting` columns 15/16 names; `LimitSearch` `SrchId=` numbering base; the 32 tone-out limit; `CustomBroadcastScreen` units (assumed hertz); how empty `IfxFreqs`/`AvoidFreqs` slots are written; the `SDS200` ProductName string; `DiscoveryTrunk` vs. `TrunkDiscovery`; Battery alert units; and the defaults used for new discovery sessions.


## Why It Matters / Design Takeaways

- The same column-in-place pattern from favorites lists protects every unknown settings column.
- Where the specification is garbled, the code records which interpretation it chose, right next to the constant.
- A table of small rules is easier to compare with the specification than a long method of `if` statements.
- Model differences are data passed to the rules, not separate code paths.
- Settings saves follow the same backup-first, delete-`app_data.cfg` discipline as list saves.

> **Maintainer's rule** — When you add or move a settings column, update the class's `<remarks>` column map, the named constant, the validator's rule table and the "Unverified on hardware" list together — and never let a model-specific limit become a hard-coded number in a rule.


# 7. Geography and the Map

*Positions, distances and Web Mercator in Core; a policy-compliant tile cache; and the custom map control.*


## What This Is / What It Is For

Scanners use location. Sites and departments carry a center point and a range in miles, and with location control turned on the radio only scans what is near it. SDS Studio draws those on a map, lets the user drag a site to a new spot or drag the edge of its range circle, and uses the same math to search the HomePatrol database by distance. This chapter covers the pure geography code in Core, the tile cache in Services, and an overview of the custom-drawn map control in the desktop app.

> **The one-sentence version** — All map math — positions, distances, Web Mercator projection, panning, zooming, which tiles are visible and what a click hit — is plain, unit-tested code in `SdsStudio.Core.Geo`; a small policy-compliant tile cache supplies OpenStreetMap images; and the desktop control only draws and forwards pointer input.

> **Jargon, in plain words** — **Latitude/longitude** — position in degrees north/south of the equator and east/west of Greenwich. **Great-circle distance** — the shortest distance between two points over the surface of a sphere. **Web Mercator** — the map projection used by almost every web map; it turns the round Earth into a square image. **Tile** — one 256×256-pixel square of map image; the world is cut into 4ⁿ tiles at zoom level n. **Slippy map** — a map you drag around, built from tiles.


## GeoPoint and GeoRect

**What it does.** `GeoPoint` is a latitude/longitude pair; `GeoRect` is an axis-aligned box, which is what a `[Rectangle]` record describes.

**Why it was built this way.** Both are `readonly record struct`s: small, immutable and compared by value, so they are cheap to pass around and safe to share between threads. Parsing is always done with the invariant culture, because the card format uses `.` as the decimal point no matter how the PC is set up. Uniden's "no location" value is 0.000000, 0.000000, and the type knows that:

```
public static bool TryParse(string latitude, string longitude, out GeoPoint point)
{
    point = default;
    if (!double.TryParse(latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
        !double.TryParse(longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
        return false;
    if (lat is < -90 or > 90 || lon is < -180 or > 180) return false;
    point = new GeoPoint(lat, lon);
    return true;
}

/// <summary>The scanner's "no location" value is 0.000000 / 0.000000 (Uniden's new-record default).</summary>
public bool IsUnset => Latitude == 0 && Longitude == 0;
```

`GeoRect.FromCorners` normalizes two corners into north/west/south/east, so it does not matter which corner a file lists first.


## Geodesy: Distances on a Round Earth

**What it does.** `Geodesy` computes the great-circle distance between two points (the haversine formula), the point reached by traveling a distance along a bearing, and a ring of points at a fixed distance around a center — which is how range circles are drawn.

**Why it was built this way.** A spherical Earth is accurate to about half a percent, far better than the scanner's 0.1-mile Range column needs, and the specification does not say which Earth model the radio uses. Drawing a circle as a ring of real great-circle points means it spans more degrees of longitude than of latitude at high latitudes (and still looks round on the Mercator screen, which a test checks), so what the map shows matches what the distance math decides.

```
/// <summary>IUGG mean Earth radius, 6371.0088 km, in statute miles.</summary>
public const double EarthRadiusMiles = 3958.7613;
…
public static double DistanceMiles(GeoPoint a, GeoPoint b)
{
    var dLat = (b.Latitude - a.Latitude) * DegToRad;
    var dLon = (b.Longitude - a.Longitude) * DegToRad;
    var h = Math.Pow(Math.Sin(dLat / 2), 2) +
            Math.Cos(a.Latitude * DegToRad) * Math.Cos(b.Latitude * DegToRad) * Math.Pow(Math.Sin(dLon / 2), 2);
    return 2 * EarthRadiusMiles * Math.Asin(Math.Min(1, Math.Sqrt(h)));
}
```

The `Math.Min(1, …)` guard keeps floating-point rounding from feeding a value slightly above 1 into `Asin` for points on opposite sides of the Earth.


## WebMercator and MapViewport: From Degrees to Pixels

**What it does.** `WebMercator` converts between latitude/longitude and "world pixels" at a zoom level, using the formulas published on the OpenStreetMap wiki. `MapViewport` holds what a map of a given size is showing — a center and a fractional zoom — and converts between screen pixels and geography, pans, zooms about the cursor, fits a box, and lists the tiles the current view needs.

**Why it was built this way.** Keeping this math out of the user-interface control means it can be unit-tested with plain numbers: the test suite checks round trips, tile addresses against the OSM wiki's examples, zoom-about-a-point, and antimeridian wrapping, with no window on screen. Only the control's pointer handling is left untested by unit tests, which is listed as unverified.

**How it works.** The projection is a few lines. Latitude is clamped to the square-world limit of about 85.05°, beyond which Web Mercator stretches to infinity:

```
public static (double X, double Y) ToWorldPixels(GeoPoint p, double zoom)
{
    var size = WorldSize(zoom);
    var latRad = ClampLatitude(p.Latitude) * Math.PI / 180;
    var x = (p.Longitude + 180) / 360 * size;
    var y = (1 - Math.Log(Math.Tan(latRad) + 1 / Math.Cos(latRad)) / Math.PI) / 2 * size;
    return (x, y);
}
```

Zooming about the mouse pointer is a neat trick: remember which place is under the pointer, change the zoom, find where that place now lands on screen, and pan by the difference:

```
public void ZoomAt(ScreenPoint anchor, double newZoom)
{
    var geo = ToGeo(anchor);
    Zoom = newZoom;
    var after = ToScreen(geo);
    PanBy(anchor.X - after.X, anchor.Y - after.Y);
}
```

`VisibleTiles` lists exactly the tiles covering the view — no look-ahead ring of extra tiles, because the OpenStreetMap tile policy forbids prefetching. Tiles are drawn from the nearest whole zoom level and scaled for the fraction; column numbers wrap around the antimeridian, and rows above or below the world are skipped:

```
public IEnumerable<TilePlacement> VisibleTiles()
{
    var tz = TileZoom;
    var scale = Math.Pow(2, Zoom - tz);
    var size = WebMercator.TileSize * scale;
    var (cx, cy) = WebMercator.ToWorldPixels(Center, Zoom);
    var left = cx - Width / 2;
    var top = cy - Height / 2;
    var n = WebMercator.TileCount(tz);
    var firstX = (int)Math.Floor(left / size);
    var lastX = (int)Math.Floor((left + Width - 1e-9) / size);
    var firstY = Math.Max(0, (int)Math.Floor(top / size));
    var lastY = Math.Min(n - 1, (int)Math.Floor((top + Height - 1e-9) / size));
    for (var ty = firstY; ty <= lastY; ty++)
        for (var tx = firstX; tx <= lastX; tx++)
        {
            var wrapped = ((tx % n) + n) % n;
            yield return new TilePlacement(new TileId(tz, wrapped, ty), tx * size - left, ty * size - top, size);
        }
}
```


## NodeLocation: Reading and Editing Location Columns

**What it does.** `NodeLocation` (in `SdsStudio.Core/Favorites/NodeLocation.cs`) is a view over the location columns of a trunked site or a department — latitude, longitude, range and location type — plus any `[Rectangle]` records under it. `NodeLocation.All(list)` yields one for every site and department in file order.

**Why it was built this way.** Sites and departments keep those values at different column indexes. One class hides that difference, so the map, the HomePatrol location search (Chapter 5) and any future editor all read and write locations the same way.

**How it works.** Writing a new center changes only the latitude and longitude columns, rounded to the specification's six decimal places; writing a range changes only the range column, rounded to one decimal place and capped at a sanity limit (the specification gives no maximum):

```
public void SetCenter(GeoPoint p)
{
    LatitudeText = Math.Round(Math.Clamp(p.Latitude, -90, 90), 6, MidpointRounding.AwayFromZero).ToString(LatLonFormat, CultureInfo.InvariantCulture);
    LongitudeText = Math.Round(WebMercator.WrapLongitude(p.Longitude), 6, MidpointRounding.AwayFromZero).ToString(LatLonFormat, CultureInfo.InvariantCulture);
}
…
public void SetRange(double miles) =>
    RangeText = Math.Round(Math.Clamp(miles, 0, MaxRangeMiles), 1, MidpointRounding.AwayFromZero).ToString(RangeFormat, CultureInfo.InvariantCulture);
```


## MapFeature and Hit Testing

**What it does.** A `MapFeature` is something to draw: a key (the node it belongs to), a label, an optional center and range circle, any rectangles, and a color. `MapHitTester.HitTest` decides what a click touched.

**Why it was built this way.** Picking a small department inside a big site's coverage would be impossible if the big circle always won. The tester uses a priority order instead: a marker within a few pixels (nearest wins), then a circle **edge** within tolerance (so the user can drag the radius), then the **smallest** circle or rectangle containing the point. Because a circle on a Mercator map is not a perfect screen circle at large radii, the edge distance is measured along the actual bearing from the center to the pointer.

```
/// <summary>
/// Decides what a click/press at a screen point touches. Priority: a marker within tolerance
/// (nearest wins), then a circle edge within tolerance (nearest wins), then the smallest circle or
/// rectangle containing the point. Smallest-area-wins lets you pick a small department sitting
/// inside a big site's coverage.
/// </summary>
public static class MapHitTester
```


## TileStore: Polite OpenStreetMap Tiles

**What it does.** `TileStore` (in `SdsStudio.Services/Maps/TileStore.cs`) downloads map tiles, keeps them in an on-disk cache in the app-data folder, and serves cached tiles when offline.

**Why it was built this way.** OpenStreetMap's tile servers are run by volunteers, and their usage policy is strict: a distinct User-Agent with contact information, HTTPS to the official host, no bulk downloading or prefetching, caching that honors the server's headers (seven days when there are none), and visible attribution. `CLAUDE.md` records the decision to draw the map ourselves rather than pull in a mapping library (Mapsui would have pinned a preview SkiaSharp and added about fifteen packages), so policy compliance is this class's job. It lives in Services because it talks to the network.

**How it works.** The User-Agent names the app, its version and the project page; library defaults are banned by the policy:

```
public static string DefaultUserAgent
{
    get
    {
        var v = typeof(TileServerOptions).Assembly.GetName().Version ?? new Version(0, 0);
        return $"SdsStudio/{v.Major}.{v.Minor}.{v.Build} (+https://github.com/KE4CON/SdsStudio)";
    }
}
```

A fresh cached tile is returned without touching the network. An expired one is **revalidated** with `If-None-Match` / `If-Modified-Since`; a `304 Not Modified` reply keeps the cached image and just updates its expiry. If the network fails, the stale tile is still returned — an old tile beats a blank square:

```
if (cached is not null && meta is not null && meta.Expires > _now()) return cached;
if (!_options.OnlineEnabled) return cached;

try
{
    await _gate.WaitAsync(ct).ConfigureAwait(false);
    try
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, _options.BuildUri(tile));
        if (cached is not null && meta is not null)
        {
            if (!string.IsNullOrEmpty(meta.ETag) && EntityTagHeaderValue.TryParse(meta.ETag, out var etag))
                req.Headers.IfNoneMatch.Add(etag);
            if (meta.LastModified is { } lm) req.Headers.IfModifiedSince = lm;
        }
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);

        if (resp.StatusCode == HttpStatusCode.NotModified && cached is not null && meta is not null)
        {
            meta = meta with { Expires = ExpiryFrom(resp) };
            await WriteMetaAsync(metaPath, meta, ct).ConfigureAwait(false);
            MarkOnline();
            return cached;
…
catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
{
    _networkFailed = true;
    Record($"Map tiles unavailable ({ex.Message}). Showing cached tiles and the grid.");
    return cached; // stale-if-error: an old tile beats a blank square
}
```

Expiry reads the server's headers (max-age first, then Expires, seven days when there are none), and then never lets a tile go stale in less than seven days — the 7-day floor `CLAUDE.md` records:

```
private DateTimeOffset ExpiryFrom(HttpResponseMessage resp)
{
    var now = _now();
    var cc = resp.Headers.CacheControl;
    DateTimeOffset expires;
    if (cc?.MaxAge is { } maxAge) expires = now + maxAge;
    else if (resp.Content.Headers.Expires is { } exp) expires = exp;
    else expires = now + _options.FallbackFreshness;
    // Headers are read (max-age first, then Expires), then never allowed below the 7-day floor.
    var floor = now + _options.MinimumFreshness;
    return expires < floor ? floor : expires;
}
```

> **Why a floor** — The OSM policy itself asks clients to honor the caching headers, and to keep tiles at least seven days only when they cannot read them. The floor goes one step further on purpose: a longer local lifetime never adds load on the volunteer-run servers, and an expired tile is still revalidated with its ETag. The floor is `TileServerOptions.MinimumFreshness`.

Two smaller details: duplicate requests for the same tile while a download is running share one task (a repaint asks again), and at most two downloads run at once. Each tile server gets its own cache folder, named from its host plus a hash of the URL template, so switching servers never mixes imagery. The store implements `ITileSource`, which the map control depends on — tests substitute a fake HTTP handler.


## MapControl: An Overview

**What it does.** `MapControl` (in `SdsStudio.Desktop/Controls/MapControl.cs`) is a custom-drawn Avalonia control: tiles under a latitude/longitude grid, features on top, a scale bar and the attribution line. Drag pans, the wheel zooms, a click picks a location, and dragging the selected circle's edge changes its radius, raising `MapClicked` and `RadiusDragged` events for the view-model.

**Why it was built this way.** All the math lives in `MapViewport`, so the control is mostly drawing and input plumbing. The grid and overlays always draw, so the map stays useful with no network at all. `MapViewModel` takes only the tile source; Chapter 13 shows how `MainViewModel` loads the Program tab's open list into it and turns its edits into `NotifyListEdited`.

**How it works.** `Render` draws in a fixed order — the trip planner's route and corridor (Chapter 16) under the markers — and the attribution is always last, so nothing can cover it:

```
public override void Render(DrawingContext context)
{
    SyncSize();
    var bounds = new Rect(Bounds.Size);
    context.FillRectangle(Background, bounds);
    if (bounds.Width < 1 || bounds.Height < 1) return;

    DrawGrid(context);
    DrawTiles(context);
    DrawGridLabels(context);
    DrawRoutes(context);
    DrawFeatures(context);
    DrawScaleBar(context);
    DrawAttribution(context);
}
```

Tiles are requested on a background task and handed back to the UI thread with `Dispatcher.UIThread.Post`, following the house rule for events raised off the UI thread. A tile that fails is left alone for 30 seconds before the control asks again, so a failing server is not hammered, and decoded tiles are kept in a small least-recently-used cache. The attribution line adds an "Offline" notice when the tile source reports a network failure:

```
private void DrawAttribution(DrawingContext context)
{
    var parts = new List<string>();
    if (TileSource is { } ts)
    {
        parts.Add(ts.Attribution);
        if (ts.IsOffline) parts.Insert(0, "Offline — cached tiles and grid only");
    }
    else parts.Add("No map tiles — grid only");
    var text = string.Join("  |  ", parts);
    var ft = MakeText(text, 11, TextBrush);
    var rect = new Rect(Bounds.Width - ft.Width - 10, Bounds.Height - ft.Height - 4, ft.Width + 8, ft.Height + 2);
    context.FillRectangle(LabelHalo, rect);
    context.DrawText(ft, new Point(rect.X + 4, rect.Y + 1));
}
```

> **Unverified on hardware** — How the radio interprets `[Rectangle]` records and the "Rectangles" location type; mouse drag, pan and zoom have been checked only through the unit-tested math, not with real pointer input.


## Why It Matters / Design Takeaways

- Pure math in Core means every projection, distance and hit-test rule is unit-tested without a screen.
- The map and the database search share `NodeLocation` and `Geodesy`, so they cannot disagree about where something is or what is in range.
- Tile downloads follow the OpenStreetMap policy point by point; caching and revalidation keep load on the volunteer servers low.
- The map degrades gracefully: offline it shows cached tiles, the grid and every feature.

> **Maintainer's rule** — Never prefetch tiles, never hide or shorten the attribution, and never send a default library User-Agent; any new geography rule goes in `SdsStudio.Core.Geo` with a test, not in the control.


# 8. Talking to the Scanner

*Transports, response framing, request/response matching, and the parsers for status, waterfall and analyze data.*


## What This Is / What It Is For

The SDS100 and SDS200 can be controlled by a computer: asked what they are doing, told to hold on a channel, avoid a talkgroup, press a key, change mode, or stream waterfall and site-analysis data. Uniden documents this in the **SDS100/SDS200 Remote Command Specification v1.02**. This chapter covers the Protocol layer that speaks it: the transports that carry bytes, the framer that cuts the byte stream into replies, the client that matches replies to requests, and the parsers for the status, waterfall and analyze data.

> **The one-sentence version** — A transport moves text to and from the radio, `ResponseFramer` turns that text into complete replies (plain CR-terminated lines or multi-line XML documents), and `ScannerClient` sends one command at a time, matches its reply by three-letter code, and raises everything else — pushed status, waterfall and analyze data — as events.

> **Jargon, in plain words** — **Remote command** — a short text command such as `MDL` (get model) sent to the radio, ending in a carriage return. **CR** (carriage return, `\r`) — the character that ends each command and reply. **Transport** — whatever carries the bytes: a USB serial port or a network socket. **UDP** (User Datagram Protocol) — a simple network protocol that sends separate packets with no connection and no delivery guarantee. **Push** — data the radio sends on its own, without being asked each time.


## Transports: Serial and UDP

**What it does.** Every connection to a scanner is an `IScannerTransport`: something that can open, write text, and raise an event when text arrives or the link fails.

```
public interface IScannerTransport : IAsyncDisposable
{
    string Description { get; }
    bool IsOpen { get; }
    Task OpenAsync(CancellationToken ct = default);
    Task WriteAsync(string text, CancellationToken ct = default);
    /// <summary>Raised on a background thread with each chunk of text received.</summary>
    event Action<string>? DataReceived;
    event Action<Exception>? Faulted;
}
```

**Why it was built this way.** `CLAUDE.md` requires all scanner I/O to go through this interface so it can be faked in tests. The client above it never knows whether it is talking to a USB cable, a network socket or the in-memory `FakeTransport` the tests use (Chapter 18).


### USB serial

**How it works.** Both models appear as a USB CDC serial device when the scanner's USB mode is set to "Serial Port" (in mass-storage mode the card appears as a drive instead): `/dev/ttyACM0` on Linux, `/dev/cu.usbmodem…` on macOS, `COMn` on Windows. Because it is USB CDC, the baud rate is nominal. The port is opened with Latin-1 encoding so every byte survives, and data is delivered from the port's background event:

```
public SerialScannerTransport(string portName, int baudRate = 115200)
{
    _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
    {
        Encoding = Encoding.Latin1,
        NewLine = "\r",
        DtrEnable = true,
        RtsEnable = true,
        ReadTimeout = 500,
        WriteTimeout = 1000,
    };
    _port.DataReceived += (_, _) =>
    {
        try { var text = _port.ReadExisting(); if (text.Length > 0) DataReceived?.Invoke(text); }
        catch (Exception ex) { Faulted?.Invoke(ex); }
    };
    _port.ErrorReceived += (_, e) => Faulted?.Invoke(new IOException($"Serial error: {e.EventType}"));
}
```


### UDP to the SDS200

The SDS200 also accepts the same commands as UDP datagrams on port 50536 (the port is documented by the community `sds200` library, cited in `CLAUDE.md`). The transport runs a receive loop on a background task. An ICMP "port unreachable" (Windows reports it as `ConnectionReset`) just means the scanner is not listening yet, so the loop keeps waiting and lets the client's timeout decide:

```
private async Task ReceiveLoop(CancellationToken ct)
{
    while (!ct.IsCancellationRequested && _client is not null)
    {
        try
        {
            var result = await _client.ReceiveAsync(ct);
            DataReceived?.Invoke(Encoding.Latin1.GetString(result.Buffer));
        }
        catch (OperationCanceledException) { break; }
        catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset)
        {
            // ICMP port-unreachable: scanner not listening (yet). Keep waiting; the client times out.
        }
        catch (Exception ex) { Faulted?.Invoke(ex); await Task.Delay(500, ct).ConfigureAwait(false); }
    }
}
```

> **Security** — The remote-command protocol has no authentication at all. Anyone who can send a UDP packet to port 50536 can control the radio. `CLAUDE.md` forbids exposing it beyond a trusted LAN or VPN, and the transport's own comment repeats the warning.


## ResponseFramer: Cutting the Stream into Replies

**What it does.** Text arrives in arbitrary pieces — a few bytes from a serial read, a datagram from UDP. `ResponseFramer.Feed` appends each piece to a buffer and returns every complete reply it can find.

**Why it was built this way.** There are two reply shapes. Most replies are one line ending in CR, such as `MDL,SDS200`. But GSI, PSI, GLT, MSI and some AST replies start with `XXX,<XML>,` and then continue with an XML document spread over **many** CR-terminated lines. A naive line splitter would cut those documents into pieces. The framer recognizes the XML header and waits until the document's root element closes.

**How it works.** For an XML reply the framer finds the first real element (skipping the `<?xml …?>` declaration), builds its closing tag, and only takes the reply once that closing tag has arrived:

```
var header = XmlHeader().Match(s);
if (header.Success)
{
    var xmlStart = header.Length;
    var root = FirstElement().Matches(s, xmlStart).FirstOrDefault(m => !s.AsSpan(m.Index).StartsWith("<?"));
    if (root is null) return false;                     // root element not received yet
    var close = $"</{root.Groups[1].Value}>";
    var closeAt = s.IndexOf(close, root.Index, StringComparison.Ordinal);
    if (closeAt < 0) return false;                      // document not complete yet
    var end = closeAt + close.Length;
    var xml = s[xmlStart..end].Trim('\r', '\n', ' ');
    var cmd = header.Groups[1].Value;
    response = new ScannerResponse(cmd, new[] { ScannerCommands.XmlMarker }, xml, s[..end]);
    _buffer.Remove(0, end);
    return true;
}
```

Otherwise the reply is the text up to the next CR or LF. A partial header such as `GSI,<XM` has no line end yet, so it naturally waits for more data:

```
var eol = s.IndexOfAny(new[] { '\r', '\n' });
if (eol < 0)
{
    // A partial "XXX,<XM" header must wait for more data rather than be treated as a line.
    return false;
}
var line = s[..eol];
_buffer.Remove(0, eol + 1);
response = ScannerResponse.ParseLine(line);
return true;
```

A parsed reply is a `ScannerResponse`: the three-letter command, its comma-separated fields, the XML document if any, and the raw text. Two reply words mean failure: `ERR` (unknown command) and `NG` ("not good" — refused in the current mode):

```
public bool IsError => Command == ScannerCommands.Error ||
    (Fields.Count > 0 && (Fields[0] == ScannerCommands.NotGood || Fields[0] == ScannerCommands.Error));
public bool IsOk => Fields.Count > 0 && Fields[0] == ScannerCommands.Ok;
```

> **Edge case: a lost UDP datagram** — Over UDP a long GSI reply arrives as several datagrams and is reassembled by the framer, but there is no retransmission. If a middle datagram is lost, the buffered document never closes until the **next** document of the same type supplies a closing tag; that one reply is then garbled — its XML fails to parse, so a GSI poll reports an error to its caller and a PSI push is reported through `Faulted` — and the stream resynchronizes. This is listed as unverified on hardware.


## ScannerClient: One Command at a Time

**What it does.** `ScannerClient` is the protocol's public face. It offers typed methods — `GetModelAsync`, `GetScannerInfoAsync`, `PressKeyAsync`, `HoldAsync`, `AvoidAsync`, `NextAsync`, `JumpNumberTagAsync`, `ScanAsync`, `SetLocationAsync`, waterfall and analyze starts — plus raw `SendAsync` for anything else.

**Why it was built this way.** The protocol has no request ids. The only way to know which reply belongs to which command is that a reply starts with the same three-letter code, so the client allows **one outstanding command at a time** and matches by code. A semaphore serializes callers, which makes it safe for the station's polling loop and a user's button press to share one client.

**How it works.** `SendAsync` records the pending code, writes the command with its CR terminator, and waits with a timeout (2 seconds by default). A timeout becomes a `TimeoutException` naming the command and the transport; cancellation by the caller stays an `OperationCanceledException`:

```
public async Task<ScannerResponse> SendAsync(string command, TimeSpan? timeout = null, CancellationToken ct = default)
{
    var code = ScannerCommands.CodeOf(command);
    await _sendLock.WaitAsync(ct);
    try
    {
        var tcs = new TaskCompletionSource<ScannerResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_pendingLock) _pending = (code, tcs);
        await _transport.WriteAsync(command + ScannerCommands.Terminator, ct);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout ?? DefaultTimeout);
        try { return await tcs.Task.WaitAsync(cts.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"No reply to '{command}' from {_transport.Description}.");
        }
        finally { lock (_pendingLock) if (_pending?.Tcs == tcs) _pending = null; }
    }
    finally { _sendLock.Release(); }
}
```

Every reply goes through `Dispatch`. If it matches the pending code (or is `ERR`, which can answer anything), it completes the waiting task. Then, independently, pushes are parsed and raised as events. A push parser that fails reports through `Faulted` and never throws into the transport's thread. Anything that was neither expected nor a known push is raised as `Unsolicited`:

```
private void Dispatch(ScannerResponse r)
{
    TaskCompletionSource<ScannerResponse>? match = null;
    lock (_pendingLock)
    {
        if (_pending is { } p && (p.Code == r.Command || r.Command == ScannerCommands.Error))
        {
            match = p.Tcs;
            _pending = null;
        }
    }
    match?.TrySetResult(r);

    bool handled = r.Command switch
    {
        ScannerCommands.PushScannerInfo when r.Xml is not null =>
            Raise(() => ScannerInfo.Parse(r.Xml), ScannerInfoPushed),
        ScannerCommands.PushWaterfallFft when WaterfallFft.IsData(r) =>
            Raise(() => WaterfallFft.Parse(r), WaterfallFftPushed),
        ScannerCommands.AnalyzeStart when r.Xml is not null =>
            Raise(() => AnalyzeParser.ParseXml(r.Xml), AnalyzeReportReceived),
        ScannerCommands.AnalyzeStart when r.Field(0) == ScannerCommands.AnalyzeModes.ActivityLog =>
            Raise(() => ActivityLogEntry.Parse(r), ActivityLogReceived),
        ScannerCommands.AnalyzeStart when r.Field(0) == ScannerCommands.AnalyzeModes.BandScope =>
            Raise(() => BandScopeSample.Parse(r), BandScopeReceived),
        _ => false,
    };
    if (!handled && match is null) Unsolicited?.Invoke(r);
}
```

Notice that a reply can do both: the first PSI push after `StartPushAsync` completes the `PSI` request **and** is raised as a status event. That is how stream-starting commands with no documented acknowledgement (PWF, BAND_SCOPE, ACTIVITY_LOG) work — `SendStreamStartAsync` waits for the first data line and returns `false` on a timeout instead of throwing, because a quiet site may simply send nothing.

`CheckedAsync` wraps `SendAsync` and turns `ERR`/`NG` into a `ScannerCommandException` carrying the raw reply, so higher layers can show the user exactly what the radio said.


## ScannerCommands: Every Wire Keyword in One Place

**What it does.** `ScannerCommands` holds every command code, reply word, separator and fixed argument as a named constant, numbered as in the specification's "Command List" sheet.

**Why it was built this way.** The house rule is "no magic command strings". With the codes in one file, a reviewer can check them against the specification in a minute, and a typo cannot hide in a method body.

```
public const string Model = "MDL";                  //  1 Get Model Info
public const string Version = "VER";                //  2 Get Firmware Version
public const string Key = "KEY";                    //  3 Push KEY
public const string QuickSearchHold = "QSH";        //  4 Go to quick search hold mode
public const string Status = "STS";                 //  5 Get Current Status
public const string JumpNumberTag = "JNT";          //  6 Jump Number tag
public const string Next = "NXT";                   //  7 Next
public const string Previous = "PRV";               //  8 Previous
public const string FavoritesQuickKeys = "FQK";     //  9 Get/Set Favorites List Quick Keys Status
public const string SystemQuickKeys = "SQK";        // 10 Get/Set System Quick Keys Status
public const string DepartmentQuickKeys = "DQK";    // 11 Get/Set Department Quick Keys Status
public const string PushScannerInfo = "PSI";        // 12 Push Scanner Information
public const string GetScannerInfo = "GSI";         // 13 Get Scanner Information
public const string GetList = "GLT";                // 14 Get xxx list
public const string Hold = "HLD";                   // 15 Hold
```

Arguments the specification leaves unexplained are constants too, each with a comment saying what was assumed. For example the JPM "reserved" index is sent as `0`, and the KEY press-mode letters `P`/`L`/`H`/`R` come from existing community software because the specification does not document them. `Build` joins a code and its fields with commas, and `CodeOf` extracts the code used for reply matching. The Target keywords (`SYS`, `DEPT`, `CFREQ`, `TGID`, `AFREQ`, …) live in a small `Target` class next to the client.


### Frequency units

Several commands take a frequency as a number with no unit in the specification. The spec's own `AVD,AFREQ,4060000` example avoids 406.0 MHz, which implies **100 Hz units**; `QuickSearchHoldAsync` and the analyze commands use that assumption, and it is listed as unverified.


## ScannerInfo: Parsing GSI and PSI

**What it does.** `GSI` (Get Scanner Information) returns an XML document describing what the scanner is doing right now: the mode, the favorites list, system, department, site and channel, signal and volume properties, and the display lines. `PSI` (Push Scanner Information) asks the radio to send the same document repeatedly. `ScannerInfo.Parse` turns either into an object.

**Why it was built this way.** Which elements appear depends on the mode (scan, search, Close Call, weather, tone-out, discovery, analyze, waterfall). Rather than one class per mode, `ScannerInfo` exposes each element as an optional `InfoElement` with case-insensitive attribute access, plus a few convenience properties. The XML reader prohibits DTDs and tolerates odd characters, because the document comes from a device on the network.

```
private static readonly string[] ChannelElements =
    { "ConvFrequency", "TGID", "SrchFrequency", "CcHitsChannel", "WxChannel", "ToneOutChannel" };
…
public string Frequency => Channel?["Freq"] is { Length: > 0 } f ? f : SiteFrequency?["Freq"] ?? "";
/// <summary>TGID without the "TGID:" prefix the scanner adds.</summary>
public string Tgid => Channel?.Element == "TGID" ? Channel["TGID"].Replace("TGID:", "").Trim() : "";
public string ServiceType => Channel?["SvcType"] ?? "";
public int? Volume => Int(Property?["VOL"]);
public int? Squelch => Int(Property?["SQL"]);
/// <summary>Signal bars 0-4.</summary>
public int? Signal => Int(Property?["Sig"]);
public double? Rssi => double.TryParse(Property?["Rssi"], NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : null;
/// <summary>True when audio is open (a transmission is being heard).</summary>
public bool IsReceiving => Property?["Mute"] == "Unmute";
```

`IsReceiving` — audio open — is what the hit logger in Chapter 10 watches. The spec lists the unit-ID attribute `U_Id` on conventional, search and discovery elements but **not** on the `TGID` element, so trunked talkgroup hits may never carry a unit ID; the parsers read it wherever it appears.

`GltParser` parses the `GLT` (Get List) reply into the same `InfoElement` rows, for browsing favorites lists, systems and departments on the radio.


## Waterfall and Analyze Commands

**What it does.** `Waterfall.cs` parses `GST` (scanner status for the waterfall: display lines, mode, marker, band edges, FFT size) and the `GWF`/`PWF` FFT lines. `Analyze.cs` covers `AST` and `APR`: current activity on a trunked site, LCN monitor and finder, the control-channel activity log, band scope, system status and RF power plot.

**Why it was built this way.** These are the least-documented parts of the specification: units, value ranges and several tables are missing or garbled. The parsers therefore keep values as raw strings wherever the specification gives no unit, accept the specification's own typos, and say so in comments. `GST` does not assume exactly 20 display lines; it counts them from the reply by subtracting the twelve fixed trailing fields:

```
var lineFieldCount = f.Count - 1 - TrailingFieldCount;
if (lineFieldCount < 0 || lineFieldCount % 2 != 0)
    throw new FormatException($"GST reply has {f.Count} fields; expected DSP_FORM, pairs of line fields and {TrailingFieldCount} trailing fields: {r.Raw}");

var lines = new List<DisplayLine>(lineFieldCount / 2);
for (int i = 1; i < 1 + lineFieldCount; i += 2)
    lines.Add(new DisplayLine(f[i].Replace('\t', ','), f[i + 1]));
```

The analyze XML is read with a deliberately tolerant regular expression instead of an XML reader, because the specification's own examples are not well-formed:

```
// Deliberately tolerant row scanner rather than XmlReader: the spec's own LCN_FINDER example has
// unterminated elements ("<LcnFinder Freq=… AccuracyStatus=…" with no "/>"), and the LCN_MONITOR
// example has spaces around "=". Each "<Name attr="v" …" up to the next '<' or '>' is one row.
[GeneratedRegex(@"<([A-Za-z_][\w\-.]*)\b([^<>]*)")]
private static partial Regex ElementRegex();
```

`AST,RAW_DATA_OUTPUT` is deliberately **not** offered: it makes the radio stream binary discriminator samples whose layout is missing from the specification text, and binary data would corrupt the text framer. `ToggleAnalyzePauseAsync` refuses modes that the specification does not list for `APR`.

> **Unverified on hardware** — KEY press-mode letters (P/L/H/R); the `PSI,<ms>` interval argument format; QSH and analyze frequency units (assumed 100 Hz); large GSI replies over UDP (reassembly works, no retransmission); GST field units and formats; GWF/PWF on/off values (1/0 sent), FFT value range, and whether PWF start/stop is acknowledged; the JPM WF_MODE index (`0` sent); band-scope span/step tables; LCN Finder accuracy digits; activity-log line format.


## Why It Matters / Design Takeaways

- The transport interface makes every byte of scanner I/O fakeable, so the whole protocol stack is tested without a radio.
- The framer understands both reply shapes, so XML documents split across many reads are reassembled correctly.
- One command at a time, matched by code, is the only safe design for a protocol without request ids.
- Pushes are parsed in a no-throw wrapper and raised as events; a malformed push can never break the link.
- Wherever the specification is silent, the assumption is a named constant with a comment and an entry in "Unverified on hardware".

> **Maintainer's rule** — Every new command code or fixed argument goes in `ScannerCommands` with its specification reference, every new reply shape gets a framer test fed in small chunks, and nothing in Protocol may throw from a transport event handler.


# 9. Network Audio

*SDS200 audio from RTSP handshake to speaker, per-hit recordings, and optional offline transcription.*


## What This Is / What It Is For

The SDS200 can stream what it is hearing over the network. SDS Studio plays that audio through the computer's speakers, saves a WAV recording of each hit, and can optionally turn recordings into text with a local speech-to-text model. This chapter follows the audio from the scanner's socket to the speaker: the RTSP session, the RTP packets, the G.711 decoder, the player, the per-platform outputs, the hit recorder and the transcription queue.

> **The one-sentence version** — `RtspAudioStream` performs Uniden's documented RTSP handshake and turns the RTP packet stream into ordered 16-bit PCM frames; `ScannerAudioPlayer` keeps that stream alive with backoff and fans the PCM out to a speaker queue and to `HitRecorder`, which writes one WAV per hit and hands it to a background transcriber.

> **Jargon, in plain words** — **RTSP** (Real Time Streaming Protocol) — a text protocol, much like HTTP, used to set up and control a media stream. **RTP** (Real-time Transport Protocol) — the packets that carry the audio itself, each with a sequence number and a timestamp. **SDP** (Session Description Protocol) — a short text description of the stream's format. **G.711 μ-law** — a telephone audio code from the 1970s that packs each sample into one byte; the SDS200 uses it. **PCM** (pulse-code modulation) — plain, uncompressed audio samples. **Jitter** — variation in when packets arrive.


## What Uniden Documents

**What it does.** Uniden publishes a packet trace of its own client talking to the SDS200's "Scanner Audio Server" (`RTSP.pdf`, cited in `CLAUDE.md`). Everything the code treats as fact comes from that trace and is gathered in one place:

```
public static class ScannerAudio
{
    /// <summary>RTSP control port (Uniden RTSP.pdf: "dst port=554(rtsp)").</summary>
    public const int DefaultRtspPort = 554;
    /// <summary>Media path (Uniden RTSP.pdf: <c>rtsp://ip/au:scanner.au</c>).</summary>
    public const string DefaultMediaPath = "/au:scanner.au";
    /// <summary>Session timeout the scanner advertises (Uniden RTSP.pdf: <c>Session: ...;timeout=60</c>).</summary>
    public const int DefaultSessionTimeoutSeconds = 60;
    /// <summary>
    /// Keepalive cadence when none is configured: a third of the session timeout (20 s for the
    /// SDS200). Uniden gives no interval; community clients use 15–20 s (unverified).
    /// </summary>
    public const int KeepAliveDivisor = 3;
    /// <summary>Non-RTP datagram sent to the scanner's RTP port to open stateful host firewalls
    /// (community practice from github.com/2E0LXY/SDS200; harmless if ignored — unverified).</summary>
    public static ReadOnlySpan<byte> FirewallPunchPayload => [0xCE, 0xFA, 0xED, 0xFE];
}
```

**Why it was built this way.** Other details — 320-byte, 40 ms packets; one listener at a time; lockups after rapid reconnects; the need for keepalives; μ-law silence while squelched — come from community reports, not Uniden. The code uses them only as defaults (most of them configurable) and labels them "community" or "unverified" in its comments. The four-byte "firewall punch" datagram, for example, is harmless if ignored and can be turned off.


## The RTSP Handshake

**What it does.** `RtspClient` (in `SdsStudio.Protocol/Audio/RtspClient.cs`) is a minimal RTSP/1.0 client; `RtspAudioStream` drives it through OPTIONS → DESCRIBE → SETUP → PLAY, then sends GET_PARAMETER as a keepalive and TEARDOWN at the end.

**Why it was built this way.** RTSP servers in small devices are fussy about URLs. The trace shows exactly which form each request uses, and the client copies it:

```
/// Request URLs follow Uniden's RTSP.pdf packet trace exactly: OPTIONS and DESCRIBE use the
/// presentation URL <em>without</em> a trailing slash (<c>rtsp://ip/au:scanner.au</c>); SETUP uses
/// Content-Base + the SDP track control (<c>.../au:scanner.au/trackID=1</c>); PLAY, GET_PARAMETER
/// and TEARDOWN use the Content-Base <em>with</em> the trailing slash (<c>.../au:scanner.au/</c>).
```

**How it works.** Requests are serialized, each carries an incrementing `CSeq`, and the reply is matched by that number (the SDS200 spells the header `Cseq`, so headers are compared case-insensitively). One background reader parses everything on the TCP connection, so the same loop can also receive RTP frames interleaved into the connection with a `$` prefix. The stream's start-up code reads like the trace:

```
await _rtsp.ConnectAsync(ct).ConfigureAwait(false);
_rtsp.ConnectionLost += ex => Fail(ex);
await _rtsp.OptionsAsync(ct).ConfigureAwait(false);
var sdp = await _rtsp.DescribeAsync(ct).ConfigureAwait(false);
var selected = sdp.SelectG711Audio()
               ?? throw new RtspException("The scanner's session description has no G.711 (PCMU/PCMA) audio track.");
Format = selected.Map;
var controlUrl = _rtsp.ResolveControlUrl(selected.Media.Control);
…
if (_options.Transport == RtpTransportMode.Udp)
{
    _udp = new UdpClient(new IPEndPoint(IPAddress.Any, _options.LocalRtpPort));
    int port = ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
    // Uniden's trace requests a single client_port (no RTCP pair).
    transport = $"RTP/AVP;unicast;client_port={port.ToString(CultureInfo.InvariantCulture)}";
…
await _rtsp.PlayAsync(ct).ConfigureAwait(false);

int timeout = _rtsp.SessionTimeoutSeconds ?? ScannerAudio.DefaultSessionTimeoutSeconds;
KeepAliveInterval = _options.KeepAliveInterval
                    ?? TimeSpan.FromSeconds(Math.Max(1, timeout / ScannerAudio.KeepAliveDivisor));
_keepAliveLoop = Task.Run(() => KeepAliveLoopAsync(_cts.Token));
if (_options.DataTimeout is { } dt) _watchdogLoop = Task.Run(() => WatchdogLoopAsync(dt, _cts.Token));
```

If any step fails, the `catch` shuts down with a best-effort TEARDOWN and rethrows. That TEARDOWN matters: by community reports, a session left open blocks the scanner for about 60 seconds, because it serves one listener at a time.


### SDP with no rtpmap line

Uniden's SDP shows only `m=audio 0 RTP/AVP 0` with no `a=rtpmap` line. The parser falls back to the static payload-type assignments of RFC 3551 (payload 0 is PCMU at 8000 Hz):

```
/// <summary>
/// The rtpmap for a payload type, falling back to the RFC 3551 static assignments
/// (PT 0 = PCMU/8000, PT 8 = PCMA/8000) when the SDP has no a=rtpmap line — which is the
/// case for the SDS200: Uniden's RTSP.pdf shows only <c>m=audio 0 RTP/AVP 0</c>.
/// </summary>
public RtpMap? ResolveRtpMap(int payloadType) =>
    RtpMaps.TryGetValue(payloadType, out var map) ? map : Sdp.StaticRtpMap(payloadType);
```


### Keeping the session alive, and noticing when it dies

Two background loops run once playing. The keepalive sends GET_PARAMETER every third of the session timeout (20 seconds for 60). The watchdog faults the stream if no RTP packet arrives for 15 seconds — community reports say the radio sends μ-law silence even while squelched, so a long gap means the stream is dead. Both are configurable in `RtspAudioStreamOptions`.


## RTP: Packets, Order and Lost Audio

**What it does.** `RtpPacket.TryParse` extracts the payload from a packet, honoring the optional CSRC list, header extension and padding (RFC 3550 §5.1). `RtpDepacketizer` puts packets back in order and fills gaps.

**Why it was built this way.** UDP can deliver packets late, twice, or not at all. Playing them in arrival order makes audio stutter; dropping a lost packet silently makes recordings shorter than real time, so a transcript or a timeline drifts. The depacketizer holds a small window of out-of-order packets (four by default), and when a gap cannot be filled it emits **concealment frames** — silence of the right length — so playback and recordings keep real-time length.

**How it works.** Sequence numbers are 16-bit and wrap around, so the distance from the expected number is computed as a signed 16-bit difference. Late packets are counted and dropped; a jump of more than 1000 (or a new SSRC, meaning the sender restarted) resynchronizes:

```
int distance = (short)(packet.SequenceNumber - _next);
if (distance < 0)
{
    if (-distance > ResyncThreshold) { Resync(); _next = packet.SequenceNumber; distance = 0; }
    else { _late++; return output; }
}
else if (distance > ResyncThreshold)
{
    Resync();
    _next = packet.SequenceNumber;
    distance = 0;
}

if (distance == 0)
{
    Deliver(packet, output);
    DrainContiguous(output);
}
else
{
    if (_pendingBySeq.ContainsKey(packet.SequenceNumber)) { _duplicates++; return output; }
    _pendingBySeq[packet.SequenceNumber] = packet;
    _reordered++;
    if (_pendingBySeq.Count > ReorderWindow) ConcealUpToOldestPending(output);
}
return output;
```

Concealment is capped at 50 frames per gap, so a long outage does not produce minutes of silence in one burst. The depacketizer also computes RFC 3550 inter-arrival jitter, exposed in `RtpStatistics` with counts of received, delivered, lost, duplicate, late and reordered packets.


## G.711: From Bytes to Samples

**What it does.** `G711` decodes μ-law (and A-law, the other static G.711 payload type) to 16-bit linear PCM, and encodes the other way for test fixtures.

**Why it was built this way.** Decoding is a lookup: each byte maps to one sample. The 256-entry tables are built once at start-up from the reference algorithm (the public-domain Sun Microsystems `g711.c`), so every value matches the ITU-T standard tables exactly and the code that builds them is short enough to check by eye:

```
private static short DecodeMuLawReference(byte code)
{
    int u = ~code & 0xFF;
    int t = ((u & QuantMask) << 3) + MuLawBias;
    t <<= (u & SegMask) >> SegShift;
    return (short)((u & SignBit) != 0 ? MuLawBias - t : t - MuLawBias);
}
```


## ScannerAudioPlayer: Never Stop, Never Throw

**What it does.** `ScannerAudioPlayer` (in `SdsStudio.Services/Audio/`) owns one `RtspAudioStream` at a time, restarts it with exponential backoff (2 seconds doubling to 60), hands raw PCM to subscribers through `PcmAvailable`, and sends a volume-adjusted copy to the speaker.

**Why it was built this way.** Community reports say the SDS200's audio server can lock up after rapid reconnects, hence the backoff. A player that throws would take the desktop app down with it, so every failure becomes a status message instead. And because a command-line audio player can block when its pipe is full, the speaker gets its own bounded queue that drops the **oldest** frames, so a stalled speaker can never stall network receive or recording.

**How it works.** Each received frame is first offered raw to subscribers (recordings stay unaffected by volume and mute), then queued for the speaker:

```
private void OnFrame(AudioFrame frame)
{
    try { PcmAvailable?.Invoke(frame.Samples, frame.SampleRate); }
    catch (Exception ex) { SetStatus(Status.State, Status.Message, $"Audio subscriber error: {ex.Message}"); }

    var queue = _outputQueue;
    if (queue is null || _muted) return;
    var volume = Volume;
    var samples = Math.Abs(volume - 1.0) < 0.001 ? frame.Samples : AudioDsp.ApplyGain(frame.Samples, volume);
    queue.Writer.TryWrite(samples);
}
```

The outer loop catches everything, sets a status (`Connecting`, `Playing`, `Reconnecting`, `Stopped`) with the last error, waits, doubles the delay and tries again. A speaker that cannot be opened is reported in `OutputError` while streaming and recording carry on — useful on a headless Pi with no speaker at all (`EnableOutput = false` skips it entirely).


## AudioDevices: The One Construction Site

**What it does.** `AudioDevices.CreateStreamOutput` picks the platform's audio output: NAudio with WASAPI on Windows, a pipe into SoX `play` on macOS, a pipe into ALSA `aplay` on Linux and the Raspberry Pi.

```
/// <summary>
/// The single place that picks the platform audio implementation, so every construction site
/// stays platform-correct (KE4CON Engineering Standard, STACK-DOTNET.md "every construction site": a
/// directly constructed Windows-only player is the bug this prevents). Windows → NAudio (WASAPI); Linux and Raspberry Pi → <c>aplay</c>;
/// macOS → SoX <c>play</c> (needs <c>brew install sox</c>).
/// </summary>
public static class AudioDevices
{
    public static IAudioStreamOutput CreateStreamOutput()
    {
        if (OperatingSystem.IsWindows()) return new NAudioStreamOutput();
        if (OperatingSystem.IsMacOS()) return new MacStreamOutput();
        return new LinuxStreamOutput(); // Linux / Raspberry Pi
    }
}
```

**Why it was built this way.** This is the **every-construction-site rule** from the KE4CON Engineering Standard (`STACK-DOTNET.md`). It exists because a Windows-only audio player constructed directly in one window once crashed a whole app on macOS, where that player cannot work. The standard requires every platform-specific service to be constructed **only** through its factory, and asks you to grep for every construction site before calling a port done. In SDS Studio the player's constructor defaults to the factory, and only tests pass anything else:

```
/// <param name="outputFactory">Defaults to <see cref="AudioDevices.CreateStreamOutput"/> — the only
/// production construction path. Tests pass a fake.</param>
public ScannerAudioPlayer(ScannerAudioPlayerOptions options, Func<IAudioStreamOutput>? outputFactory = null)
{
    _options = options ?? throw new ArgumentNullException(nameof(options));
    _outputFactory = outputFactory ?? AudioDevices.CreateStreamOutput;
}
```

**How it works.** The Linux and macOS outputs share `PipeStreamOutput`, which starts the player process and writes raw little-endian 16-bit mono samples to its standard input. The macOS output looks for SoX on `PATH` and then in the usual Homebrew and MacPorts folders, because an app opened from Finder gets a `PATH` without them. A missing player produces a plain-language message naming the package to install:

```
protected override string MissingPlayerMessage =>
    "Could not start 'aplay' for audio output. Install ALSA utilities (for example 'sudo apt install alsa-utils').";
…
protected override string BuildArguments(int sampleRateHz, string? deviceName)
{
    var device = string.IsNullOrWhiteSpace(deviceName) ? "" : $"-D {deviceName} ";
    return $"{device}-f S16_LE -c 1 -r {sampleRateHz} -t raw -q";
}
```

On Windows, NAudio 3.x's WASAPI player adapts bit depth and channel count but not sample rate, so `NAudioStreamOutput` resamples the 8 kHz scanner audio to the device's mix rate. NAudio.Wasapi is a separate package because NAudio 3.x ships no playback classes for a plain `net10.0` target.

> **Grep before you ship** — Before calling an audio change done, run a search for `new NAudioStreamOutput`, `new LinuxStreamOutput` and `new MacStreamOutput`. The only hits outside tests should be inside `AudioDevices.CreateStreamOutput`.


## HitRecorder: One WAV per Hit

**What it does.** `HitRecorder` listens to the hit logger's `HitStarted` and `HitEnded` events (Chapter 10) and to the player's PCM, and writes one WAV file per hit to `<folder>/yyyy-MM-dd/yyyyMMdd-HHmmss_<channel>.wav`.

**Why it was built this way.** Status polling lags the audio by a fraction of a second, so the first syllable would be clipped if recording began only when the poll noticed the hit. A ring buffer keeps the last two seconds (**pre-roll**) and writes them at the start of each file; a short **post-roll** keeps the tail. The hit logger drops very short "kerchunks" without raising `HitEnded`, so a recording still open when the next hit starts is known to be one of those and is deleted:

```
if (_writer is not null)
{
    if (_endedHit is not null) saved = FinishLocked();  // still in post-roll: keep it
    else DiscardLocked();                              // HitLogger dropped it (too short)
}
```

Disk use is bounded three ways: a single file is capped at ten minutes (a stuck-open channel cannot fill the disk), recordings older than 30 days are deleted, and the oldest go first once the folder exceeds 2 GB — always with their transcript sidecars, and never the file being written. File names are sanitized for every operating system, including Windows reserved names such as `CON`, because cards and folders get copied between machines. The default folder is under local application data, not Documents, which may be redirected to OneDrive or iCloud. `WavWriter` writes a placeholder header, streams samples, and patches the sizes on close, in pure managed code with no audio library.

> **Watch for** — Unlike the speaker and the transcriber, the recorder has no queue of its own: `HitRecorder.OnPcm` appends samples to the WAV file under its lock on the thread that delivered the audio frame — the RTP receive path. On fast storage this is negligible, but a slow microSD card on a Raspberry Pi could delay packet processing. If that shows up in practice, give the recorder a bounded queue like the speaker's.


## Transcription: Optional, Offline, Off the Hot Path

**What it does.** When enabled with a user-supplied Whisper model file, `TranscriptionQueue` transcribes each saved recording with Whisper.net and writes a UTF-8 `.txt` beside the `.wav`. The app never downloads models.

**Why it was built this way.** Speech-to-text is slow, especially on a Raspberry Pi. Recording must never wait for it, so jobs go into a bounded channel that drops the **oldest** waiting job when full; one worker processes them one at a time:

```
public TranscriptionQueue(ITranscriber transcriber, int capacity = DefaultCapacity)
{
    _transcriber = transcriber ?? throw new ArgumentNullException(nameof(transcriber));
    _queue = Channel.CreateBounded<string>(new BoundedChannelOptions(Math.Max(1, capacity))
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
    }, _ => Interlocked.Increment(ref _dropped));
    _worker = Task.Run(() => WorkAsync(_cts.Token));
}
```

Whisper expects 16 kHz floating-point samples; `AudioDsp.ResampleToFloat` does a linear-interpolation resample from 8 kHz, which is good enough for speech recognition. When a transcript is ready, `LiveSession` attaches it to the stored hit by recording path (Chapter 11).

> **Unverified on hardware** — The whole audio path is tested only against a fake RTSP server that mirrors Uniden's trace. Community-only details: 320-byte/40 ms packets, one listener at a time (~60 s block after a stale session), lockups after rapid reconnects, 20 s keepalive, μ-law silence while squelched (15 s dead-stream check), the 4-byte firewall punch, RTP-over-TCP (probably unsupported). Windows and macOS playback have not been run; Whisper has not been run with a real model; an `aplay`/`play` crash mid-stream is not restarted automatically.


## Why It Matters / Design Takeaways

- Only Uniden's own trace is treated as fact; everything else is a named default, labeled as community or unverified.
- Ordering and concealment keep audio and recordings in real time even when packets are lost.
- The speaker and the transcriber each have their own drop-oldest queue, so neither can stall the network; the recorder only appends to an already-open file.
- Platform outputs are built only through `AudioDevices`; that single factory is how SDS Studio follows the standard's every-construction-site rule.
- Recording disk use is bounded by length, age and total size.

> **Maintainer's rule** — Never construct a platform audio output anywhere but `AudioDevices.CreateStreamOutput`, never let audio work block the receive loop, and always send TEARDOWN on the way out.


# 10. Hits, Activity, and Alerts

*Turning status snapshots into hits, storing them safely in SQLite, and raising alerts through ntfy and MQTT.*


## What This Is / What It Is For

Neither Sentinel nor ARC536 keeps a history of what the scanner heard. SDS Studio does: every transmission becomes a **hit** with its start, end, system, department, channel, frequency, talkgroup and (when the radio reports one) unit ID. Hits are stored in a local SQLite database for reports, checked against the user's alert rules, and optionally pushed to a phone through ntfy or to Home Assistant through MQTT. This chapter covers the hit logger, the sink interface that isolates every destination, the activity store, unit IDs, and the alert engine with its two sinks.

> **The one-sentence version** — `HitLogger` turns a stream of status snapshots into discrete hits and hands each one to a list of `IHitSink`s — the SQLite `ActivityStore` first, as the backup-of-record, then the best-effort alert engine and MQTT — catching anything a sink throws so a failing integration can never stop logging or polling.

> **Jargon, in plain words** — **SQLite** — a small database stored in one ordinary file, with no server. **WAL** (write-ahead logging) — a SQLite mode in which writes go to a side file first, so readers and a writer can work at the same time. **Schema migration** — a numbered script that upgrades the database layout from one version to the next. **MQTT** (Message Queuing Telemetry Transport) — a lightweight publish/subscribe messaging protocol used by home-automation systems. **ntfy** — a free service (or self-hosted server) that delivers push notifications to a phone from a simple HTTP POST. **Unit ID** — the ID of the individual radio that transmitted.


## HitLogger: From Snapshots to Hits

**What it does.** `HitLogger.Observe` is fed every status snapshot (a GSI poll or a PSI push, Chapter 8). A hit **starts** when audio opens on a channel and **ends** when it closes or the channel changes. `Close` ends any open hit, for example on disconnect.

**Why it was built this way.** The scanner reports state, not events. Comparing a small key built from the system, department and channel indexes plus frequency and talkgroup is a cheap, reliable way to see "something new started". The unit ID often arrives a moment after the channel opens, so the logger keeps the latest one seen during the hit:

```
public void Observe(ScannerInfo info, DateTime? at = null)
{
    var now = at ?? DateTime.Now;
    var key = info.IsReceiving && info.Channel is not null
        ? $"{info.System?.Index}|{info.Department?.Index}|{info.Channel.Index}|{info.Frequency}|{info.Tgid}"
        : "";

    if (key == _openKey)
    {
        // The unit ID often arrives a moment after the channel opens; keep the latest one seen.
        if (key.Length > 0 && Activity.UnitIdParser.FromInfo(info) is { } uid) _openUnitId = uid;
        return;
    }
    Close(now);
    if (key.Length > 0)
    {
        _openKey = key;
        _openInfo = info;
        _openStart = now;
        _openUnitId = Activity.UnitIdParser.FromInfo(info);
        HitStarted?.Invoke(info);
        if (Sinks.Count > 0)
        {
            var provisional = ToHit(info, now, now, _openUnitId);
            foreach (var sink in Sinks) Safe(sink, () => sink.OnHitStarted(provisional));
        }
    }
}
```

Hits shorter than `MinimumDuration` (half a second by default) are dropped as squelch "kerchunks". Sinks get a **provisional** hit at the start (end time equal to start, unit ID possibly missing) so alerts can fire immediately, and the final hit at the end.


### Ending a hit, sinks first

**How it works.** When a hit ends, sinks are called first, then the optional CSV file, then the `HitEnded` event. The order is deliberate: the local activity store is the record and must not depend on the CSV file or on whoever subscribed to the event:

```
public void Close(DateTime? at = null)
{
    if (_openInfo is null) return;
    var hit = ToHit(_openInfo, _openStart, at ?? DateTime.Now, _openUnitId);
    _openInfo = null;
    _openKey = "";
    _openUnitId = null;
    if (hit.Duration < MinimumDuration) return;
    // Sinks first: the local activity store is the record and must not depend on CSV or events.
    foreach (var sink in Sinks) Safe(sink, () => sink.OnHitEnded(hit));
    if (CsvPath is not null)
    {
        Safe(null, () =>
        {
            var exists = File.Exists(CsvPath);
            File.AppendAllText(CsvPath, (exists ? "" : Hit.CsvHeader + "\n") + hit.ToCsv() + "\n", Encoding.UTF8);
        });
    }
    HitEnded?.Invoke(hit);
}
```

Every sink call goes through `Safe`, which records the failure in `LastSinkError`, raises `SinkFaulted`, and even protects against a `SinkFaulted` handler that itself throws:

```
private void Safe(IHitSink? sink, Action action)
{
    try { action(); }
    catch (Exception ex)
    {
        LastSinkError = ex;
        try { SinkFaulted?.Invoke(sink, ex); }
        catch (Exception handlerEx) { LastSinkError = new AggregateException(ex, handlerEx); }
    }
}
```


## IHitSink: One Interface, Isolated Failures

**What it does.** `IHitSink` is all a destination has to implement. `OnHitStarted` has a default empty body, so a sink that only cares about finished hits implements one method.

```
public interface IHitSink
{
    /// <summary>
    /// A transmission just started. <paramref name="provisional"/> has <c>End == Start</c>; its unit ID
    /// may be missing because the scanner often reports it a moment later.
    /// </summary>
    void OnHitStarted(Hit provisional) { }

    /// <summary>A transmission ended (only hits at least <see cref="HitLogger.MinimumDuration"/> long).</summary>
    void OnHitEnded(Hit hit);
}
```

**Why it was built this way.** `HitLogger` knows only this interface, so it has no dependency on SQLite, MQTT or HTTP. The `ActivityStore`, `AlertEngine`, `MqttSink`, the station's `CsvHitSink` and the tests' fake sinks all plug in the same way. `CLAUDE.md` states the rule this enables: "MQTT, ntfy, web remote, and other integrations are one-way, best-effort additions; none may be a dependency that stops a hit from being logged locally, and none may throw back into the scanner polling loop."

In the station host (Chapter 11), sinks passed to `StationHost` are called from a **background hit pump** with a per-sink timeout, so even a slow sink cannot delay polling. Sinks added directly to a scanner's `HitLogger.Sinks` — as `LiveSession` does for the alert engine, so rules can fire on hit **start** — run synchronously on the polling thread, which is why the alert engine only evaluates rules there and hands delivery off to background tasks.


## ActivityStore: The Backup-of-Record

**What it does.** `ActivityStore` (in `SdsStudio.Services/Activity/ActivityStore.cs`) inserts every hit into a SQLite file — by default `activity.db` in the OS application-data folder — and answers report queries: busiest channels or talkgroups by hit count or airtime, activity by hour of day and day of week, per-system summaries, units heard, and paged search.

**Why it was built this way.** A local file with no server has nothing to go down or time out. WAL mode lets the desktop app, the station server and several scanners share one database, with SQLite serializing writers and `Microsoft.Data.Sqlite` retrying for up to 30 seconds while the file is busy. Each call opens a pooled connection, so the store is safe from any thread. The native SQLite library is pinned (`SQLitePCLRaw.lib.e_sqlite3` 3.53.3) because the version `Microsoft.Data.Sqlite` pulls in transitively is vulnerable to CVE-2025-6965; a test asserts the loaded library is at least 3.50.2.


### Schema and migrations

**How it works.** The schema is a list of migration scripts; the index plus one is the schema version, stored in SQLite's `PRAGMA user_version`. The rule is written into the comment: append only, never edit a migration that has shipped. Hour of day and day of week are stored as columns so the time-of-day reports are simple `GROUP BY` queries:

```
private static readonly string[] Migrations =
{
    // v1 — hits + unit names.
    """
    CREATE TABLE hits (
        id             INTEGER PRIMARY KEY AUTOINCREMENT,
        start_time     TEXT    NOT NULL,
        end_time       TEXT    NOT NULL,
        duration_ms    INTEGER NOT NULL,
        hour           INTEGER NOT NULL,
        day_of_week    INTEGER NOT NULL,
…
    CREATE INDEX ix_hits_start ON hits(start_time);
    CREATE INDEX ix_hits_system_start ON hits(system, start_time);
    CREATE INDEX ix_hits_unit ON hits(system, unit_id) WHERE unit_id IS NOT NULL;
```

`Migrate` runs at construction inside a `BEGIN IMMEDIATE` transaction, so two processes opening the database at the same moment cannot both apply the same migration. A database **newer** than the app understands is refused with a clear message rather than modified:

```
private void Migrate()
{
    using var c = Open();
    using (var wal = c.CreateCommand())
    {
        wal.CommandText = "PRAGMA journal_mode=WAL;"; // persistent: stored in the database file
        wal.ExecuteNonQuery();
    }
    // BeginTransaction is BEGIN IMMEDIATE: a second process migrating at the same moment waits here.
    using var tx = c.BeginTransaction();
    var version = UserVersion(c, tx);
    if (version > Migrations.Length)
        throw new NotSupportedException(
            $"Activity database '{DatabasePath}' has schema version {version}, newer than this app supports ({Migrations.Length}).");
    for (var v = version; v < Migrations.Length; v++)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = Migrations[v] + $"\nPRAGMA user_version = {v + 1};";
        cmd.ExecuteNonQuery();
    }
    tx.Commit();
}
```


### Writing hits

As a sink, the store inserts synchronously — a local WAL insert takes well under a millisecond — and rethrows a failure after recording it, so the caller (the hit logger or the station's pump) can surface it:

```
public void OnHitEnded(Hit hit)
{
    try { Insert(hit); }
    catch (Exception ex) { LastError = ex; throw; }
}
```

> **Comment versus composition** — The comment above `OnHitEnded` says it is "called by HitLogger on the polling thread". That is true when the store is added to a `HitLogger.Sinks` list directly, but in the current compositions (`LiveSession` and the station server) the store is passed to `StationHost` and is called from the background hit pump instead. Both are safe; the comment describes only the first.

Times are stored as sortable local wall-clock text with millisecond precision (`yyyy-MM-dd HH:mm:ss.fff`), which keeps the reports' date-range filters simple string comparisons. All SQL uses parameters, and the free-text search escapes `%`, `_` and `\` in `LIKE` patterns.


### Attaching recordings and transcripts later

The recorder only knows the `Hit`, not the row id, and it can finish before the store's background insert has run. `AttachRecordingAsync` therefore remembers the attachment first, then looks for the newest row with the same scanner id, start time and channel; if the row is not there yet it returns `null` and the pending attachment is applied when the row is inserted:

```
public async Task<long?> AttachRecordingAsync(Hit hit, string path, CancellationToken ct = default)
{
    var key = RecordingKey(hit);
    lock (_pendingLock)
    {
        Prune(_pendingRecordings, v => v.AddedUtc);
        _pendingRecordings[key] = (path, DateTime.UtcNow);
    }

    await using var conn = await OpenAsync(ct).ConfigureAwait(false);
    await using var cmd = conn.CreateCommand();
    cmd.CommandText =
        "SELECT id FROM hits WHERE scanner_id = $sid AND start_time = $start AND channel = $ch ORDER BY id DESC LIMIT 1";
    cmd.Parameters.AddWithValue("$sid", hit.ScannerId);
    cmd.Parameters.AddWithValue("$start", key.Item2);
    cmd.Parameters.AddWithValue("$ch", hit.Channel);
    if (await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) is not long id) return null; // deferred to insert
    await SetRecordingPathAsync(id, path, ct).ConfigureAwait(false);
```

> **Why the pending table exists** — In `LiveSession` the hit is inserted by the station's background pump while the recorder's post-roll runs, so the row usually exists in time — but with post-roll set to zero, or a recording capped and finished at once, the recorder can win the race. An earlier version simply returned `null` and the recording was never linked to its hit. Pending recordings (and transcripts, which can arrive just as early) are now held briefly and pruned by age, so either order ends with the row, the recording and the transcript linked.


## Unit IDs

**What it does.** `UnitIdParser` reads the `U_Id` attribute (`UID 1234` or `None`) from a status snapshot. The store keeps user-given names per system and unit in a `unit_names` table, and `UnitIdExport` writes named units into a trunked system of a favorites list as `[UnitIds]` records, so the scanner itself can show the names.

**Why it was built this way.** The specification allows unit IDs from 1 to 16,777,215; zero, `None` and garbage are treated as "no unit". The specification lists `U_Id` on conventional, search and discovery elements but not on `TGID`, so the parser checks the current channel element first and then any element:

```
public static int? Parse(string? value)
{
    if (string.IsNullOrWhiteSpace(value)) return null;
    var s = value.Trim();
    if (s.Equals(NoneValue, StringComparison.OrdinalIgnoreCase)) return null;
    if (s.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) s = s[Prefix.Length..].TrimStart(':', ' ', '\t');
    return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id is > 0 and <= MaxUnitId
        ? id : null;
}
```

`UnitIdExport` follows the house column rules: an existing record for the same unit gets only its Name Tag column changed (its alert settings are kept), and new records go after the last existing `[UnitIds]` line, or right after the `Trunk` line.

> **Two small inconsistencies** — `ScannerInfo.ParseUnitId` (Protocol) and `UnitIdParser.Parse` (Services) both parse `U_Id` with slightly different rules (the first accepts any integer, the second only 1–16,777,215). The hit logger and MQTT use the Services one. Also, `UnitIdExport.CleanName` removes control characters but keeps non-ASCII letters, which the favorites validator then rejects; reusing `ImportText.CleanName` (Chapter 4) would keep exported names displayable.


## Alert Rules and Matching

**What it does.** An `AlertRule` (in `SdsStudio.Services/Alerts/AlertRule.cs`) says which hits should raise an alert: system, department, channel, talkgroup, frequency, service type and unit ID, each optional; whether to check at hit start or hit end; a minimum duration; a cooldown; a push priority and tags; and which sinks to use. Rules are saved as JSON (`alert-rules.json` in the app-data folder) and never hold secrets.

**Why it was built this way.** Users think in patterns — "any Fire talkgroup", "TGIDs 1000 to 1099", "154.415". Text fields accept `*` and `?` wildcards and `|`-separated alternatives, case-insensitively; talkgroup and unit fields also accept numeric ranges; frequency compares numerically in MHz within 50 Hz, so `154.415` matches the scanner's ` 154.4150MHz`. An empty field means "any".

```
public bool Matches(Hit hit) =>
    AlertPattern.MatchText(System, hit.System)
    && AlertPattern.MatchText(Department, hit.Department)
    && AlertPattern.MatchText(Channel, hit.Channel)
    && AlertPattern.MatchNumberOrText(Tgid, hit.Tgid)
    && AlertPattern.MatchFrequency(Frequency, hit.Frequency)
    && AlertPattern.MatchText(ServiceType, hit.ServiceType)
    && AlertPattern.MatchUnitId(UnitId, hit.UnitId);
…
public static bool Glob(string pattern, string value)
{
    if (pattern.IndexOfAny(new[] { '*', '?' }) < 0) return string.Equals(pattern, value, StringComparison.OrdinalIgnoreCase);
    var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
    return Regex.IsMatch(value, regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
}
```

The wildcard is turned into an escaped regular expression with a 100 ms timeout, so a pathological pattern cannot hang the polling thread.


## AlertEngine: Match Now, Deliver Later

**What it does.** `AlertEngine` is an `IHitSink`. For each hit it evaluates the rules for that trigger and hands every match to the matching sinks.

**Why it was built this way.** Matching is synchronous and cheap; delivery uses the network and can be slow. Separating them keeps the polling thread fast. Cooldowns are measured with the **hit's own timestamps**, not the wall clock, so the behavior is deterministic and testable:

```
public IReadOnlyList<AlertEvent> Evaluate(Hit hit, AlertTrigger trigger)
{
    var at = trigger == AlertTrigger.HitEnd ? hit.End : hit.Start;
    var fired = new List<AlertEvent>();
    lock (_gate)
    {
        foreach (var rule in _rules)
        {
            if (!rule.Enabled || rule.Trigger != trigger) continue;
            if (trigger == AlertTrigger.HitEnd && hit.Duration.TotalSeconds < rule.MinimumDurationSeconds) continue;
            if (!rule.Matches(hit)) continue;
            if (_lastFired.TryGetValue(rule.Id, out var last) && at - last < rule.Cooldown && at >= last) continue;
            _lastFired[rule.Id] = at;
            fired.Add(new AlertEvent(rule, hit, trigger, at));
        }
    }
    return fired;
}
```

**How it works.** Each delivery runs on the thread pool through `Task.Run` — not `Task.Yield`, which would post back to the caller's synchronization context if it had one — so even the synchronous part of a sink's `SendAsync` never runs on the polling loop. Failures are reported through `DeliveryFailed`, even when a sink breaks its own no-throw contract. In-flight tasks are tracked so `WhenIdleAsync` can wait for them at shutdown or in a test:

```
/// <summary>
/// Task.Run (not Task.Yield, which posts back to a SynchronizationContext if the caller has one):
/// the send — including any synchronous part of a sink's SendAsync — never runs on the polling loop.
/// </summary>
private Task DeliverAsync(IAlertSink sink, AlertEvent e) => Task.Run(async () =>
{
    string name = "sink";
    try
    {
        name = sink.Name;
        if (!await sink.SendAsync(e).ConfigureAwait(false)) Report(name, sink.LastError ?? "send failed");
    }
    catch (Exception ex) { Report(name, ex.Message); } // a sink broke its no-throw contract
});
```


## ntfy and MQTT Sinks


### NtfySink

`NtfySink` sends an HTTP POST of the alert body to `<server>/<topic>` with `Title`, `Priority` and `Tags` headers, as documented by ntfy. Topics are checked against ntfy's own rule (1–64 letters, digits, `-` or `_`). Header values are forced to ASCII (an em dash becomes `-`) so a channel name can never make the request fail. Authentication is a bearer token or basic user/password, supplied at run time from `AppSecrets` and marked `[JsonIgnore]` so it is never serialized. A rule priority of 3 means "use the sink's default"; any other value from 1 to 5 overrides it.


### MqttSink and Home Assistant discovery

`MqttSink` publishes the scanner's current state (retained), a message per hit, and alerts, under `<base>/<scannerId>/state`, `/hit`, `/alert` and `/availability`. With discovery on, it also publishes Home Assistant MQTT discovery configs, so Home Assistant creates a "Receiving" binary sensor and sensors for system, department, channel, frequency, talkgroup, unit ID, service type and last hit by itself. The design is in the class comment:

```
/// Publishes scanner state (retained), a per-hit event and alerts to MQTT, plus Home Assistant discovery
/// configs so HA creates the sensors by itself. Everything goes through a bounded queue drained by one
/// background task: callers (the polling loop) only enqueue, never wait on the network, and never see an
/// exception. If the broker is down, messages are dropped (oldest first) and the sink reconnects with
/// back-off; state is retained, so the broker catches up on the next state change.
```

The broker connection carries a **last will** of `offline` on the availability topic, so Home Assistant marks the scanner unavailable if SDS Studio disappears. After reconnecting, the latest state is re-sent if anything was dropped while offline. State is published only when it changes. Topic levels and Home Assistant ids are sanitized to `[a-zA-Z0-9_-]`, and discovery topics follow Home Assistant's `<prefix>/<component>/<object_id>/config` form:

```
public static string UniqueId(MqttOptions o, string key) => $"sdsstudio_{SafeId(o.ScannerId)}_{key}";

public static string DiscoveryTopic(MqttOptions o, string component, string key) =>
    $"{o.DiscoveryPrefix.Trim('/')}/{component}/{UniqueId(o, key)}/{ConfigSuffix}";
```

`MqttPayloads` is a static class of pure builders, so every topic and payload is unit-tested without a broker; the network side is behind `IMqttPublisher`, faked in tests.

> **Unverified on hardware** — Alerts have not been tested against a live ntfy server or MQTT broker. Home Assistant config is not re-sent when Home Assistant restarts (the design relies on retained discovery messages). Unit IDs: the specification does not list `U_Id` on `TGID`, so talkgroup hits may never carry one; the placement of exported `[UnitIds]` lines (right after the `Trunk` line) must be checked against a Sentinel-written file; the 64-character name limit comes from the remote-command specification.


## Why It Matters / Design Takeaways

- A tiny sink interface keeps the hit logger free of database and network code, and every sink failure is caught in one place.
- The local SQLite store is always first; everything else is a best-effort extra.
- Append-only migrations, an immediate transaction and a refusal to touch newer schemas keep the database safe across versions and processes.
- Alert matching is cheap and synchronous; delivery is asynchronous and isolated.
- Secrets never enter serialized settings or messages.

> **Maintainer's rule** — Never let a new integration run before the `ActivityStore`, never let it throw into `HitLogger` or the polling loop, and never edit a shipped migration — add a new one.


# 11. Live Session and the Station Server

*Polling and reconnecting scanners, routing commands, the desktop composition, and the headless web remote.*


## What This Is / What It Is For

Chapters 8 to 10 built the pieces: a client that talks to one scanner, a logger that turns its status into hits, and sinks that store and announce them. This chapter covers the code that assembles those pieces into something that runs for days: `StationHost`, which polls one or more scanners and reconnects them when they drop; `LiveSession`, the desktop and command-line composition around it; the command router that turns "hold this department" into the right wire command; the headless **station server** with its phone web remote; and the stores that remember settings and secrets.

> **The one-sentence version** — `StationHost` gives each scanner its own polling loop with reconnect backoff and a background hit pump, `LiveSession` wraps one such scanner with the activity store, alerts, audio and rig link for the desktop and CLI, and `SdsStudio.Server` puts the same host behind a token-protected ASP.NET Core web API, WebSocket feed and self-contained phone page.

> **Jargon, in plain words** — **Polling** — asking the same question over and over (here, GSI about four times a second). **Backoff** — waiting longer after each failed reconnect so a dead radio is not hammered. **Minimal API** — ASP.NET Core's compact way of declaring web endpoints in a few lines. **WebSocket** — a connection that stays open so the server can push updates to a browser. **Token** — a long random password the phone must present. **Self-signed certificate** — an HTTPS certificate the server makes for itself; it encrypts the link, but browsers warn because no authority vouches for it.


## StationHost and StationScanner

**What it does.** `StationHost` (in `SdsStudio.Services/Station/`) takes a validated list of `ScannerConfig` entries and runs one `StationScanner` per radio. Each scanner owns its connection, polls GSI, feeds its own `HitLogger`, publishes an immutable `ScannerSnapshot` (connection health plus a flat copy of the last status), and runs commands. The host keeps the most recent hits in memory and raises `StateChanged` and `HitLogged`.

**Why it was built this way.** The same host serves a Raspberry Pi with two radios and a desktop app with one, so the polling, reconnect and hit-logging logic exists exactly once. `CLAUDE.md`'s rule that nothing may throw into a polling loop shows in the class comment: "Nothing here throws to callers — every failure is recorded in `Snapshot.LastError`."


### Configuration

A scanner entry gives exactly one connection — `serial` or `udp` — plus an id, a friendly name, a poll interval (250 ms by default, never below 100 ms) and an optional CSV file. The id appears in web addresses, so it is restricted to letters, digits, `-` and `_`. `StationHost.Validate` lets every host refuse a bad configuration up front with all its problems listed at once:

```
public IReadOnlyList<string> Validate()
{
    var errors = new List<string>();
    var label = string.IsNullOrWhiteSpace(Id) ? "(scanner with no id)" : $"Scanner '{Id}'";
    if (!IdPattern().IsMatch(Id ?? ""))
        errors.Add($"{label}: id must be 1-32 letters, digits, '-' or '_' (it appears in web addresses).");
    var hasSerial = !string.IsNullOrWhiteSpace(Serial);
    var hasUdp = !string.IsNullOrWhiteSpace(Udp);
    if (hasSerial == hasUdp) errors.Add($"{label}: give exactly one connection — \"serial\" or \"udp\".");
    if (UdpPort is < 1 or > 65535) errors.Add($"{label}: udpPort must be 1-65535.");
    if (BaudRate <= 0) errors.Add($"{label}: baudRate must be positive.");
    if (PollIntervalMs < MinimumPollIntervalMs) errors.Add($"{label}: pollIntervalMs must be at least {MinimumPollIntervalMs}.");
    return errors;
}
```


### The polling loop and reconnect backoff

**How it works.** `RunAsync` loops for the life of the host: connect and poll until something fails, publish "Reconnecting", wait, and try again. The wait starts at one second and doubles up to 30 seconds; a connection that managed at least one good poll resets it, so a brief glitch reconnects quickly while a radio that is switched off is retried gently:

```
internal async Task RunAsync(CancellationToken stop)
{
    var delay = _options.ReconnectInitialDelay;
    var first = true;
    while (!stop.IsCancellationRequested)
    {
        Publish(s => s with { Status = first ? ScannerStatus.Connecting : ScannerStatus.Reconnecting });
        first = false;
        var healthy = await ConnectAndPollAsync(stop);
        if (stop.IsCancellationRequested) break;
        if (healthy) delay = _options.ReconnectInitialDelay;
        Publish(s => s.WithoutInfo() with { Status = ScannerStatus.Reconnecting, ConnectedSince = null });
        try { await Task.Delay(delay, stop); } catch (OperationCanceledException) { break; }
        delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, _options.ReconnectMaxDelay.Ticks));
    }
    Publish(s => s.WithoutInfo() with { Status = ScannerStatus.Stopped, ConnectedSince = null });
}
```

Inside one connection's lifetime, the scanner reads the model and firmware (a failure is recorded but not fatal), raises `ClientConnected` so features such as the waterfall can subscribe to the new client's push events, then polls. Three consecutive failed polls (`FailuresBeforeReconnect`) or a transport fault end the connection. The `finally` block always clears the client, closes any open hit and disposes the transport. Tests substitute the transport through `StationHostOptions.TransportFactory`.


### The hit pump

Finished hits go into an unbounded channel drained by one background task. For each hit the pump calls every host-level sink (the activity store) and then the scanner's own sinks (its CSV file), each on the thread pool with a 10-second timeout. A slow or failing sink is abandoned for that hit and recorded in the scanner's snapshot; polling is never delayed. On shutdown the pump keeps draining, so hits closed during shutdown still reach the store:

```
private async Task PumpHitsAsync()
{
    await foreach (var item in _hitQueue.Reader.ReadAllAsync(CancellationToken.None))
    {
        var own = Find(item.ScannerId)?.Sinks ?? [];
        foreach (var sink in _sinks.Concat(own))
        {
            using var timeout = new CancellationTokenSource(_options.SinkWriteTimeout);
            try { await Task.Run(() => sink.OnHitEnded(item.Hit), timeout.Token).WaitAsync(timeout.Token); }
            catch (Exception ex)
            {
                var msg = $"{sink.GetType().Name}: {ex.Message}";
                _lastBackgroundError = msg;
                Find(item.ScannerId)?.RecordError($"Hit sink {msg}");
            }
        }
    }
}
```


## CommandRouter: From "Hold Department" to HLD,DEPT

**What it does.** Hosts send a `StationCommand` — `{"action":"hold","level":"department"}` — and `CommandRouter` turns it into the right `ScannerClient` call using the scanner's **current** GSI state, because the index to hold or avoid is whatever is on the screen right now. Actions are hold, avoid, unavoid, scan, next, previous, key and jump.

**Why it was built this way.** Hosts never speak the wire protocol (Chapter 1). The router is the one place that knows which target keyword and which indexes each HLD/AVD/NXT/PRV call takes, following the specification's "tkd and 1st,2nd opt" sheet. It returns a `CommandResult` with an outcome (`Ok`, `Invalid`, `NotConnected`, `Failed`, `UnknownScanner`) and a plain message, so the web page can show "No department on the scanner's screen." instead of a stack trace.

**How it works.** `Locate` finds the target in the GSI reply. A department hold takes the parent system's index as its second option. A search frequency cannot be avoided by index, so it is avoided with `AFREQ` and the frequency in 100 Hz units, exactly as the specification's own example (`AVD,AFREQ,4060000` for 406.0 MHz) shows:

```
case StationLevels.Department:
    if (info.Department is not { Index.Length: > 0 } dpt) { problem = "No department on the scanner's screen."; return null; }
    // HLD/NXT/PRV DEPT take the parent system index as the 2nd option.
    return new Spot(Target.Department, dpt.Index, info.System?.Index ?? "", dpt.Name);
…
        case "SrchFrequency" when forAvoid:
            // Search / Close Call frequencies are avoided with AFREQ (spec Note 1).
            if (!TryAvoidFrequencyUnits(info.Frequency, out var units)) { problem = $"Can't read the frequency '{info.Frequency}'."; return null; }
            return new Spot(Target.AvoidedFrequency, units, "", info.Frequency);
```

The tests assert the exact wire strings the router produces against a fake scanner, for example:

```
"HLD,CFREQ,290,\r", "HLD,DEPT,286,283\r", "HLD,SYS,283,\r",
"AVD,CFREQ,290,,2\r", "AVD,DEPT,286,,1\r", "AVD,CFREQ,290,,3\r",
```

> **Unverified on hardware** — Hold and next on talkgroups in ID Search mode (GSI does not say which mode, so TGID is sent with the index); the `CCHIT` target keyword; whether a serial `ErrorReceived` should force a reconnect (it currently does). Volume and squelch are read-only because the v1.02 specification has no command to set them.


## LiveSession: The Desktop and CLI Composition

**What it does.** `LiveSession` (in `SdsStudio.Services/Live/LiveSession.cs`) is what the desktop app and `sds monitor` talk to. It builds the activity store, the alert engine and its sinks from the user's settings and secrets, connects one scanner through a `StationHost`, and optionally starts SDS200 audio, recording, transcription and the rig link.

**Why it was built this way.** Its class comment states the contract: "Hosts (desktop view-models, CLI) talk to this class — never to the wire protocol directly. Nothing here throws to callers after construction; problems surface via `Problem`." Reusing `StationHost` means the desktop gets the server's reconnect behavior for free.

**How it works.** The order of sinks encodes the backup-of-record rule. The activity store goes to the host's pump first, then MQTT. The alert engine is attached to the scanner's own `HitLogger` instead, because rules can fire on hit **start**, which the pump never sees:

```
// Order matters: the activity store (the record) first, then MQTT. The alert engine is attached
// to the HitLogger itself (below) because rules can fire on hit START as well as end.
var sinks = new List<IHitSink> { Activity };
if (Mqtt is not null) sinks.Add(Mqtt);

_host = new StationHost([config], _hostOptions, sinks);
_host.StateChanged += s => StateChanged?.Invoke(s);
_host.HitLogged += h => HitLogged?.Invoke(h);
var scanner = _host.Scanners[0];
scanner.ClientConnected += c => ClientConnected?.Invoke(c);
scanner.InfoPolled += OnInfoPolled;
scanner.HitLogger.Sinks.Add(Alerts); // HitLogger isolates sink exceptions (SinkFaulted)
scanner.HitLogger.SinkFaulted += (sink, ex) => Report($"{sink?.GetType().Name ?? "Hit log"}: {ex.Message}");
Mqtt?.Start();
_host.Start();
```

When audio recording is on, `StartAudioAsync` connects the pieces from Chapter 9: a `HitRecorder` listening to this scanner's `HitLogger` and the audio player, a `TranscriptionQueue` if a Whisper model is configured, and handlers that attach each saved recording and transcript to its stored hit. Every background failure goes to `Report`, which sets `Problem` and raises `ProblemReported`.


## The Station Server

**What it does.** `SdsStudio.Server` (the `sdsstudio-server` program) runs a `StationHost` for every scanner in a JSON config file, stores every hit in the SQLite activity database, and serves a phone/tablet web remote. It is designed for a Raspberry Pi under systemd: no prompts, logs to the console (and so to journald), and a clean stop on SIGTERM.

**Why it was built this way.** `CLAUDE.md` records the decision to use ASP.NET Core rather than a hand-rolled `TcpListener` server, for correct HTTP, WebSocket and TLS handling and proper shutdown. The cost is that the Pi needs the ASP.NET Core runtime or a self-contained build; it is a shared-framework reference, not a NuGet package.


### Options and the token

Settings come from the command line, then the `SDSSTUDIO_TOKEN` environment variable, then the config file, then defaults (port 8536, bind 0.0.0.0). The config file reader **rejects unknown properties**, so a typo such as `udpport` is reported instead of silently ignored. An empty token is always refused — at parse time and again when the server is built:

```
var token = (Opt("--token") ?? env(TokenEnvironmentVariable) ?? file.Token ?? "").Trim();
if (token.Length == 0)
    throw new ArgumentException(
        $"No access token. Refusing to start an open web remote.\n" +
        $"Make one with 'sdsstudio-server --generate-token', then pass it with --token, " +
        $"the {TokenEnvironmentVariable} environment variable, or \"token\" in the config file.");
```

`--generate-token` prints 32 random bytes as URL-safe base64; tokens shorter than 16 characters produce a warning. The environment variable lets systemd supply the token through `EnvironmentFile=` so it never appears in a process list.


### Routes and authentication

The API is small: `GET /api/scanners`, `GET /api/scanners/{id}`, `POST /api/scanners/{id}/command`, `GET /api/hits`, the `/ws` WebSocket, the `/ws/audio?scanner={id}` WebSocket, and the `/ws/scanner?scanner={id}` WebSocket. One middleware adds security headers to every response and requires the token on every `/api` and `/ws` request, as `Authorization: Bearer …` or `?token=`. The page at `/` holds no data and is served to anyone, so it can ask for the token:

```
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["Referrer-Policy"] = "no-referrer";          // the page URL may carry ?token=
    h["X-Frame-Options"] = "DENY";
    h["Cache-Control"] = "no-store";
    var path = ctx.Request.Path;
    if ((path.StartsWithSegments("/api") || path.StartsWithSegments("/ws")) && !IsAuthorized(ctx.Request))
    {
        _log.LogWarning("Rejected {Method} {Path} from {Remote}: missing or wrong token.",
            ctx.Request.Method, path.Value, ctx.Connection.RemoteIpAddress);
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        ctx.Response.Headers.WWWAuthenticate = "Bearer";
        await ctx.Response.WriteAsJsonAsync(new { error = "unauthorized", message = "Missing or wrong access token." }, JsonOptions);
        return;
    }
    await next(ctx);
});
```

The token is compared as SHA-256 hashes with `CryptographicOperations.FixedTimeEquals`, so the comparison time does not reveal how many characters were right:

```
private bool IsAuthorized(HttpRequest request)
{
    string? presented = null;
    var auth = request.Headers.Authorization.ToString();
    const string bearer = "Bearer ";
    if (auth.StartsWith(bearer, StringComparison.OrdinalIgnoreCase)) presented = auth[bearer.Length..].Trim();
    else if (request.Query.TryGetValue("token", out var q)) presented = q.ToString();
    if (string.IsNullOrEmpty(presented)) return false;
    return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(presented)), _tokenHash);
}
```

Command outcomes map to HTTP status codes (400 invalid, 404 unknown scanner, 409 not connected, 502 the scanner refused or did not answer), and every command is logged with its source address.


### WebSocket pushes

A connected page first receives a `hello` message with every scanner's snapshot and the recent hits. After that, at most every 250 ms (about 4 Hz), it receives a `state` message for each scanner whose snapshot `Version` changed, and a `hit` message for each finished hit. Each client has its own bounded hit queue that drops the oldest, so a slow phone cannot hold up the station. Incoming messages are ignored — commands use POST — and a close frame or shutdown ends the session with a proper close.


### Shared audio

**What it does.** `StationAudio` (in `SdsStudio.Services/Station/StationAudio.cs`) shares one SDS200 network audio stream with many listeners. Each `StationScanner` with a known network address has one. `/ws/audio` hands each client a `StationAudioListener` and forwards what it reads.

**Why it was built this way.** The SDS200 is reported to serve one audio listener at a time (a community report, not yet checked on hardware). The station therefore holds the single connection. It opens it for the first listener and closes it `AudioLinger` (10 seconds) after the last one leaves, so an idle station never blocks another program, and a page reload does not cause the rapid reconnects that reportedly lock up the scanner.

**How it works.** It reuses `ScannerAudioPlayer` with `EnableOutput = false`, so reconnect and backoff behave exactly as on the desktop. Start and stop decisions run one at a time behind a semaphore, and each asks "is anyone listening now?" inside it, so a listener who arrives during a stop is still served. Each listener has its own queue of 50 chunks that drops the oldest: a slow phone loses its own sound and nobody else's. Sound travels as G.711 mu-law, about 8 kB per second per listener.

| Message on `/ws/audio` | When | Content |
| --- | --- | --- |
| Text `status` | First, and on every change | `state` (stopped, connecting, playing, reconnecting) and `error` |
| Text `audio` | Before the first sound, and if the rate changes | `codec` (`mulaw`), `sampleRate`, `channels` |
| Binary | Continuously | Sound in the announced format, one byte per sample |

An unknown scanner, or one without audio, is refused with 404, and a listener over the limit of 20 with 503. The page decodes mu-law itself and queues the pieces on the browser's audio clock, a quarter of a second ahead. It does not use AudioWorklet, because browsers offer that only on HTTPS pages and the station normally serves plain HTTP.


### The desktop app through a station

**What it does.** `/ws/scanner` lets SDS Studio on another computer use a scanner that the station looks after. On the desktop, `StationScannerTransport` (in `StationLink.cs`) is one more `IScannerTransport`, so `ScannerClient`, `LiveSession`, the waterfall and site analysis run unchanged. On the station, a `StationRelay` checks each command and passes it to the station's own `ScannerClient`.

**Why it was built this way.** The alternative was to teach the desktop to use the web API. That API carries a summary for a phone page: no waterfall, no site analysis, no unit IDs. Carrying the scanner's own words keeps one code path for all three kinds of connection.

| Message on `/ws/scanner` | Direction | Content |
| --- | --- | --- |
| Text, one command | Desktop to station | The command as `ScannerClient` writes it, for example `MDL` and a carriage return |
| Text `data` | Station to desktop | `text`: one complete reply or push, exactly as the scanner sent it |
| Text `error` | Station to desktop | `message`: why the scanner cannot be reached. The desktop treats it as a lost connection and retries |

- **Only known commands pass.** `StationRelay.AllowedCommands` lists the codes SDS Studio itself uses. Anything else, anything with a control character in it, and `AST` raw data output (binary, which would garble every reply) is answered with `ERR` and never reaches the scanner. A new `ScannerClient` command must be added to the list, or it will not work through a station.
- **Status requests cost nothing extra.** `GSI` is answered from the station's own last poll while that is at most two poll intervals old, so eight computers load the scanner no more than one.
- **Waterfall lines go only to those watching.** The scanner has one on/off switch, so a computer that stops watching does not switch it off for the others. When the last one stops or vanishes, the station sends the stop itself.
- **A command the scanner ignores gets no answer**, and the desktop's own time limit applies. `LiveSession` allows at least 5 seconds through a station, longer than the station's own wait.

**Sound.** `IScannerAudioStream` is the seam: `RtspAudioStream` talks to the scanner and `StationAudioStream` reads `/ws/audio`. `ScannerAudioPlayer` takes a `StreamFactory` and does not know which it has, so volume, recording and reconnecting are the same.

**The certificate.** A station started with `--https` makes a new certificate every time, so the desktop cannot remember it. `StationLink` accepts a certificate that carries the station's name. That encrypts the link, but anyone could make such a certificate, so it does not prove who answered. The token travels in the `Authorization` header, never in an address.


### The inline web page

`WebRemotePage.Html` is one HTML document with inline CSS and JavaScript: no frameworks, no CDN, no external requests, so it works on an isolated network in the field. It takes the token from `?token=` once, stores it in the browser, and removes it from the address bar; it checks the token over HTTP first (a browser cannot see why a WebSocket was refused); and it inserts every scanner-supplied string with `textContent`, never as HTML. The page is served with a strict Content Security Policy, `X-Frame-Options: DENY` and `Referrer-Policy: no-referrer` (the URL may carry the token).


### HTTPS with a self-signed certificate

With `--https`, the server makes an RSA-2048 certificate in memory at start-up, valid for five years, with the machine's host name, `localhost`, the loopback address and every LAN IPv4 address as subject alternative names. Nothing is written to disk. The browser warns once; the link is still encrypted:

```
var san = new SubjectAlternativeNameBuilder();
san.AddDnsName("localhost");
try { san.AddDnsName(Dns.GetHostName()); } catch (SocketException) { /* no hostname: localhost + IPs still work */ }
san.AddIpAddress(IPAddress.Loopback);
foreach (var ip in LanAddresses()) san.AddIpAddress(ip);
req.CertificateExtensions.Add(san.Build());

var now = DateTimeOffset.UtcNow;
using var cert = req.CreateSelfSigned(now.AddDays(-1), now.AddYears(ValidYears));
// Round-trip through PFX so the private key is usable by SslStream on every platform.
return X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
```

> **Keep it on the LAN** — `CLAUDE.md` forbids exposing the web remote (or the SDS200's UDP port) beyond a trusted LAN or VPN, and forbids running it with an empty token. The server prints a reminder at start-up whenever it is bound to anything other than localhost.


## Settings and Secrets

**What it does.** `SettingsStore` (in `SdsStudio.Services/Settings/AppSettings.cs`) loads and saves `settings.json` (everything the app remembers) and `secrets.json` (MQTT, ntfy and RadioReference passwords and keys) in the OS application-data folder. Neither file is ever in the repository.

**Why it was built this way.** A known bug pattern (recorded in the KE4CON Engineering Standard's `STACK-DOTNET.md`): a settings window builds a fresh settings object and saves it, resetting settings owned by other windows. `SettingsStore.Update` makes the safe pattern the only easy one: load the current file, apply a change function, save:

```
public AppSettings Update(Func<AppSettings, AppSettings> change)
{
    AppSettings saved;
    lock (_lock)
    {
        saved = change(Read<AppSettings>(SettingsPath) ?? new AppSettings());
        Write(SettingsPath, saved, ownerOnly: false);
    }
    Changed?.Invoke(saved);
    return saved;
}
```

**How it works.** Writes go to a temporary file that is then moved over the real one, so a crash never leaves a half-written file. On Linux and macOS the secrets file is **created** owner-read/write-only (`UnixCreateMode`) rather than tightened after writing, which would leave a moment when other users could read it; a stale temporary file from a crash is deleted first, because the create mode applies only to a new file. An unreadable file is copied to `.bad` for inspection and the defaults are used, with `LastError` explaining why — settings problems never crash the app:

```
private void Write<T>(string path, T value, bool ownerOnly)
{
    Directory.CreateDirectory(Folder);
    var tmp = path + ".tmp";
    var json = JsonSerializer.Serialize(value, Json);
    if (ownerOnly && !OperatingSystem.IsWindows())
    {
        // Create the file owner-only from the start: writing it with default permissions and
        // tightening afterwards leaves a window where other users can read the secrets.
        // UnixCreateMode applies only when the file is CREATED, so a stale temp file (left by a
        // crash, possibly with wider permissions) is removed first and CreateNew is used.
        File.Delete(tmp);
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            UnixCreateMode = OwnerReadWrite,
        };
        using (var stream = new FileStream(tmp, options))
        using (var writer = new StreamWriter(stream))
            writer.Write(json);
        File.SetUnixFileMode(tmp, OwnerReadWrite); // no-op normally; the umask can only narrow it
    }
    else
    {
        File.WriteAllText(tmp, json);
    }
    TempFileWritten?.Invoke(tmp);
    File.Move(tmp, path, overwrite: true);
}
```

Secrets are a separate record whose `ToString` prints `AppSecrets(hidden)`, and the option records that carry them at run time mark those properties `[JsonIgnore]`.


## Why It Matters / Design Takeaways

- One `StationHost` serves the Pi server, the desktop app and the CLI, so reconnect and logging behavior is identical everywhere.
- Polling, hit storage and command handling are isolated from each other: a slow sink, a failed command or a crashing handler is recorded, not propagated.
- Commands are routed from the scanner's current state through one table of target rules, and tests pin the exact wire strings.
- The server refuses to run without a token, compares it in constant time, and serves a page that never trusts scanner text as HTML.
- Settings are always load-modify-save; secrets live in their own owner-only file.

> **Maintainer's rule** — Hosts send `StationCommand`s, never wire strings (the server hands `/ws/scanner` text to `StationRelay` without looking inside); every new route goes behind the token middleware; and every settings change goes through `SettingsStore.Update`, never a freshly constructed `AppSettings`.


# 12. Rig Link and Updates

*Tuning a ham rig through Hamlib's rigctld, and telling the user about new releases.*


## What This Is / What It Is For

Two small services round out the live side. The **rig link** tunes a ham transceiver to whatever the scanner just heard, through Hamlib's `rigctld` network daemon — handy for answering a call or listening on a better antenna. The **update check** asks GitHub whether a newer SDS Studio release exists and tells the user, without ever downloading or installing anything. Both are small, but both follow the same house rule: a network service never throws into its caller's loop.

> **The one-sentence version** — `RigctldClient` speaks rigctld's one-line text protocol and always returns a result instead of throwing, `RigLinkService` maps scanner frequency and modulation to Hamlib commands and can follow the scanner at a rate limit, and `UpdateChecker` compares this build's semantic version with GitHub's latest release and only ever points the user at the project's own release page.

> **Jargon, in plain words** — **Hamlib** — the open-source library most ham software uses to control radios. **rigctld** — Hamlib's small server program that accepts radio commands over a TCP connection, so several programs can share one radio. **Passband** — the width of the receive filter. **Semantic versioning** — a version-numbering scheme, MAJOR.MINOR.PATCH, with optional pre-release tags such as `-beta.2`.


## RigctldClient: rigctld's Text Protocol

**What it does.** `RigctldClient` (in `SdsStudio.Services/RigLink/RigctldClient.cs`) connects to `rigctld` (default port 4532) and offers `TrySetFrequencyAsync`, `TrySetModeAsync`, `TryGetFrequencyAsync` and `TryGetModeAsync`.

**Why it was built this way.** `CLAUDE.md` says the rig link is "protocol-level only; no code shared with IcomRigControl — the apps stay separate, as IcomRigControl's Phase 6 decision requires." Talking to rigctld rather than to a specific radio means SDS Studio works with any of the hundreds of rigs Hamlib supports, and can share the rig with logging or digital-mode software at the same time. The syntax comes from the rigctld manual page, cited in the class comment:

```
/// <summary>
/// Client for Hamlib's rigctld network daemon ("default protocol", one command per line).
/// Syntax per the rigctld(1)/rigctl(1) manual pages (hamlib.sourceforge.net/html/rigctld.1.html):
/// <list type="bullet">
/// <item><c>F &lt;Hz&gt;</c> set frequency; <c>f</c> get frequency (integer Hz on one line).</item>
/// <item><c>M &lt;Mode&gt; &lt;Passband&gt;</c> set mode; passband in Hz, "0" = backend default, "-1" = no change.
/// <c>m</c> get mode: mode token and passband, each on its own line.</item>
/// <item>Set commands answer one line "RPRT x": 0 = success, negative = Hamlib error code.
/// Get commands answer their values, or "RPRT x" on error.</item>
/// <item>Each command is terminated with a newline. Default port 4532.</item>
/// </list>
/// The connection is opened on first use and re-opened after any failure. Commands are serialized.
/// The public Try* methods never throw: errors (including cancellation and timeouts) come back as a
/// failed result and are also recorded in <see cref="LastError"/>.
/// </summary>
```

**How it works.** Every public method starts with `Try` and returns a `RigResult` (success, an error message, and Hamlib's `RPRT` code when there was one). Set commands send one line and read one `RPRT x` reply:

```
public async Task<RigResult> TrySetFrequencyAsync(long hz, CancellationToken ct = default)
{
    if (hz <= 0) return Record(RigResult.Fail($"Invalid frequency {hz} Hz."));
    var r = await ExchangeAsync($"{SetFrequencyCommand} {hz.ToString(CultureInfo.InvariantCulture)}", 1, ct);
    return r.Success ? ReportResult(r.Value![0]) : RigResult.Fail(r.Error!);
}
…
public static bool TryParseReport(string line, out int code)
{
    code = 0;
    var t = line.Trim();
    return t.StartsWith(ReportPrefix + " ", StringComparison.Ordinal)
        && int.TryParse(t[(ReportPrefix.Length + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out code);
}
```


### Reconnect and retry once

The connection is opened on first use. If an **existing** connection turns out to be broken — rigctld was restarted, for instance — `ExchangeAsync` disconnects and retries once on a fresh connection. That is safe only because every command used is idempotent: setting the same frequency twice does no harm. A timeout disconnects too, because a late reply could otherwise be read as the answer to the next command:

```
catch (OperationCanceledException) when (ct.IsCancellationRequested)
{
    Disconnect();   // a reply may still be in flight; start clean next time
    return new(false, null, "Canceled.");
}
catch (Exception ex) when (wasConnected && attempt == 0 && ex is IOException or SocketException or ObjectDisposedException)
{
    Disconnect();   // stale connection (rigctld restarted?) — reconnect and retry once
}
catch (OperationCanceledException)
{
    Disconnect();
    var f = Record(RigResult.Fail($"No reply from {Description} within {CommandTimeout.TotalSeconds:0.#} s."));
    return new(false, null, f.Error);
}
```

Commands are serialized with a semaphore, and the `StatusChanged` event is raised through a wrapper that swallows a subscriber's exception (recording it in `LastError`), so even a buggy status handler cannot make a `Try` method throw.


## HamlibModes: Scanner Modulation to Hamlib Mode

**What it does.** `HamlibModes` maps the scanner's modulation keywords from GSI (`Auto`, `AM`, `NFM`, `FM`, `WFM`, `FMB`) to Hamlib mode tokens, and parses the scanner's frequency text (`" 154.4150MHz"`) into hertz.

**Why it was built this way.** Hamlib's documented tokens include AM, FM and WFM but no narrow-FM token. Rather than invent one, NFM and FM both map to `FM` with a passband of `0`, which Hamlib defines as "the backend's default". `Auto` and digital or unknown modes return `null`, so the rig keeps its current mode:

```
public static HamlibMode? FromScannerModulation(string? modulation) => modulation?.Trim().ToUpperInvariant() switch
{
    "AM" => new HamlibMode(Am, BackendDefaultPassband),
    "NFM" => new HamlibMode(Fm, BackendDefaultPassband),
    "FM" => new HamlibMode(Fm, BackendDefaultPassband),
    "WFM" => new HamlibMode(Wfm, BackendDefaultPassband),
    "FMB" => new HamlibMode(Wfm, BackendDefaultPassband),   // FM broadcast
    _ => null,
};
```

> **Unverified on hardware** — Hamlib has no narrow-FM mode, so NFM tunes as FM with the rig's default passband.


## RigLinkService: Tune Once, or Follow the Scanner

**What it does.** `RigLinkService.TuneAsync` sets the rig to a frequency and, if the modulation maps, to a mode. `TuneToHitAsync` and `TuneToScannerInfoAsync` take a logged hit or a status snapshot. With `FollowScanner` on, `ObserveAsync` is fed every status snapshot and retunes the rig to each new frequency.

**Why it was built this way.** Following has to be gentle. A scanner steps through channels many times a second; retuning a real radio that fast would be pointless and could wear relays. So by default the service follows only while audio is open (a real transmission), only on a **new** frequency, at most once a second, and skips a snapshot while a previous tune is still running. A failed tune clears the remembered frequency so the next snapshot tries again:

```
public async Task<RigResult?> ObserveAsync(ScannerInfo info, CancellationToken ct = default)
{
    if (!FollowScanner) return null;
    if (FollowOnlyWhenReceiving && !info.IsReceiving) return null;
    if (HamlibModes.ParseScannerFrequencyHz(info.Frequency) is not { } hz) return null;

    lock (_gate)
    {
        var now = _clock();
        if (hz == _lastFollowedHz) return null;
        if (now - _lastFollowAt < MinFollowInterval) return null;
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return null;
        _lastFollowAt = now;
        _lastFollowedHz = hz;
    }
    try
    {
        var r = await TuneAsync(hz, ModulationOf(info), ct);
        if (!r.Success) lock (_gate) _lastFollowedHz = null;   // retry on the next snapshot
        return r;
    }
    finally { Interlocked.Exchange(ref _busy, 0); }
}
```

**How it works.** In the desktop composition, `LiveSession` calls `ObserveAsync` from its `InfoPolled` handler without awaiting it, and reports any fault through its `Problem` property — the polling thread never waits on the rig:

```
if (RigLink is { FollowScanner: true } rig)
    _ = rig.ObserveAsync(info).ContinueWith(t => { if (t.Exception is { } e) Report($"Rig link: {e.GetBaseException().Message}"); },
        TaskScheduler.Default);
```


## UpdateChecker: Tell, Never Install

**What it does.** `UpdateChecker.CheckAsync` calls GitHub's "get the latest release" API for `KE4CON/SdsStudio` and returns an `UpdateInfo` (version, release page link, release notes) if that release is newer than this build, or `null` if not.

**Why it was built this way.** The policy is that the app only **tells** the user — it never downloads or installs anything; the user runs the installer. The check is opt-out (`UpdateCheckOptions.Enabled`), uses a five-second timeout so a slow network never delays start-up, and never throws: any failure returns `null` and is recorded in `LastError` for the status bar. GitHub's API rejects requests without a User-Agent, so one is sent. Drafts and pre-releases are ignored.

**How it works.** The link shown to the user is accepted only if it is an HTTPS URL on `github.com` under this project's own path; anything else is replaced with the project's releases page. That means a compromised or spoofed API response cannot send the user to some other download site:

```
// Only ever send the user to this project's own GitHub pages.
var url = Uri.TryCreate(Str(root, "html_url"), UriKind.Absolute, out var u)
          && u.Scheme == Uri.UriSchemeHttps
          && u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
          && u.AbsolutePath.StartsWith($"/{RepositoryOwner}/{RepositoryName}/", StringComparison.OrdinalIgnoreCase)
    ? u
    : ReleasesPage;
```

This build's own version comes from the entry assembly's informational version, which the release workflow sets from the git tag (`-p:Version=1.2.3`). The SDK appends `+<commit>` to that string, which is stripped; a local build reports `0.0.0-dev`:

```
public static string GetCurrentVersion(Assembly? assembly = null)
{
    var info = (assembly ?? Assembly.GetEntryAssembly())
        ?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    if (string.IsNullOrWhiteSpace(info)) return "0.0.0-dev";
    var plus = info.IndexOf('+'); // the SDK appends "+<commit>" — not part of the version
    return plus >= 0 ? info[..plus] : info;
}
```

> **CLI uses a different version source** — `sds check-update` builds the current version from `typeof(Cli).Assembly.GetName().Version?.ToString(3)` rather than `UpdateChecker.GetCurrentVersion`. The assembly version drops any pre-release tag, so a `1.2.0-beta.1` build of the CLI would compare as `1.2.0` and never be offered `1.2.0`. Using `GetCurrentVersion` in the CLI would make it match the desktop app.


## SemanticVersion: Ordering Releases Correctly

**What it does.** `SemanticVersion` parses `MAJOR.MINOR.PATCH`, an optional pre-release (`-beta.2`, `-rc.1`) and optional build metadata (`+abc123`, ignored for ordering). A leading `v`, as in the git tag `v1.2.3`, is accepted, and `1.2` is read as `1.2.0` for robustness.

**Why it was built this way.** Comparing version strings as text gets `1.10.0` versus `1.9.0` wrong, and treats `1.0.0-rc.1` as newer than `1.0.0`. The class follows semver.org §11: a pre-release sorts before its release, numeric identifiers compare as numbers (`beta.2 < beta.10`), and a numeric identifier sorts before a textual one:

```
public int CompareTo(SemanticVersion? other)
{
    if (other is null) return 1;
    var c = Major.CompareTo(other.Major);
    if (c != 0) return c;
    c = Minor.CompareTo(other.Minor);
    if (c != 0) return c;
    c = Patch.CompareTo(other.Patch);
    if (c != 0) return c;

    // A release outranks any pre-release of the same MAJOR.MINOR.PATCH.
    if (!IsPreRelease && other.IsPreRelease) return 1;
    if (IsPreRelease && !other.IsPreRelease) return -1;

    for (var i = 0; i < Math.Min(PreRelease.Count, other.PreRelease.Count); i++)
    {
        c = CompareIdentifier(PreRelease[i], other.PreRelease[i]);
        if (c != 0) return c;
    }
    return PreRelease.Count.CompareTo(other.PreRelease.Count);
}
```

Because records compare collection members by reference, `Equals` and `GetHashCode` are overridden to compare the pre-release identifiers by value. (One small departure from the standard: identifiers are compared case-insensitively, where semver specifies plain ASCII ordering; it only matters for tags that differ in case alone.)


## Why It Matters / Design Takeaways

- `Try` methods that return results, not exceptions, make network helpers safe to call from any loop.
- Idempotent commands make "reconnect and retry once" a safe recovery strategy.
- Following the scanner is rate-limited and gated on real transmissions, so the rig is never hammered.
- The update check can only ever send users to the project's own release page, and never installs anything.
- Version ordering follows semver, so pre-releases and two-digit components sort correctly.

> **Maintainer's rule** — Rig-link and update code must never throw to its caller and must never block the polling thread; and the update checker must never download, install, or link anywhere but this project's own GitHub pages.


# 13. The Desktop Shell and AppServices

*Start-up and shutdown, the AppServices composition root, every tab's view-model, how tabs stay in sync, the import windows, and the house UI rules.*


## What This Is / What It Is For

`SdsStudio.Desktop` is the Avalonia program most people run. It is a thin layer: every interesting rule lives in Core, Protocol and Services (Chapters 2–12), and the desktop project only binds those to screens. This chapter shows how that layer is put together — how the program starts and stops, the one object every tab shares, how each tab's view-model reaches the services, how an edit on one tab reaches the others, how the import windows are opened, and the user-interface rules every view follows. Chapter 14 then covers the biggest single view-model, the Program tab's editing tools.

> **The one-sentence version** — `App` builds one `AppServices` (settings, the live session, the tile store, and the shared "current card / current list"), hands it to every tab's view-model through `MainViewModel`, and tabs then talk only through it — chiefly the `ListEdited` event — while `ShutdownCoordinator` makes the app wait for cleanup before it exits.

> **Jargon, in plain words** — **Avalonia** — a cross-platform user-interface framework for .NET (Windows, macOS, Linux). **View / view-model (MVVM)** — the view is the XAML layout; the view-model is a plain class holding the data and commands the view binds to, so it can be tested without a screen. **Composition root** — the one place where an application creates its long-lived services and wires them together. **Binding** — a declared link between a control property and a view-model property. **Converter** — a small class that turns a bound value into what the control shows (for example `true` into the words **Avoid: ON**). **UI thread** — the single thread allowed to touch on-screen controls. **Modal window** — a window that blocks its owner until it closes.


## Start-Up

**What it does.** `Program.Main` starts Avalonia with the classic desktop lifetime. Two developer-only switches open a standalone harness instead — the map (`Preview/MapPreview.cs`) and the RepeaterBook import window with fixture data (`Preview/RepeaterBookPreview.cs`) — so those can be worked on, and screenshotted, without a card or a live service:

```
public static void Main(string[] args)
{
    // Developer-only standalone map harness (see Preview/MapPreview.cs).
    if (args.Contains(Preview.MapPreview.Switch)) { Preview.MapPreview.Run(args); return; }
    // Developer-only RepeaterBook window harness with fixture data (see Preview/RepeaterBookPreview.cs).
    if (args.Contains(Preview.RepeaterBookPreview.Switch)) { Preview.RepeaterBookPreview.Run(args); return; }
    BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
}
```

**Why it was built this way.** Everything the app needs is created in one method, in a fixed order, so there is exactly one settings store, one live session and one tile cache, and a test can build the same graph by calling the same constructors.

**How it works.** When the framework is ready, `App.OnFrameworkInitializationCompleted` creates `AppServices`, starts loading the saved alert rules, builds `MainViewModel` and the window, starts the background update check, opens a card (the one named on the command line, else the last one used, from settings), and hooks shutdown:

```
var services = new AppServices();
_ = services.Live.LoadAlertRulesAsync();
var vm = new MainViewModel(services);
var window = new MainWindow { DataContext = vm };
desktop.MainWindow = window;
_ = vm.CheckForUpdatesOnStartupAsync(); // background; shows the banner only if a newer release exists

// sdsstudio [card-path] [--live <SDS200 address>]
var args = desktop.Args ?? System.Array.Empty<string>();
var live = System.Array.IndexOf(args, "--live");
var tab = System.Array.IndexOf(args, "--tab"); // DEV-ONLY, see below
var card = args.Where((a, i) => !a.StartsWith("--") && (live < 0 || i != live + 1) && (tab < 0 || i != tab + 1)).FirstOrDefault();
card ??= services.Settings.Load().LastCardPath is { Length: > 0 } last && Directory.Exists(last) ? last : null;
if (card is not null) vm.Program.LoadCard(card);
// Cancel the first shutdown request, ask about unsaved favorites-list changes (Cancel keeps
// the app running), finish disposing (bounded), then shut down for real.
var shutdown = new ShutdownCoordinator(services.DisposeAsync, () => desktop.Shutdown(),
    confirmAsync: window.ConfirmExitAsync);
desktop.ShutdownRequested += shutdown.OnShutdownRequested;
```

The lines after this excerpt handle `--live <address>` (switch to the Live tab and connect to an SDS200 at once) and a developer-only `--tab <header>` used when taking screenshots.


## ShutdownCoordinator: Waiting for Cleanup

**What it does.** `ShutdownCoordinator` (in `SdsStudio.Desktop/ShutdownCoordinator.cs`) first runs an optional confirm step — the unsaved-changes prompt — and then makes closing the window wait for `AppServices.DisposeAsync` — closing the scanner connection, flushing queued hits to the activity store, publishing the MQTT "offline" message and stopping audio — for at most ten seconds (`DefaultTimeout`).

**Why it was built this way.** Avalonia raises `ShutdownRequested` synchronously. An `async` handler there is never awaited, so the process could exit half-way through disposal and lose the last hits — the gap an earlier edition of this chapter warned about. The standard fix is to refuse the first request, clean up, and then shut down for real:

```
public void OnShutdownRequested(object? sender, CancelEventArgs e)
{
    switch (_state)
    {
        case State.Done:
            return;                 // cleanup finished: let this (our own) shutdown through
        case State.Confirming:
        case State.Disposing:
            e.Cancel = true;        // a second click while asking or cleaning up: keep waiting
            return;
        default:
            e.Cancel = true;
            _state = State.Confirming;
            Completion = RunAsync();
            return;
    }
}
```

**How it works.** `RunAsync` first awaits `confirmAsync` when one was given. If it answers false (the user chose **Cancel**, or **Save** was blocked) — or throws, which is logged — the state goes back to `Idle`, nothing is disposed and the app keeps running; the next request asks again. Otherwise it sets `Disposing`, awaits the cleanup with `WaitAsync(timeout)`, logs a timeout or failure instead of throwing, sets the state to `Done` in a `finally` block, and calls the shutdown action — which raises `ShutdownRequested` again, and this time it is let through. A second click while cleanup is running is simply cancelled again, so it can never loop. `Completion` exposes the run so tests can await it.


### The Unsaved-Changes Prompt

**What it does.** Before a card is reopened or the app exits, favorites lists with unsaved edits are named and the user picks **Save**, **Don't save** or **Cancel**. **Why it was built this way.** Each list's in-memory session lives only until `LoadCard` or exit, so both used to drop unsaved work silently. The decision is view-model logic so it can be tested without a window: `ProgramViewModel.PendingChanges()` rechecks every session (other tabs edit lists in place) and returns a `PendingChangesSummary` whose `Message` is the prompt's text; `ResolvePendingChangesAsync(ask)` asks only when something is unsaved and maps the answer to a `PendingChangesOutcome` — **Save** runs `SaveAllAsync()`, the same `SaveCore` that **Save to card** uses, so validation errors (or an unwritable card) give `SaveBlocked`.

**How it works.** The view supplies `ask`: `UnsavedChangesWindow.ConfirmAsync` shows the dialog and, on `SaveBlocked`, a **Not saved** notice with the status line's reason. `ProgramView.OpenCard_Click` calls it after the folder is picked. `MainWindow.OnClosing` cancels the close, calls `ConfirmExitAsync` and closes again only on a yes; the same method is the coordinator's `confirmAsync`, and a `_exitConfirmed` flag makes sure the user is asked once whether the window's close or an app-level shutdown request (macOS Quit, logging out) comes first. Scanner Settings keeps its own unsaved state and is not covered.


## AppServices: The Composition Root

**What it does.** `AppServices` (in `SdsStudio.Desktop/AppServices.cs`) holds the `SettingsStore`, the shared `LiveSession` (Chapter 11), the map `TileStore` (Chapter 7), and four pieces of shared, observable state: the open `SdCard`, the selected `FavoritesListEntry`, the in-memory `FavoritesList` being edited, and an `IsDirty` flag.

**Why it was built this way.** Several tabs work on the same list at once: the Program tab edits it, the Map tab moves its sites, the Database tab copies systems into it, the Activity tab adds unit names, and importers add channels. If each tab held its own copy they would drift. One observable object that every view-model reads keeps them in step, and tabs never need references to each other:

```
public AppServices(SettingsStore? store = null, StationHostOptions? hostOptions = null)
{
    Settings = store ?? new SettingsStore();
    _hostOptions = hostOptions;
    var settings = Settings.Load();
    Live = new LiveSession(settings, Settings.LoadSecrets(), hostOptions: _hostOptions);
    Tiles = new TileStore(settings.Map, TileStore.DefaultCacheDirectory);
}

public SettingsStore Settings { get; }
public LiveSession Live { get; private set; }
public TileStore Tiles { get; }

/// <summary>The open SD card (or copy), if any.</summary>
[ObservableProperty] public partial SdCard? Card { get; set; }

/// <summary>The favorites-list entry selected in the Program tab.</summary>
[ObservableProperty] public partial FavoritesListEntry? CurrentEntry { get; set; }

/// <summary>The favorites list being edited (the Program tab's in-memory copy).</summary>
[ObservableProperty] public partial FavoritesList? CurrentList { get; set; }

/// <summary>True when <see cref="CurrentList"/> has unsaved edits (any tab may set it).</summary>
[ObservableProperty] public partial bool IsDirty { get; set; }

/// <summary>
/// Runs a change on <see cref="CurrentList"/> as one undoable step of the Program tab's edit history
/// (set by the Program tab; null in tests without it). Returns true when the list changed. Windows
/// that add to the list (Discovery) use this so the change can be undone with Ctrl+Z; without it they
/// fall back to <see cref="NotifyListEdited"/>.
/// </summary>
public Func<string, Action<FavoritesList>, bool>? ListEditor { get; set; }

/// <summary>Raised when a tab edits the current list in place (e.g. Map moves a site) so other tabs refresh.</summary>
public event Action<object?>? ListEdited;

public void NotifyListEdited(object? sender)
{
    IsDirty = true;
    ListEdited?.Invoke(sender);
}

/// <summary>
/// Raised after a tab writes a NEW favorites list straight to the card (the Trip planner's
/// "Create travel list…"), so the Program tab re-reads f_list.cfg and shows it. Saving the Program
/// tab's older in-memory copy of f_list.cfg would otherwise drop the new list from the index.
/// </summary>
public event Action<Core.Favorites.FavoritesListEntry>? ListCreatedOnCard;

public void NotifyListCreatedOnCard(Core.Favorites.FavoritesListEntry entry) => ListCreatedOnCard?.Invoke(entry);
```

`hostOptions` exists for tests: they pass a fake transport factory so a whole `LiveSession` runs against a simulated scanner. The app passes nothing and gets the station defaults.

**How it works.** When settings that shape the live session change (alerts, MQTT, the activity database path), `ReloadLiveSessionAsync` builds a fresh `LiveSession` from the saved settings and secrets, raises a property change for `Live` so view-models re-attach, disposes the old session and reloads the alert rules. The scanner is disconnected as a result, so callers offer to reconnect.


## Each Tab's View-Model and What It Reaches

**What it does.** `MainViewModel` creates one child view-model per tab, every one of them given the same `AppServices`, and wires the few cross-tab reactions that belong to no single tab:

```
public MainViewModel(AppServices app)
{
    App = app;
    Program = new ProgramViewModel(app);
    Database = new DatabaseViewModel(app);
    Map = new MapViewModel(app.Tiles, new TripViewModel(app));
    ScannerSettings = new ScannerSettingsViewModel(app);
    Live = new LiveViewModel(app);
    Activity = new ActivityViewModel(app);
    Alerts = new AlertsViewModel(app);
    Updates = new UpdateBannerViewModel(app);
    Preferences = new PreferencesViewModel(app, Updates);

    // The map shows whichever favorites list the Program tab has open, and its edits mark it dirty.
    app.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppServices.CurrentList)) Map.Load(app.CurrentList); };
    app.ListEdited += sender => { if (sender != Map) Map.Load(app.CurrentList); };
    Map.Changed += (_, _) => app.NotifyListEdited(Map);
}
```

**Why it was built this way.** Each view-model depends on `AppServices` and nothing else, so each can be constructed alone in a test with a temporary settings folder. The only exception is the map, which takes just the tile source; `MainViewModel` feeds it the current list and turns its `Changed` event into `NotifyListEdited(Map)`, so the map control stays free of the rest of the app.

**How it works.** The table lists what each view-model takes from `AppServices` (and through it, from Services and Core).

| Tab | View-model | What it reaches through AppServices |
| --- | --- | --- |
| Program | `ProgramViewModel` (+ `BulkEditViewModel`, `QuickKeysViewModel`) | Sets `Card`, `CurrentEntry`, `CurrentList` and `IsDirty`; saves the last card path in `Settings`; calls `NotifyListEdited(this)` after each edit and listens to `ListEdited`. Chapter 14. |
| Database | `DatabaseViewModel` | Reads the HomePatrol database from `Card`; copies systems into `CurrentList`, then `NotifyListEdited(this)`. |
| Map | `MapViewModel` | Only the tile source (`app.Tiles`); `MainViewModel` loads `CurrentList` into it and forwards its edits. |
| Scanner Settings | `ScannerSettingsViewModel` | Reloads `profile.cfg` and `discvery.cfg` whenever `Card` changes; saves through `SdCard` with its own backup. |
| Live | `LiveViewModel` (+ audio, rig link, waterfall and site-analysis panels) | Attaches to `Live` (connect, poll, hits, recordings, transcripts) and re-attaches when `Live` is replaced; stores the connection choice in `Settings`. |
| Activity | `ActivityViewModel` | Queries `Live.Activity` (the SQLite store); plays recordings on the audio device from `Settings`; exports unit names into `CurrentList`, then `NotifyListEdited(this)`. |
| Alerts | `AlertsViewModel` | Edits `Live.Alerts.Rules`; reads `Live.Mqtt` and sink errors; saves settings and secrets, then `ReloadLiveSessionAsync`. |
| Preferences | `PreferencesViewModel` (+ the update banner) | Loads, then modifies, `Settings` and secrets; may call `ReloadLiveSessionAsync`. |
| (above the tabs) | `UpdateBannerViewModel` | The update-check options in `Settings`. |


### Following a replaced service

Two view-models must notice when `AppServices` swaps an object out from under them. The Live tab listens for a new `Live` session and moves its event handlers across:

```
{
    if (e.PropertyName != nameof(AppServices.Live) || _app is null) return;
    // ReloadLiveSessionAsync replaced the session (and disconnects the old one).
    _post(() =>
    {
        Attach(_app.Live);
        IsConnected = false;
        ShowSnapshot(null);
        Status = "Settings changed — the live session was restarted. Press Connect to reconnect.";
        Audio.OnSessionReplaced();
        Rig.OnSessionReplaced();
    });
}
```

The Scanner Settings tab does the same for `Card`: its `OnAppPropertyChanged` reloads the settings files whenever the Program tab opens a different card, posting to the UI thread if the change arrived from elsewhere.


## ListEdited and NotifyListEdited: Keeping Tabs in Sync

**What it does.** `NotifyListEdited(sender)` is the hand-off: any code that changes `CurrentList` in place marks it dirty and raises `ListEdited`, passing itself as the sender so it can ignore its own edit. The Database tab, for example, ends a copy like this:

```
if (changed > 0)
{
    ClearPicks();
    _app.NotifyListEdited(this);
}
```

| Raises it (sender) | When | Listens and does |
| --- | --- | --- |
| `ProgramViewModel` | After every recorded edit, undo and redo | — |
| `MapViewModel` (via `MainViewModel`) | A site or department is moved or resized | `MainViewModel` reloads the map unless the Map sent it |
| `DatabaseViewModel` | Systems were added or merged | `ProgramViewModel` rebuilds its tree and clears Undo |
| `ActivityViewModel` | Unit names were exported | `ActivityViewModel` refreshes its list of export targets |
| Import view-models | An import finished | (the same listeners) |

**Why it was built this way.** The Program tab records every edit as a before/after snapshot of the whole list (Chapter 14). An edit made by another tab is not in that history, so undoing an older step would quietly throw the other tab's change away. The Program tab therefore clears its history when someone else edits the list: Windows that change the list through `AppServices.ListEditor` instead — **Discovery…** and **Check against database…** (Chapters 15 and 16) — become ordinary undoable steps, so they keep the history.

```
public ProgramViewModel(AppServices app)
{
    _app = app;
    BulkEdit = new BulkEditViewModel(ApplyBulkEdit);
    QuickKeys = new QuickKeysViewModel(this);
    // Another tab edited the list in place (Map moved a site, Database added systems, Import...).
    _app.ListEdited += sender => OnUiThread(() => OnListEditedElsewhere(sender));
    _app.ListCreatedOnCard += entry => OnUiThread(() => OnListCreatedElsewhere(entry));
    // Other windows (Discovery) add to the open list through this tab's undo history.
    _app.ListEditor = Edit;
}
…
private void OnListEditedElsewhere(object? sender)
{
    if (sender == this || _session is null) return;
    var hadHistory = _session.History.CanUndo || _session.History.CanRedo;
    // Undo steps hold whole-list snapshots taken before the other tab's change; undoing one
    // now would silently throw that change away too, so the history has to go.
    _session.History.Clear();
    RebuildKeepingSelection();
    RefreshDirty();
    RefreshNumberTagProblems();
    QuickKeys.Refresh();
    if (hadHistory)
        Status = $"{SourceName(sender)} changed this list, so Undo/Redo history was cleared (undoing older steps would also have undone that change).";
}
```

**How it works.** `ListEdited` may be raised from a background continuation (an import awaits a file or a web call), so the handler goes through `OnUiThread`, which runs at once on the UI thread — or directly in tests, which have no Avalonia application — and otherwise posts. `IsDirty` is then recomputed by comparing each list's text with what was last saved, so an import that changed nothing does not leave the list falsely unsaved.

> **Every in-place edit must announce itself** — New code that changes `AppServices.CurrentList` without calling `NotifyListEdited(this)` leaves the Program tab's tree stale and — worse — its Undo history intact, so the next Undo silently reverts that change. The other half of the rule: announce only a real change, because the announcement clears the Program tab's Undo history. The CHIRP and ICS 205 import view-models compare `list.ToString()` before and after the import and call `NotifyListEdited` only when the text differs; `ChirpCsvImporter` also removes the system or department it created when nothing was added, so an import that adds nothing leaves the list byte-for-byte unchanged.


## The Import Windows

**What it does.** The Program tab's **Import ▾** and **Export ▾** menus open four modal windows — CHIRP, ICS 205 import, RadioReference and ICS 205 export. `Views/ImportMenu.cs` finds `AppServices` through the main window's view-model and shows each window over it:

```
private static (Window Owner, AppServices App)? Context(Control from) =>
    TopLevel.GetTopLevel(from) is Window { DataContext: MainViewModel main } w ? (w, main.App) : null;

private static async Task ShowAsync(Control from, Func<AppServices, Window> make)
{
    if (Context(from) is not { } c) return;
    await make(c.App).ShowDialog(c.Owner);
}

public static Task OpenChirpAsync(Control from) =>
    ShowAsync(from, app => new ImportChirpWindow { DataContext = new ImportChirpViewModel(app) });
```

**Why it was built this way.** The windows work on `AppServices.CurrentList`, so the Program tab's view-model needs no knowledge of them and the importers stay testable on their own. Each window's view-model (`ImportChirpViewModel`, `ImportIcs205ViewModel`, `ImportRadioReferenceViewModel`, `Ics205ExportViewModel`) shows **Into favorites list: …** from `CurrentEntry`, calls a Core or Services importer (Chapter 4), shows the `ImportReport`, and announces the change with `NotifyListEdited(this)`.

**How it works.** The RadioReference window is the only one doing network work: its view-model takes an `HttpMessageHandler` and a `runOnUiThread` function so tests can replace both, and it applies the import to the list on the UI thread because the Program tab may be reading the same list. It saves the user name and options in `Settings` and, only if asked, the password and app key in the secrets file.


## The House UI Rules

These rules come from the KE4CON Engineering Standard (`standards/STACK-DOTNET.md`), where each is backed by a real Avalonia bug. Every view in this project follows them.


### ToggleButton with its own converter — never CheckBox

**What.** Avalonia 12's `CheckBox` has a confirmed rendering bug (AvaloniaUI/Avalonia#20726), so every on/off control is a `ToggleButton` whose words state its state. **Why.** A button that says **Avoid: ON** cannot be misread, and it renders correctly. **How.** Each toggle carries all three selectors — `:checked`, `:pointerover` and `:checked:pointerover` — because leaving one out makes the button lose its color under the mouse:

```
<ToggleButton IsChecked="{Binding Avoid}" Content="{Binding Avoid, Converter={x:Static conv:AvoidButtonTextConverter.Instance}}" VerticalAlignment="Center">
  <ToggleButton.Styles>
    <Style Selector="ToggleButton:checked /template/ ContentPresenter">
      <Setter Property="Background" Value="#2E6DA4" /><Setter Property="TextBlock.Foreground" Value="White" />
    </Style>
    <Style Selector="ToggleButton:pointerover /template/ ContentPresenter">
      <Setter Property="Background" Value="#D7E3F0" />
    </Style>
    <Style Selector="ToggleButton:checked:pointerover /template/ ContentPresenter">
      <Setter Property="Background" Value="#3D80BD" /><Setter Property="TextBlock.Foreground" Value="White" />
    </Style>
  </ToggleButton.Styles>
</ToggleButton>
```

…and each toggle gets its own dedicated converter, even when the words look like another one's, so changing one label can never change another:

```
public static class AvoidButtonTextConverter
{
    public static readonly AvoidButtonTextConverterInstance Instance = new();
}

public class AvoidButtonTextConverterInstance : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "Avoid: ON" : "Avoid: OFF";

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
```

When a toggle binds both `IsChecked` and a `Command` whose handler sets the same property, `IsChecked` is bound one-way, so the click and the command do not both flip it:

```
<ToggleButton Classes="live" IsChecked="{Binding IsListening, Mode=OneWay}" Command="{Binding ToggleListenCommand}"
              Content="{Binding IsListening, Converter={x:Static conv:ListenButtonTextConverter.Instance}}"
```

The Live view puts the three selectors on a `live` style class once instead of on each toggle; the rule is that all three exist, not where they are written.


### ItemsControl and ListBox, not DataGrid

Lists and tables are `ItemsControl` or `ListBox` with a `DataTemplate`, never `DataGrid`. Evenly spaced items use an `ItemsControl` with a `UniformGrid` panel rather than a `Canvas` and a position converter — the quick-key planner's 100 cells are exactly that:

```
<ItemsControl ItemsSource="{Binding Cells}">
  <ItemsControl.ItemsPanel>
    <ItemsPanelTemplate>
      <UniformGrid Columns="10" Rows="10" />
    </ItemsPanelTemplate>
  </ItemsControl.ItemsPanel>
```

A per-row lookup against a view-model collection should use an `IMultiValueConverter` with a `MultiBinding`; none of the current views needs one, because rows carry what they show (for example `ChannelViewModel.DepartmentName`).


### Other rules

- **Go through Services.** Live control uses `AppServices.Live`, never a `ScannerClient` or transport built in a view-model. Card saves go through `SdCard`; imports through the Core importers and `RadioReferenceImporter`.
- **Marshal to the UI thread.** Service events arrive on background threads; view-models take a `post` function (default `Dispatcher.UIThread.Post`) so tests can run them synchronously.
- **Validation errors block saving; warnings never do** (Chapter 3).
- **Settings windows load, then modify** through `SettingsStore.Update` — never build a fresh `AppSettings`, which would reset settings owned by other tabs.
- **Ask first.** `CLAUDE.md` says not to begin a UI redesign pass without the user's input.


## Why It Matters / Design Takeaways

- One composition root means one live session, one tile cache and one current list for the whole app.
- Tabs coordinate through shared observable state and a single "list edited" event, never through references to each other.
- Shutdown is deliberately two-step, so the last hits and the MQTT "offline" message are not lost when the window closes.
- The UI rules are written down because each one was learned from a real bug.
- Everything interesting lives below the desktop project, so views can change without touching tested logic.

> **Maintainer's rule** — A desktop view-model may bind, command and display — it must not open transports, parse files, or write to the card except through `AppServices` and the Services/Core classes behind it; and any code that edits `CurrentList` in place must call `NotifyListEdited(this)`.


# 14. The Editing Tools

*Phase 6: undo and redo, copy and paste, bulk edit, the quick-key planner, sorting and number tags — the SdsStudio.Core/Editing classes and how the Program tab uses them.*


## What This Is / What It Is For

Sentinel edits one channel at a time. Phase 6 adds the tools that make big edits safe: select many items and change one setting on all of them, cut, copy and paste between lists, undo anything, plan the scanner's 0–99 quick keys without clashes, sort a department and renumber a system. The logic is in `SdsStudio.Core/Editing` — pure functions over the favorites tree of Chapter 2, with no user interface — and the Program tab's view-models (Chapter 13) only call it.

> **The one-sentence version** — Every edit runs through `EditHistory.Do`, which stores the list's lossless text before and after so undo restores it byte for byte; the tools themselves (`NodeClipboard`, `BulkEditor`, `QuickKeyPlanner`, `ChannelSorter`, `NumberTags`) each change only the columns or nodes they must, check values against the spec first, and report a plain-language outcome.

> **Jargon, in plain words** — **Undo stack** — the list of steps that can be taken back, newest last. **Snapshot** — a full copy of something at one moment. **Deep copy (clone)** — a copy that shares nothing with the original, so changing one never changes the other. **Quick key** — a number 0–99 that turns a favorites list, system or department on or off from the scanner's keypad. **Quick-key space** — a set of keys that must not clash: the lists on a card, the systems in one list, or the departments in one system. **Number tag** — a number used to jump straight to a system (0–99) or a channel (0–999). **Stable sort** — a sort that keeps items with equal keys in their original order.


## EditHistory: Undo by Snapshot

**What it does.** `EditHistory` (in `SdsStudio.Core/Editing/EditHistory.cs`) gives one `FavoritesList` undo and redo. Each step holds a description and the list's full text before and after the change; up to 100 steps are kept (`DefaultCapacity`), oldest dropped first.

**Why it was built this way.** A list's text form is lossless (Chapter 2): writing an unchanged list reproduces the file byte for byte. So the simplest correct undo is to remember the text and parse it back — no per-operation "inverse" to write and get wrong, and every future tool is undoable for free. A list is a few kilobytes, so 100 snapshots cost little. A change that leaves the text identical is not recorded, and a change that throws is rolled back, so a failed edit never leaves half a change behind:

```
public T Do<T>(Func<FavoritesList, T> change, Func<T, string> describe)
{
    ArgumentNullException.ThrowIfNull(describe);
    var before = List.ToString();
    var result = Run(change, before);
    Record(describe(result), before);
    return result;
}
…
/// <summary>A change that throws is rolled back, so a failed edit never leaves half a change behind.</summary>
private T Run<T>(Func<FavoritesList, T> change, string before)
{
    ArgumentNullException.ThrowIfNull(change);
    try { return change(List); }
    catch
    {
        Restore(before);
        throw;
    }
}

private bool Record(string description, string before)
{
    var after = List.ToString();
    if (string.Equals(before, after, StringComparison.Ordinal)) return false;
    _undo.AddLast(new Step(description, before, after));
    while (_undo.Count > Capacity) _undo.RemoveFirst();
    _redo.Clear();
    Changed?.Invoke(this, new(EditHistoryAction.Done, description));
    return true;
}
```

**How it works.** `Undo` pops the newest step, restores its *before* text and pushes it on the redo stack; `Redo` does the reverse; any new step clears redo. `Restore` rebuilds the list's items **in place**, keeping the same `FavoritesList` object (other tabs hold references to it) and its line-ending style:

```
private void Restore(string text)
{
    var parsed = FavoritesList.Parse(text);
    List.Items.Clear();
    List.Items.AddRange(parsed.Items);
    // Text with no line break can't tell us the list's line-ending style; keep the current one.
    if (text.Contains('\n')) List.NewLine = parsed.NewLine;
    if (text.Length > 0) List.EndsWithNewLine = parsed.EndsWithNewLine;
}
```

> **Node references go stale** — Because undo and redo re-parse the list, every node object is replaced. Code holding a `ChannelNode` from before an undo is holding a node that is no longer in the list. The Program tab handles this by remembering its selection as index paths and finding it again after `Changed` (see below).


## NodeCloner and NodeClipboard: Copy and Paste

**What it does.** `NodeCloner.CloneNode` makes a deep copy of any favorites subtree — the node's record and every child, including raw lines such as `Rectangle`, `DQKs_Status` and `BandPlan_P25` — with the same node types, so the copy writes exactly the same lines. `NodeClipboard` holds such copies and pastes fresh copies of them into a list.

```
public static HpdNode CloneNode(HpdNode node)
{
    ArgumentNullException.ThrowIfNull(node);
    var record = node.Record.Clone();
    HpdNode copy = node switch
    {
        ConventionalSystem => new ConventionalSystem(record),
        TrunkSystem => new TrunkSystem(record),
        ChannelGroup => new ChannelGroup(record),
        TalkgroupGroup => new TalkgroupGroup(record),
        Site => new Site(record),
        ConventionalChannel => new ConventionalChannel(record),
        Talkgroup => new Talkgroup(record),
        SiteFrequency => new SiteFrequency(record),
        _ => throw new NotSupportedException($"Cannot clone node type {node.GetType().Name}."),
    };
    foreach (var child in node.Children)
    {
        copy.Children.Add(child switch
        {
            HpdNode n => CloneNode(n),
            HpdRecord r => r.Clone(),
            _ => throw new NotSupportedException($"Unexpected child {child.GetType().Name}."),
        });
    }
    return copy;
}
```

**Why it was built this way.** The lossless rule applies to pasted items too: a pasted channel keeps every column of the original, including ones SDS Studio does not understand. Copying clones at once, so the source may be edited, deleted, or in another list by the time of the paste; pasting clones again, so one copy can be pasted many times. Pasting follows the favorites hierarchy of the File Specification and is all-or-nothing — if any item does not fit, nothing is pasted:

```
private static string? Reject(HpdNode item, object target) => item switch
{
    SystemNode when target is not FavoritesList =>
        "Systems can only be pasted at the top level of a favorites list.",
    ChannelGroup when target is not ConventionalSystem =>
        "A conventional department (C-Group) can only be pasted into a conventional system.",
    TalkgroupGroup when target is not TrunkSystem =>
        "A trunked department (T-Group) can only be pasted into a trunked system.",
    Site when target is not TrunkSystem =>
        "Sites can only be pasted into a trunked system.",
    ConventionalChannel when target is not ChannelGroup =>
        "Channels can only be pasted into a conventional department (C-Group).",
    Talkgroup when target is not TalkgroupGroup =>
        "Talkgroups can only be pasted into a trunked department (T-Group).",
    SiteFrequency when target is not Site =>
        "Site frequencies can only be pasted into a site.",
    SystemNode or ChannelGroup or TalkgroupGroup or Site or ConventionalChannel or Talkgroup or SiteFrequency => null,
    _ => $"Cannot paste a {item.GetType().Name}.",
};
```

**How it works.** `Copy` skips a node already inside another selected node (it travels with its parent) and orders the rest by level — loose channels first, then departments and sites, then systems. That order matters for the text form: `ToText` writes the copies as ordinary `.hpd` lines under a `TargetModel`/`FormatVersion` header, and in `.hpd` text a channel line belongs to the department line above it. `FromText` reads such text back from the operating-system clipboard, so copy and paste work between two SDS Studio windows; it runs the normal `Validator` over the fragment and refuses text with errors, so nothing unchecked reaches a list. `Paste` puts sites after a trunked system's last site (Uniden files list sites before T-Groups) and reports, as warnings, any talkgroup whose TGID is not valid for its new system's type.


## BulkEditor and SpecValues: One Setting, Many Items

**What it does.** `BulkEditor.Apply` sets one of thirteen `BulkField`s — Service Type, Delay, Avoid, Priority, Volume Offset, Alert Tone, Alert Volume, Alert Light Color, Alert Light Pattern, Attenuator, Audio Type, TDMA Slot and Modulation — on many channels and talkgroups, and returns a per-item result: `Changed`, `Unchanged`, `NotApplicable` (for example Attenuator on a talkgroup) or `Rejected`.

**Why it was built this way.** A bulk edit is the easiest way to write one bad value into a hundred lines, so the value is checked once, up front, against the spec's allowed set in `SpecValues`, and a refused value changes nothing. Each list in `SpecValues` is copied from the File Specification v2.00 with its source cited, in the exact spelling written to the file:

```
/// <summary>Delay: "30,10,5,4,3,2,1,0,-5,-10".</summary>
public static readonly IReadOnlyList<string> Delays = new[] { "30", "10", "5", "4", "3", "2", "1", "0", "-5", "-10" };

/// <summary>Volume Offset: "-3/-2/-1/0/1/2/3".</summary>
public static readonly IReadOnlyList<string> VolumeOffsets = new[] { "-3", "-2", "-1", "0", "1", "2", "3" };
```

**How it works.** `TryNormalize` matches the input case-insensitively and returns the set's own spelling (so `nfm` is written `NFM`); Service Type accepts a number or a name. `Apply` then uses a getter/setter pair per field and item kind (`Accessor`) to write only that one column, leaving lines that already hold the value untouched:

```
public static BulkEditResult Apply(IEnumerable<ChannelNode> items, BulkField field, string? value)
{
    var list = items.Distinct().ToList();
    var label = Label(field);
    if (!TryNormalize(field, value, out var fileValue, out var error))
    {
        var rejected = list.Select(n => new BulkItemResult(n, BulkItemStatus.Rejected, null, null, error)).ToList();
        return new BulkEditResult(label, (value ?? "").Trim(), false, error, rejected);
    }
```

`SetAvoid` does the same for the Avoid column of systems, departments and sites as well as channels; site frequencies are skipped because their Avoid column is reserved in the spec.

> **Unverified on hardware** — Service types 5, 10, 18, 19, 27, 28, 35 and 36 are marked "non" on the spec's Service Type sheet, so bulk edit refuses them, while `Validator` accepts the spec's parameter range 1–37/208–218 — deliberately, since the validator mirrors the parameter line. The Alert Light Pattern spellings `Slow Blink`/`Fast Blink` come from the spec text with no file example, and channel/talkgroup Alert Tone uses Off/1–9 while the Trunk record's lists 0 as well.


## QuickKeyPlanner: The 0–99 Grid

**What it does.** `QuickKeyPlanner` builds a `QuickKeyPlan` for one of three spaces — `ForFavoritesLists` (keys in `f_list.cfg`, on/off status from `profile.cfg`, which `ProgramViewModel` loads with the card and hands the planner through `IQuickKeyHost.Profile`), `ForSystems` (systems in one list) and `ForDepartments` (departments and sites in one system). The plan has exactly 100 slots, each with its users and the scanner's on/off status for that key, plus the conflicts, the items with no key, the items with an invalid value, and `NextFreeKey`.

**Why it was built this way.** The three spaces are the File Specification's, and they match the remote-command spec's FQK, SQK and DQK commands, so a plan shows exactly what the scanner will do. A clash is shown, not forbidden: `Assign` writes the key even if it is taken, because a user moving items around must pass through a clash on the way to fixing it.

```
internal QuickKeyPlan(QuickKeyScope scope, string scopeName, IReadOnlyList<QuickKeyUser> users, Func<int, bool?> enabled)
{
    Scope = scope;
    ScopeName = scopeName;
    var byKey = new List<QuickKeyUser>[SpecValues.QuickKeyCount];
    var unassigned = new List<QuickKeyUser>();
    var invalid = new List<QuickKeyUser>();
    foreach (var u in users)
    {
        if (!SpecValues.TryParseKey(u.RawValue, SpecValues.QuickKeyMax, out var key)) invalid.Add(u);
        else if (key is null) unassigned.Add(u);
        else (byKey[key.Value] ??= new()).Add(u);
    }
    Slots = Enumerable.Range(0, SpecValues.QuickKeyCount)
        .Select(k => new QuickKeySlot(k, (IReadOnlyList<QuickKeyUser>?)byKey[k] ?? Array.Empty<QuickKeyUser>(), enabled(k)))
        .ToList();
    Conflicts = Slots.Where(s => s.IsConflict).Select(s => new QuickKeyConflict(s.Key, s.Users)).ToList();
    Unassigned = unassigned;
    Invalid = invalid;
```

**How it works.** The on/off status is read from the column the spec names for each space: `S-Qkey_00…99` in the list's `[F-List]` entry for systems, the system's `DQKs_Status` line for departments, and `profile.cfg`'s `QuickKeys` line for lists. `Assign` and `AssignNextFree` change only the quick-key column of one item and return an `EditOutcome` sentence for the status line.

> **Unverified on hardware** — `[Site]` has a Quick Key column, but the spec does not say which space it belongs to. Sites are planned with their system's departments (the only per-system key space the spec defines) until a real radio confirms it. The desktop planner also does not yet pass `profile.cfg` to `ForFavoritesLists`, so list keys never show as switched off.


## ChannelSorter and NumberTags

**What it does.** `ChannelSorter.Sort` reorders the channels or talkgroups inside one department by name, frequency (conventional only) or TGID (trunked only), ascending or descending. `NumberTags.RenumberChannels` numbers every channel and talkgroup of a system `start, start+step, …` in file order, and `FindDuplicateSystemTags` / `FindDuplicateChannelTags` report numbers used twice.

**Why it was built this way.** Sorting only moves whole nodes into the slots channels already occupied, so no line is rewritten and other lines in the department (such as `Rectangle`) keep their places. The sort is stable, and TGIDs sort numbers first, then `i…` I-Call IDs, then other formats (EDACS AFS, LTR) as text. Renumbering refuses a run that would pass 999 rather than writing a value the scanner rejects:

```
public static EditOutcome RenumberChannels(SystemNode system, int start = 1, int step = 1)
{
    if (start < 0 || start > SpecValues.ChannelNumberTagMax)
        return EditOutcome.Fail($"The first number tag must be 0-{SpecValues.ChannelNumberTagMax}.");
    if (step < 1) return EditOutcome.Fail("The step must be 1 or more.");
    var channels = Channels(system).ToList();
    if (channels.Count == 0) return EditOutcome.Fail($"'{system.Name}' has no channels or talkgroups to number.");
    var last = start + (long)step * (channels.Count - 1);
    if (last > SpecValues.ChannelNumberTagMax)
        return EditOutcome.Fail($"Numbering {channels.Count} items from {start} in steps of {step} would reach {last}; the highest number tag is {SpecValues.ChannelNumberTagMax}.");
```

**How it works.** The ranges are from the spec (systems Off/0–99, channels Off/0–999). The uniqueness scopes — system tags unique within a list, channel tags unique within their system — follow the scanner's list → system → channel addressing but are not stated in the file spec, and are listed as unverified.


## The Program Tab's Use of the Core

**What it does.** `ProgramViewModel` (split into `ProgramViewModel.cs` and `ProgramViewModel.Editing.cs`) keeps a private `ListSession` for every favorites list opened since the card was opened: the in-memory list, its `EditHistory`, the text last saved, and the selection to restore. Switching lists switches sessions, so unsaved edits and undo history survive, and `Save` writes every dirty session (plus `f_list.cfg` when favorites-list quick keys changed) after validating all of them.

**Why it was built this way.** Copy-and-paste between lists is only useful if switching lists does not throw away the first list's edits. Dirty is computed by comparing each list's text with its saved text, so undoing back to the card's state really is "nothing to save". Every change — the old add/delete buttons, the channel editor's fields, CSV import and all the new tools — goes through one runner, so each is one undoable step and the other tabs always hear about it:

```
private bool Edit(string description, Action<FavoritesList> change)
{
    if (_session is null) return false;
    bool done;
    try { done = _session.History.Do(description, change); }
    catch (Exception ex)
    {
        Status = $"{description} failed and was rolled back: {ex.Message}";
        return false;
    }
    if (done) ListChangedHere();
    return done;
}
```

**How it works.** Because `EditHistory` replaces every node on undo, `Undo` first records the selection as index paths (`NodePath.Of`), and the history's `Changed` handler re-reads the tree and resolves those paths again (shown in Chapter 13). `BulkEditViewModel` receives the runner as a delegate, so it never touches the list itself, and `QuickKeysViewModel` reaches the list through the small `IQuickKeyHost` interface; favorites-list quick keys live in `f_list.cfg`, outside any list's history, so they are the one edit Undo does not cover. Keyboard shortcuts are a bubbling `KeyDown` handler rather than `KeyBinding`s, because a text box passes Ctrl+Z on when it has nothing of its own to undo — which would undo list items while the user types:

```
private void OnKeyDown(object? sender, KeyEventArgs e)
{
    if (e.Handled || _vm is null || e.Source is not Visual source) return;
    if (source.FindAncestorOfType<TextBox>(includeSelf: true) is not null) return;
    var inList = source.FindAncestorOfType<TreeView>(includeSelf: true) == SystemTree
                 || source.FindAncestorOfType<ListBox>(includeSelf: true) == ChannelList;
    var command = Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;
    if (_vm.FindShortcut(e.Key, e.KeyModifiers, command, inList) is not { } shortcut) return;
    if (shortcut.Command.CanExecute(null)) shortcut.Command.Execute(null);
    e.Handled = true;
}
```

> **Watch for** — Shortcuts are looked up with `FindShortcut` in the view's KeyDown handler, never turned into KeyBindings (the `ProgramShortcut` comment says so). Opening a card again, or closing the app, drops every session — so both first go through the unsaved-changes prompt (Chapter 13), which names the dirty sessions and saves through the same `SaveCore` as **Save to card**.


## Testing the Editing Tools

Five Core test files — `EditingHistoryTests`, `EditingCloneClipboardTests`, `EditingBulkEditTests`, `EditingQuickKeyTests` and `EditingNumberTagSortTests` — check each class on a sample list, and `ProgramEditingViewModelTests` drives the real `ProgramViewModel` against the fixture card: bulk edits across several items, refused values, undo/redo with the tree re-read, cut in one list and paste into another followed by a save, pasting from system-clipboard text, quick-key conflicts, sorting, renumbering and the shortcut table. The history tests pin the central promise — that a run of edits undone all the way returns the original text exactly:

```
[Fact]
public void Undo_and_redo_across_bulk_edits_and_pastes_are_lossless()
{
    var list = Sample();
    var h = new EditHistory(list);

    var bulk = h.Do(l => BulkEditor.Apply(Items(l), BulkField.Delay, "5"), r => r.Description);
```


## Why It Matters / Design Takeaways

- Undo by lossless snapshot is small, obviously correct, and covers every future edit for free.
- Each tool writes only the columns or nodes it must, so the backup-of-record promise of Chapter 2 holds for bulk changes too.
- Values are checked against the spec before anything changes; a refused bulk edit or paste changes nothing at all.
- Clashes are shown, not forbidden, because fixing them means passing through them.
- The view-models hold sessions, selection and wording; every rule about the file lives in Core and is tested there.

> **Maintainer's rule** — Every new editing operation goes through the Program tab's `Edit(...)` runner (and so through `EditHistory.Do`), writes only the columns it means to change, checks its values against `SpecValues` or the spec first, and returns an `EditOutcome` or result the status line can show as-is.


# 15. Card Tools: Two-Radio Sync, Backups and the Card's Own Folders

*SdsStudio.Core/Sync, SdsStudio.Core/Backups and SdsStudio.Core/CardFolders: copying favorites lists between an SDS100 and an SDS200 card, browsing and restoring SDS Studio's backups, and reading what the scanner writes to its own card — discovery results, activity logs, recordings and version details.*


## What This Is / What It Is For

Three Core folders added in the card-tools work all deal with the SD card as a whole rather than one favorites list. `Sync/CardSync.cs` copies one card's favorites lists to the other radio's card (the desktop's **Copy to another card…** and `sds sync`). `Backups/CardBackups.cs` lists the backups SDS Studio has written beside `BCDx36HP`, compares one with the card, and restores it (**Backups…**, `sds backups`, `sds restore`). `CardFolders/` reads the folders the scanner itself writes — `discovery`, `activity_log`, `audio`, `alert` and `firmware` — plus `scanner.inf` (**Discovery…**, **Import from card…**, the Database tab's freshness line, `sds card-info`). All three follow Chapter 2's card-write discipline; the folder readers never write at all.

> **The one-sentence version** — Sync and restore are whole-card writes, so each takes a **fresh** backup first, copies files byte for byte rather than rebuilding them, and deletes `app_data.cfg` afterwards; the folder readers are read-only and tolerant, turning every line they cannot use into a reported reason instead of an exception, because no real sample of those folders has been seen yet.

> **Jargon, in plain words** — **Source / target** — the card copied from and the card copied to. **Preview / plan** — the list of changes worked out before anything is written. **Byte for byte** — copying a file's exact bytes, so nothing is reinterpreted. **Safety backup** — the backup taken just before a restore, so the restore can be undone. **FAT time stamp** — the 32-bit date-and-time packing used by the FAT file system (two-second resolution). **ESN** — the scanner's Electronic Serial Number, in `scanner.inf`. **Idempotent** — doing it twice has the same effect as doing it once. **Hex** — hexadecimal, base 16 (digits 0–9 and A–F).


## CardSync: One Set of Lists on Two Radios

**What it does.** `CardSync.Preview(source, target, options)` compares the source card's favorites (its `f_list.cfg` and every list file) with the target's and returns a `SyncPreview`: one `SyncListPlan` per list, the optional settings sections, and validation issues. `CardSync.Apply` writes it. Each list gets one action:

```
/// <summary>What a sync does to one favorites list on the target card.</summary>
public enum SyncAction
{
    /// <summary>On the source, not on the target: copied across as a new list.</summary>
    Add,
    /// <summary>On both, different: the target's copy is replaced with the source's.</summary>
    Update,
    /// <summary>Only on the target, and "remove lists that aren't on the source" is on: deleted.</summary>
    Remove,
    /// <summary>On both and identical: nothing to do.</summary>
    Unchanged,
    /// <summary>Only on the target, and removing extras is off: left alone.</summary>
    Keep,
}
```

**Why it was built this way.** The class comment records the model research. Favorites list files are the same format on both models (header `TargetModel BCDx36HP`) and every favorites value has the same range on both, so list files can be copied unchanged. Everything model-specific — volume 0–29 on the SDS200 versus 0–15 on the SDS100, squelch, the Backlight columns marked "Only SDS100" or "Only SDS200", Battery — lives in `profile.cfg`, so that file is **never** copied whole. Only three self-contained sections may be copied, each opt-in through `SyncOptions`, and they are validated against the **target** model:

```
/// <summary>Which optional profile.cfg sections to copy as well. All off by default.</summary>
public sealed record SyncOptions
{
    /// <summary>Delete target lists that the source doesn't have. Off by default.</summary>
    public bool DeleteExtraLists { get; init; }
    /// <summary>Copy the custom search ranges (profile.cfg LimitSearch records).</summary>
    public bool CopyCustomSearches { get; init; }
    /// <summary>Copy the fire tone-out channels (profile.cfg ToneOut records).</summary>
    public bool CopyToneOuts { get; init; }
    /// <summary>Copy the Close Call settings (profile.cfg CloseCall record).</summary>
    public bool CopyCloseCall { get; init; }

    public bool CopiesAnySettings => CopyCustomSearches || CopyToneOuts || CopyCloseCall;
```

**How it works.** `Apply` re-plans first, so it acts on the cards as they are now rather than as they were when the preview was shown, and refuses when the plan has errors or nothing to do. Then it follows the discipline: a new backup through `SdCard.TakeBackup` (Chapter 2), byte-for-byte copies (the source file is what the user built, so it is never rebuilt), the index saved through `SaveIndex`, `profile.cfg` saved through `SaveProfile` (which backs it up first), and `app_data.cfg` deleted:

```
var session = SdCard.Open(target.DataRoot); // a fresh session object, so its backup is a new one
var backup = session.TakeBackup();
Directory.CreateDirectory(session.FavoritesFolder);
var written = new List<string>();
var removed = new List<string>();

foreach (var l in p.Lists)
{
    switch (l.Action)
    {
        case SyncAction.Add or SyncAction.Update:
            // Byte-for-byte copy: the source file is what the user built; never rebuild it.
            File.Copy(Path.Combine(source.FavoritesFolder, l.SourceFile!), Path.Combine(session.FavoritesFolder, l.TargetFile!), overwrite: true);
            written.Add(l.TargetFile!);
            break;
        case SyncAction.Remove:
            var path = Path.Combine(session.FavoritesFolder, l.TargetFile!);
            if (File.Exists(path)) { File.Delete(path); removed.Add(l.TargetFile!); }
            break;
    }
}
if (plan.IndexChanged)
{
    session.SaveIndex(plan.TargetIndex); // backup already taken; deletes app_data.cfg
    written.Add("f_list.cfg");
}
string? profileBackup = null;
if (plan.TargetProfile is { } profile && p.Settings.Any(s => s.Changes))
{
    session.SaveProfile(profile); // backs up profile.cfg first; deletes app_data.cfg
    profileBackup = session.SettingsBackupPaths.TryGetValue(ProfileConfig.FileName, out var pb) ? pb : null;
    written.Add(ProfileConfig.FileName);
}
session.InvalidateResumeState();
```


### Matching Lists, and What the f_list.cfg Columns Do

Each card numbers its own files (`f_000001.hpd`, …), so lists are matched by their **display name**, case-insensitively, with an occurrence number so that two lists with the same name pair up in order. An updated list keeps the target's file name; a new one gets the target's next free name:

```
/// <summary>(name key, entry) pairs: lower-cased name plus its occurrence number, so repeats match in order.</summary>
private static List<KeyValuePair<string, FavoritesListEntry>> KeyByName(IEnumerable<FavoritesListEntry> entries)
{
    var seen = new Dictionary<string, int>(StringComparer.Ordinal);
    var result = new List<KeyValuePair<string, FavoritesListEntry>>();
    foreach (var e in entries)
    {
        var name = e.UserName.Trim().ToUpperInvariant();
        var n = seen.GetValueOrDefault(name) + 1;
        seen[name] = n;
        result.Add(new($"{name}\u0001{n}", e));
    }
    return result;
}
```

The `[F-List]` record mixes columns that describe the list with columns that describe what one radio is scanning right now. The decision, recorded in the class comment and tested by `F_list_quick_key_and_number_tag_sync_but_on_off_columns_stay_per_target`:

| Synced from the source | Kept as the target has it |
| --- | --- |
| `UserName` (the list's name), `Quick key`, `NumberTag` | `LocationControl`, `Monitor` (list on/off), Startup keys 0–9, the 100 `S-Qkey_00..99` system quick-key on/off columns, later columns, and the list's position in `f_list.cfg` |
| A list **new** to the target: every column from the source (the target has no state for it yet) | Records other than `[F-List]` in the target's `f_list.cfg` |

Settings sections are replaced in place where the first old record was (or before trailing blank lines when the target had none). An empty section on the source never wipes the target's — that would be a silent loss:

```
if (from.Count == 0 && to.Count > 0)
{
    // Copying "nothing" would wipe the target's section — never do that silently.
    issues.Add(new(Severity.Warning, keyword, $"The source card has no {section.ToLowerInvariant()}, so the target's are left as they are."));
    plans.Add(new SyncSettingsPlan(section, keyword, false, 0, to.Count, "None on the source; the target's are kept"));
    return;
```

> **Unverified on hardware** — Sync has not yet been run on Jim's SDS100 card or loaded in either radio — it is tested on synthetic cards and on a copy of the SDS200 card synced to a synthetic SDS100 profile. Unverified: that each radio accepts list files written by the other model unchanged; how a radio handles a favorites-list quick key used twice in `f_list.cfg` (sync only warns); where `LimitSearch`/`ToneOut`/`CloseCall` lines belong when the target's `profile.cfg` had none. The `f_list.cfg` column split is a design choice, not a specification fact.


## CardBackups: Listing, Comparing and Restoring

**What it does.** `CardBackups.List` finds every backup in `SdsStudio_backups` by name, newest first; `Compare` says how one differs from the card now; `Restore` and `RestoreList` put a whole backup, or one list, back. Backups are recognized only by the exact names `SdCard` writes, so nothing else in the folder is ever touched:

```
[GeneratedRegex(@"^(?<prefix>favorites_lists|profile|discvery)_(?<stamp>\d{8}_\d{6})(?:_(?<n>\d+))?(?<ext>\.cfg)?$")]
private static partial Regex NamePattern();
```

**Why it was built this way.** A comparison runs **from the card now to the backup**, so every change shown is exactly what restoring would do. Each list falls into one of four states: `Same`, `Changed`, `OnlyInBackup` (deleted since; restoring brings it back) and `OnlyOnCard` (made since; restoring the whole backup removes it). A restore is itself a write, so it takes a **fresh** safety backup first — the restore can always be undone from the same browser. Restores are deliberately **not** blocked by validation errors: a backup is the card's own earlier state, and refusing it would leave the user stuck with whatever broke the card.

**How it works.** A whole favorites restore makes `favorites_lists` exactly match the backup: files made since are deleted (they are in the safety backup), then every backed-up file is copied back byte for byte:

```
safety = session.TakeBackup();
Directory.CreateDirectory(session.FavoritesFolder);
foreach (var f in Directory.GetFiles(session.FavoritesFolder))
{
    var name = System.IO.Path.GetFileName(f);
    if (backupFiles.Contains(name)) continue;
    File.Delete(f);
    removed.Add(name);
}
foreach (var name in backupFiles.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
{
    File.Copy(System.IO.Path.Combine(backup.Path, name), System.IO.Path.Combine(session.FavoritesFolder, name), overwrite: true);
    written.Add(name);
}
session.InvalidateResumeState();
```

Restoring one list copies just that file and leaves its `f_list.cfg` line (name, quick key, on/off settings) as it is on the card now — unless the list was deleted since, in which case the backup's own line is put back:

```
var index = session.LoadIndex();
if (!index.Entries.Any(e => string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase)))
{
    var backupIndexPath = System.IO.Path.Combine(backup.Path, FavoritesIndexFileName);
    var fromBackup = File.Exists(backupIndexPath)
        ? FavoritesIndex.Load(backupIndexPath).Entries.FirstOrDefault(e => string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase))
        : null;
    index.File.Records.Add(fromBackup?.Record.Clone()
                           ?? FavoritesListEntry.Create(System.IO.Path.GetFileNameWithoutExtension(fileName), fileName).Record);
    session.SaveIndex(index); // backup already taken above; also deletes app_data.cfg
    written.Add(FavoritesIndexFileName);
```

> **Unverified on hardware** — Restoring a whole favorites backup deletes list files made since (they go into the safety backup first). No restored card has yet been checked in a radio.


## CardFolders: Reading What the Scanner Writes

**What it does.** `CardPaths` names the folders; `CardInfo` reads `scanner.inf`, `hpdb.cfg`'s date and the table files; `DiscoveryReader` and `DiscoveryFavorites` read Discovery results and add them to a list; `ActivityLogReader` and `CardRecordings` read the radio's own history, which `CardActivityImporter` (Services) puts into the activity database; `CardTimeNames` decodes the time stamps in folder and file names.

**Why it was built this way.** Jim's real card has these folders but they are **empty**, so every layout here comes from the File Specification text alone. The readers therefore never throw for bad content: what they cannot use is recorded, with a reason, in an `ImportReport` or a skipped list, and the rest is still read. The card is FAT, which ignores case, but a copy on a Linux or macOS disk does not — so lookups ignore case too:

```
/// <summary>The child folder of <paramref name="parent"/> named <paramref name="name"/> (any case), or null.</summary>
public static string? FindFolder(string? parent, string name)
{
    if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return null;
    var exact = Path.Combine(parent, name);
    if (Directory.Exists(exact)) return exact;
    try
    {
        return Directory.EnumerateDirectories(parent)
            .FirstOrDefault(d => string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase));
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
}
```


### FAT Time Stamps and the Specification's Broken Example

Folders under `audio/user_rec` are named with a hexadecimal FAT time stamp. The specification gives the bit layout, an example and a C sample — and two of the three are wrong. The example "4D786CA → 2018-11-24_13-37-24" has lost a digit (that date packs to `0x4D786CAC`; the seven-digit text decodes to 1982), and the C sample parses the name with `strtol(…, 10)`, base 10, which cannot read hex letters. The decoder documents both and parses as hexadecimal:

```
/// <summary>
/// Decodes a user_rec sub-folder name. The spec's bit layout (a FAT/DOS date-time packed into
/// 32 bits, written in hexadecimal):
/// <code>
///   31-25 YYYY-1980 | 24-21 MM | 20-16 DD | 15-11 hh | 10-5 mm | 4-0 ss÷2
/// </code>
/// Notes on the spec text (both checked by unit tests):
/// <list type="bullet">
/// <item>Its example "4D786CA → 2018-11-24_13-37-24" has lost its last digit: 2018-11-24 13:37:24
/// packs to 0x4D786CAC. Read literally, 0x04D786CA is 1982-06-23 16:54:20.</item>
/// <item>Its C sample parses the name with <c>strtol(source_name, NULL, 10)</c> — base 10 — which
/// cannot read hexadecimal letters; the name is parsed as hexadecimal here.</item>
/// </list>
/// Returns null for a name that is not 1-8 hex digits or whose fields are not a real date/time.
/// </summary>
public static DateTime? DecodeHexTimestamp(string? name)
{
    var text = name?.Trim();
    if (string.IsNullOrEmpty(text) || text.Length > 8 ||
        !uint.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var fat))
        return null;
    int year = (int)((fat >> 25) & 0x7F) + 1980;
    int month = (int)((fat >> 21) & 0xF);
    int day = (int)((fat >> 16) & 0x1F);
    int hour = (int)((fat >> 11) & 0x1F);
    int minute = (int)((fat >> 5) & 0x3F);
    int second = (int)((fat << 1) & 0x3F);
    if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) ||
        hour > 23 || minute > 59 || second > 59)
        return null;
    return new DateTime(year, month, day, hour, minute, second, DateTimeKind.Local);
}
```

Two tests pin the finding down, so nobody "fixes" the decoder back to the printed example:

```
[Fact]
public void Hex_timestamp_decodes_the_spec_example_with_its_lost_digit_restored()
{
    // Spec: "4D786CA -> 2018-11-24_13-37-24". 2018-11-24 13:37:24 packs to 0x4D786CAC.
    Assert.Equal(new DateTime(2018, 11, 24, 13, 37, 24), CardTimeNames.DecodeHexTimestamp("4D786CAC"));
    Assert.Equal("4D786CAC", CardTimeNames.EncodeHexTimestamp(new DateTime(2018, 11, 24, 13, 37, 24)));
}
…
[Fact]
public void Hex_timestamp_spec_example_read_literally_is_a_different_date()
{
    // The 7-digit example as printed decodes (with the spec's own bit layout) to 1982 — proof the
    // example lost its last hex digit, not that the layout is wrong.
    Assert.Equal(new DateTime(1982, 6, 23, 16, 54, 20), CardTimeNames.DecodeHexTimestamp("4D786CA"));
}
```

Discovery recordings are drawn in the specification as `ss-mm-hh_DD-MM-YYYY.wav`, the reverse of every other recording name. `TryParseRecordingName` accepts both orders, so whichever the radio really writes is read.


### Discovery Results, Activity Logs and Recordings

**Discovery.** A run folder (`<Session>_Run0001`) holds `summary.log`, `detail.log` and one folder per channel (`<Hz>_<MOD>_<tone>`) or talkgroup. `ReadRun` merges all three into `DiscoveryItem`s, and anything missing is a note rather than a failure:

```
var summary = CardPaths.FindFile(info.FolderPath, CardPaths.SummaryLog);
if (summary is null) report.Note(null, "This run has no summary.log, so hit counts come from detail.log or the recordings.");
else summaryLines = ReadLog(summary, CardPaths.SummaryLog, info.Kind, items, report, ref settings, ct);

var detail = CardPaths.FindFile(info.FolderPath, CardPaths.DetailLog);
if (detail is null) report.Note(null, "This run has no detail.log, so there are no \"last heard\" times except from recording names.");
else detailLines = ReadLog(detail, CardPaths.DetailLog, info.Kind, items, report, ref settings, ct);

foreach (var dir in CardPaths.SubFolders(info.FolderPath))
{
    ct.ThrowIfCancellationRequested();
    if (ReadChannelFolder(dir, info.Kind, items, report)) folders++;
}

foreach (var name in OtherFiles(info.FolderPath))
    report.Note(null, $"Ignored the file \"{name}\" (only summary.log, detail.log and channel folders are read).");
```

`DiscoveryFavorites` adds the chosen items with the same factories every importer uses, skips anything already in the department, and names new channels `Disc 154.4150` / `Disc TG 125` unless the log gave a database name. A `,L/O` tone-lockout suffix has no favorites column, so the tone is added plainly with a note.

**Activity logs.** The specification gives only the file name (`YYYY-MM-DD_hh-mm-ss_SystemName.log`), not the line format. The closest documented format is the remote protocol's `AST,ACTIVITY_LOG` output, so lines are read on that assumption: a line is a talkgroup call when it has a time and a `Tid:` or `Gad:` description, and everything else is skipped with its reason:

```
/// <summary>Talkgroup: "Tid:" (Motorola/EDACS/LTR/DMR) or "Gad:" (P25 group address), value up to the next separator.</summary>
[GeneratedRegex(@"(?<![A-Za-z])(?:Tid|Gad)\s*:\s*(?<v>[0-9A-Fa-f][0-9A-Za-z\-]*)")]
private static partial Regex TalkgroupPattern();

/// <summary>Unit: "Uid:" / "Uid Src:" (Motorola, EDACS, DMR) or "Sad:" (P25 source address).</summary>
[GeneratedRegex(@"(?<![A-Za-z])(?:Uid(?:\s+Src)?|Sad)\s*:\s*(?<v>\d+)")]
private static partial Regex UnitPattern();
```

**Importing without duplicates.** `CardActivityImporter` gives every imported line and recording an import key built from the radio, the path on the card and the content, stored under a unique index in the activity database, so importing the same card again adds nothing. Recordings are **copied** into the recordings folder under `card-import/<ESN>`, never linked to the card:

```
var key = $"{result.ScannerId}|{rel}|{hash}|{n.ToString(CultureInfo.InvariantCulture)}";
var hit = new Hit(e.Time, e.Time, "", file.SystemName, "", $"TGID {e.Talkgroup}", "", e.Talkgroup, "")
{
    ScannerId = result.ScannerId,
    ScannerName = result.ScannerName,
    UnitId = e.UnitId,
    Source = HitSources.CardImport,
```


### CardInfo and the Database Freshness Check

`CardInfo.Read` takes the model, ESN, firmware and table versions from `scanner.inf` — whose column order **was** confirmed on Jim's SDS200 card, including a trailing space after the firmware version — and the database date from `hpdb.cfg`:

```
// scanner.inf: Scanner  Model  ESN  F_Ver  R_Ver  Reserve  Zip_Ver  City_Ver  WiFi_Ver  SCPU_Ver  BT_Ver
if (File.Exists(card.ScannerInfoPath))
{
    try
    {
        if (HpdFile.Load(card.ScannerInfoPath).Find(ScannerKeyword) is { } rec)
        {
            string F(int i) => rec.Get(i).Trim();
            info = info with
            {
                HasScannerInfo = true,
                ModelName = F(0),
                Model = ScannerModels.Parse(F(0)),
                Esn = F(1),
                Firmware = F(2),
                RegistryVersion = F(3),
                ZipTableVersion = F(5),
                CityTableVersion = F(6),
                WifiVersion = F(7),
                SubCpuVersion = F(8),
```

The age rule is deliberately simple — whole days between the database date and today, compared with the Preferences threshold (`CardCheckSettings.DefaultDatabaseWarningDays`, 30) — and nothing is downloaded, because Uniden's update service is undocumented; the Database tab and `sds card-info` point to Sentinel instead:

```
/// <summary>Whole days between the database date and <paramref name="now"/> (0 when newer); null without a date.</summary>
public int? HpdbAgeDays(DateTime now) => HpdbDate is { } d ? Math.Max(0, (int)(now.Date - d.Date).TotalDays) : null;

/// <summary>True when the database date is more than <paramref name="thresholdDays"/> old.</summary>
public bool IsHpdbStale(DateTime now, int thresholdDays) => HpdbAgeDays(now) is { } age && age > thresholdDays;
```

> **Unverified on hardware** — Every card-folder layout: TAB-separated log lines (comma split as fallback); the `RunInfo_C/T`, `Summary_C/T_Log` and `Detail_C/T_Log` column orders; channel folder names and their tone strings; the undocumented `_A` suffix on trunk folders; the discovery WAV name order; `Color Code=1` vs `ColorCode=1`; the `,L/O` suffix; the activity-log line format; the hex folder names (decoded from the spec's layout, its example corrected); the WAV encoding of card recordings (anything but 16-bit PCM is copied but cannot be played); and what fills `alert/` and `inner_rec/`. Only the `scanner.inf` column order is confirmed.


## The Hosts on Top

The view-models only gather choices, show results and refuse unsafe moments. `CardSyncViewModel` refuses to write to the card open on the Program tab while it has unsaved edits, because the copy would write over them; `BackupsViewModel` runs the same unsaved-changes prompt as opening another card before a restore, then asks **Restore / Cancel** with Cancel as the default:

```
/// <summary>Why writing to <paramref name="target"/> must be refused right now, or null.</summary>
private string? Refusal(SdCard target)
{
    if (_program.HasUnsavedChangesOn(target)) return UnsavedTargetMessage;
    if (Options.CopiesAnySettings && _program.IsOpenCard(target) && _scannerSettingsDirty()) return UnsavedSettingsMessage;
    return null;
}
```

`DiscoveryViewModel` adds items through `AppServices.ListEditor`, the Program tab's undoable edit runner (Chapter 13), so a Discovery add is one **Undo** step. On the command line, `sds sync` prints the same preview (with `--dry-run` it stops there), and `sds backups`, `sds restore`, `sds card-info` and `sds import-card-activity` are thin printers over the same Core and Services calls.


## Testing the Card Tools

`CardSyncTests` (16 tests) cover previews, byte-for-byte apply with the backup and `app_data.cfg` delete, the `f_list.cfg` column split, validation blocking, settings sections validated against the target model, and two backups in one second. `CardBackupsTests` (10) cover listing, comparing, whole and single-list restores, undoing a restore, and that backups never go inside `favorites_lists`. `CardFoldersTests` (25) and `CardActivityImportTests` (8) cover the time stamps, tones, discovery runs, activity logs, recordings, `CardInfo`, and importing twice without duplicates. `RealCardSyncTests` and `CardFoldersRealCardTests` run against a copy of Jim's card when `SDSSTUDIO_REAL_CARD` is set. A representative test:

```
public void Apply_backs_up_the_target_first_copies_byte_for_byte_and_deletes_app_data()
{
    var source = Source();
    var target = Target();
    var oldFire = Text(target, "f_000002.hpd");
    var oldIndex = File.ReadAllText(target.FavoritesIndexPath);

    var r = CardSync.Apply(source, target);

    Assert.True(r.Applied);
    Assert.NotNull(r.BackupPath);
    Assert.StartsWith(target.BackupRoot, r.BackupPath);
    Assert.Equal(oldFire, File.ReadAllText(Path.Combine(r.BackupPath!, "f_000002.hpd"), HpdFile.FileEncoding));
    Assert.Equal(oldIndex, File.ReadAllText(Path.Combine(r.BackupPath!, "f_list.cfg")));
    Assert.False(File.Exists(target.AppDataPath));
    Assert.True(File.Exists(source.AppDataPath)); // the source is only read
```


## Why It Matters / Design Takeaways

- A whole-card write takes a **fresh** backup (`TakeBackup`), so sync and restore can each be undone from the backup browser.
- Files are copied byte for byte; nothing a user built is re-serialized on its way to another card.
- What differs between the models lives in `profile.cfg`, so that file stays per radio and only opt-in, self-contained sections cross over, validated against the target.
- Readers of undocumented folders report every line they skip, with a reason, instead of guessing silently or throwing.
- Where the specification is wrong (the hex example, the base-10 C sample), the code says so and a test pins the correction.

> **Maintainer's rule** — Any new tool that writes more than one favorites list calls `SdCard.TakeBackup` first, copies files rather than rebuilding them, ends with `InvalidateResumeState`, and adds its "not yet seen on a real card" facts to `CLAUDE.md`'s "Unverified on hardware" list in the same commit.


# 16. Reports and the Trip Planner

*The ICS 214 Activity Log export (SdsStudio.Core/Import/Ics214.cs and Services/Activity/Ics214Export.cs), the "what changed in the database" report (SdsStudio.Core/Hpdb/HpdbChanges.cs), and the trip planner (SdsStudio.Core/Trip).*


## What This Is / What It Is For

Three features turn data SDS Studio already has into something new. The **ICS 214 export** turns logged hits into the Incident Command System's Activity Log form. **HpdbChanges** compares a favorites list with the card's HomePatrol database (Chapter 5) and lists what Uniden has renamed, removed or added since the list was made. The **trip planner** samples a route, works out the states it crosses, and finds every database department and site in reach of a corridor around it. All three keep their logic in Core (the activity hits arrive through a small Services adapter), so the desktop windows, the `sds` commands and the tests share one implementation.

> **The one-sentence version** — The ICS 214 code copies FEMA's form into named constants and makes rows from hits; HpdbChanges matches by names, frequencies and talkgroup IDs because favorites carry no database ids, and applies only renames and additions; the trip planner reuses the Database tab's location matcher along sampled points, searching only the states the ZIP table says the route crosses plus the multi-state file.

> **Jargon, in plain words** — **ICS** — Incident Command System; the **ICS 214** is its Activity Log form, with numbered **blocks**. **Operational period** — the time span an ICS form covers. **Collapse** — merging hits on one channel close together into one row. **HPDB id** — a database number such as `TrunkId=1001`. **Corridor** — the band of a given width either side of a route. **Sample** — a point on the route every so many miles. **Leg** — a stretch of route inside one state. **Great circle** — the shortest path between two points on the Earth's surface. **GPX** — GPS Exchange Format, an XML file of track points.


## Ics214: the Form as Constants

**What it does.** `Ics214` (Core) makes block 7 rows from hits and writes the form as CSV or as a printable HTML page laid out like the paper form. `Ics214Header` holds blocks 1–6 and 8. The block labels, the column headers and the number of rows per printed page are named constants, copied from FEMA's ICS 214 version 3.1 PDF, whose address is cited in the class comment:

```
public const string FormTitle = "ACTIVITY LOG (ICS 214)";

// Block labels as printed on the form.
public const string B1 = "1. Incident Name:", B2 = "2. Operational Period:", B3 = "3. Name:", B4 = "4. ICS Position:",
    B5 = "5. Home Agency (and Unit):", B6 = "6. Resources Assigned:", B7 = "7. Activity Log:",
    B7Continued = "7. Activity Log (continuation):", B8 = "8. Prepared by:";

public const string HDateTime = "Date/Time", HNotableActivities = "Notable Activities";

/// <summary>Rows printed on the form (page 1: resources and activity; continuation pages: activity).</summary>
public const int ResourceRows = 8, FirstPageActivityRows = 24, ContinuationActivityRows = 36;

/// <summary>Roughly how many characters of Notable Activities fit on one printed row (for paging long rows).</summary>
public const int CharactersPerRow = 95;
```

**Why it was built this way.** A form someone hands in during an incident must look like the form. Keeping the labels as constants copied from the real PDF means the HTML, the CSV and any future format print the same words, and a reviewer can check them against FEMA's document in one place. The row counts (24 on page 1, 36 on a continuation page) were counted on that PDF; `CharactersPerRow` is an estimate and is listed as unverified.


### From Hits to Block 7 Rows

**How it works.** `BuildEntries` sorts hits by start time and, when `CollapseMinutes` is above zero, keeps one open run per channel: a hit that starts within the window of the previous hit on the same channel joins that run, so a busy dispatch channel becomes **5 transmissions 14:02–14:09** instead of five rows:

```
/// <summary>
/// Block 7 rows, oldest first. Each hit becomes "Label — 154.2500 — 0:42" (or "TGID 1143" for a
/// talkgroup), with its transcript added when <see cref="Ics214Options.IncludeTranscripts"/> is on.
/// With <see cref="Ics214Options.CollapseMinutes"/> above 0, a run of hits on the same channel,
/// each starting within that many minutes of the one before, becomes one row.
/// </summary>
public static IReadOnlyList<Ics214Entry> BuildEntries(IEnumerable<Ics214Hit> hits, Ics214Options? options = null)
{
    options ??= new Ics214Options();
    var ordered = hits.OrderBy(h => h.Start).ToList();
    var window = TimeSpan.FromMinutes(Math.Max(0, options.CollapseMinutes));
    var groups = new List<List<Ics214Hit>>();
    var open = new Dictionary<string, List<Ics214Hit>>(StringComparer.OrdinalIgnoreCase);
    foreach (var h in ordered)
    {
        var key = KeyOf(h);
        if (window > TimeSpan.Zero && open.TryGetValue(key, out var run) && h.Start - run[^1].Start <= window)
        {
            run.Add(h);
            continue;
        }
        var g = new List<Ics214Hit> { h };
        groups.Add(g);
        open[key] = g;
    }
    return groups.Select(g => ToEntry(g, options)).OrderBy(e => e.Time).ToList();
}
```

Each row reads *label — where — length*. The label avoids repeating the system name when the channel name already starts with it, and falls back to the department or the system when a hit has no channel name:

```
/// <summary>"McHenry Fire: Dispatch" — system then channel; the department or frequency when there is no channel name.</summary>
public static string Label(Ics214Hit h)
{
    var system = h.System.Trim();
    var channel = FirstNonEmpty(h.Channel, h.Department);
    if (channel.Length == 0) return system.Length > 0 ? system : "Unknown channel";
    if (system.Length == 0 || channel.StartsWith(system, StringComparison.OrdinalIgnoreCase)) return channel;
    return system + " " + channel;
}
```


### Reading the Hits, and Making the PDF

`Ics214Export` (Services) is the only part that touches the activity database. It pages through `ActivityStore.SearchAsync` with the Activity tab's own `HitQuery`, so the form contains exactly the hits the user was looking at, and hands plain `Ics214Hit` records to Core:

```
/// <summary>Every hit matching <paramref name="query"/> (its Page/PageSize are ignored), oldest first.</summary>
public static async Task<IReadOnlyList<StoredHit>> LoadHitsAsync(ActivityStore store, HitQuery query, CancellationToken ct = default)
{
    var all = new List<StoredHit>();
    for (int page = 0; ; page++)
    {
        ct.ThrowIfCancellationRequested();
        var result = await store.SearchAsync(query with { Page = page, PageSize = ReadPageSize }, ct).ConfigureAwait(false);
        all.AddRange(result.Items);
        if (result.Items.Count < ReadPageSize || all.Count >= result.TotalCount) break;
    }
    all.Reverse(); // SearchAsync is newest first
    return all;
}
```

The PDF is made by LibreOffice, run as a separate process with a timeout. The page is opened as an ordinary Writer document rather than as Writer/Web, which is what makes the table borders and page breaks come out as on the paper form:

```
public const string HtmlImportFilter = "HTML (StarWriter)";

/// <summary>Writer's PDF export filter (pairs with <see cref="HtmlImportFilter"/>).</summary>
public const string PdfExportFilter = "pdf:writer_pdf_Export";
```

> **Unverified on hardware** — The PDF route ("HTML (StarWriter)" import plus `writer_pdf_Export`) was measured only with LibreOffice 24.2 on Linux, not yet on Windows or macOS; the HTML page was checked in WebKit, not in Chrome, Edge or Safari; and ~95 characters per printed row is an estimate.


## HpdbChanges: Matching a List to the Database

**What it does.** `HpdbChanges.Check(list, options)` returns a `DbChangeReport`: for each favorites system, the database system it was matched with, a note saying where that system lives, and a list of `DbChange` rows — renamed, gone, new, moved, service type changed, or system not found. Only renames and additions are safe to apply:

```
/// <summary>True for the safe changes: renames and additions (new channels/talkgroups, sites, site frequencies).</summary>
public bool CanApply => Kind is DbChangeKind.ChannelRenamed or DbChangeKind.DepartmentRenamed or DbChangeKind.SiteRenamed
    or DbChangeKind.ChannelNew or DbChangeKind.SiteAdded or DbChangeKind.SiteFrequencyNew;
```

**Why it was built this way.** A system copied from the database carries no HPDB ids — `HpdbFavorites` blanks `MyId` and `ParentId` as the File Specification asks (Chapter 5), and Jim's Sentinel-written lists have them blank too — so names, frequencies and talkgroup IDs must do the matching. Names alone are not enough: "McHenry" is a county in Illinois and in North Dakota. Every candidate is therefore scored by how many department names, site names, frequencies and TGIDs it shares with the list, and a tie goes to a candidate in a state where the list's other systems were found. Every state file is searched, including the multi-state file `s_000000.hpd` (Chapter 17), and multi-state and statewide systems count for every state in their `[AreaState]`:

```
/// <summary>The best candidate, and whether it is a clear winner (only one, or a strictly higher score).</summary>
private static (Candidate? Best, bool Clear) Best(List<Candidate> candidates, HashSet<int>? homeStates)
{
    if (candidates.Count == 0) return (null, false);
    if (candidates.Count == 1) return (candidates[0], true);
    var ordered = candidates.OrderByDescending(c => c.Score)
        .ThenByDescending(c => homeStates is not null && StatesOf(c.System).Any(homeStates.Contains))
        .ToList();
    return (ordered[0], ordered[0].Score > ordered[1].Score);
}
…
/// <summary>States a database system belongs to: [AreaState], its ParentId StateId, and (outside the multi-state file) the file's own state.</summary>
private static IEnumerable<int> StatesOf(HpdbSystem s)
{
    foreach (var id in s.StateIds) yield return id;
    if (s.ParentId is { Kind: HpdbId.State } p && p.Value != HpdbCatalog.MultipleStatesId) yield return p.Value;
    if (s.StateFileId != HpdbCatalog.MultipleStatesId) yield return s.StateFileId;
}
```

**How it works.** Departments are paired by HPDB id when the list kept one, then by name, then by content: a renamed department keeps at least half of its frequencies or talkgroups. When several of your departments were merged into one database department, the one sharing the most wins:

```
// 3. Content: a renamed department keeps most of its frequencies/TGIDs. When several of your
//    departments were merged into one database department, the one sharing the most wins.
var overlaps = new List<(GroupNode Fav, GroupNode Db, int Shared, int Of)>();
foreach (var f in favDepts.Where(f => !pairs.ContainsKey(f)))
{
    var keys = ChannelKeys(f).Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    if (keys.Count == 0) continue;
    foreach (var d in dbDepts.Where(d => !claimed.Contains(d)))
    {
        var shared = ChannelKeys(d).Select(x => x.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count(keys.Contains);
        if (shared > 0 && shared * 2 >= keys.Count) overlaps.Add((f, d, shared, keys.Count));
```

Sites are paired the same way (id, name, then half their frequencies). A database site your list lacks is reported only when its tower is inside the coverage circle of a site you already have, because a statewide trunked system can have hundreds of sites; `DbChangeOptions.NewSitesNearbyOnly = false` (the window's toggle, `sds db-changes --all-sites`) lists them all.


### Applying the Safe Changes

`Apply` carries out renames and additions on the same list the report was made from, skipping any row whose node is no longer in the list. Additions are copied with the Database tab's own `HpdbFavorites.CopyItem`, so they arrive cleaned of database ids exactly as a Database-tab copy would; a new site is placed before the first department, as Uniden's files do:

```
public static int Apply(FavoritesList list, IEnumerable<DbChange> changes)
{
    var inList = new HashSet<HpdNode>(list.Systems.SelectMany(AllNodes), ReferenceEqualityComparer.Instance);
    var applied = 0;
    foreach (var c in changes)
    {
        if (!c.CanApply) continue;
        switch (c.Kind)
        {
            case DbChangeKind.ChannelRenamed or DbChangeKind.DepartmentRenamed or DbChangeKind.SiteRenamed
                when c.Target is { } t && inList.Contains(t):
                t.Name = c.NewValue;
                applied++;
                break;
            case DbChangeKind.ChannelNew when c.Parent is GroupNode g && inList.Contains(g) && c.Source is ChannelNode src:
                g.Children.Add(HpdbFavorites.CopyItem(src));
                applied++;
                break;
            case DbChangeKind.SiteAdded when c.Parent is TrunkSystem ts && inList.Contains(ts) && c.Source is Site site:
                var firstGroup = ts.Children.FindIndex(x => x is TalkgroupGroup);
                var copy = HpdbFavorites.CopyItem(site);
                if (firstGroup < 0) ts.Children.Add(copy); else ts.Children.Insert(firstGroup, copy);
                applied++;
                break;
            case DbChangeKind.SiteFrequencyNew when c.Parent is Site s && inList.Contains(s) && c.Source is SiteFrequency f:
                var lastFreq = s.Children.FindLastIndex(x => x is SiteFrequency);
                s.Children.Insert(lastFreq + 1, HpdbFavorites.CopyItem(f));
                applied++;
                break;
        }
    }
    return applied;
}
```

`DbChangesViewModel` runs `Apply` through the Program tab's undoable edit runner (`AppServices.ListEditor`), so **Apply all safe changes** is one **Undo** step. `sds db-changes` only reads and prints the report.

> **Unverified on hardware** — The matching rules are SDS Studio's own: favorites carry no HPDB ids, so names, frequencies and TGIDs decide; a renamed department or site must keep half its frequencies; "nearby" new sites are towers inside the range circle of a site you have. Added talkgroups, channels and sites are copied like the Database tab copies them, but have not yet been loaded on a radio after an Apply.


## The Trip Planner: Stops, Samples and States

**What it does.** `TripStops` turns typed text into points — a US ZIP (`60098`, `60098-1234`), a Canadian postal code, or `lat,lon` — using the scanner's own ZIP table from the card. `GpxReader` reads GPX 1.0/1.1 tracks, routes or waypoints with `System.Xml` only (no DTDs, no external fetches). `TripRoute` measures and samples the route along great-circle lines. `TripPlanner.Plan` finds the systems; `TravelList` writes them to the card.

**Why it was built this way.** The route is sampled rather than treated as line segments so that the Database tab's own `HpdbLocationMatcher` can be reused unchanged: "is this department within the corridor" becomes "is it within the corridor's width of any sample". The sample spacing is chosen so that the error is negligible, and the reasoning is in the code:

```
/// <summary>
/// Distance between route samples. Null picks half the corridor, kept between 0.5 and 2 miles.
/// Between two samples s miles apart, a point exactly at the corridor edge is at most
/// √(w² + (s/2)²) − w miles further from the nearest sample than from the route — under 0.05 mile
/// for the default 10-mile corridor and 2-mile step.
/// </summary>
public double? SampleStepMiles { get; init; }
…
public double EffectiveStepMiles => SampleStepMiles ?? Math.Clamp(CorridorMiles / 2, MinAutoStep, MaxAutoStep);
```

**How it works.** Jim's full card holds 68 state files (about 57 MB with the rest of the database), and reading them all is slow, so the planner reads only the states the route passes through. The ZIP table holds only each code's **center**, not its boundary, so a sample's state is "the state of the nearest ZIP center", and every state with a ZIP center within the corridor plus a 15-mile margin is searched as well. `ZipStateIndex` buckets the ~43,000 centers into half-degree cells so each lookup looks at a few hundred. Without a ZIP table, every state is searched:

```
// ---- States along the route
var legs = new List<TripStateLeg>();
List<HpdbState> states;
if (zips is not null)
{
    var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var perSample = new string?[samples.Count];
    for (var i = 0; i < samples.Count; i++)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var p = samples[i].Point;
        perSample[i] = zips.Nearest(p, NearestZipMaxMiles)?.StateCode;
        if (perSample[i] is { } c) codes.Add(c);
        foreach (var e in zips.Within(p, options.CorridorMiles + options.StateMarginMiles)) codes.Add(e.StateCode);
    }
    legs = BuildLegs(catalog, samples, perSample, length);
    states = codes.Select(catalog.FindState).OfType<HpdbState>()
        .Where(s => s.Id != HpdbCatalog.MultipleStatesId).DistinctBy(s => s.Id).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
}
else states = catalog.SelectableStates.ToList();
```


### Matching Departments and Sites to the Corridor

For each system, every department and site with a location is tested against every sample, after a cheap bounding-box test (`MightReach`) rules out the thousands that cannot possibly come close. The first and last route miles where an item reaches the corridor become its `FirstMile`/`LastMile`, so results come back in the order you reach them. Systems in the multi-state file are kept only when their `[AreaState]` names a searched state:

```
/// <summary>
/// A quick, conservative box test before the per-sample distance checks: can this item possibly
/// come within the corridor of any sample? Saves testing every one of a state's thousands of
/// departments against every sample.
/// </summary>
private static bool MightReach(NodeLocation loc, GeoRect routeBox, double corridor)
{
    if (loc.IsRectangles && loc.Rectangles.Count > 0)
        return loc.Rectangles.Any(r => Overlaps(Expand(routeBox, corridor), r));
    if (loc.Center is not { } c) return false;
    return Expand(routeBox, corridor + loc.RangeMiles).Contains(c);
}
…
if (stateIds.Count > 0 && catalog.LoadState(HpdbCatalog.MultipleStatesId, cancellationToken) is { } multi)
    foreach (var sys in multi.Systems)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (sys.StateIds.Any(stateIds.Contains) && Match(sys, samples, options.CorridorMiles, box) is { } hit) hits.Add(hit);
```


### TravelList: Writing the Result

A picked system becomes an `HpdbSelection` of its departments and sites in reach plus — SDS Studio's own rule — the system's departments that have no location at all, so a trunked system whose talkgroup departments carry no location still brings its talkgroups along with the matching sites:

```
/// <summary>
/// What to copy for a travel list: the departments and sites that reach the corridor, plus (by
/// default) the system's departments that have no location — SDS Studio's own rule, so a
/// trunked system whose talkgroup departments carry no location still brings its talkgroups along
/// with the matching sites. The spec does not say how the radio's location control treats a
/// department with no location.
/// </summary>
public HpdbSelection ToSelection(bool includeUnlocatedDepartments = true)
{
    var wanted = new HashSet<HpdNode>(Items.Select(i => i.Node), ReferenceEqualityComparer.Instance);
    if (includeUnlocatedDepartments) wanted.UnionWith(UnlocatedDepartments);
    // Keep file order so the copy reads like the database.
    return new HpdbSelection(System, System.Items.Where(wanted.Contains).ToList());
}
```

`TravelList.Create` copies the selections with the Database tab's code, validates the result (errors refuse the write and leave the card untouched), and writes a **new** list through `SdCard.CreateList` with location control on — `favorites_lists` is backed up first and `app_data.cfg` deleted. Names are cleaned to ASCII because card files are ASCII:

```
public static TravelListResult Create(SdCard card, string name, IEnumerable<HpdbSelection> selections)
{
    if (CheckName(name) is { } problem) throw new ArgumentException(problem, nameof(name));
    var picked = selections.ToList();
    if (picked.Count == 0) throw new ArgumentException("Nothing is picked for the travel list.", nameof(selections));

    var (list, copy) = Build(picked);
    var issues = Validator.Validate(list);
    var errors = issues.Where(i => i.Severity == Severity.Error).ToList();
    if (errors.Count > 0)
        throw new InvalidOperationException("The travel list was not written — the copied systems have errors: " +
                                            string.Join("; ", errors.Take(5).Select(e => e.ToString())));

    var entry = card.CreateList(CleanName(name), list, locationControl: true);
    return new TravelListResult(entry, list, copy, issues.Where(i => i.Severity != Severity.Error).ToList());
}
```

On the desktop, `TripViewModel` raises `AppServices.NotifyListCreatedOnCard`, and the Program tab re-reads `f_list.cfg` so that saving its older in-memory index later cannot drop the new list (Chapter 13). `sds trip` prints the same plan, grouped by state leg, and leaves list-making to the desktop.

> **Unverified on hardware** — Checked on a real card only as a search (60098 → 53703 finds STARCOM21 and WISCOM; a travel list built from all 157 hits validates); no travel list has yet been loaded into an SDS100/SDS200 and scanned on the road. Unverified: that a list with LocationControl On and Quick key Off is scanned with no further setup; how location control treats a department with no location; the nearest-ZIP-center state rule and its 15-mile margin; real Garmin or phone GPX exports. The route is straight great-circle lines, not roads.


## Testing the Reports and the Planner

`Ics214Tests` (18) cover labels, collapsing, transcripts, paging and the CSV/HTML output; `Ics214ExportTests` (3) read hits from a real SQLite store. `HpdbChangesTests` (15) cover renames by content, gone and moved items, nearby sites, same-named systems in two states, and `Apply`; `RealCardDbChangesTests` runs a real list against a copy of Jim's card. `TripPlannerTests` (26) use `TripFixture`, a synthetic card with invented states, systems and ZIP codes, to test sampling, legs, corridor edges, the multi-state file and the no-ZIP-table fallback; `TravelListTests` (5) cover names, validation and the backup; `RealCardTripTests` runs Woodstock to Madison on the real card; `TripViewModelTests` drive the desktop panel.


## Why It Matters / Design Takeaways

- A printed form's wording is data copied from the official form, kept as constants with the source cited.
- When files carry no ids, match on content and score the candidates; never assume a name is unique across states.
- Only renames and additions are applied automatically; removals are shown and left to the user.
- The trip planner reuses the Database tab's location rules instead of inventing new geometry, and limits the search with the scanner's own ZIP table.
- Every list these features write goes through the same copy, validate, backup and `app_data.cfg` path as the rest of the app.

> **Maintainer's rule** — A report that adds to a favorites list copies from the database with `HpdbFavorites`, applies only changes it can undo through the Program tab's edit runner, and never removes anything the user programmed; anything that writes a new list goes through `SdCard.CreateList` so the backup and `app_data.cfg` delete happen.


# 17. RepeaterBook, the ZIP Table and Multi-State Systems

*The RepeaterBook client and mapper (token handling, the 429 back-off, attribution), the scanner's own ZIP table decoded from a real card (SdsStudio.Core/Geo/ZipTable.cs), and the HomePatrol database's multi-state file.*


## What This Is / What It Is For

This chapter covers three things that reach outside Uniden's specification. The **RepeaterBook import** is SDS Studio's second web service after RadioReference (Chapter 4): `RepeaterBookClient` (Services) talks to RepeaterBook's Export API and `RepeaterBookMapper` (Core) turns repeaters into conventional channels. The **ZIP table** is the scanner's own ZIP-code file, which the specification lists but does not describe; it was decoded from a real card and now drives the Database tab's ZIP search, the trip planner, `sds db --zip` and the RepeaterBook ZIP search. The **multi-state file** is a HomePatrol database file the specification does not mention, which holds systems such as STARCOM21.

> **The one-sentence version** — The RepeaterBook client sends each user's own token only in a header, never logs or saves it unless asked, backs off after a 429 and always shows RepeaterBook's credit line; the ZIP table is 16-byte big-endian records proven against public ZIP centers; and every state search also reads `s_000000.hpd`, keeping the multi-state systems that name that state.

> **Jargon, in plain words** — **API** — Application Programming Interface, the way a program asks a web service for data. **Token** — a long password that identifies one user of one approved program. **HTTP 429** — the web's "too many requests" answer; **Retry-After** is its optional "wait this long" header. **User-Agent** — the header that names the program making a request. **FIPS code** — the U.S. government's number for a state (Illinois is 17). **FSA** — Forward Sortation Area, the first three characters of a Canadian postal code. **Big-endian** — a multi-byte number stored most-significant byte first. **Centroid** — the center point of an area.


## RepeaterBook: a Per-User Token That Never Leaks

**What it does.** `RepeaterBookClient.SearchAsync(query)` runs one search on the North America endpoint (`api/export.php`) by state plus county or city, and returns an `RbResult<RbExport>` — never an exception. Band and mode filtering happen on the reply, so one search is one request.

> **Not usable until RepeaterBook approves SDS Studio** — RepeaterBook's API page says distributed programs "must not receive, embed, or distribute one shared app_ token"; instead each user generates their own token for an **approved** application. SDS Studio has not yet been approved, so no token exists and **no live call has ever been made**. Everything below is tested against recorded and hand-made replies.

**Why it was built this way.** The token is a credential, so it gets a type of its own. It is a class, not a record, so no generated `ToString` or `Equals` can print it; its value is `internal`; any text shown to the user passes through `Redact`; and a shared `app_` token is refused before anything is sent:

```
/// <summary>
/// The user's own RepeaterBook app token ("rbuapp_…"). RepeaterBook's API page: distributed apps such as
/// SDS Studio "must not receive, embed, or distribute one shared app_ token. Instead, each RepeaterBook
/// user generates their own app-bound user token for the approved application" at /user/api_apps.php.
/// Not a record, so no generated ToString/Equals can print it; nothing logs or saves it except
/// <see cref="Settings.AppSecrets"/> when the user turns "Remember on this computer" on.
/// </summary>
public sealed class RepeaterBookToken
{
    /// <summary>Prefix of a distributed app's per-user token (API page, "Distributed/client-side applications").</summary>
    public const string UserTokenPrefix = "rbuapp_";
    /// <summary>Prefix of a shared server-side token, which must never be used in a desktop app (API page).</summary>
    public const string SharedTokenPrefix = "app_";

    public RepeaterBookToken(string? value) => Value = (value ?? "").Trim();

    internal string Value { get; }
    public bool IsEmpty => Value.Length == 0;
    public bool IsSharedServerToken => Value.StartsWith(SharedTokenPrefix, StringComparison.Ordinal);

    /// <summary>Removes the token from any text before it is shown or logged.</summary>
    public string Redact(string text) => Value.Length == 0 ? text : text.Replace(Value, "[token hidden]", StringComparison.Ordinal);

    public override string ToString() => IsEmpty ? "RepeaterBook token (none)" : "RepeaterBook token (hidden)";
}
```

The token is saved only in `secrets.json`, and only when the user turns **Remember on this computer** on (Chapter 13 covers the settings store). The command-line tool goes further: a token typed on the command line would land in shell history and process listings, so `sds import-repeaterbook` refuses `--token` outright and reads it from the saved secrets, an environment variable, or a hidden prompt:

```
if (Option(args, "--token") is not null)
    return Fail("For safety the token is never typed on the command line. Use --token-from-settings, " +
                $"the {TokenEnvironmentVariable} environment variable, or enter it when asked.");
```


### The Request, and Backing Off After a 429

**How it works.** The token goes in the `X-RB-App-Token` header, which the API page calls "preferred and more reliable" — never in the URL — and the User-Agent names the program and a contact address, as the page requires:

```
/// <summary>"SDSStudio/1.2.0 (+https://github.com/KE4CON/SdsStudio; ke4con@users.noreply.github.com)".</summary>
public static string UserAgentFor(string version) =>
    $"SDSStudio/{(string.IsNullOrWhiteSpace(version) ? "0.0.0-dev" : version.Trim())} (+{ProjectUrl}; {ContactEmail})";
…
using var request = new HttpRequestMessage(HttpMethod.Get, uri);
request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
request.Headers.TryAddWithoutValidation(TokenHeader, _token.Value);
request.Headers.TryAddWithoutValidation("Accept", "application/json");
```

RepeaterBook's rate limits are "intentionally unpublished", and clients "must back off immediately on 429 responses". There is no documented wait, so `RbBackoff` honors a `Retry-After` header in full when one is sent and otherwise waits 60 seconds, doubling on each further 429 up to 15 minutes. Those two numbers are SDS Studio's own choice and are listed as unverified. Requests are never retried automatically — while the back-off runs, `SearchAsync` returns `RateLimited` without sending anything, and the user sees how long to wait:

```
/// <summary>Records a 429 and returns how long the client will now wait.</summary>
public TimeSpan OnRateLimited(TimeSpan? retryAfter)
{
    lock (_lock)
    {
        // A server-given Retry-After is always honored in full (never shortened).
        var wait = retryAfter is { } ra && ra > TimeSpan.Zero ? ra : _next;
        if (retryAfter is null) _next = _next * 2 > MaxBackoff ? MaxBackoff : _next * 2;
        _until = _clock.GetUtcNow() + wait;
        return wait;
    }
}
…
if (response.StatusCode == HttpStatusCode.TooManyRequests || code == ErrRateLimited)
{
    var backoff = Backoff.OnRateLimited(RetryAfter(response));
    return RbResult<RbExport>.Fail(RbErrorKind.RateLimited, RateLimitMessage(backoff), ErrRateLimited, backoff);
```

Other failures map RepeaterBook's documented error codes (`auth_missing`, `auth_invalid`, `auth_inactive`, `auth_revoked`, `auth_scope_denied`, `ua_mismatch`) to `Authentication` or `Forbidden`, and network faults, time-outs and unreadable replies to their own kinds, each with a plain message that has passed through `Redact`. The house rule for network services (Chapter 1) holds: nothing throws back into the caller.


### Attribution

RepeaterBook requires its credit wherever its data is shown. The wording is a constant, quoted verbatim from the API page, and every RepeaterBook surface prints it: the import window's credit bar, the first line of every import report, and the command-line output:

```
public static class RepeaterBookAttribution
{
    /// <summary>The wording RepeaterBook requires, verbatim (API page, read 2026-10-18).</summary>
    public const string Text = "Data courtesy of RepeaterBook.com.";
    public const string SiteUrl = "https://www.repeaterbook.com/";
    /// <summary>The attribution line with its link, for plain-text places (import report, CLI).</summary>
    public const string Line = Text + " " + SiteUrl;
}
```


## RepeaterBookMapper: Repeaters to Channels

**What it does.** `RepeaterBookMapper.Plan` decides, per repeater, how it will become a `[C-Freq]`: the **output** frequency (what a scanner listens to), NFM or FM from the listed bandwidth (AUTO when unknown, and for any digital mode), the output tone or the DMR color code / P25 NAC / NXDN RAN as the Audio Option, and service type 13 ("Ham"). D-STAR, System Fusion, M17 and TETRA cannot be decoded by the SDS100/SDS200, so a repeater with only those is skipped with a reason. The window shows the same plan the import writes, so what the user sees is what is written.

**Why it was built this way.** The tone is the subtle part. RepeaterBook lists an **access** tone (PL — what you transmit to open the repeater) and sometimes an **output** tone (TSQ — what the repeater sends). Its own wiki warns that many repeaters do not transmit their access tone, so using it as the receive tone can leave a channel that never opens. That choice is therefore off by default (changed on 2026-10-18) and warned on every channel it touches:

```
/// <summary>
/// When RepeaterBook lists no output (TSQ) tone but does list the access (PL, uplink) tone, use the
/// access tone as the receive tone. RepeaterBook's own wiki (downlink_tone) warns that many repeaters
/// do not transmit their access tone, which would keep the channel silent — so every channel this
/// applies to gets a warning in the report. OFF by default (2026-10-18): with no tone the channel
/// opens on any carrier, which is a better failure than a channel that never opens.
/// </summary>
public bool UseAccessToneWhenNoOutputTone { get; init; }
```

```
var access = ParseTone(r.UplinkTone);
switch (access.Kind)
{
    case ToneKind.Ok when options.UseAccessToneWhenNoOutputTone:
        notes.Add(new(ImportIssueKind.Warning,
            $"receive tone {access.Display} is the repeater's ACCESS tone (RepeaterBook PL / uplink) — RepeaterBook lists no output tone. " +
            "Many repeaters don't transmit their access tone; if this channel stays silent while the repeater is busy, clear its tone."));
        return (access.Audio, $"{access.Display} (access tone)");
```

Band edges come from 47 CFR 97.301 (the U.S. amateur band plan), cited in the code. Tone text forms (`100.0`, `D023`, `CSQ`, `Restricted`) are the ones CHIRP's RepeaterBook source parses, because RepeaterBook does not document them; JSON key names likewise come from QDMR, CHIRP and the `repeaterbook` Python package and are collected in `RbFields`.

> **Unverified on hardware** — The API page shows no JSON key names or sample reply; no source shows an NXDN RAN key, so NXDN channels usually import with no RAN. Unverified: the `county` value form (sent without " County"), city search, the tone text forms, the "On-air" status spelling, the error-body shape, whether a 429 carries Retry-After, and the 60-second-to-15-minute back-off. ZIP search is a state query filtered by distance (the API has no latitude/longitude parameter), and RepeaterBook's terms list "nearby repeater discovery tools" as generally not authorized — to be confirmed with RepeaterBook when applying. The department reach (25 miles) is the user's estimate, not data.


## The ZIP Table: a File the Specification Does Not Describe

**What it does.** `ZipTable` reads `BCDx36HP/firmware/ZipTable_Vx_xx_xx.dat` — the table the radio itself uses when you set its location by ZIP code — and answers `Find("60098")` with the state and the code's center point. It is read from the user's card each time and never bundled, because it is Uniden's data.

**Why it was built this way.** The File Specification lists the file but not its format. Rather than guess, the layout was worked out from a real SDS200 card's 693,758-byte table and written down at the top of the class, then proven against independent public ZIP centers:

```
///   "START_ZIP_TABLE\0"                                  16-byte header
///   US record, 16 bytes:  state[2] zip[5] 0x00  lat:u32be lon:u32be
///   Canada record, 16 bytes: province[2] fsa[3] 0x00 ?[2]  lat:u32be lon:u32be
///   16 zero bytes, then "END_ZIP_TABLE\0"
///
/// Coordinates are unsigned 1/600000-degree units (1/10000 of a minute) offset so they never go
/// negative: latitude = v / 600000 − 90, longitude = v / 600000 − 360. The two Canadian bytes after
/// the FSA are ASCII digits whose meaning is unknown; they are ignored.
```

**How it works.** `Parse` checks the header, then reads 16-byte records until the all-zero record. A record is a US ZIP when byte 7 is zero and bytes 2–6 are digits, otherwise a Canadian FSA; anything else is refused rather than guessed. Coordinates are unsigned big-endian integers in 1/600,000 of a degree, offset by +90 and +360 so they are never negative:

```
public static ZipTable Parse(ReadOnlySpan<byte> data)
{
    var start = Encoding.ASCII.GetBytes(StartMarker + "\0");
    if (data.Length < RecordSize || !data[..start.Length].SequenceEqual(start))
        throw new InvalidDataException($"Not a scanner ZIP table: it does not start with {StartMarker}.");

    var byCode = new Dictionary<string, ZipEntry>(StringComparer.Ordinal);
    for (var o = RecordSize; o + RecordSize <= data.Length; o += RecordSize)
    {
        var r = data.Slice(o, RecordSize);
        if (r[0] == 0) break; // the all-zero record before END_ZIP_TABLE
        if (!IsUpper(r[0]) || !IsUpper(r[1])) throw new InvalidDataException($"Unexpected ZIP table record at byte {o}.");
        var state = Encoding.ASCII.GetString(r[..2]);
        string code;
        if (r[7] == 0 && AllDigits(r.Slice(2, 5))) code = Encoding.ASCII.GetString(r.Slice(2, 5)); // US
        else if (r[5] == 0) code = Encoding.ASCII.GetString(r.Slice(2, 3));                           // Canada FSA
        else throw new InvalidDataException($"Unexpected ZIP table record at byte {o}.");
        var lat = BinaryPrimitives.ReadUInt32BigEndian(r.Slice(8, 4)) / UnitsPerDegree - LatitudeOffset;
        var lon = BinaryPrimitives.ReadUInt32BigEndian(r.Slice(12, 4)) / UnitsPerDegree - LongitudeOffset;
        byCode.TryAdd(code, new ZipEntry(state, code, new GeoPoint(Math.Round(lat, 6), Math.Round(lon, 6))));
    }
    return new ZipTable(byCode);

    static bool IsUpper(byte b) => b is >= (byte)'A' and <= (byte)'Z';
    static bool AllDigits(ReadOnlySpan<byte> s)
    {
        foreach (var b in s) if (b is < (byte)'0' or > (byte)'9') return false;
        return true;
    }
}
```

`Find` accepts what people type — a ZIP+4, stray spaces, or a full Canadian postal code — and `SdCard.LoadZipTable` finds the newest table in the card's `firmware` folder. The trip planner wraps the entries in a cell index, `ZipStateIndex` (Chapter 16):

```
/// <summary>
/// Looks up a US ZIP (first five digits; "60098-1234" works) or a Canadian postal code (first three
/// characters, e.g. "K1A 0B1" → "K1A"). Null when the code isn't in the table.
/// </summary>
public ZipEntry? Find(string? code)
{
    if (string.IsNullOrWhiteSpace(code)) return null;
    var c = code.Trim().ToUpperInvariant();
    if (c.Length >= 5 && c.Take(5).All(char.IsAsciiDigit)) return _byCode.GetValueOrDefault(c[..5]);
    c = c.Replace(" ", "");
    return c.Length >= 3 ? _byCode.GetValueOrDefault(c[..3]) : null;
}
…
/// <summary>The scanner's own ZIP-code table from this card, or null when the card has none.</summary>
public Geo.ZipTable? LoadZipTable() =>
    Geo.ZipTable.FindFile(FirmwareFolder) is { } path ? Geo.ZipTable.Load(path) : null;
```

The proof is a gated test that runs only when `SDSSTUDIO_REAL_CARD` points at a copy of a real card; the synthetic tests build tiny tables with `ZipTableFixture` so no Uniden data enters the repository:

```
/// <summary>Phase 4: the owner's real card (see RealCardTests for how to point at a copy).</summary>
[Fact]
public void Real_card_zip_table_matches_known_zip_centers()
{
    if (Environment.GetEnvironmentVariable("SDSSTUDIO_REAL_CARD") is not { Length: > 0 } path) return;
    var table = SdCard.Open(path).LoadZipTable();
    if (table is null) return;
    // Independent reference points (public ZIP centroids), each must land within ~2 miles.
    (string Zip, string State, double Lat, double Lon)[] known =
    {
        ("60098", "IL", 42.32, -88.45), // Woodstock IL
        ("90210", "CA", 34.09, -118.41),
        ("10001", "NY", 40.75, -74.00),
        ("98101", "WA", 47.61, -122.33),
    };
    foreach (var k in known)
    {
        var e = table.Find(k.Zip)!;
        Assert.Equal(k.State, e.StateCode);
        Assert.True(Geodesy.DistanceMiles(e.Location, new GeoPoint(k.Lat, k.Lon)) < 2, $"{k.Zip} decoded to {e.Location}");
    }
}
```


## Multi-State Systems and the Statewide Marker

**What it does.** The HomePatrol database keeps one `s_xxxxxx.hpd` file per state, numbered by `StateId` (Chapter 5). A real SDS200 card showed what the specification never mentions: `hpdb.cfg` lists a `StateId=0` entry named `_MultipleStates`, and `s_000000.hpd` holds every system that covers more than one state — STARCOM21, which lists Illinois and Missouri in `[AreaState]`, lives there, not in Illinois' file. Before this was found, the Database tab simply could not find STARCOM21.

**Why it was built this way.** Rather than special-case one system, every per-state query also reads the multi-state file and keeps the systems whose `[AreaState]` names the state being searched, and the internal entry is hidden from the state pickers:

```
/// <summary>
/// StateId 0 is "_MultipleStates": s_000000.hpd holds every system that covers more than one
/// state (STARCOM21, for example, lists Illinois and Missouri in [AreaState]). Seen on a real
/// card 2026-10-18; the spec does not describe it. Each search for a state also searches this file,
/// keeping only systems whose [AreaState] names that state.
/// </summary>
public const int MultipleStatesId = 0;
…
/// <summary>
/// Every system in the state's file. The file is the state ("Scan channel (each state)"), so no
/// filtering by ParentId/[AreaState] is applied; a system that lists more than one state in
/// [AreaState] is found under whichever state's file Uniden put it in.
/// </summary>
public IReadOnlyList<HpdbSystem> SystemsInState(int stateId, CancellationToken cancellationToken = default)
{
    var own = LoadState(stateId, cancellationToken)?.Systems ?? (IReadOnlyList<HpdbSystem>)Array.Empty<HpdbSystem>();
    if (stateId == MultipleStatesId || LoadState(MultipleStatesId, cancellationToken) is not { } multi) return own;
    return own.Concat(multi.Systems.Where(s => s.StateIds.Contains(stateId))).ToList();
}
…
/// <summary>States a user can pick: every StateInfo except the internal "_MultipleStates" entry.</summary>
public IEnumerable<HpdbState> SelectableStates => States.Where(s => s.Id != MultipleStatesId && !s.Name.StartsWith('_'));
```

**How it works.** (The summary comment above `SystemsInState` predates the multi-state change and still says a system is found only under its own state's file; the code under it is current.) `FindNear` and `SearchByName` do the same for location and name searches, filtering the multi-state file's matches by the states asked for. The same card showed how Uniden marks a statewide system — `[AreaCounty] CountyId=0`, on STARCOM21 and 98 other systems — which `HpdbSystem.IsStatewide` now uses (Chapter 5). `HpdbChanges` describes a match in this file as "multiple states", and the trip planner always adds it to the states it searches (Chapter 16):

```
if (!ids.Contains(MultipleStatesId) && ids.Count > 0 && LoadState(MultipleStatesId, cancellationToken) is { } multi)
{
    var file = multi;
    results.AddRange(file.FindNear(center, radiusMiles).Where(m => m.System.StateIds.Any(ids.Contains)));
```


## Testing

`RepeaterBookTests` (28) cover reply parsing, the state FIPS table, every tone and mode rule, filters, imports and their attribution, the header and User-Agent (and that the token never appears in a URL, a message or `ToString`), county and city encoding, both back-off paths with a fake clock, error-code mapping, refusing empty and shared tokens, and that the token is saved only in `secrets.json`. `ImportRepeaterBookViewModelTests` drive the window and the CLI tests run the command against a fake HTTP handler. `ZipTableTests` (6) and `HpdbMultiStateTests` (5) cover the two file discoveries, with gated real-card runs in `RealCardTests`. The back-off test shows the style — a fake clock, and a check that nothing was sent while waiting:

```
public async Task Back_off_after_429_honors_retry_after_and_sends_nothing_until_it_ends()
{
    var clock = new ManualClock();
    var backoff = new RbBackoff(clock);
    var first = true;
    var h = new FakeRbHandler(_ =>
    {
        if (!first) return FakeRbHandler.Json(File.ReadAllText(Fixture("empty.json")));
        first = false;
        var resp = FakeRbHandler.Json("""{"status":"error","error_code":"rate_limited","message":"Too many requests"}""", HttpStatusCode.TooManyRequests);
        resp.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
        return resp;
    });
    var client = Client(h, backoff);

    var r1 = await client.SearchAsync(McHenry);
    Assert.Equal(RbErrorKind.RateLimited, r1.Error);
    Assert.Equal(TimeSpan.FromSeconds(120), r1.RetryAfter);
    Assert.Contains("will not ask again for 2 minutes", r1.Message);

    clock.Now += TimeSpan.FromSeconds(60);
    var r2 = await client.SearchAsync(McHenry);
    Assert.Equal(RbErrorKind.RateLimited, r2.Error);
    Assert.Single(h.Requests); // backed off: nothing was sent

    clock.Now += TimeSpan.FromSeconds(61);
    Assert.True((await client.SearchAsync(McHenry)).Success);
    Assert.Equal(2, h.Requests.Count);
}
```


## Why It Matters / Design Takeaways

- A credential gets its own type that cannot print itself, travels only in a header, and is saved only on request, in the secrets file.
- When a service says "back off" without saying how long, pick a conservative wait, never retry automatically, and tell the user.
- Required attribution is a constant used by every surface, not a sentence typed in three places.
- An undocumented file is decoded from a real sample, written down where the code is, and proven against independent data by a test.
- A file the specification never mentions is handled generally (every state query reads it), not by special-casing the one system that exposed it.

> **Maintainer's rule** — Never let a token reach a URL, a log line, an exception message or `ToString`; never ship or commit Uniden's ZIP table or database files — tests build synthetic ones, and real-card checks stay behind `SDSSTUDIO_REAL_CARD`; and when RepeaterBook approves SDS Studio and the first live call is made, update every "unverified" item above and in `CLAUDE.md` in the same commit.


# 18. Building, Testing, and Releasing

*The test project and its fakes, test timing rules, CI, the release pipeline, packaging, and dormant signing.*


## What This Is / What It Is For

This chapter covers how SDS Studio is kept honest and how it reaches users: the xUnit test project and its fakes, the rules for tests that involve timing, the continuous-integration workflow that runs on every push, and the release pipeline that turns a git tag into installers for Windows, macOS, Linux and the Raspberry Pi — with code signing wired in but dormant until the accounts are configured.

> **The one-sentence version** — Every layer is tested against in-memory fakes (transports, scanners, an RTSP server, HTTP handlers, an MQTT publisher, a rigctld server), CI builds and tests on three operating systems and smoke-installs the Linux package, and a tag push builds portable zips, a DMG, an NSIS installer and .deb/.rpm packages, signing each one only when its credentials exist.

> **Jargon, in plain words** — **xUnit** — the .NET test framework used here; `[Fact]` marks a test, `[Theory]` a test run with several inputs. **Fake** — a small stand-in for a real device or service, written for tests. **CI** (continuous integration) — a service (here GitHub Actions) that builds and tests every change automatically. **Self-contained publish** — a build that bundles the .NET runtime, so the target machine needs nothing installed. **Code signing** — attaching a publisher's cryptographic signature so the operating system can tell who made a program.


## The Test Project

**What it does.** `SdsStudio.Tests` is one xUnit project organized by layer: `Core/` (file round trips, favorites, validation, CSV and diff, settings, the HPDB, geography, importers), `Protocol/` (framing, client, GSI, waterfall and analyze), `Audio/` (RTSP, RTP, G.711, player, recorder, transcription), `Services/` (activity store, alerts, RadioReference, rig link, tile store, unit IDs, update check, live session and settings), `Station/` (station host and web server) and `Desktop/` (the tabs' and windows' view-models, driven against fixture cards). There are 874 `[Fact]` and `[Theory]` methods in 64 files. Tests that need Jim's real card (`RealCardTests`, `RealCardSyncTests`, `RealCardTripTests`, `RealCardDbChangesTests`, `CardFoldersRealCardTests`) return early unless `SDSSTUDIO_REAL_CARD` points at a copy, so no Uniden data is ever committed.

**Why it was built this way.** `CLAUDE.md` asks for every layer-1 and layer-2 class to have tests, with fakes for transports and audio. Fixture files in `Fixtures/` — a sample favorites list, `f_list.cfg`, `profile.cfg`, `discvery.cfg`, a tiny hand-made HPDB and trimmed RadioReference captures — are copied next to the test assembly so tests open them by path. The RadioReference captures come from the dsd-neo project (GPL-3.0-or-later, compatible with SDS Studio's GPL v3) and are credited in the test files.

**How it works.** The first test in the suite is also the most important one — the lossless round trip from Chapter 2:

```
public void Unmodified_file_round_trips_byte_for_byte()
{
    var original = File.ReadAllBytes(Fixture("sample_favorites.hpd"));
    var text = HpdFile.FileEncoding.GetString(original);
    var roundTrip = HpdFile.FileEncoding.GetBytes(HpdFile.Parse(text).ToString());
    Assert.Equal(original, roundTrip);
}
```


## The Fakes

Each fake replaces exactly one real boundary, so the code above it runs unchanged.

| Fake | Stands in for | Used to test |
| --- | --- | --- |
| `FakeTransport` | A serial port or UDP socket (`IScannerTransport`) | Framing across chunk boundaries, request/response matching, push events, faults. |
| `FakeScanner` | A whole SDS radio behind a `FakeTransport` | `StationHost` polling, reconnect, hits, and the exact HLD/AVD wire strings. |
| `FakeScannerAudioServer` | The SDS200's RTSP audio server, on loopback | The full RTSP handshake, UDP and interleaved RTP, keepalive, reconnect. |
| `FakeOutput`, `FakePcmSource`, `FakeTranscriber` | Speakers, the audio player, Whisper | Player queueing, recording boundaries, the transcription queue. |
| `FakeRrHandler` and other `HttpMessageHandler` fakes | RadioReference, ntfy, GitHub, the OSM tile server | SOAP envelopes and faults, ntfy headers, update parsing, tile caching and revalidation. |
| `FakePublisher` | An MQTT broker (`IMqttPublisher`) | Topics, retained state, discovery, reconnect. |
| `FakeRigctld`, `FakeRig` | Hamlib's rigctld server; any `IRigControl` | The rigctld text protocol and the follow-mode rate limit. |
| `FakeSink`, `ThrowingSink` | Any `IHitSink` | That hits reach sinks, and that a throwing sink does not stop the others. |
| `FakeRbHandler`, `ManualClock` | RepeaterBook's Export API; the clock (`TimeProvider`) | Token header and User-Agent, error codes, and the 429 back-off without real waiting. |
| `HpdbFixture`, `TripFixture`, `ZipTableFixture` | A card's HomePatrol database and ZIP table, with invented states, systems and codes | Database search, multi-state systems, the trip planner and ZIP decoding — with no Uniden data in the repository. |

`FakeTransport` shows the idea in a few lines. Replies are produced by a script and delivered in seven-character pieces, "like a serial port or several UDP datagrams would", so every protocol test also exercises reassembly:

```
internal sealed class FakeTransport : IScannerTransport
{
    public List<string> Written { get; } = new();
    public Func<string, string?> Responder { get; set; } = _ => null;
    public string Description => "fake";
    public bool IsOpen { get; private set; }
    public event Action<string>? DataReceived;
    public event Action<Exception>? Faulted;

    public Task OpenAsync(CancellationToken ct = default) { IsOpen = true; return Task.CompletedTask; }

    public Task WriteAsync(string text, CancellationToken ct = default)
    {
        Written.Add(text);
        var reply = Responder(text.TrimEnd('\r'));
        if (reply is not null) _ = Task.Run(() => Push(reply));
        return Task.CompletedTask;
    }

    /// <summary>Delivers text in small pieces, like a serial port or several UDP datagrams would.</summary>
    public void Push(string text, int chunk = 7)
    {
        for (int i = 0; i < text.Length; i += chunk) DataReceived?.Invoke(text.Substring(i, Math.Min(chunk, text.Length - i)));
    }

    public void RaiseFault(Exception ex) => Faulted?.Invoke(ex);
    public ValueTask DisposeAsync() { IsOpen = false; return ValueTask.CompletedTask; }
}
```

`FakeScanner` builds on it to answer `MDL`, `VER` and `GSI` from a sample document taken from the specification, `OK` everything else, and record every command so a test can assert exact wire strings. The audio server fake mirrors Uniden's trace, including its `Cseq` header spelling and single `client_port` transport.


## Test Timing Rules

**What it does.** Tests that pass through background tasks or real sockets never use a single fixed delay. They poll for the expected condition with a generous deadline and fail with a message saying what they were waiting for.

**Why it was built this way.** `CLAUDE.md` records the incident that made this a rule: a 500 ms timeout on the fake transport passed on its own but flaked under full-suite load, and was fixed by raising it to five seconds. A flaky test is worse than none, because it teaches people to ignore failures.

**How it works.** One small helper, shared by the station, audio and desktop tests, implements the rule:

```
internal static class Wait
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Polls until <paramref name="condition"/> holds, failing with a clear message after <paramref name="timeout"/> (default 10 s).</summary>
    public static async Task UntilAsync(Func<bool> condition, string what, TimeSpan? timeout = null)
    {
        var limit = timeout ?? DefaultTimeout;
        var deadline = DateTime.UtcNow + limit;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail($"Timed out after {limit.TotalSeconds:0.#} s waiting for: {what}");
            await Task.Delay(20);
        }
    }
}
```

Station tests also shrink the host's own timings through `StationHostOptions` (reconnect delays of 50–200 ms, zero minimum hit length) while keeping the command timeout at five seconds. A test that needs longer than ten seconds passes its own `timeout`; none may fall back to a single fixed `Task.Delay`.


## Continuous Integration

**What it does.** `.github/workflows/ci.yml` runs on every push and pull request to `main`. One job restores, builds (Release) and tests the whole solution on Ubuntu, Windows and macOS in parallel, with `fail-fast` off so one platform's failure does not hide another's:

```
- name: Restore
  run: dotnet restore SdsStudio.slnx

- name: Build
  run: dotnet build SdsStudio.slnx -c Release --no-restore -v minimal

- name: Test
  run: dotnet test SdsStudio.slnx -c Release --no-build -v minimal
```

A second job lint-checks every shell script (`bash -n` and `shellcheck`), builds the Linux `.deb`, **installs it for real** on the runner, checks that the `sds` command runs, that the `sdsstudio` service user exists and is in `dialout`, that the udev rule and desktop entry are in place, runs the one-command setup script in `--dry-run --yes` mode, and finally removes the package and checks the command is gone. (A comment in the CI file still says the Server project will be built "once it lands"; it already has.)


## The Release Pipeline

**What it does.** Pushing a tag such as `v1.2.0` runs `.github/workflows/release.yml`. The version comes from the tag (`v` removed) and is passed to every build as `-p:Version=`, which is also where the update checker's version comes from (Chapter 12).

| Job | Produces |
| --- | --- |
| `build` (matrix of five runtimes) | Portable zips for macOS arm64 and x64, Windows x64, Linux arm64 and x64, via `scripts/publish-all.sh`. |
| `installer-macos` | `SDS Studio.app` and a `.dmg` per architecture (`scripts/make-macos-app.sh`); signed and notarized when Apple secrets exist. |
| `installer-windows` | An NSIS `Setup.exe` (`scripts/make-windows-installer.ps1`); signed by Azure Trusted Signing when configured. |
| `installer-linux` | `.deb` and `.rpm` for x64 and arm64 (`scripts/make-linux-packages.sh`). |
| `release` | `SHA256SUMS.txt` for every file, and a **draft** GitHub release with install instructions. |

Tags containing `-alpha`, `-beta` or `-rc` are marked as pre-releases, which the in-app update check ignores.


### One folder, several apps

`publish-all.sh` publishes the desktop app, the `sds` CLI and (on Linux) `sdsstudio-server` self-contained, each to its own staging folder, then merges them into one folder so they share a single copy of the .NET runtime. If two apps would ship **different** copies of the same file, the merge stops with an error instead of letting one app silently break another:

```
if [[ -e "$dest" ]]; then
  if ! cmp -s "$f" "$dest"; then
    echo "CONFLICT: $rel differs between apps (from '$app')." >&2
    conflicts=$((conflicts + 1))
  fi
```

ReadyToRun precompilation is used only when the target operating system matches the build machine's, a limitation of the cross-compiler; cross-architecture builds on the same OS are fine.


### Linux packages

The packages install everything to `/opt/sdsstudio`, put launchers for `sdsstudio`, `sds` and `sdsstudio-server` in `/usr/bin` (Debian policy reserves `/usr/local` for the administrator), add a desktop menu entry, create a no-login `sdsstudio` system user in `dialout`, and install a udev rule and a systemd unit. Pre-release versions are rewritten with `~` (`1.0.0-beta.1` becomes `1.0.0~beta.1`) so package managers sort them before the release, matching semver. The systemd unit is installed **disabled** and only starts once a config exists; it runs as the service user with basic hardening, but deliberately not `PrivateDevices`, because the server must reach `/dev/ttyACM*`:

```
[Service]
Type=simple
User=sdsstudio
Group=sdsstudio
SupplementaryGroups=dialout
ExecStart=/opt/sdsstudio/sdsstudio-server --config /etc/sdsstudio/server.json
WorkingDirectory=/var/lib/sdsstudio
StateDirectory=sdsstudio
Environment=HOME=/var/lib/sdsstudio
Environment=DOTNET_CLI_TELEMETRY_OPTOUT=1
Restart=on-failure
RestartSec=5

# Hardening. Not PrivateDevices: the server must reach /dev/ttyACM* (USB serial).
NoNewPrivileges=yes
ProtectSystem=full
ProtectHome=yes
PrivateTmp=yes
```

The udev rule matches Uniden's USB vendor id 1965 for **any** product, because Uniden does not publish the SDS100/SDS200 product ids and they are not in the public `usb.ids` list. The rule's comment says how to narrow it once `lsusb` has been run with each radio.


### One-command setup

Following the house installer standard, each platform has a one-command setup script with Enter-to-accept prompts: `scripts/sdsstudio-setup.sh` for Linux and the Pi (piped from `curl` into `sudo bash`), `scripts/setup-macos.sh`, and `scripts/setup-windows.ps1`. The Linux script detects the architecture, downloads the right package and checks it against the release's `SHA256SUMS.txt` (skipping the check, with a warning, if that file cannot be fetched), adds the user to `dialout`, and can set up the station server — port, a random token, USB scanners found automatically, an SDS200 by address — writing `/etc/sdsstudio/server.json` readable only by the service. Because the server refuses to start with no scanners, the script never writes or switches on a config without one: it offers to go back and add a scanner, and otherwise leaves the station unconfigured (an existing `server.json` with no scanners is treated as absent). `--dry-run` shows what it would do without changing anything, and `--yes` accepts every default for unattended installs.

> **Config file name** — The packages, the setup script, the comment on `StationConfigFile` in `SdsStudio.Server/ServerOptions.cs`, and the server's `--help` all use `/etc/sdsstudio/server.json`. There are two examples: `build/linux/server.example.json` (shipped in the packages, the shape the setup writes) and `samples/server.example.json` (every option, with comments). Any file name works with `--config`.


## Dormant Signing

**What it does.** Signing is wired in for Windows and macOS but switches itself on only when credentials exist. With no credentials, the same pipeline produces unsigned output (on macOS, an ad-hoc signature only — `codesign --sign -` in `scripts/make-macos-app.sh` — because Apple Silicon will not run arm64 code with no signature at all) and the release notes tell users the one-time approval to get past the operating system's warning (on macOS 15 and later that is **System Settings → Privacy & Security → Open Anyway**; right-click → Open no longer works).

**Why it was built this way.** Signing certificates and Apple developer accounts are account-level secrets shared by all of the author's apps, not something a repository should hold. Making every signing step self-gating means a fork, a local build or a release before the accounts are set up all still work.

**How it works.** In the release workflow, the Windows step runs only when the account-level variable `AZURE_SIGNING_ACCOUNT` is set; the macOS step runs only when the secret `APPLE_SIGNING_IDENTITY` is set, and then signs every inner binary, the main executable and the bundle (never `--deep`), notarizes, staples, and re-signs the rebuilt `.dmg`. For local Windows builds, `build/sign-windows.ps1` is a shim that delegates to the author's central signer and skips cleanly — with a warning, never a failure — if it is not found or the user is not logged in to Azure:

```
- name: Sign installer (Azure Trusted Signing)
  if: ${{ vars.AZURE_SIGNING_ACCOUNT != '' }}
```

> **Unverified on hardware** — SDS100/SDS200 USB product ids are unpublished, so the udev rule matches any Uniden device; that the radios enumerate as `/dev/ttyACM*` in Serial mode; Windows and macOS installers, `.rpm` installation and signing are verified only in CI or structurally, not on real machines.


## Why It Matters / Design Takeaways

- Fakes at every boundary let nearly the whole application run in tests, on any operating system, with no radio attached.
- Polling helpers with generous deadlines keep the suite reliable under load.
- CI does not stop at "it compiles": it installs the real Linux package and runs the setup script.
- A tag is the single source of the version, from file names to the update check.
- Signing switches on by itself when credentials appear, so nothing in the repository depends on secrets.

> **Maintainer's rule** — Every new boundary gets a fake and a test; every test that waits on a background task polls with a clear message and a 5–10 second deadline; and no signing key, token or password ever goes into the repository.


# 19. Reference

*Glossary, file keywords, remote commands, ports and paths, and the complete "Unverified on hardware" list.*


## What This Is / What It Is For

This chapter gathers the facts you will look up again and again while working on SDS Studio: a glossary, the file keywords and where each is handled, the remote commands and which method sends each, the fixed ports and paths, and the complete "Unverified on hardware" list with what confirming or correcting each item would change.

> **The one-sentence version** — Look things up here; learn why they are the way they are in the chapter cited next to each entry.


## Glossary

Terms are defined in full on first use in each chapter; this is the collected list.

| Term | Meaning |
| --- | --- |
| Access tone / output tone | On a ham repeater, the tone a radio sends to open it (PL, uplink) and the tone the repeater sends (TSQ, downlink). Only the output tone helps a receiver (17). |
| AFS | Agency-Fleet-Subfleet, the EDACS talkgroup notation such as `05-123`. |
| `app_data.cfg` | The scanner's resume-state file; Uniden's specification requires a PC application to delete it after writing program data. |
| Attribution | RepeaterBook's required credit, `RepeaterBookAttribution.Text` (17). |
| Backup-of-record | The copy SDS Studio treats as irreplaceable: the card's lists (backed up before every save) and the SQLite hit log (written before any integration). |
| `BCDx36HP` | The data folder on the card, named after the BCD436HP/BCD536HP models that share the file format. |
| Close Call | A scanner feature that detects strong nearby transmitters. |
| Color code / RAN / NAC | Access codes that pick one user group on a shared DMR, NXDN or P25 channel. |
| Concealment frame | Silence of the right length inserted for lost audio packets so recordings stay in real time. |
| Corridor / sample / leg | The trip planner's band either side of the route, its points every 0.5–2 miles, and a stretch inside one state (16). |
| CSV / RFC 4180 | Comma-separated values, and the document defining their quoting rules. |
| CTCSS / DCS | Sub-audible tone and digital code squelch systems for analog FM. |
| Department | Uniden's word for a group of channels or talkgroups inside a system (`C-Group`/`T-Group`). |
| `EditHistory` | Undo/redo for one favorites list by whole-list text snapshots, up to 100 steps (14). |
| ESN | Electronic Serial Number, from `scanner.inf`; tags card imports (15). |
| FAT time stamp | 32-bit packed date and time used for `audio/user_rec` folder names, written in hexadecimal (15). |
| Favorites list | A user-made collection of systems on the card (`favorites_lists/f_xxxxxx.hpd`). |
| FIPS / SAME | County codes and the weather-alert encoding that uses them. |
| FSA | Forward Sortation Area: a Canadian postal code's first three characters, as stored in the ZIP table (17). |
| FuncTagId | The numeric service type stored in channel records (e.g. 3 = Fire Dispatch). |
| G.711 μ-law | The 8 kHz, 8-bit telephone audio code the SDS200 streams. |
| GSI / PSI | Get / Push Scanner Information: the XML status document. |
| Hamlib / rigctld | The ham-radio control library and its network daemon. |
| Hit | One transmission, from audio open to audio close. |
| HPDB | HomePatrol Database: Uniden's built-in database on the card. |
| `HpdRecord` / sentence | One tab-separated line of a Uniden file. |
| ICS 214 | The Incident Command System's Activity Log form (16). |
| Kerchunk | A very short key-up; hits shorter than half a second are dropped. |
| Lossless round trip | Load then save produces identical bytes. |
| MQTT | A publish/subscribe messaging protocol used by home automation. |
| Multi-state file | `s_000000.hpd` (`StateId=0`, `_MultipleStates`): every system covering more than one state (17). |
| ntfy | A push-notification service driven by HTTP POST. |
| Number tag | A number for jumping straight to a system (Off/0–99) or a channel/talkgroup (Off/0–999) (14). |
| Pre-roll / post-roll | Audio kept from just before and just after a hit in its recording. |
| Profile | The scanner's settings file, `profile.cfg`. |
| Quick-key space | One set of 0–99 quick keys that must not clash: favorites lists, systems in a list, or departments and sites in a system (14). |
| RTSP / RTP / SDP | The audio session control protocol, its media packets, and the stream description. |
| Safety backup | The fresh backup a restore or sync takes first, so it can be undone (15). |
| Sink | A destination for hits (`IHitSink`) or alerts (`IAlertSink`). |
| Snapshot | An immutable copy of one station scanner's state (`ScannerSnapshot`). |
| Statewide marker | `[AreaCounty] CountyId=0` (`HpdbSystem.StatewideCountyId`) (5, 17). |
| Talkgroup / TGID | A virtual channel on a trunked system and its id. |
| Token (RepeaterBook) | A user's own `rbuapp_` key for one approved app; `RepeaterBookToken` (17). |
| Travel list | A favorites list written by the trip planner with LocationControl On (16). |
| Trunked system | A radio system that assigns frequencies on demand via a control channel; it needs sites. |
| Typed view | A class whose properties read and write single columns of an `HpdRecord`. |
| Unit ID / `U_Id` | The id of the individual radio that transmitted. |
| WAL | SQLite's write-ahead logging mode, allowing concurrent readers and a writer. |
| Web Mercator | The square map projection used by OpenStreetMap tiles. |
| ZIP table | `firmware/ZipTable_Vx_xx_xx.dat`, 16-byte records of state, code and center (17). |


## File and Record Keywords

Every keyword is a named constant (usually `Keyword` on the class that handles it). "Raw" means the record is preserved verbatim but has no typed view.

| Keyword | File | Handled by (chapter) |
| --- | --- | --- |
| `TargetModel`, `FormatVersion` | every `.hpd`/`.cfg` | `HpdFile.TargetModel`, `FormatVersion` (2) |
| `Conventional` | favorites list, HPDB state file | `ConventionalSystem` (2, 5) |
| `Trunk` | favorites list, HPDB state file | `TrunkSystem` (2, 5) |
| `C-Group` | favorites list, HPDB state file | `ChannelGroup` (2) |
| `T-Group` | favorites list, HPDB state file | `TalkgroupGroup` (2) |
| `Site` | favorites list, HPDB state file | `Site` (2, 7) |
| `C-Freq` | favorites list, HPDB state file | `ConventionalChannel` (2, 3) |
| `TGID` | favorites list, HPDB state file | `Talkgroup` (2, 3) |
| `T-Freq` | favorites list, HPDB state file | `SiteFrequency` (2) |
| `Rectangle` | favorites list, HPDB state file | Raw; read by `NodeLocation` (5, 7) |
| `UnitIds` | favorites list | `UnitIdRecord`, `UnitIdExport` (10) |
| `BandPlan_*`, `FleetMap`, `AvoidTgids`, `DQKs_Status` | favorites list, HPDB | Raw, kept in position (2); `DQKs_Status` is also read and written by `QuickKeyPlanner` (14) |
| `AreaState`, `AreaCounty` | HPDB state file | `HpdbSystem`; dropped on copy (5) |
| `F-List` | `favorites_lists/f_list.cfg` | `FavoritesListEntry` (2) |
| `DateModified`, `StateInfo`, `CountyInfo` / `County`, `LM`, `LM_Frequency` | `HPDB/hpdb.cfg` | `HpdbCatalog` (5) |
| `Avoid` | `HPDB/s_xxxxxx.avd` | `HpdbAvoidList` (5) |
| `ProductName` | `profile.cfg` | `ProfileConfig.ProductName`, `ScannerModels` (6) |
| `GlobalSetting`, `SearchCommon`, `CloseCall`, `Weather`, `CurrentLocation`, `ClockOption`, `DisplayOption`, `Backlight`, `Battery` | `profile.cfg` | Typed views in `ProfileRecords.cs` (6) |
| `LimitSearch`, `ToneOut`, `WxSameList` | `profile.cfg` (repeating) | `CustomSearchRange`, `ToneOutChannel`, `WxSameGroup` (6) |
| `ServiceType`, `CustomServiceType` | `profile.cfg` | `ServiceTypeFilter` (6) |
| `IfxFreqs`, `AvoidFreqs` | `profile.cfg` | `FrequencyList` (6) |
| `PresetBroadcastScreen`, `CustomBroadcastScreen` | `profile.cfg` | `BroadcastScreen` (6) |
| `ConvDiscovery` | `discvery.cfg` | `ConvDiscoverySession` (6) |
| `TrunkDiscovery` / `DiscoveryTrunk` | `discvery.cfg` | `TrunkDiscoverySession` (6) |
| `Scanner` | `scanner.inf` | `SdCard.ReadScannerInfo` (2) |
| (whole file) | `app_data.cfg` | Deleted by `SdCard` after every write (2, 6) |
| `RunInfo_C`, `RunInfo_T`, `Summary_C_Log`, `Summary_T_Log`, `Detail_C_Log`, `Detail_T_Log` | discovery `summary.log`, `detail.log` | `DiscoveryReader` constants (15) |
| `START_ZIP_TABLE`, `END_ZIP_TABLE` | `firmware/ZipTable_*.dat` | `ZipTable.StartMarker`, `EndMarker` (17) |


## Remote Commands

From the "Command List" sheet of the Remote Command Specification v1.02; constants in `ScannerCommands` (Chapter 8).

| Code | Meaning | Sent by |
| --- | --- | --- |
| `MDL` | Get model | `ScannerClient.GetModelAsync` |
| `VER` | Get firmware version | `GetFirmwareAsync` |
| `KEY` | Push a key | `PressKeyAsync`; station action `key` |
| `QSH` | Quick search hold on a frequency | `QuickSearchHoldAsync` (100 Hz units, assumed) |
| `STS` | Get current status | Constant only |
| `JNT` | Jump to number tag | `JumpNumberTagAsync`; station action `jump` |
| `NXT` / `PRV` | Next / previous | `NextAsync` / `PreviousAsync`; station actions |
| `FQK` / `SQK` / `DQK` | Favorites / system / department quick keys | Constants only |
| `PSI` | Push scanner information | `StartPushAsync` / `StopPushAsync` |
| `GSI` | Get scanner information | `GetScannerInfoAsync`; station polling |
| `GLT` | Get a list | `GetListAsync` |
| `HLD` | Hold — an on/off switch: the same HLD again releases (confirmed on an SDS200) | `HoldAsync`; station actions `hold` and `release`, and `scan` (releases held levels before `JPM`) |
| `AVD` | Avoid / unavoid | `AvoidAsync`; station actions `avoid`, `unavoid` |
| `SVC` | Service type settings | Constant only |
| `JPM` | Jump to a mode | `ScanAsync`, `EnterWaterfallModeAsync`; station action `scan` |
| `DTM` | Date and time | `GetDateTimeAsync` / `SetDateTimeAsync` |
| `LCR` | Location and range | `GetLocationAsync` / `SetLocationAsync` |
| `AST` | Analyze start | `StartCurrentActivityAsync`, `StartLcnMonitorAsync`, `StartLcnFinderAsync`, `StartActivityLogAsync`, `StartSystemStatusAsync`, `StartRfPowerPlotAsync`, `StartBandScopeAsync` |
| `APR` | Analyze pause/resume | `ToggleAnalyzePauseAsync` |
| `URC`, `MNU`, `MSI`, `MSV`, `MSB` | User record and menu commands | Constants only |
| `GST` | Status for the waterfall | `GetWaterfallStatusAsync` |
| `PWF` | Push waterfall FFT | `StartWaterfallPushAsync` / `StopWaterfallPushAsync` |
| `GWF` | Get waterfall FFT | `GetWaterfallFftAsync` |
| `ERR` / `NG` / `OK` | Reply words: unknown command / refused / success | `ScannerResponse.IsError`, `IsOk` |


## Ports, Paths and Defaults

| Item | Value | Defined in |
| --- | --- | --- |
| SDS200 network control | UDP 50536 | `UdpScannerTransport.DefaultPort` |
| SDS200 audio (RTSP) | TCP 554, path `/au:scanner.au` | `ScannerAudio` |
| Station web remote | TCP 8536, bind 0.0.0.0 | `ServerOptions` |
| rigctld | TCP 4532 | `RigctldClient.DefaultPort` |
| MQTT | 1883 (8883 with TLS), base topic `sdsstudio`, discovery prefix `homeassistant` | `MqttOptions` |
| Station GSI poll | 250 ms (minimum 100 ms) | `ScannerConfig` |
| Reconnect backoff (scanner) | 1 s doubling to 30 s; 3 failed polls end a connection | `StationHostOptions` |
| Reconnect backoff (audio) | 2 s doubling to 60 s | `ScannerAudioPlayerOptions` |
| Minimum hit length | 500 ms | `HitLogger`, `StationHostOptions` |
| Settings and secrets | `<app-data>/SdsStudio/settings.json`, `secrets.json` | `SettingsStore` |
| Activity database | `<app-data>/SdsStudio/activity.db` | `ActivitySettings` |
| Alert rules | `<app-data>/SdsStudio/alert-rules.json` | `AlertRuleStore` |
| Map tile cache | `<app-data>/SdsStudio/tiles/<host-hash>/` | `TileStore` |
| Recordings | `<local-app-data>/SdsStudio/Recordings/`; 2 GB, 30 days, 10 min per file | `AudioSettings`, `HitRecorderOptions` |
| Card backups | `SdsStudio_backups/` beside `BCDx36HP`: `favorites_lists_yyyyMMdd_HHmmss[_n]/`, `profile_…[_n].cfg`, `discvery_…[_n].cfg` | `SdCard.BackupRoot`, `CardBackups` |
| Card-import recordings | `<recordings folder>/card-import/<ESN>/<path on card>` | `CardActivityImporter.ImportFolderName` |
| Database age warning | 30 days (0 = never) | `CardCheckSettings.DefaultDatabaseWarningDays` |
| Trip corridor | 10 miles each side; samples 0.5–2 miles; state margin 15 miles | `TripPlanOptions` |
| RepeaterBook API | `https://www.repeaterbook.com/api/export.php`; token header `X-RB-App-Token`; token page `/user/api_apps.php` | `RepeaterBookClient` |
| RepeaterBook back-off | Retry-After honored; else 60 s doubling to 15 min; never retried automatically | `RbBackoff` |
| RepeaterBook token (CLI) | `--token-from-settings`, `SDSSTUDIO_REPEATERBOOK_TOKEN`, or a hidden prompt | `Cli.TokenEnvironmentVariable` |
| ICS 214 PDF | LibreOffice, `HTML (StarWriter)` import, `pdf:writer_pdf_Export`, 2-minute timeout | `LibreOfficePdf` |
| Linux install | `/opt/sdsstudio`; config `/etc/sdsstudio/server.json`; data `/var/lib/sdsstudio` | `scripts/make-linux-packages.sh`, `build/linux/` |

`<app-data>` is `Environment.SpecialFolder.ApplicationData`: `%APPDATA%` on Windows, `~/.config` on Linux, `~/Library/Application Support` on macOS.


## Unverified on Hardware

This is the list from `CLAUDE.md`, grouped by area, with what confirming or correcting each item would change in the code. None of these may be presented as fact until checked against Jim's own SDS100/SDS200 and cards (Phase 4).


### Files and favorites

| Item | If it turns out different |
| --- | --- |
| Column layout of real Sentinel-written `.hpd` files vs. the specification's column order | Adjust column constants in `Nodes.cs`; round-trip safety is unaffected because unknown columns are preserved. |
| Placement of exported `UnitIds` lines (right after the `Trunk` line) | Change `UnitIdExport.InsertIndex`. |
| Unit ID name limit of 64 characters (from the remote-command spec) | Change `UnitIdExport.MaxNameLength`. |


### Remote commands

| Item | If it turns out different |
| --- | --- |
| KEY press-mode letters P/L/H/R (from community tools) | Change `ScannerClient.ModeCode`. |
| `PSI,<ms>` interval argument format | Change `StartPushAsync`/`StopPushAsync` and `PsiStopInterval`. |
| QSH and analyze frequency units (assumed 100 Hz) | Change `QuickSearchHoldAsync` and `AnalyzeParser.FrequencyArgumentUnitHz`. |
| Large GSI replies over UDP: reassembly works, no retransmission | Consider a framer buffer limit or re-request on parse failure. |
| GST field units/formats; GWF/PWF on/off values; FFT value range; whether PWF start/stop is acknowledged; JPM WF_MODE index (`0`); band-scope span/step tables; LCN Finder accuracy digits; activity-log format | Tighten `WaterfallStatus`, `WaterfallFft`, `AnalyzeParser` tables and parsers; replace raw strings with typed values. |
| Hold/next on talkgroups in ID Search mode; the `CCHIT` target; whether serial `ErrorReceived` should force a reconnect | Change `CommandRouter.Locate` and the station's fault handling. |
| Volume/squelch are read-only (no set command in v1.02) | Add set commands if a later spec provides them. |


### Scanner settings

| Item | If it turns out different |
| --- | --- |
| `DisplayOption` column map (highest risk); `Backlight` reserve-column count; `GlobalSetting` columns 15/16 names | Change the column constants in `ProfileRecords.cs` and the validator's rule table. |
| `LimitSearch` `SrchId=` numbering base; 32 tone-out limit | Map `SrchId` to Custom0–9; change `ToneOutChannel.MaxChannels`. |
| `CustomBroadcastScreen` units (assumed Hz); how empty `IfxFreqs`/`AvoidFreqs` slots are written | Change `BroadcastScreenMaxHz` and `FrequencyList.SetSlot`. |
| `SDS200` ProductName string; `DiscoveryTrunk` vs. `TrunkDiscovery`; Battery alert units; new discovery session defaults | Change `ScannerModels.Sds200Name`, `TrunkDiscoverySession.Keyword`, and `DiscoveryConfig` defaults. |


### HomePatrol database

| Item | If it turns out different |
| --- | --- |
| `County` as an alternative to `CountyInfo` (the real card uses `CountyInfo` and the `StateId=17` form) | Drop the alternative read. |
| `LM`/`LM_Frequency` layout | Add typed views for Locate-Me data. |
| `.avd` vs. `*.avoid` naming; department-vs-site avoid rows | Change `AvoidFileName` and `HpdbAvoidList.LevelFor`. |
| Location rules (range 0 = point, 0/blank = no location, Rectangles fallback, no antimeridian boxes); a state-listed system with **no** `[AreaCounty]` treated as statewide (`CountyId=0` is the real marker) | Change `HpdbLocationMatcher` and `HpdbSystem.IsStatewide`. |
| The two ASCII digits after a Canadian FSA in `ZipTable_*.dat` (ignored) | Read them in `ZipTable.Parse` if they turn out to matter. |


### Editing tools

| Item | If it turns out different |
| --- | --- |
| Which quick-key space `[Site]` belongs to (planned with the system's departments) | Change `QuickKeyPlanner.ForDepartments` and add a site space; the planner's scope list follows. |
| Channel/talkgroup number tags unique per system (inferred from the scanner's addressing) | Change the scope in `NumberTags.FindDuplicateChannelTags` and `RenumberChannels`. |
| Alert Light Pattern spelling `Slow Blink`/`Fast Blink` (spec text, no file example) | Change `SpecValues.AlertPatterns`. |
| Service types 5, 10, 18, 19, 27, 28, 35, 36 ("non" on the sheet) refused by bulk edit while `Validator` accepts 1–37/208–218 | Align `BulkEditor.TryNormalize` and `ServiceTypes.IsValidId` with whichever the radio accepts. |
| C-Freq/TGID Alert Tone Off/1–9 vs. the Trunk record's Off/0–9 | Change `SpecValues.AlertTones`. |


### Importers

| Item | If it turns out different |
| --- | --- |
| RadioReference tag id used 1:1 as FuncTagId | Add a mapping table in `RadioReferenceMapper.FuncTagIdFor`. |
| RR NAC tone text (`293 NAC`); LTR TGID layout; NXDN RAN meaning | Change `ToneToAudioOption`, `Tgid` and the conventional-networked mapping. |
| Whether the SDS follows Hytera XPT, Capacity Max, NXDN Type D, LTR MultiNet/Passport | Change `RrSystemTypes.Map` (to Unsupported, or remove the warning). |
| Writing `Sprinter`/`Narrow` band types; reverse DCS polarity (no file column) | Change the site band-type writes; keep the polarity warning. |


### Two radios, backups and the card's own folders

| Item | If it turns out different |
| --- | --- |
| Sync not yet run on Jim's SDS100 card or in either radio; that each radio accepts list files written by the other model unchanged | Add a per-model conversion step in `CardSync.Apply` (today files are copied byte for byte). |
| How a radio handles a favorites-list quick key used twice in `f_list.cfg` (sync only warns) | Make the warning an error, or renumber on sync. |
| Where `LimitSearch`/`ToneOut`/`CloseCall` lines belong when the target `profile.cfg` had none (appended before trailing blank lines) | Change `CardSync.ReplaceSection`. |
| The `f_list.cfg` split: `UserName`/`Quick key`/`NumberTag` sync; LocationControl, Monitor, Startup keys, `S-Qkey_00..99` stay per radio (a design choice) | Change `CardSync.Plan` and its class comment. |
| A restored card not yet checked in a radio; a whole favorites restore deletes lists made since | Change `CardBackups.Restore`. |
| Discovery: TAB-separated lines; the `RunInfo`/`Summary`/`Detail` column orders; channel folder names and tone strings; the trunk folder `_A` suffix; WAV name order; `Color Code=1` vs `ColorCode=1`; the `,L/O` suffix | Change `DiscoveryReader`, `DiscoveryTone` and `CardTimeNames`. |
| Activity-log line format (not in the spec; read as the remote `AST,ACTIVITY_LOG` layout) | Change `ActivityLogReader.ParseLine`. |
| `user_rec` hex folder names (spec example lost a digit; C sample parses base 10); card WAV encoding; what fills `alert/` and `inner_rec/` | Change `CardTimeNames.DecodeHexTimestamp`, `CardRecordings` and the importer's WAV check. |


### Reports and the trip planner

| Item | If it turns out different |
| --- | --- |
| ICS 214: rows per page counted on FEMA's v3.1 PDF; ~95 characters per printed row (estimate); PDF measured only with LibreOffice 24.2 on Linux; HTML checked in WebKit only | Change `Ics214` constants or `LibreOfficePdf` filters. |
| Database changes: matching by names, frequencies and TGIDs; a renamed department/site keeps half its frequencies; "nearby" = inside a site's range circle; applied additions not yet loaded on a radio | Change `HpdbChanges` matching passes and `DbChangeOptions`. |
| Trip planner: no travel list yet scanned on the road; LocationControl On with Quick key Off needing no further setup; location control with unlocated departments; the nearest-ZIP-center state rule and 15-mile margin; real Garmin/phone GPX files | Change `TripHit.ToSelection`, `TravelList.Create`, `TripPlanOptions.StateMarginMiles` or `GpxReader`. |


### RepeaterBook

| Item | If it turns out different |
| --- | --- |
| No live call made: SDS Studio is not yet an approved app, so no token exists | Run the tests' recorded scenarios against the live API once approved. |
| JSON key names (from QDMR, CHIRP and the `repeaterbook` Python package); no NXDN RAN key | Change `RbFields` and `RepeaterBookJson`. |
| `county` value form, city search, tone text forms, "On-air" spelling, error-body shape, whether 429 carries Retry-After, the 60 s → 15 min back-off | Change `RepeaterBookClient.BuildUri`, `RepeaterBookMapper.ParseTone`, `RbBackoff`. |
| ZIP search is a state query filtered by distance; RepeaterBook's terms list nearby-discovery tools as generally not authorized — confirm when applying | Remove or change the ZIP search mode in the window and CLI. |


### Map, audio, alerts, station, rig and installers

| Item | If it turns out different |
| --- | --- |
| How the radio interprets `[Rectangle]` / "Rectangles"; pointer drag/pan/zoom only unit-tested | Change `HpdbLocationMatcher` and map drawing; add UI tests. |
| SDS200 audio community details (packet size, one listener, lockups, 20 s keepalive, silence while squelched, firewall punch, RTP over TCP); Windows/macOS playback; Whisper with a real model; `aplay`/`play` crash not restarted | Adjust `RtspAudioStreamOptions` defaults; add output restart in `ScannerAudioPlayer`. |
| Alerts untested against live ntfy/MQTT; HA config not re-sent on HA restart | Subscribe to HA's birth message and re-publish discovery. |
| SDS100/SDS200 USB product ids; `/dev/ttyACM*` enumeration; Windows/macOS installers, `.rpm` install and signing verified only in CI | Narrow the udev rule; fix packaging scripts as needed. |
| Hamlib has no narrow-FM mode (NFM tunes as FM, default passband) | Pass an explicit passband in `HamlibModes` if wanted. |


## Why It Matters / Design Takeaways

- Keywords, commands and defaults are all named constants, so this chapter is a map from the documentation to the code.
- The unverified list is the project's honesty ledger: it says exactly what is assumed and exactly where to change it.

> **Maintainer's rule** — When an unverified item is confirmed or corrected on real hardware, change the code, update the comment, remove or amend the line in `CLAUDE.md`'s "Unverified on hardware" list, and update this chapter — all in the same commit.
