# Development Workflow

*KE4CON Engineering Standard v1.1.1 — how work moves from an idea to a release.*

> **In a nutshell.** Start every session by reading CLAUDE.md, then building and testing. Work on a branch,
> one piece per pull request. CI must be green on Windows, macOS and Linux before merging. Update the docs,
> the checklist and the changelog in the same PR. Releases are built from tags by CI.

---

## 1 · Session start checklist (every session, every project)

1. Read the project's `CLAUDE.md` (it imports this standard).
2. **Build and run the whole test suite before changing anything.** Never assume an earlier session left
   the files intact.
3. Confirm which phase is active, and that the layer you are about to touch belongs to it.
4. Do not refactor other layers unless the current phase requires it.
5. Check for open pull requests and unpushed branches from earlier sessions before starting new work.
6. When completing a phase: update the user documentation, the test checklist and the changelog in the
   same commit.
7. For any platform-specific service, grep every construction site of the type being replaced.
8. For tests that relay through background tasks or real sockets: the `SerialIo` collection, generous
   timeouts or polling (QA.md).
9. Before committing: read the message back against `git diff --cached --stat`.
10. After writing any large file: check its size and line count, and read its start and its end.

Projects add their own stack-specific items (for .NET: STACK-DOTNET.md's checklist).

## 2 · Planning: phases and the backlog

- **Phases** are listed in CLAUDE.md in build order, each with its status and date (AUDIT-TRAIL.md, §6).
  Build in that order; do not start a later phase without an explicit go.
- **Possible future features** live in a separate backlog section headed *"NOT scheduled — do not build
  without an explicit go"*. Ideas go there, not into code.
- **Large features** are planned as a numbered sequence of PRs, foundations first (PRINCIPLES.md, P1).
- **A user-interface redesign** starts with the owner's input and a mockup, never on assumption.

## 3 · Branches and pull requests

1. Branch from the latest `main`: `phase4/sds200-hardware`, `feat/repeaterbook`, `docs/…`, `fix/…`.
2. Commit in logical steps. Run the fast checks on what you changed before each push.
3. Open the PR as a **draft**, with the description format in AUDIT-TRAIL.md (§5).
4. CI must be green on the **current head**. A red CI is fixed at its root cause — never by skipping a test,
   pushing an empty commit, or closing and reopening the PR.
5. Answer review comments; fix the small ones; propose (do not push) the large ones.
6. Mark ready, merge with a merge commit, delete the branch. Then pull `main` on every computer you work on.
7. A merged PR is finished. Follow-up work is a new branch from the latest `main` and a new PR.

## 4 · Continuous integration (CI)

Every project's `.github/workflows/ci.yml` runs on every push to `main` and every PR:

| Job | Does |
|---|---|
| Build and test | On Windows, macOS **and** Linux: restore, build (zero warnings), full test suite. |
| Docs drift guard | `python docs/build_all.py --check` — fails if a generated document differs from its source. |
| Package smoke test | Builds and installs the Linux package (or equivalent) and starts the program. |
| Standard check | Warns (never fails) when the project's copy of this standard is behind (`templates/standard-check.yml`). |

`release.yml` builds installers for every supported platform from a version tag (`v1.2.3`) and attaches
them to a GitHub release, **signed** on Windows (Azure Trusted Signing) and signed + notarized on macOS
(Apple Developer ID) from account-level GitHub secrets. The sign steps are credential-gated, so the same
workflow still builds unsigned output if signing is ever unavailable. See DISTRIBUTION.md.

## 5 · The documentation pipeline

- **Source-of-truth manifest.** CLAUDE.md lists every published document, its one source, and the
  command that regenerates it. Published `.docx`/`.pdf` and generated `.md` mirrors are **never
  hand-edited**:

  | Published | Source | Regenerate |
  |---|---|---|
  | `docs/published/<Project>_User_Manual.docx` / `.pdf` + Markdown mirror | `docs/user-manual/chapters/*.json` | `python docs/build_all.py` |
  | `docs/published/<Project>_Programming_Guide.docx` / `.pdf` + mirror | `docs/programming-guide/chapters/*.json` | `python docs/build_all.py` |
  | `docs/published/<Project>_Installation_Guide.docx` / `.pdf` + mirror | `docs/installation-guide/chapters/*.json` | `python docs/build_all.py` |
  | `docs/published/<Project>_Changelog.docx` / `.pdf` | `docs/CHANGELOG.md` (hand-written; it *is* the source) | `python docs/build_all.py` |
  | `docs/published/<Project>_Test_Checklist_*.pdf` | `docs/test-checklist/checklist_data.py` | `python docs/test-checklist/build.py` |

- **One command** rebuilds everything: `python docs/build_all.py` (`--no-pdf` to skip PDFs,
  `--check` for the drift guard).
- **PDFs** are built on Windows with Microsoft Word (so the Contents page gets real page numbers), else
  LibreOffice. Rebuild all guides with the same engine. Commit each `.pdf` with its `.docx`.
- **The drift guard** checks only the deterministic Markdown mirrors, **ignoring volatile lines such as a
  "Generated <date>" stamp** (a plain `git diff` fails every day); `.docx`/`.pdf` are byte-for-byte
  non-deterministic and are rebuilt locally as release artifacts. `templates/build_all.py` implements this:
  it rebuilds each mirror, compares with the date line masked, and restores the committed files.
- **Hardware test checklist**: printable, one PDF per operating system plus a combined one, updated in the
  same PR whenever a feature, label, message, command or install step changes. ★ items stay in step with
  the Unverified list (AUDIT-TRAIL.md, §3).
- DOCUMENTATION.md sets the audience, voice and depth of every guide.

## 6 · Hardware verification sessions

1. Print (or open) the project's test checklist for the operating system in use.
2. Copy the device's data first (for example the radio's SD card) and keep the copy outside the repository.
3. Record the device, firmware, computer and operating system at the top of the session.
4. Work the ★ items. Capture real replies verbatim.
5. In the same PR: move confirmed lines to Verified, fix anything disproved (with a regression test), add a
   findings-ledger entry and a changelog entry.

## 7 · Working safely on each computer

- **Windows (primary).** Scroll to the bottom of a large code block before clicking Copy — a block copied
  before it has fully scrolled into view can arrive incomplete. If a whole-file paste does not verifiably
  land, use File → New File → Save As instead of re-pasting into the same tab.
- **macOS.** Do not rely on VS Code's Select All + Delete to clear a file. Write files from the terminal
  (`cat > file <<'EOF' … EOF`, or `sed -i '' 's/old/new/'` — note the empty `''` that BSD sed needs), in
  **small** chunks. If a heredoc sits at a `>` prompt, press Ctrl+C, check nothing partial was written, and
  retry with a smaller chunk.
- **Everywhere.** After a paste, confirm it landed in the intended file (`grep`/`findstr` for a line
  you expect). After a large write, check line count and both ends (PRINCIPLES.md, P11).
- **Antivirus** (for example Norton) may pause a freshly built program the first time it runs. That is
  expected for a new build; if it *blocks* or *quarantines* a file inside the project, stop and check what
  it named before allowing it.

## 8 · Keeping CLAUDE.md healthy

CLAUDE.md is the project's memory. Keep, in this order: project identity and scope decision; core design
principle(s) specific to the project; architecture layers; coding standards (beyond this standard);
feature phases with status; Verified / Unverified lists; decision records; package list; what NOT to do;
key references; related projects; deployment targets. History that no longer guides decisions moves to
the changelog.
