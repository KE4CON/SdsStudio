# Engineering and Design Principles

*KE4CON Engineering Standard v1.0.1 — the standing rules every decision follows.*

> **In a nutshell.** Foundations first, one piece at a time. Never guess. Only claim what you can test.
> Protect the user's data. Be honest about what is not yet confirmed. Fail safe. Keep the layers apart.
> Write every decision down with its reason.

Each principle says **what** it is, **why** it exists (usually a real incident), and **how** to apply it.
Projects may add principles of their own; they may not weaken these.

---

## P1 · Foundations first, one piece per pull request ("Rule #1")

**What.** Build the base a feature stands on before the feature itself, and land each piece as its own
pull request (PR), in order: the engine or API first (no visible change), then the screens that use it,
then the polish.

**Why.** Building on an unvalidated core means reworking it twice. Small, ordered PRs are each reviewable,
each testable, and each easy to undo. It is called "Rule #1" because every multi-part feature — a
redesigned main window, a new menu structure, a new integration — has followed it.

**How.**
- Plan a large feature as a numbered sequence of PRs before writing code. Say which PR is which.
- A structural change (a new menu bar, a new layer, a new shared API) lands *before* the features that
  depend on it.
- Never mix a refactor and a behavior change in one PR.
- Build phases in the order the project's CLAUDE.md lists them. Do not jump ahead without an explicit go.

## P2 · Never guess — ground every value in the primary source

**What.** Every protocol byte, file column, unit, scale and default comes from the authoritative
specification (the manufacturer's manual, the published file format, the RFC). Where the specification
is silent, ambiguous or garbled, say so — in a code comment **and** in the project's "Unverified" list.

**Why.** Guesses look exactly like facts in code. A protocol command was once written from memory
instead of from the manual — it would never have worked on the real device — and even its first fix got
a field's length wrong (3 bytes instead of 6), caught only by rendering the manual's diagram at high zoom
and counting the bytes.

**How.**
- Read the real document. For a diagram or table, render the page and read it — do not work from memory
  or a summary. Count the bytes.
- Cite the source (document, version, page or sheet) next to the constant.
- Name every magic number and command string as a constant.
- When two sources disagree, record both and which one you followed.
- A community library or forum post is evidence, not proof: label it "community" until confirmed.

## P3 · Only claim what you can test

**What.** Support only the hardware, platforms and integrations you can actually test. Code may *tolerate*
more, but no document, screen or release note may *claim* it.

**Why.** An untested claim becomes a support promise you cannot keep. Supporting only the devices you
own — even when a file format or protocol also covers a sibling model — keeps every claim honest.

**How.** Write the scope decision into CLAUDE.md, mark it LOCKED with the date, and list what is
deliberately excluded and why.

## P4 · Protect the user's data — backup of record

**What.** The user's own data (a logbook, a radio's programming card, an incident record) is sacred. The
program keeps its own local record first; everything else is a best-effort extra.

**Why.** EMCOMM discipline: when the network, the cloud service or the other program fails, the operator
still has a complete record — the local log is written first, a device's storage is backed up before every
write, and no upload, alert or bridge can stop either.

**How.**
- Back up before every write to user data. Keep the backup outside the folder the device reads.
- File formats you edit round-trip **losslessly**: an unedited file comes back byte-for-byte; unknown
  records and fields are kept as-is, in place.
- No integration (sync, upload, push alert, bridge) may be a dependency that stops the local record.
- Validation errors block saving; warnings never do.

## P5 · Be honest about what is verified — the honesty gate

**What.** Every project keeps two lists in its CLAUDE.md: **Verified** (confirmed on real hardware or real
data, with date, version and machine) and **Unverified** (built from the specification but not yet
confirmed). Anything on the Unverified list is never presented as fact — not in code comments, not in the
manual, not in the user interface.

**Why.** A feature that *sends* the right bytes is not the same as one that *works*. The gap between them
is where field failures live. (A "resume" command was assumed, from the specification, to release a hold;
on the real device it did not.)

**How.**
- A control or feature that is not hardware-confirmed says so where the user sees it.
- When something is confirmed, move its line from Unverified to Verified, with the evidence.
- When something is disproved, fix it, add a regression test, and record what the hardware actually did.
- The hardware test checklist marks every Unverified item (★) so a test session closes them.

