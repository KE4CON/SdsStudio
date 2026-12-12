# Documentation and Installer Standards

*KE4CON Engineering Standard v1.0.0 — applies to **every** user-facing document (installation guide, user
manual, programming guide, README) and **every** installer or setup script, in every project.*

> **In a nutshell.** Write for a busy, non-technical reader who copies commands literally. Spell out every
> click and say what they will see. Lead with a short summary. Automate installs with a one-command setup
> script. Every project ships an Installation Guide, a User Manual and a Programming Guide, generated from
> per-chapter JSON in the navy-and-gold house style, as both .docx and printable .pdf.

### Audience & voice
- Assume a **lazy, non-technical reader**: does the least effort, won't read ahead, copy-pastes literally.
- **Plain, simple, layman's language**; short sentences. Detailed but easy to follow.
- **Spell out every step and click**; name the exact button/menu/field label. Say **what the reader will see** after each action.
- **Front-load a short "In a nutshell" / "Quick version" summary** at the top of each document and each chapter, so a skimmer still succeeds.
- **Define every acronym in full on first use** — e.g. "Application Programming Interface (API)" — then use the short form.
- **Never use a placeholder a reader might type literally** (e.g. `SERVER-IP`). Tell them to substitute their real value and give a concrete example.
- **Anticipate common errors** and say exactly what to do about each.
- **Length is not a concern — thoroughness is.** Never trade completeness for brevity.
- **American English spelling** (color, center, meters).

### User manuals — depth standard (the APRS-Command User Manual is the benchmark)
- Roughly **1,500–1,800 words and ~33 content blocks per chapter**.
- **Name every UI element exactly**; **tabulate every field / column / option** with a plain-language "what it means".
- Use sub-sections for variations/edge cases; **end every feature chapter with a Troubleshooting section** (symptom → fix).
- Include dedicated **reference chapters**: Troubleshooting & FAQ, Glossary, Keyboard Shortcuts, Menu/Navigation Reference (and Licenses & Credits where relevant).
- **Ground every step in the real application UI / source** — read the actual screens; never guess a label.

### Installation guides — standard (the OpenTrack Installation Guide is the model)
- Lead with a short **"In a nutshell"** summary of the whole install (download → run → answer prompts → done).
- **Spell out every click**, name exact buttons/menus, and say **what the reader will see** after each step.
- **Automate first:** the primary path is a **one-command setup script** with **interactive prompts** (Enter accepts each default); keep by-hand steps only as a clearly-marked fallback.
- Never use a literal placeholder (e.g. `SERVER-IP`) in a step — tell the reader to use their real value with a concrete example (`http://192.168.1.50:5035`).
- Remove tricks that cause failures (e.g. "drag the folder into the window" instead of typing a path); use the real folder/file names.
- Cover **every operating system** the product supports (e.g. Windows and macOS), each spelled out.
- End with a **Troubleshooting** section (symptom → fix) and a backups / keeping-it-running note where relevant.

### Programming guides — standard (the APRS-Command / OpenTrack Programming Guide is the model)
- A developer / maintainer book that explains **how AND why** the code works — plain enough for a curious non-programmer to follow, deep enough for a maintainer.
- Every section answers **What it does → Why it was built this way → How it works**.
- **Define jargon inline** with a "Jargon, in plain words" callout; open each chapter with a "What This Is / What It Is For" and a one-sentence-version callout; close with "Why It Matters / Design Takeaways" and a **maintainer's rule** callout.
- **Ground every claim in the real source** — read the actual files and quote exact code excerpts; never invent class names, methods, or paths.
- Built on the same per-chapter-JSON pipeline (Markdown is the living source of truth). No screenshots — it is a code book.

### Installers / setup
- **Automate as much as possible**: a **one-command setup script** with **interactive prompts** whose defaults are accepted by pressing **Enter**. The fewer chances to fail installing, the better.

### House doc pipeline
- Navy + gold python-docx house style (`style.py`). **Markdown is the living source of truth**; the styled `.docx` / PDF is generated from **per-chapter JSON** (`chapters/*.json` + a `build.py`) — the same pipeline as the APRS-Command manual and the OpenTrack guides.
- Each project ships three core documents: **Installation Guide, User Manual, Programming Guide.**
- **Every guide is published as both .docx and a printable .pdf** in `docs/published/` (Jim prints
  them — 2026-10-18). Each `build.py` writes the PDF automatically through
  `docs/docs_generators/make_pdf.py`, which fills in the Contents page with real page numbers (a
  plain `soffice --convert-to pdf` leaves it empty). Engine (2026-11-08): **Microsoft Word on
  Windows** when installed (`word_pdf.ps1` — never saves the .docx; always `Quit([ref]0)`), else
  LibreOffice over UNO; `PDF_ENGINE=word|libreoffice` overrides. Word's page breaks differ from
  LibreOffice's, so rebuild all three guides with the same engine. Rebuild all PDFs with
  `python docs/docs_generators/make_pdf.py`. Commit the .pdf with its .docx, always together.
- **Hardware test checklist** (`docs/test-checklist/`), for any project that talks to hardware: printable
  test sheets, one PDF per supported operating system plus a combined one, in
  `docs/published/<Project>_Test_Checklist_*.pdf`. The items live in `checklist_data.py`;
  `python docs/test-checklist/build.py` prints them to PDF with headless Chromium via Playwright — on
  Windows the installed Microsoft Edge, so only `pip install playwright` is needed (no browser download);
  `CHECKLIST_BROWSER=msedge|chrome|chromium` overrides. **Update the checklist in the same commit whenever
  a feature, UI label, message, command or install step changes**, and keep its ★ items in step with the
  project's "Unverified on hardware" list in CLAUDE.md (AUDIT-TRAIL.md, §3) — the build fails if a ★ item's
  quoted CLAUDE.md line no longer exists (move settled lines to "Verified", then drop the ★).
- **Every guide is published as both .docx and a printable .pdf** — see WORKFLOW.md §5 for the one
  rebuild command (`python docs/build_all.py`) and the drift guard.
