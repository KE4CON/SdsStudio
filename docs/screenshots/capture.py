#!/usr/bin/env python3
"""
Retake the guide pictures from the real SDS Studio program (KE4CON Engineering Standard 1.3.2,
DOCUMENTATION.md "Screenshots").

    python docs/screenshots/capture.py                  # retake every AUTO picture that has a scene
    python docs/screenshots/capture.py database.png     # retake just these
    python docs/screenshots/capture.py --report         # list missing, not-yet-scripted and LIVE pictures
    python docs/screenshots/capture.py --list           # write docs/internal/SCREENSHOT_SHOTLIST.md

The list of pictures is docs/internal/screenshots/shotlist.json (the one source). Each AUTO row with a
"scene" is made by starting the program in its developer-only screenshot mode
(SdsStudio.Desktop/Preview/ScreenshotMode.cs) on a COPY of the synthetic test card
(SdsStudio.Tests/Fixtures/CardFolders — no real card data) and a throw-away settings folder, so your own
settings, cards and logs are never touched. On Linux without a display it runs under Xvfb (xvfb-run);
on Windows and macOS it opens the window on screen for a few seconds per picture.

Pictures keep the window size and scale in shotlist.json (1300x880 at 1) because the guides crop and
blank parts of them by pixel position. Needs the .NET 10 SDK; pure Python standard library otherwise.
"""
import json
import os
import platform
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
SHOTS_DIR = os.path.join(REPO, "docs", "internal", "screenshots")
SHOTLIST = os.path.join(SHOTS_DIR, "shotlist.json")
SHOTLIST_MD = os.path.join(REPO, "docs", "internal", "SCREENSHOT_SHOTLIST.md")
DESKTOP = os.path.join(REPO, "SdsStudio.Desktop")
DLL = os.path.join(DESKTOP, "bin", "Release", "net10.0", "SdsStudio.dll")

# Folders the synthetic card needs that git cannot store (empty) — the same list as
# SdsStudio.Tests/Support/CardFolderFixture.EmptyFolders.
EMPTY_FOLDERS = [
    "discovery/Conventional/Session0001_Run0001/25000000_AM_None",
    "discovery/Conventional/Session0001_Run0001/154415000_NFM_D023",
    "discovery/Conventional/Session0001_Run0001/notafrequency",
    "discovery/Trunk/Session0002_Run0001/65535_A",
]


def load():
    with open(SHOTLIST, encoding="utf-8") as f:
        return json.load(f)


def card_root():
    """A plainly named place for the card copy, because its path shows in some pictures."""
    if platform.system() == "Windows":
        return os.path.join(os.environ.get("SystemDrive", "C:") + os.sep, "SdsStudioShots")
    return os.path.join(tempfile.gettempdir(), "SdsStudioShots")


def prepare_card(doc):
    root = os.path.join(card_root(), "Scanner card")
    if os.path.isdir(root):
        shutil.rmtree(root)
    shutil.copytree(os.path.join(REPO, doc["card"]), root)
    for rel in EMPTY_FOLDERS:
        os.makedirs(os.path.join(root, "BCDx36HP", *rel.split("/")), exist_ok=True)
    for target, source in doc.get("card_extra_files", {}).items():   # files the fixture card lacks (profile.cfg …)
        shutil.copyfile(os.path.join(REPO, source), os.path.join(root, *target.split("/")))
    return root


def build():
    print("Building SdsStudio.Desktop (Release)…")
    r = subprocess.run(["dotnet", "build", DESKTOP, "-c", "Release", "-v", "q", "-nologo"])
    if r.returncode != 0:
        sys.exit("Build failed — fix it, then run capture.py again.")


def launcher():
    """How to start the program: under Xvfb on Linux without a display, directly elsewhere."""
    if platform.system() == "Linux" and not os.environ.get("DISPLAY"):
        if not shutil.which("xvfb-run"):
            sys.exit("No display and no xvfb-run. Install it (Debian/Ubuntu: sudo apt install xvfb) and try again.")
        return ["xvfb-run", "-a", "-s", "-screen 0 1600x1000x24"]
    return []


