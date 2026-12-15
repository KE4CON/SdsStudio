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
settings, cards and logs are never touched.

LINUX ONLY (this includes WSL on Windows and a Raspberry Pi): each picture runs with HOME and the XDG
folders pointed at a throw-away folder, so the program cannot see your real activity history, recordings
or settings — a picture can never contain your own data. Windows and macOS do not let a program's folders
be redirected like that, so the command refuses to run there. Without a display it uses Xvfb (xvfb-run).

Map scenes with "online_map" fetch OpenStreetMap tiles (into the throw-away cache, following the OSM tile
policy) when this computer can reach the tile server; where it is blocked they show the map grid only.

Pictures keep the window size and scale in shotlist.json (1300x880 at 1) because the guides crop and
blank parts of them by pixel position. Needs the .NET 10 SDK; pure Python standard library otherwise.
"""
import datetime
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
# Made-up example files a scene can place into the throw-away home ("files" in a scene: home-relative
# destination -> repository-relative source), e.g. docs/screenshots/scene-data/alert-rules.json or a test
# fixture such as SdsStudio.Tests/Fixtures/Import/chirp_sample.csv. Never real data. In a scene's "set"
# values, {home} stands for the throw-away home folder.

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
    return os.path.join(tempfile.gettempdir(), "SdsStudioShots")


def prepare_card(doc, scene=None):
    """A fresh copy of the synthetic card for one picture. A scene can replace whole card folders
    ("card_folders": card-relative folder -> repository folder) and single files ("card_files")."""
    scene = scene or {}
    root = os.path.join(card_root(), "Scanner card")
    if os.path.isdir(root):
        shutil.rmtree(root)
    shutil.copytree(os.path.join(REPO, doc["card"]), root)
    for rel in EMPTY_FOLDERS:
        os.makedirs(os.path.join(root, "BCDx36HP", *rel.split("/")), exist_ok=True)
    for target, source in doc.get("card_extra_files", {}).items():   # files the fixture card lacks (profile.cfg …)
        shutil.copyfile(os.path.join(REPO, source), os.path.join(root, *target.split("/")))
    for target, source in scene.get("card_folders", {}).items():
        dest = os.path.join(root, *target.split("/"))
        shutil.rmtree(dest, ignore_errors=True)
        shutil.copytree(os.path.join(REPO, *source.split("/")), dest)
    for target, source in scene.get("card_files", {}).items():
        shutil.copyfile(os.path.join(REPO, *source.split("/")), os.path.join(root, *target.split("/")))
    if "hpdb_age_days" in scene:   # make the card's database look this many days old (the freshness warning)
        set_hpdb_date(root, datetime.date.today() - datetime.timedelta(days=int(scene["hpdb_age_days"])))
    return root


def set_hpdb_date(root, day):
    """Rewrites the DateModified line of the card copy's hpdb.cfg, keeping its tab and line ending."""
    cfg = os.path.join(root, "BCDx36HP", "HPDB", "hpdb.cfg")
    with open(cfg, "rb") as f:
        lines = f.read().split(b"\n")
    stamp = day.strftime("%m/%d/%Y").encode() + b" 08:00:00"
    for i, line in enumerate(lines):
        if line.startswith(b"DateModified\t"):
            lines[i] = b"DateModified\t" + stamp + (b"\r" if line.endswith(b"\r") else b"")
            break
    else:
        sys.exit("The card's hpdb.cfg has no DateModified line.")
    with open(cfg, "wb") as f:
        f.write(b"\n".join(lines))


def build():
    print("Building SdsStudio.Desktop and SdsStudio.Server (Release)…")
    r = subprocess.run(["dotnet", "build", DESKTOP, "-c", "Release", "-v", "q", "-nologo"])
    if r.returncode == 0:
        r = subprocess.run(["dotnet", "build", SERVER, "-c", "Release", "-v", "q", "-nologo"])
    if r.returncode != 0:
        sys.exit("Build failed — fix it, then run capture.py again.")


def require_linux():
    if platform.system() != "Linux":
        sys.exit("capture.py runs on Linux only (WSL on Windows works), so that the program can be fully cut off "
                 "from your own settings, activity history and recordings. See the comment at the top of this file.")


