# KE4CON Engineering Standard — Change Log

Every change to the standard, newest first. Each entry gives the version, the date, what changed and
why, and the pull request.

---

## 1.0.1 — 2026-12-12

### Rules made project-neutral (patch: wording only — no rule changed)

Jim asked that nothing specific to one project travel to others through the standard. Every rule's
reason and examples are now written in general terms; the rules themselves are unchanged. Removed from
inside the rules: IcomRigControl's scope-span command, QSO log, `NAudioPlayer`, Concentus/PdfPig and
Whisper.net package names; SDS Studio's SD card, SDS200 and hold/scan specifics (in PRINCIPLES.md,
STACK-DOTNET.md, QA.md, AUDIT-TRAIL.md's examples, and the printable guide's sample line).

For the record (provenance lives here, not in the rules): P1, P2, P11, P12, the version decisions, the
settings-window and platform-construction lessons, and the test-reliability rules were learned on
**IcomRigControl** (2026-08 to 2026-12); P5's "resume did not release a hold", the second
test-reliability case, and P3/P4's scope and backup examples on **SDS Studio** (2026-10 to 2026-11).
CLAUDE.md's "General rules only" rule now says exactly this. Printable guide rebuilt.

## 1.0.0 — 2026-12-12

### First version

Distilled from IcomRigControl's CLAUDE.md and audit catalog (August–December 2026) and SDS Studio's
CLAUDE.md (October–November 2026), with each rule rewritten to apply to any project:

- **ESSENTIALS.md** — the one-page summary that projects import into CLAUDE.md (Claude Code loads imported
  files in full every session, so the full documents are read on demand instead).
- **PRINCIPLES.md** — 16 engineering and design principles, each with its reason and the incident it came
  from: foundations first ("Rule #1"), never guess, only claim what you can test, backup of record, the
  honesty gate, fail safe, layers, gated side effects, secure by default, every bug gets a test, trust
  evidence, decision records, one source of truth, ask before redesign, lean dependencies, respect others'
  work.
- **QA.md** — the quality gates, the test-reliability rules (the `SerialIo` collection, inject-after-request),
  and IcomRigControl's 12-method audit catalog, made project-neutral.
- **AUDIT-TRAIL.md** — the five records every project keeps: changelog, findings ledger,
  Verified/Unverified lists, decision records, and git history.
- **WORKFLOW.md** — session start, phases and backlog, branches and PRs, CI, the docs pipeline and its
  source-of-truth manifest, hardware verification sessions, per-computer safety notes.
- **DOCUMENTATION.md** — the house documentation and installer standards (unchanged from the projects).
- **STACK-DOTNET.md** — the .NET/Avalonia rules and version decisions.
- **ADOPTION.md** — adoption tiers, the adoption PR, the register of all 17 KE4CON repositories, and
  **how the standard grows**: a project's new test procedure, audit method or rule is used locally,
  listed as a candidate in its findings ledger, then promoted here (next M/P number, minor version).
- **guides/How_To_Add_To_The_Standard.pdf** — a printable, step-by-step guide (with the exact words to say
  to Claude) for adding something new to the standard and syncing it into every project; built from the
  `.md` beside it by `scripts/build_guides.py`.
- **templates/** and **scripts/sync_standard.py** — the files a project needs to adopt.

To confirm: the wording of "Rule #1" (P1) is reconstructed from how IcomRigControl's notes use it; the
original lives in earlier session notes that were not available.
