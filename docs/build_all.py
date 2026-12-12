#!/usr/bin/env python3
"""
Regenerate EVERY published SDS Studio document from its single source of truth.
(KE4CON Engineering Standard — WORKFLOW.md §5 and PRINCIPLES.md P13.)

    Document              Source of truth                          Builder
    --------------------- ---------------------------------------- ------------------------------------
    User Manual           docs/user-manual/chapters/*.json         docs/user-manual/build.py
    Programming Guide     docs/programming-guide/chapters/*.json   docs/programming-guide/build.py
    Installation Guide    docs/installation-guide/chapters/*.json  docs/installation-guide/build.py
    Test checklists       docs/test-checklist/checklist_data.py    docs/test-checklist/build.py
    Change Log            docs/CHANGELOG.md (hand-written; it IS the source — not generated)

Each guide builder writes a Markdown mirror beside its build.py, a .docx in docs/published/, and (unless
skipped) a printable .pdf. The Markdown mirror is the deterministic text the drift guard compares.

Usage:
    python docs/build_all.py            # rebuild everything: guides (.md + .docx + .pdf) and checklists
    python docs/build_all.py --no-pdf   # guides' .md + .docx only; checklists skipped (they are PDF-only)
    python docs/build_all.py --check    # DRIFT GUARD (CI): rebuild each guide's Markdown in place, compare it
                                        # with the committed copy (ignoring the "Generated <date>" line), put
                                        # the committed files back, and FAIL if any differ. Also checks that
                                        # every ★ checklist item still quotes a real CLAUDE.md line. Writes no
                                        # .docx/.pdf into docs/published/.
"""
import os
import re
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, ".."))

GUIDES = [
    ("user-manual", "SdsStudio_User_Manual.md"),
    ("programming-guide", "SdsStudio_Programming_Guide.md"),
    ("installation-guide", "SdsStudio_Installation_Guide.md"),
]
# The mirror's date stamp changes every day; it is not content, so the drift guard ignores it.
GENERATED_LINE = re.compile(r"^\*Generated .* · Markdown is the living source of truth\.\*$", re.M)


def run(args, cwd, env=None):
    print(f"\n=== {os.path.relpath(cwd, REPO)}: {' '.join(args[1:]) or 'build'} ===", flush=True)
    return subprocess.run(args, cwd=cwd, env=env).returncode


def build_guides(env):
    failed = [g for g, _ in GUIDES if run([sys.executable, "build.py"], os.path.join(HERE, g), env) != 0]
    if failed:
        sys.exit("\nBUILD FAILED for: " + ", ".join(failed))


def build_checklists():
    if run([sys.executable, "build.py"], os.path.join(HERE, "test-checklist")) != 0:
        sys.exit("\nBUILD FAILED for: test-checklist")


def check_checklist_stars():
    code = ("import build; build.check_stars(); build.resolve_unverified(); "
            "print('Checklist: every star item quotes a real CLAUDE.md line.')")
    if run([sys.executable, "-c", code], os.path.join(HERE, "test-checklist")) != 0:
        sys.exit("\nCHECKLIST CHECK FAILED: a ★ item's quoted CLAUDE.md line no longer exists "
                 "(docs/test-checklist/checklist_data.py UNVERIFIED).")


def normalize(text):
    return GENERATED_LINE.sub("*Generated <date> · Markdown is the living source of truth.*", text)


def check_drift():
    paths = [os.path.join(HERE, g, md) for g, md in GUIDES]
    committed = {p: open(p, encoding="utf-8").read() for p in paths}
    drifted = []
    with tempfile.TemporaryDirectory() as tmp:
        try:
            for guide, md in GUIDES:
                env = dict(os.environ, GUIDE_NO_PDF="1", GUIDE_OUT=os.path.join(tmp, md[:-3] + ".docx"))
                if run([sys.executable, "build.py"], os.path.join(HERE, guide), env) != 0:
                    sys.exit(f"\nBUILD FAILED for: {guide}")
                path = os.path.join(HERE, guide, md)
                if normalize(open(path, encoding="utf-8").read()) != normalize(committed[path]):
                    drifted.append(os.path.relpath(path, REPO))
        finally:
            for p, text in committed.items():   # never leave a check's rebuild behind
                with open(p, "w", encoding="utf-8") as f:
                    f.write(text)
    check_checklist_stars()
    if drifted:
        sys.exit("\n*** DOCS DRIFT DETECTED ***\n"
                 "These committed Markdown mirrors do not match a fresh rebuild from their chapters:\n  "
                 + "\n  ".join(drifted) +
                 "\nDo NOT hand-edit generated docs. Edit docs/<guide>/chapters/*.json, run\n"
                 "    python docs/build_all.py\n"
                 "and commit the regenerated .md, .docx and .pdf in the SAME commit as the source change.")
    print("\nNo docs drift: every generated Markdown mirror matches its chapters.")
    screenshot_report()


def screenshot_report():
    """Lists missing, not-yet-scripted and owner (LIVE/PHOTO) pictures — information, never a failure
    (KE4CON Engineering Standard 1.3.2, "Screenshots"). Retake pictures with docs/screenshots/capture.py."""
    print()
    run([sys.executable, os.path.join("screenshots", "capture.py"), "--report"], HERE)


def main():
    args = set(sys.argv[1:])
    if "--check" in args:
        check_drift()
    elif "--no-pdf" in args:
        build_guides(dict(os.environ, GUIDE_NO_PDF="1"))
        print("\nGuides built (.md + .docx). PDFs and checklists skipped (--no-pdf).")
    else:
        build_guides(dict(os.environ))
        build_checklists()
        print("\nAll documents built.")
        screenshot_report()


if __name__ == "__main__":
    main()