def isolated_env(scene, home):
    """The program sees an empty throw-away home: no real activity.db, recordings, settings or tile cache."""
    env = dict(os.environ, HOME=home, XDG_CONFIG_HOME=os.path.join(home, ".config"),
               XDG_DATA_HOME=os.path.join(home, ".local", "share"), XDG_CACHE_HOME=os.path.join(home, ".cache"),
               XDG_DOCUMENTS_DIR=os.path.join(home, "Documents"))
    env.update(scene.get("env", {}))
    return env


def launcher():
    """How to start the program: under Xvfb on Linux without a display, directly elsewhere."""
    if platform.system() == "Linux" and not os.environ.get("DISPLAY"):
        if not shutil.which("xvfb-run"):
            sys.exit("No display and no xvfb-run. Install it (Debian/Ubuntu: sudo apt install xvfb) and try again.")
        return ["xvfb-run", "-a", "-s", "-screen 0 1600x1000x24"]
    return []


def place_scene_files(scene, home):
    """Copy a scene's example files and folders ("files", "home_folders": home-relative destination ->
    repository-relative source) into the throw-away home before the program starts."""
    for dest, source in scene.get("home_folders", {}).items():
        target = os.path.normpath(os.path.join(home, dest))
        if os.path.isabs(dest) or not target.startswith(home + os.sep):
            sys.exit(f"Scene folder destination must stay inside the throw-away home: {dest}")
        shutil.copytree(os.path.join(REPO, *source.split("/")), target)
    for dest, source in scene.get("files", {}).items():
        target = os.path.normpath(os.path.join(home, dest))
        if os.path.isabs(dest) or not target.startswith(home + os.sep):
            sys.exit(f"Scene file destination must stay inside the throw-away home: {dest}")
        os.makedirs(os.path.dirname(target), exist_ok=True)
        shutil.copyfile(os.path.join(REPO, *source.split("/")), target)


SERVER = os.path.join(REPO, "SdsStudio.Server")
SERVER_DLL = os.path.join(SERVER, "bin", "Release", "net10.0", "sdsstudio-server.dll")