## P6 · Fail safe — never crash the main loop

**What.** Background work, network calls and integrations catch their own errors, record them, and show
them in the status line. They never throw back into the polling loop, the event dispatcher or the user
interface thread.

**Why.** One flaky web service must not stop the radio from being controlled or the log from being
written.

**How.**
- Network-calling services never throw to their caller's loop; they return a result or record an error.
- Never swallow an exception silently — log it and surface it.
- Use cancellation tokens on every asynchronous path; never block with sleeps.

## P7 · Keep the layers apart

**What.** Each project defines its layers (for example: protocol → model → services → user interface) and
code never reaches across them. The user interface never speaks the wire protocol or parses files itself.

**Why.** Layers are what make the code testable with fakes, portable to a headless server, and
understandable a year later.

**How.** Write the layer list into CLAUDE.md. All device I/O goes through an interface that tests can fake.
Do not refactor another layer unless the current phase requires it.

## P8 · Real-world side effects need a deliberate, gated path

**What.** Anything that acts on the world — keying a transmitter, writing to a radio, sending a message,
deleting a file — goes through one explicit, guarded path. Test, exercise and replay modes can never
perform the real action.

**Why.** Software that can key a transmitter is safety-critical. Nothing should transmit unintentionally,
or as an unidentified station.

**How.** Identify every side-effect path in the project's audit hooks. Confirm actions that cannot be
undone. Audit these paths first (QA.md, M6).

## P9 · Secure by default

**What.** Secrets never go in source control. Network services listen only on a trusted LAN or VPN,
require a non-empty token, and fail closed.

**How.** User settings and secrets live in the operating system's per-user app-data folder, never beside
the program and never in the repository. Never run a remote-control server with an empty token. Never
forward its port to the internet.

## P10 · Every bug gets a regression test

**What.** Before moving on from any bug — found by an audit, a user or the hardware — write a test that
fails without the fix and passes with it.

**Why.** A fix without a test can silently come back. This one habit is what makes the bug count go down
and stay down. (See QA.md, "The one rule".)

## P11 · Trust evidence, not memory

**What.** Never assume an earlier session left things intact. Build and test before changing anything.
After any large write, check the file's size and line count against expectation and read both its start
and its end.

**Why.** A user manual was once found on GitHub silently truncated to 86 lines, missing its whole first
half, for an unknown time — every check had searched for a keyword deep in the file, never its length or
its first line.

## P12 · Write every decision down, with its reason and its trigger to revisit

**What.** A decision that took research (which framework version, which library, which design) is recorded
in CLAUDE.md as **DECIDED (date)**, with the findings, the choice, and the specific new evidence that would
reopen it.

**Why.** Without the reason, the same question is researched again every few months, and sometimes
answered differently. (Examples: the framework-version decisions in STACK-DOTNET.md.)

**How.** Use the decision-record format in AUDIT-TRAIL.md. "Do not revisit without new evidence" means
exactly that.

## P13 · One source of truth for every generated file

**What.** Every published document or generated file is built from exactly one source and is never edited
by hand. A drift check in CI proves the published copy matches its source.

**How.** Keep a source-of-truth manifest (WORKFLOW.md). Edit the source, then regenerate.

## P14 · Ask before redesigning; build in phase order

**What.** Do not start a user-interface redesign, a new phase, or a backlog item without the owner's
explicit go. Clarify direction with a mockup first.

**Why.** The owner decides what the product is. A "Possible future features" list is a parking lot, not a
plan.

## P15 · Lean, portable dependencies

**What.** List a package in CLAUDE.md (with version and reason) *before* adding it. Prefer fully managed,
cross-platform libraries that run on Windows, macOS, Linux and the Raspberry Pi. Pin around known
vulnerabilities, and do not remove a pin until the fix is confirmed upstream.

**Why.** Every dependency is code you did not write and must keep secure. A native-only library quietly
drops a platform.

## P16 · Respect other people's work

**What.** Do not reproduce copyrighted product photography or redistribute a manufacturer's data files.
Credit and license-check any borrowed code or test data (for GPL projects: compatible licenses only).
Read the data from the user's own device instead of bundling it.