def capture(doc, row, card):
    scene = row["scene"]
    out = os.path.join(SHOTS_DIR, row["file"])
    with tempfile.TemporaryDirectory(prefix="sdsstudio-shot-") as settings:
        args = launcher() + ["dotnet", DLL, "--screenshot", out, "--settings-folder", settings,
                             "--size", doc["window"], "--scale", str(doc["scale"])]
        if scene.get("tab"):
            args += ["--tab", scene["tab"]]
        if scene.get("subtab"):
            args += ["--subtab", scene["subtab"]]
        if scene.get("scroll_end"):
            args += ["--scroll-end"]
        if scene.get("fake_update"):
            args += ["--fake-update", scene["fake_update"]]
        args.append(card)
        env = dict(os.environ, **scene.get("env", {}))
        r = subprocess.run(args, env=env, capture_output=True, text=True, timeout=120)
    ok = r.returncode == 0 and os.path.isfile(out)
    print(("  ✓ " if ok else "  ✗ ") + row["file"] + ("" if ok else "\n" + (r.stdout + r.stderr).strip()))
    return ok


def report(doc):
    """Missing files, AUTO rows without a scene, LIVE/PHOTO rows — printed, never an error."""
    missing = [r for r in doc["shots"] if not os.path.isfile(os.path.join(SHOTS_DIR, r["file"]))]
    unscripted = [r for r in doc["shots"] if r["kind"] == "AUTO" and "scene" not in r]
    owner = [r for r in doc["shots"] if r["kind"] in ("LIVE", "PHOTO")]
    retake = [r for r in doc["shots"] if r.get("retake")]
    print(f"Screenshots: {len(doc['shots'])} in the shot list — "
          f"{sum(1 for r in doc['shots'] if 'scene' in r)} made by capture.py, {len(unscripted)} AUTO not scripted yet, "
          f"{len(owner)} for the owner (LIVE/PHOTO), {len(missing)} missing, {len(retake)} marked retake.")
    for title, rows in (("Missing (the guide shows a placeholder)", missing),
                        ("Marked retake", retake)):
        if rows:
            print(f"  {title}:")
            for r in rows:
                print(f"    - {r['file']} ({r['kind']})")


def write_markdown(doc):
    lines = ["# SDS Studio — screenshot shot list", "",
             "*Generated from `docs/internal/screenshots/shotlist.json` by `python docs/screenshots/capture.py --list`. "
             "Do not edit by hand.*", "",
             "**AUTO** pictures are retaken by `python docs/screenshots/capture.py`. **LIVE** and **PHOTO** pictures "
             "are taken by the owner.", "",
             "## For the owner (LIVE / PHOTO)", "",
             "| File | What to show | Used by |", "|---|---|---|"]
    for r in doc["shots"]:
        if r["kind"] in ("LIVE", "PHOTO"):
            lines.append(f"| `{r['file']}`{' (retake)' if r.get('retake') else ''} | {r['shows'] or r.get('note', '')} "
                         f"| {', '.join(r['used_by'])} |")
    lines += ["", "## Made by capture.py (AUTO)", "", "| File | Scene | Used by |", "|---|---|---|"]
    for r in doc["shots"]:
        if r["kind"] == "AUTO":
            scene = r.get("scene")
            how = ", ".join(f"{k}={v}" for k, v in scene.items()) if scene else "not scripted yet"
            lines.append(f"| `{r['file']}` | {how} | {', '.join(r['used_by']) or '(not used)'} |")
    with open(SHOTLIST_MD, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print(f"Wrote {os.path.relpath(SHOTLIST_MD, REPO)}")


def main(argv):
    doc = load()
    if "--report" in argv:
        report(doc)
        return 0
    if "--list" in argv:
        write_markdown(doc)
        return 0
    wanted = [a for a in argv if not a.startswith("--")]
    rows = [r for r in doc["shots"] if "scene" in r and (not wanted or r["file"] in wanted)]
    unknown = set(wanted) - {r["file"] for r in rows}
    if unknown:
        sys.exit("Not an AUTO picture with a scene: " + ", ".join(sorted(unknown)))
    build()
    card = prepare_card(doc)
    print(f"Card copy: {card}")
    failed = [r["file"] for r in rows if not capture(doc, r, card)]
    shutil.rmtree(card, ignore_errors=True)
    write_markdown(doc)
    report(doc)
    if failed:
        print("Failed: " + ", ".join(failed))
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
