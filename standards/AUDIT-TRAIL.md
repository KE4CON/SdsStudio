# Audit Trail

*KE4CON Engineering Standard v1.0.0 — the written record every project keeps.*

> **In a nutshell.** Five records, kept current in the same pull request as the work: a **changelog**
> (what changed, when, which PR), a **findings ledger** (what audits and testing found, and what happened
> to each finding), **Verified / Unverified lists** (what is confirmed on real hardware and what is not),
> **decision records** (what was decided, why, and what would reopen it), and **git history** with honest
> commit messages and PR descriptions. Anyone — including a future you, or an AI assistant starting cold —
> can answer "what happened and why?" without asking.

---

## 1 · The changelog — `docs/CHANGELOG.md`

A running diary of changes, **newest first**, in plain language a user can follow.

```markdown
## 2026-11-29

### Hold release fixed — "scan" never released a hold (PR #2)

On the real SDS200, sending "scan" left the system and department held. Release now
re-sends the hold command (the radio treats it as an on/off switch), and Resume scan
releases every held level first. Confirmed on the radio the same night.
```

Rules:
- One `##` heading per date, one `###` per change, ending with the PR number.
- Say **what changed for the user and why** — not a list of files.
- Written in the same PR as the change. The changelog is itself a source document: it is published with
  the other guides (`build_all.py`) but never generated from anything else.
- A project adopting the standard starts its changelog with a short summary of its history so far.

## 2 · The findings ledger — `docs/internal/audit/FINDINGS.md`

The record of every audit and test session. It starts with the project's **audit hooks** (build and test
commands, parsers, reference oracles, concurrency hot spots, side-effect paths) so any method in QA.md can
be run without rediscovering them. Then one entry per session, newest first:

```markdown
### 2026-11-29 — M12 Real-endpoint (Jim's SDS200, firmware 1.27.00, front USB = COM6)
Scope: the KEY, PSI, QSH, HLD and JPM commands only.
- ☑ "scan" (JPM) did not release holds — fixed: release re-sends HLD (PR #2). Test: StationHostTests.Scan_releases_every_held_level…
- ☐ How long press (L) and hold (H) differ from press (P) — open; Func looks the same for all three.
```

Status marks: ☑ fixed · ◐ partial · ☐ open · ⏸ won't-fix (with the reason). Every ☑ names its regression
test. Every deferred item says why. Template: `templates/FINDINGS-LEDGER.md`.

## 3 · Verified and Unverified lists — in `CLAUDE.md`

The honesty gate (PRINCIPLES.md, P5) made concrete.

- **Verified on real hardware / real data** — one section per test session, headed with the **date, the
  device and its firmware, the computer and operating system**. Each line says what was sent, what came
  back, and what that proves. Quote real replies.
- **Unverified on hardware** — everything built from a specification but not yet confirmed, grouped by
  feature. Each line says where the value came from (spec page, community source, inference).
- Moving a line from Unverified to Verified happens in the same PR that records the evidence.
- The hardware test checklist marks each Unverified item with ★ and quotes its CLAUDE.md line; its build
  fails if that line no longer exists, so the two lists can never silently drift apart.

## 4 · Decision records — in `CLAUDE.md`

For any choice that took research. Format:

```markdown
## .NET Version Decision (DECIDED 2026-12-02 — do not revisit without new evidence)
FINDINGS: .NET 11 is short-term support and ends the same month as .NET 10 LTS.
DECISION: stay on .NET 10 LTS; move straight to .NET 12 LTS.
REVISIT WHEN: a dependency requires .NET 11, or .NET 12 LTS ships.
BEFORE CHANGING: confirm Avalonia supports it; retarget on a branch; full suite; update CI and installers.
```

Also recorded the same way: **scope decisions** (LOCKED, with date), **package choices** (the NuGet list,
with the reason for each), and **features deliberately excluded**.

## 5 · Git history, commits and pull requests

- **One logical change per commit and per PR** (PRINCIPLES.md, P1).
- **Commit message**: a short summary line naming the area ("Phase 4: …", "Docs: …", "CLI: …"), a blank
  line, then *what* changed and *why* — the root cause for a bug fix. **Read it back against
  `git diff --cached --stat` before committing — every time.**
- **PR description**: Summary · What changed · Testing (commands run, counts, hardware checks) · Not
  covered. State plainly what was *not* tested.
- **Merge with a merge commit**, not squash, so each step of a multi-PR feature stays in the history.
  Delete the branch after merging.
- **AI-assisted work is labeled.** Commits and PRs made with Claude carry its attribution lines, and the
  PR links the session that produced it.
- **Never rewrite published history** (no force-push to `main` or to someone else's branch).

## 6 · Phase status — in `CLAUDE.md`

Each phase line carries its state and date: `IN PROGRESS 2026-10-18` → `COMPLETE 2026-11-08 (1,257 tests)`,
with what closed it out and what is still to do. A phase is not COMPLETE until its user documentation and
changelog are updated in the same commit.