def capture_web_remote(row):
    """The station server's web remote on a phone (scene "web_remote": a scene-data JSON file). The real
    server serves its real page on this computer only (127.0.0.1, a throw-away HOME, no scanners); a headless
    browser sized like a phone then answers the page's /api and /ws requests with the made-up scanners and
    hits from the JSON file, and clicks one button so its confirmation message shows. Needs Python
    Playwright (pip install playwright); nothing is sent to any real scanner or over the network."""
    import datetime as dt
    import socket
    import time
    from playwright.sync_api import sync_playwright
    scene = row["scene"]
    with open(os.path.join(REPO, *scene["web_remote"].split("/")), encoding="utf-8") as f:
        data = json.load(f)
    now = dt.datetime.now(dt.timezone.utc)
    hits = [dict({k: v for k, v in h.items() if k != "minutesAgo"},
                 start=(now - dt.timedelta(minutes=h["minutesAgo"])).isoformat()) for h in data["hits"]]
    out = os.path.join(SHOTS_DIR, row["file"])
    with socket.socket() as probe:
        probe.bind(("127.0.0.1", 0))
        port = probe.getsockname()[1]
    token = "example-token-for-pictures-only"
    with tempfile.TemporaryDirectory(prefix="sdsstudio-shot-") as home:
        for sub in (".config", os.path.join(".local", "share"), ".cache"):
            os.makedirs(os.path.join(home, sub), exist_ok=True)
        # The server refuses to start with no scanners: give it one on a serial port that doesn't exist (it
        # only retries opening it). The page never sees it — the browser answers /api and /ws itself.
        config = os.path.join(home, "server.json")
        with open(config, "w", encoding="utf-8") as f:
            json.dump({"scanners": [{"id": "placeholder", "name": "Placeholder", "serial": os.path.join(home, "no-such-port")}]}, f)
        server = subprocess.Popen(["dotnet", SERVER_DLL, "--config", config, "--bind", "127.0.0.1", "--port", str(port), "--token", token],
                                  env=isolated_env(scene, home), cwd=home, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        try:
            for _ in range(100):   # wait for the server to answer
                try:
                    with socket.create_connection(("127.0.0.1", port), timeout=0.2):
                        break
                except OSError:
                    time.sleep(0.1)
            with sync_playwright() as pw:
                browser = pw.chromium.launch()
                page = browser.new_page(viewport={"width": 390, "height": 844}, device_scale_factor=doc_scale(scene),
                                        is_mobile=True, has_touch=True)
                page.route("**/api/scanners", lambda r: r.fulfill(json=data["scanners"]))
                page.route("**/api/scanners/*/command", lambda r: r.fulfill(json=data["commandReply"]))

                def socket_handler(ws):
                    ws.send(json.dumps({"type": "hello", "scanners": data["scanners"], "hits": hits}))
                page.route_web_socket("**/ws*", socket_handler)
                page.goto(f"http://127.0.0.1:{port}/?token={token}")
                page.wait_for_selector("article.card")
                page.wait_for_timeout(500)
                click = data.get("click")
                if click:
                    page.locator("article.card").nth(click["scanner"]).get_by_role("button", name=click["button"], exact=True).click()
                    page.wait_for_timeout(600)
                page.screenshot(path=out)
                browser.close()
        finally:
            server.terminate()
            server.wait(timeout=10)
    ok = os.path.isfile(out)
    print(("  ✓ " if ok else "  ✗ ") + row["file"])
    return ok


def doc_scale(scene):
    return scene.get("scale", 2)


def capture(doc, row):
    scene = row["scene"]
    if scene.get("web_remote"):
        return capture_web_remote(row)
    card = prepare_card(doc, scene)
    out = os.path.join(SHOTS_DIR, row["file"])
    with tempfile.TemporaryDirectory(prefix="sdsstudio-shot-") as home:
        settings = os.path.join(home, "settings")
        # The folders must exist (on Linux .NET returns an EMPTY path for a missing special folder, and the
        # program would then write relative to the current folder); it also runs from inside the throw-away
        # folder, so nothing can land in the repository.
        for sub in ("Documents", ".config", os.path.join(".local", "share"), ".cache"):
            os.makedirs(os.path.join(home, sub), exist_ok=True)
        place_scene_files(scene, home)
        args = launcher() + ["dotnet", DLL, "--screenshot", out, "--settings-folder", settings,
                             "--size", doc["window"], "--scale", str(doc["scale"])]
        if scene.get("tab"):
            args += ["--tab", scene["tab"]]
        if scene.get("subtab"):
            args += ["--subtab", scene["subtab"]]
        if scene.get("section"):
            args += ["--section", scene["section"]]
        if scene.get("example_activity"):
            args += ["--example-activity"]
        if "select_row" in scene:
            args += ["--select-row", str(scene["select_row"])]
        if scene.get("open_menu"):
            args += ["--open-menu", scene["open_menu"]]
        if scene.get("tree"):
            args += ["--tree", scene["tree"]]
        if scene.get("expand"):
            args += ["--expand"]
        if scene.get("click"):
            args += ["--click", scene["click"]]
        for name, value in scene.get("set", {}).items():
            args += ["--set", f"{name}={value.replace('{home}', home)}"]
        for name, value in scene.get("set_after", {}).items():
            args += ["--set-after", f"{name}={value.replace('{home}', home)}"]
        for step in scene.get("steps", []):
            args += ["--step", step]
        if scene.get("online_map"):   # street maps when this computer can reach OpenStreetMap; grid only otherwise
            args += ["--online-map"]
        if scene.get("run"):
            args += ["--run", scene["run"]]
        if scene.get("repeaterbook_results"):
            args += ["--repeaterbook-results", os.path.join(REPO, *scene["repeaterbook_results"].split("/"))]
        if scene.get("radioreference_replies"):
            args += ["--radioreference-replies", os.path.join(REPO, *scene["radioreference_replies"].split("/"))]
        if scene.get("then_click"):
            args += ["--then-click", scene["then_click"]]
        if scene.get("close_popup"):
            args += ["--close-popup"]
        if scene.get("scroll_end"):
            args += ["--scroll-end"]
        if scene.get("fake_update"):
            args += ["--fake-update", scene["fake_update"]]
        args.append(card)
        env = isolated_env(scene, home)
        r = subprocess.run(args, env=env, cwd=home, capture_output=True, text=True, timeout=120)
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
    require_linux()
    build()
    print(f"Card copies (one per picture): {os.path.join(card_root(), 'Scanner card')}")
    failed = [r["file"] for r in rows if not capture(doc, r)]
    shutil.rmtree(os.path.join(card_root(), "Scanner card"), ignore_errors=True)
    write_markdown(doc)
    report(doc)
    if failed:
        print("Failed: " + ", ".join(failed))
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
