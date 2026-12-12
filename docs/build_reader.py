#!/usr/bin/env python3
"""
KE4CON Engineering Standard template — the Manuals web reader (DOCUMENTATION.md, "Manuals on the web").

Builds ONE offline, searchable page that bundles every guide in this repository from the same single
source of truth as the published Word/PDF files: the per-chapter JSON under docs/<guide>/chapters/*.json,
plus docs/CHANGELOG.md. Copy this file to docs/build_reader.py — nothing in it is project-specific:

  * Guides are FOUND, not listed: every docs/<folder>/chapters/ with JSON chapters is a guide. Order:
    Installation Guide, User Manual, Programming Guide, then any other guides alphabetically, Change Log
    last. A guide's title comes from its folder name ("digital-modes-guide" -> "Digital Modes Guide").
  * The project name comes from docs/published/<Project>_User_Manual.* (else the repository folder name).
  * Optional docs/reader.json overrides either: {"project": "My App", "titles": {"folder": "Title"}}.
  * A guide whose PDF exists in docs/published/ gets a "PDF" download link (PDFs stay optional).
  * House style "Look B" (navy #1F3A5F, gold #D9A521, Segoe UI) — the same values as the Word guides.

The output is a self-contained index.html (content, CSS, JS and figures inlined) plus a small PWA wrapper
(manifest, service worker, icon) so a phone or tablet can add it to the home screen and read offline.

Run:
    python docs/build_reader.py            # writes docs/reader/
    python docs/build_reader.py --out DIR  # write somewhere else

docs/reader/ is a BUILD OUTPUT: git-ignore it. CI (templates/pages.yml) builds it fresh on every push to
main and deploys it to GitHub Pages, so the web manual is always current and can never drift.
Pure Python standard library — no pip installs.
"""
import os
import re
import sys
import glob
import json
import html
import base64
import hashlib
import shutil

HERE = os.path.dirname(os.path.abspath(__file__))

# Screenshot/figure images encountered while rendering, de-duplicated by content hash
# (the same window render is reused across many figures). Inlined as base64 data URIs via a
# tiny script so the reader stays a single self-contained, offline file. { sha1hex: b64png }.
IMG_MAP = {}

CORE_ORDER = ["installation-guide", "user-manual", "programming-guide"]


def _config():
    path = os.path.join(HERE, "reader.json")
    if os.path.isfile(path):
        with open(path, encoding="utf-8") as f:
            return json.load(f)
    return {}


CONFIG = _config()


def _title_from_folder(folder):
    return " ".join(w.capitalize() for w in re.split(r"[-_]+", folder) if w)


def discover_guides():
    """[(folder, title, tag)] for every docs/<folder>/chapters/*.json, in house order."""
    folders = sorted(d for d in os.listdir(HERE)
                     if glob.glob(os.path.join(HERE, d, "chapters", "*.json")))
    folders.sort(key=lambda d: (CORE_ORDER.index(d) if d in CORE_ORDER else len(CORE_ORDER), d))
    titles = CONFIG.get("titles", {})
    return [(d, titles.get(d, _title_from_folder(d)), f"g{i + 1}") for i, d in enumerate(folders)]


def project_name():
    if CONFIG.get("project"):
        return CONFIG["project"]
    for path in glob.glob(os.path.join(HERE, "published", "*_User_Manual.*")):
        return os.path.basename(path).split("_User_Manual")[0]
    return os.path.basename(os.path.dirname(HERE))


def _norm(s):
    return re.sub(r"[^a-z0-9]", "", s.lower())


def find_pdf(title):
    """The guide's PDF in docs/published/, matched by title ("User Manual" -> *_User_Manual.pdf)."""
    want = _norm(title)
    for path in sorted(glob.glob(os.path.join(HERE, "published", "*.pdf"))):
        if _norm(os.path.splitext(os.path.basename(path))[0]).endswith(want):
            return path
    return None


GUIDES = discover_guides()
PROJECT = project_name()
PDFS = {}   # tag -> source path of that guide's PDF (copied to <out>/pdf/ by main)


# ───────────────────────── inline markdown → HTML ─────────────────────────

def _inline(text):
    """Escape HTML, then apply the inline markdown the chapters use: `code`, **bold**,
    *italic*, __italic__, and [text](url). Order matters: code spans first so markup inside
    them is left literal."""
    s = html.escape(str(text), quote=False)
    # code spans -> placeholder so we don't format inside them
    spans = []

    def _stash(m):
        spans.append(m.group(1))
        return f"\x00{len(spans) - 1}\x00"

    s = re.sub(r"`([^`]+)`", _stash, s)
    s = re.sub(r"\[([^\]]+)\]\((https?://[^)\s]+)\)",
               r'<a href="\2" target="_blank" rel="noopener">\1</a>', s)
    s = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", s)
    s = re.sub(r"__(.+?)__", r"<em>\1</em>", s)
    s = re.sub(r"(?<!\*)\*(?!\s)(.+?)(?<!\s)\*(?!\*)", r"<em>\1</em>", s)
    s = re.sub(r"\x00(\d+)\x00", lambda m: "<code>" + spans[int(m.group(1))] + "</code>", s)
    return s


def _plain(text):
    """Strip markdown to bare words for the search index."""
    s = re.sub(r"[`*_]+", "", str(text))
    s = re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", s)
    return s


# ───────────────────────── block rendering ─────────────────────────

def render_blocks(blocks, folder=None):
    out = []
    text_acc = []
    for blk in blocks:
        if not isinstance(blk, dict):
            continue
        if "h1" in blk:
            out.append(f"<h2>{_inline(blk['h1'])}</h2>")
            text_acc.append(_plain(blk["h1"]))
        elif "h2" in blk:
            out.append(f"<h3>{_inline(blk['h2'])}</h3>")
            text_acc.append(_plain(blk["h2"]))
        elif "p" in blk:
            out.append(f"<p>{_inline(blk['p'])}</p>")
            text_acc.append(_plain(blk["p"]))
        elif "bullets" in blk:
            out.append("<ul>" + "".join(f"<li>{_inline(b)}</li>" for b in blk["bullets"]) + "</ul>")
            text_acc += [_plain(b) for b in blk["bullets"]]
        elif "steps" in blk:
            out.append("<ol>" + "".join(f"<li>{_inline(s)}</li>" for s in blk["steps"]) + "</ol>")
            text_acc += [_plain(s) for s in blk["steps"]]
        elif "callout" in blk:
            c = blk["callout"] if isinstance(blk["callout"], dict) else {}
            kind = html.escape(str(c.get("kind", "note")), quote=True)
            label = _inline(c.get("label", c.get("kind", "NOTE")))
            out.append(f'<div class="callout callout-{kind}"><span class="callout-label">'
                       f'{label}</span> {_inline(c.get("text", ""))}</div>')
            text_acc.append(_plain(c.get("text", "")))
        elif "screenshot" in blk:
            out.append(f'<div class="figure">[Figure: {_inline(blk["screenshot"])}]</div>')
        elif "image" in blk:
            # Image blocks carry a real screenshot path (relative to the guide folder). If the
            # file exists, inline it as a de-duplicated base64 data URI (via IMG_MAP + a tiny
            # script) so the reader stays one self-contained, offline file. If the file is
            # missing (e.g. a hardware photo the operator supplies later), fall back to a
            # labeled caption placeholder rather than an <img> that 404s.
            img = blk["image"] if isinstance(blk["image"], dict) else {}
            cap = _inline(img.get("caption") or img.get("path") or "screenshot")
            path = img.get("path") or ""
            fpath = os.path.join(HERE, folder, path) if (folder and path) else None
            if fpath and os.path.isfile(fpath):
                data = open(fpath, "rb").read()
                key = hashlib.sha1(data).hexdigest()
                if key not in IMG_MAP:
                    IMG_MAP[key] = base64.b64encode(data).decode("ascii")
                out.append(f'<figure class="figure shot"><img data-k="{key}" alt="{cap}" '
                           f'loading="lazy"><figcaption>{cap}</figcaption></figure>')
            else:
                out.append(f'<div class="figure">[Figure: {cap}]</div>')
        elif "code" in blk:
            code = blk["code"]
            code = "\n".join(code) if isinstance(code, list) else str(code)
            out.append(f"<pre><code>{html.escape(code, quote=False)}</code></pre>")
        elif "table" in blk:
            t = blk["table"] if isinstance(blk["table"], dict) else {}
            headers = t.get("headers", [])
            rows = t.get("rows", [])
            if headers:
                thead = "<tr>" + "".join(f"<th>{_inline(h)}</th>" for h in headers) + "</tr>"
                body = "".join("<tr>" + "".join(f"<td>{_inline(c)}</td>" for c in r) + "</tr>"
                               for r in rows)
                out.append(f"<table><thead>{thead}</thead><tbody>{body}</tbody></table>")
                for r in rows:
                    text_acc += [_plain(c) for c in r]
    return "\n".join(out), " ".join(text_acc)


def load_guide(folder):
    chapters = []
    for path in sorted(glob.glob(os.path.join(HERE, folder, "chapters", "*.json"))):
        with open(path, encoding="utf-8") as f:
            raw = json.load(f)
        ch = raw.get("chapter", raw)
        order = int(raw.get("order", ch.get("order", 999)))
        chapters.append((order, ch))
    chapters.sort(key=lambda x: x[0])
    return chapters


def render_changelog():
    """Light Markdown -> HTML for the hand-written CHANGELOG.md (headings, bullets, inline)."""
    path = os.path.join(HERE, "CHANGELOG.md")
    if not os.path.exists(path):
        return "", ""
    out, text_acc, in_ul = [], [], False
    for line in open(path, encoding="utf-8").read().splitlines():
        if line.strip() == "---":
            continue
        m = re.match(r"^(#{1,3})\s+(.*)", line)
        if m:
            if in_ul:
                out.append("</ul>"); in_ul = False
            lvl = min(len(m.group(1)) + 1, 4)
            out.append(f"<h{lvl}>{_inline(m.group(2))}</h{lvl}>")
            text_acc.append(_plain(m.group(2)))
            continue
        bm = re.match(r"^\s*[-*]\s+(.*)", line)
        if bm:
            if not in_ul:
                out.append("<ul>"); in_ul = True
            out.append(f"<li>{_inline(bm.group(1))}</li>")
            text_acc.append(_plain(bm.group(1)))
            continue
        if in_ul:
            out.append("</ul>"); in_ul = False
        if line.strip():
            out.append(f"<p>{_inline(line)}</p>")
            text_acc.append(_plain(line))
    if in_ul:
        out.append("</ul>")
    return "\n".join(out), " ".join(text_acc)


# ───────────────────────── page assembly ─────────────────────────

def build():
    guides = []          # [{slug,title,tag,chapters:[{id,number,title,html}]}]
    search = []          # [{id,guide,title,text}]

    for folder, title, tag in GUIDES:
        chs = load_guide(folder)
        items = []
        for number, (_order, ch) in enumerate(chs, 1):
            cid = f"{tag}-{number}"
            body, text = render_blocks(ch.get("blocks", []), folder)
            ctitle = ch.get("title", "Untitled")
            sub = ch.get("subtitle")
            head = f'<h1>{number}. {_inline(ctitle)}</h1>'
            if sub:
                head += f'<p class="subtitle">{_inline(sub)}</p>'
            items.append({"id": cid, "number": number, "title": ctitle, "html": head + body})
            search.append({"id": cid, "guide": title, "title": f"{number}. {ctitle}",
                           "text": _plain(ctitle) + " " + text})
        guides.append({"slug": folder, "title": title, "tag": tag, "chapters": items})
        pdf = find_pdf(title)
        if pdf:
            PDFS[tag] = pdf

    # Change Log as a final guide with a single section.
    cl_html, cl_text = render_changelog()
    if cl_html:
        guides.append({"slug": "changelog", "title": "Change Log", "tag": "cl",
                       "chapters": [{"id": "cl-1", "number": 1, "title": "Change Log",
                                     "html": '<h1>Change Log</h1>' + cl_html}]})
        search.append({"id": "cl-1", "guide": "Change Log", "title": "Change Log", "text": cl_text})
        pdf = find_pdf("Changelog") or find_pdf("Change Log")
        if pdf:
            PDFS["cl"] = pdf

    nav = []
    content = []
    for g in guides:
        pdf_link = ""
        if g["tag"] in PDFS:
            name = os.path.basename(PDFS[g["tag"]])
            pdf_link = (f'<a class="nav-pdf" href="pdf/{html.escape(name, quote=True)}" download '
                        f'title="Download the printable PDF of the {html.escape(g["title"])}">PDF</a>')
        nav.append(f'<div class="nav-guide"><div class="nav-guide-row"><button class="nav-guide-h" '
                   f'data-guide="{g["tag"]}">{html.escape(g["title"])}</button>{pdf_link}</div>'
                   f'<ul class="nav-list" data-guide="{g["tag"]}">')
        for c in g["chapters"]:
            nav.append(f'<li><a href="#{c["id"]}">{c["number"]}. {html.escape(c["title"])}</a></li>')
        nav.append("</ul></div>")
        for c in g["chapters"]:
            content.append(
                f'<article class="chapter" id="{c["id"]}" data-guide="{html.escape(g["title"])}">'
                f'<div class="chapter-tools"><span class="chapter-guide">{html.escape(g["title"])}</span>'
                f'<button class="print-btn" onclick="printChapter(\'{c["id"]}\')">⎙ Print this section</button></div>'
                f'{c["html"]}</article>')

    search_json = json.dumps(search, ensure_ascii=False)

    page = (_TEMPLATE
            .replace("__PROJECT__", html.escape(PROJECT))
            .replace("/*NAV*/", "\n".join(nav))
            .replace("/*CONTENT*/", "\n".join(content))
            .replace("/*SEARCH_DATA*/", search_json)
            .replace("/*COUNTS*/", f"{sum(len(g['chapters']) for g in guides)} chapters across "
                                   f"{len(guides)} guides"))

    # Inline the (de-duplicated) figure images as base64 data URIs via one small script, so the
    # reader stays a single self-contained, offline file. Built after rendering, when IMG_MAP is
    # complete; harmless no-op when there are no images.
    if IMG_MAP:
        img_js = ("<script>(function(){var IMG=" + json.dumps(IMG_MAP) + ";"
                  "document.querySelectorAll('img[data-k]').forEach(function(i){"
                  "var d=IMG[i.getAttribute('data-k')];"
                  "if(d){i.src='data:image/png;base64,'+d;}});})();</script>")
        img_css = ("<style>.shot{margin:1.2em 0;text-align:center}"
                   ".shot img{max-width:100%;height:auto;border:1px solid var(--line,#ccc);"
                   "border-radius:8px;box-shadow:0 2px 10px rgba(0,0,0,.12)}"
                   ".shot figcaption{font-size:.85em;color:var(--muted,#666);margin-top:.5em;"
                   "font-style:italic}</style>")
        page = page.replace("</head>", img_css + "</head>").replace("</body>", img_js + "</body>")
    return page


# ───────────────────────── HTML/CSS/JS template ─────────────────────────
# Content, CSS and JS are all inlined so the page is fully self-contained and works offline.

_TEMPLATE = r"""<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
<title>__PROJECT__ Manuals</title>
<link rel="manifest" href="manifest.webmanifest">
<!-- Deliberately NOT apple-mobile-web-app-capable: launching the home-screen icon inside a
     standalone web app gives iOS no Share/Print button, so printing is impossible there. Opening
     in Safari keeps the Share -> Print button available. Reading and offline still work. -->
<meta name="apple-mobile-web-app-title" content="__PROJECT__">
<meta name="theme-color" content="#1F3A5F">
<link rel="apple-touch-icon" href="icon.svg">
<link rel="icon" href="icon.svg">
<style>
:root{
  --navy:#1F3A5F; --gold:#D9A521; --bg:#ffffff; --fg:#222B38;
  --muted:#64748B; --line:#e2e6ec; --side:#EAF0F6; --accent:#2E6DA4; --code:#f0f2f5;
  --callout:#f7f4e9; --calloutline:#D9A521;
}
@media (prefers-color-scheme: dark){
  :root{ --bg:#14181f; --fg:#e6e9ee; --muted:#9aa4b2; --line:#2a313c; --side:#1b212b;
         --accent:#7fb0e0; --code:#1e242e; --callout:#232017; --calloutline:#D9A521; }
}
html[data-theme="light"]{ --bg:#ffffff; --fg:#222B38; --muted:#64748B; --line:#e2e6ec; --side:#EAF0F6; --accent:#2E6DA4; --code:#f0f2f5; --callout:#f7f4e9; }
html[data-theme="dark"]{ --bg:#14181f; --fg:#e6e9ee; --muted:#9aa4b2; --line:#2a313c; --side:#1b212b; --accent:#7fb0e0; --code:#1e242e; --callout:#232017; }
*{box-sizing:border-box}
body{margin:0;font-family:"Segoe UI",-apple-system,BlinkMacSystemFont,Roboto,Helvetica,Arial,sans-serif;
     color:var(--fg);background:var(--bg);line-height:1.55;font-size:17px}
header{position:sticky;top:0;z-index:20;background:var(--navy);color:#fff;display:flex;align-items:center;
       gap:12px;padding:10px 14px;padding-top:calc(10px + env(safe-area-inset-top))}
header .title{font-weight:700;font-size:17px;color:#fff;white-space:nowrap}
header .title b{color:var(--gold)}
#search{flex:1;min-width:0;padding:9px 12px;border-radius:8px;border:1px solid #2E4A70;background:#17314F;
        color:#fff;font-size:16px}
#search::placeholder{color:#9fb0cf}
header button.icon{background:#2A4A72;color:#fff;border:0;border-radius:8px;padding:9px 12px;font-size:15px;cursor:pointer}
#menuBtn{display:none}
.layout{display:flex;align-items:flex-start}
#sidebar{width:320px;flex:0 0 320px;background:var(--side);border-right:1px solid var(--line);
         height:calc(100vh - 56px);overflow:auto;position:sticky;top:56px;padding:10px 0}
.nav-guide-h{display:block;width:100%;text-align:left;background:none;border:0;cursor:pointer;
             font-weight:700;color:var(--accent);padding:10px 16px 6px;font-size:15px;letter-spacing:.02em}
.nav-list{list-style:none;margin:0 0 6px;padding:0}
.nav-list.collapsed{display:none}
.nav-list li a{display:block;padding:5px 16px 5px 24px;color:var(--fg);text-decoration:none;font-size:14.5px;
               border-left:3px solid transparent}
.nav-list li a:hover{background:rgba(127,127,127,.12)}
.nav-list li a.active{border-left-color:var(--gold);background:rgba(217,165,33,.14);font-weight:600}
main{flex:1;min-width:0;max-width:860px;margin:0 auto;padding:24px 28px 120px}
.chapter{scroll-margin-top:70px;border-bottom:1px solid var(--line);padding-bottom:30px;margin-bottom:10px}
.chapter-tools{display:flex;justify-content:space-between;align-items:center;gap:10px;margin-bottom:4px}
.chapter-guide{font-size:12px;text-transform:uppercase;letter-spacing:.08em;color:var(--muted)}
.print-btn{background:none;border:1px solid var(--line);border-radius:7px;color:var(--accent);
           padding:5px 10px;font-size:13px;cursor:pointer}
.print-btn:hover{border-color:var(--accent)}
h1{font-size:27px;color:var(--accent);margin:.2em 0 .1em;line-height:1.25}
.subtitle{color:var(--muted);font-style:italic;margin:.1em 0 1em;font-size:16px}
h2{font-size:21px;margin:1.3em 0 .3em;color:var(--fg);border-bottom:2px solid var(--gold);display:inline-block;padding-bottom:2px}
h3{font-size:18px;margin:1.1em 0 .2em;color:var(--fg)}
p{margin:.55em 0}
ul,ol{margin:.5em 0;padding-left:1.5em}
li{margin:.3em 0}
code{background:var(--code);padding:1px 5px;border-radius:4px;font-size:.9em;
     font-family:"SF Mono",Menlo,Consolas,monospace}
pre{background:var(--code);padding:12px 14px;border-radius:8px;overflow:auto}
pre code{background:none;padding:0}
table{border-collapse:collapse;width:100%;margin:.8em 0;font-size:15px}
th,td{border:1px solid var(--line);padding:7px 10px;text-align:left;vertical-align:top}
th{background:rgba(217,165,33,.16)}
.callout{background:var(--callout);border-left:4px solid var(--calloutline);border-radius:0 8px 8px 0;
         padding:10px 14px;margin:.8em 0}
.callout-label{font-weight:700;color:var(--accent)}
/* Look B callouts — the same fill / border / label colors as the Word guides (style.py). */
.callout-note{background:#E7F0FA;border-left-color:#2E6DA4}.callout-note .callout-label{color:#1F3A5F}
.callout-tip{background:#E8F5E9;border-left-color:#43A047}.callout-tip .callout-label{color:#2E7D32}
.callout-important{background:#FFF4CC;border-left-color:#E0A800}.callout-important .callout-label{color:#8A6D00}
.callout-warning{background:#FDECEA;border-left-color:#D9534F}.callout-warning .callout-label{color:#A32A2A}
@media (prefers-color-scheme: dark){html:not([data-theme="light"]) .callout-note,html:not([data-theme="light"]) .callout-tip,
  html:not([data-theme="light"]) .callout-important,html:not([data-theme="light"]) .callout-warning{background:var(--callout)}
  html:not([data-theme="light"]) .callout .callout-label{color:var(--accent)}}
html[data-theme="dark"] .callout{background:var(--callout)}html[data-theme="dark"] .callout .callout-label{color:var(--accent)}
.nav-guide-row{display:flex;align-items:center;justify-content:space-between;padding-right:12px}
.nav-pdf{font-size:12px;font-weight:600;color:var(--accent);text-decoration:none;border:1px solid var(--line);
         border-radius:6px;padding:2px 7px;white-space:nowrap}
.nav-pdf:hover{border-color:var(--accent)}
.figure{background:var(--side);border:1px dashed var(--line);border-radius:8px;padding:14px;color:var(--muted);
        font-style:italic;margin:.8em 0;font-size:14.5px}
figure{margin:.8em 0}figure img{max-width:100%;border-radius:8px;border:1px solid var(--line)}
#results{position:absolute;left:0;right:0;top:56px;background:var(--bg);border-bottom:1px solid var(--line);
         max-height:70vh;overflow:auto;z-index:15;display:none;box-shadow:0 8px 20px rgba(0,0,0,.18)}
#results.show{display:block}
.result{display:block;padding:12px 18px;border-bottom:1px solid var(--line);text-decoration:none;color:var(--fg)}
.result:hover{background:rgba(127,127,127,.1)}
.result .g{font-size:12px;color:var(--muted);text-transform:uppercase;letter-spacing:.06em}
.result .t{font-weight:600;color:var(--accent);margin:2px 0}
.result .s{font-size:14px;color:var(--muted)}
.result mark{background:var(--gold);color:#000;padding:0 2px;border-radius:2px}
#noresults{padding:16px 18px;color:var(--muted)}
.backdrop{display:none}
@media (max-width:860px){
  #menuBtn{display:inline-block}
  #sidebar{position:fixed;top:0;left:0;height:100vh;z-index:40;transform:translateX(-100%);
           transition:transform .2s;box-shadow:2px 0 18px rgba(0,0,0,.3);padding-top:calc(10px + env(safe-area-inset-top))}
  #sidebar.open{transform:translateX(0)}
  .backdrop.show{display:block;position:fixed;inset:0;background:rgba(0,0,0,.4);z-index:35}
  main{padding:18px 16px 120px}
}
/* Single-section view: the Print button opens the chapter at ?print=<id> in a new tab.
   This shows ONLY that chapter (chrome hidden) on screen and in print — it is the reliable
   way to print from an iPad home-screen app, where the browser's own print is unavailable. */
body.single-print header,body.single-print #sidebar,body.single-print #results,
body.single-print .backdrop,body.single-print .chapter-tools{display:none!important}
body.single-print .layout{display:block}
body.single-print main{max-width:800px;margin:0 auto;padding:24px 28px}
body.single-print .chapter{display:none;border:0}
body.single-print .chapter.print-target{display:block}
#printtip{background:var(--accent);color:#fff;line-height:1.5;font-size:16px;
          padding:16px 20px;padding-top:calc(16px + env(safe-area-inset-top))}
#printtip b{color:#fff}
#printtip .pt-actions{margin-top:10px;display:flex;flex-wrap:wrap;gap:10px;align-items:center}
#printtip button{background:#fff;color:var(--accent);border:0;border-radius:8px;
                 padding:10px 18px;font-size:16px;font-weight:600;min-height:44px;cursor:pointer}
#printtip a{color:#fff;text-decoration:underline;min-height:44px;display:inline-flex;align-items:center}
@media print{
  #printtip{display:none!important}
  header,#sidebar,#results,.backdrop,.chapter-tools,.nav-guide{display:none!important}
  main{max-width:none;margin:0;padding:0}
  .chapter{border:0;page-break-after:always}
  body.single-print .chapter{display:none!important}
  body.single-print .chapter.print-target{display:block!important}
  a{color:#000;text-decoration:none}
  h1,h2,h3{color:#000}
}
</style>
</head>
<body>
<header>
  <button class="icon" id="menuBtn" aria-label="Menu" onclick="toggleNav()">&#9776;</button>
  <span class="title">__PROJECT__ <b>Manuals</b></span>
  <input id="search" type="search" placeholder="Search all guides&#8230;" autocomplete="off" spellcheck="false">
  <button class="icon" id="themeBtn" aria-label="Theme" onclick="toggleTheme()">&#9728;</button>
</header>
<div id="results"></div>
<div class="backdrop" id="backdrop" onclick="toggleNav(false)"></div>
<div class="layout">
  <nav id="sidebar">
    <div style="padding:6px 16px 10px;color:var(--muted);font-size:13px">/*COUNTS*/ &#183; fully offline</div>
    /*NAV*/
  </nav>
  <main id="main">
    /*CONTENT*/
  </main>
</div>
<script>
const SEARCH = /*SEARCH_DATA*/;
// ----- theme -----
function toggleTheme(){
  const h=document.documentElement;
  const cur=h.getAttribute('data-theme')|| (matchMedia('(prefers-color-scheme:dark)').matches?'dark':'light');
  const next=cur==='dark'?'light':'dark';
  h.setAttribute('data-theme',next);
  try{localStorage.setItem('manuals-theme',next)}catch(e){}
}
(function(){try{const t=localStorage.getItem('manuals-theme');if(t)document.documentElement.setAttribute('data-theme',t)}catch(e){}})();
// ----- mobile nav -----
function toggleNav(force){
  const s=document.getElementById('sidebar'),b=document.getElementById('backdrop');
  const open=force===undefined?!s.classList.contains('open'):force;
  s.classList.toggle('open',open);b.classList.toggle('show',open);
}
// collapse/expand a guide group in the sidebar
document.querySelectorAll('.nav-guide-h').forEach(btn=>btn.addEventListener('click',()=>{
  const list=document.querySelector('.nav-list[data-guide="'+btn.dataset.guide+'"]');
  if(list) list.classList.toggle('collapsed');
}));
// close mobile nav after picking a chapter; highlight active
document.querySelectorAll('#sidebar a').forEach(a=>a.addEventListener('click',()=>{
  if(window.innerWidth<=860) toggleNav(false);
}));
// ----- active-chapter highlight on scroll -----
const navLinks={};
document.querySelectorAll('#sidebar a').forEach(a=>navLinks[a.getAttribute('href').slice(1)]=a);
const obs=new IntersectionObserver(es=>{
  es.forEach(e=>{if(e.isIntersecting){
    Object.values(navLinks).forEach(x=>x.classList.remove('active'));
    const l=navLinks[e.target.id]; if(l){l.classList.add('active');}
  }});
},{rootMargin:'-60px 0px -70% 0px'});
document.querySelectorAll('.chapter').forEach(c=>obs.observe(c));
// ----- print one section -----
// Open the chosen chapter as its own page in a new tab (?print=<id>). On a computer the new
// tab shows just that chapter and auto-opens the print dialog. On an iPad/iPhone home-screen
// app this breaks out to Safari — the ONLY place iOS can print — where the auto-print fires or
// the reader tells the user to tap Share then Print. Opening a real URL (not window.print on
// the installed app, which iOS makes a no-op) is what makes printing work everywhere.
function printChapter(id){
  const url=location.pathname+'?print='+encodeURIComponent(id);
  const w=window.open(url,'_blank');
  if(!w){ // pop-ups blocked: fall back to printing this section in place
    document.querySelectorAll('.chapter.print-target').forEach(x=>x.classList.remove('print-target'));
    const el=document.getElementById(id); if(!el)return;
    el.classList.add('print-target'); document.body.classList.add('single-print');
    const clean=()=>{document.body.classList.remove('single-print');el.classList.remove('print-target');
                     window.removeEventListener('afterprint',clean)};
    window.addEventListener('afterprint',clean);
    setTimeout(()=>window.print(),100);
  }
}
// If this page was opened as a single-section print view, show only that chapter. On a
// computer the print dialog opens by itself; on iOS the browser forbids a page from starting
// a print, so we don't pretend a button can — we show the real, working path (Share -> Print).
(function(){
  const pid=new URLSearchParams(location.search).get('print');
  if(!pid) return;
  const el=document.getElementById(pid);
  if(!el){document.title='Section not found';return;}
  document.body.classList.add('single-print');
  el.classList.add('print-target');
  const isIOS=/iPad|iPhone|iPod/.test(navigator.userAgent)||
              (navigator.platform==='MacIntel'&&navigator.maxTouchPoints>1);
  const back='<a href="'+location.pathname+'">← Back to the manual</a>';
  const tip=document.createElement('div');
  tip.id='printtip';
  if(isIOS){
    // iOS cannot print from JavaScript — only the user can, via Safari's Share menu.
    tip.innerHTML='<b>To print or save this page on your iPad or iPhone:</b> tap the '+
      '<b>Share</b> button (the square with an up-arrow, in Safari’s toolbar), then choose '+
      '<b>Print</b> — or <b>Save to Files</b> to keep it as a PDF. Only this one section will print.'+
      '<div class="pt-actions">'+back+'</div>';
  }else{
    tip.innerHTML='Opening your print dialog… if it didn’t appear, use the button below.'+
      '<div class="pt-actions"><button type="button" onclick="window.print()">Print now</button>'+back+'</div>';
  }
  document.body.prepend(tip);
  // Auto-open the dialog on desktop only (iOS silently ignores a scripted print anyway).
  if(!isIOS) window.addEventListener('load',()=>setTimeout(()=>{try{window.print();}catch(e){}},400));
})();
// ----- search -----
const box=document.getElementById('search'), results=document.getElementById('results');
function esc(s){return s.replace(/[&<>]/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;'}[c]))}
function snippet(text,q){
  const i=text.toLowerCase().indexOf(q.toLowerCase());
  if(i<0) return esc(text.slice(0,140))+'…';
  const a=Math.max(0,i-50),b=Math.min(text.length,i+q.length+90);
  const pre=(a>0?'…':'')+esc(text.slice(a,i));
  const hit='<mark>'+esc(text.slice(i,i+q.length))+'</mark>';
  const post=esc(text.slice(i+q.length,b))+(b<text.length?'…':'');
  return pre+hit+post;
}
function runSearch(){
  const q=box.value.trim();
  if(q.length<2){results.classList.remove('show');results.innerHTML='';return;}
  const ql=q.toLowerCase();
  const hits=[];
  for(const s of SEARCH){
    const hay=(s.title+' '+s.text).toLowerCase();
    let idx=hay.indexOf(ql), n=0;
    while(idx>=0){n++;idx=hay.indexOf(ql,idx+ql.length);}
    if(n>0) hits.push({s,n});
  }
  hits.sort((a,b)=>b.n-a.n);
  if(!hits.length){results.innerHTML='<div id="noresults">No matches for “'+esc(q)+'”.</div>';
                   results.classList.add('show');return;}
  results.innerHTML=hits.slice(0,40).map(h=>
    '<a class="result" href="#'+h.s.id+'"><div class="g">'+esc(h.s.guide)+'</div>'+
    '<div class="t">'+esc(h.s.title)+'</div><div class="s">'+snippet(h.s.text,q)+'</div></a>').join('');
  results.classList.add('show');
}
box.addEventListener('input',runSearch);
results.addEventListener('click',e=>{if(e.target.closest('.result')){results.classList.remove('show');box.value='';}});
document.addEventListener('keydown',e=>{if(e.key==='Escape'){results.classList.remove('show');}});
// register service worker for offline (no-op when opened as a local file)
if('serviceWorker' in navigator && location.protocol.startsWith('http')){
  window.addEventListener('load',()=>navigator.serviceWorker.register('service-worker.js').catch(()=>{}));
}
</script>
</body>
</html>
"""

_MANIFEST = """{
  "name": "__PROJECT__ Manuals",
  "short_name": "__PROJECT__",
  "description": "All __PROJECT__ guides in one offline, searchable reader.",
  "start_url": ".",
  "scope": ".",
  "display": "browser",
  "orientation": "any",
  "background_color": "#1F3A5F",
  "theme_color": "#1F3A5F",
  "icons": [
    { "src": "icon.svg", "sizes": "any", "type": "image/svg+xml", "purpose": "any" }
  ]
}
"""

# Simple, dependency-free navy+gold "book + signal" icon.
_ICON = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512">
<rect width="512" height="512" rx="96" fill="#1F3A5F"/>
<rect x="150" y="120" width="220" height="272" rx="14" fill="#EAF0F6"/>
<rect x="150" y="120" width="34" height="272" rx="14" fill="#D9A521"/>
<rect x="208" y="168" width="130" height="16" rx="8" fill="#1F3A5F"/>
<rect x="208" y="206" width="130" height="12" rx="6" fill="#64748B"/>
<rect x="208" y="236" width="104" height="12" rx="6" fill="#64748B"/>
<rect x="208" y="266" width="130" height="12" rx="6" fill="#64748B"/>
<g fill="none" stroke="#D9A521" stroke-width="13" stroke-linecap="round">
<path d="M300 300 q28 28 0 56"/><path d="M324 282 q52 46 0 92"/>
</g>
<circle cx="292" cy="328" r="11" fill="#D9A521"/>
</svg>
"""

_SW = """// Offline cache for the __PROJECT__ Manuals reader.
const CACHE='__SLUG__-manuals-v1';
const ASSETS=['./','./index.html','./manifest.webmanifest','./icon.svg'];
self.addEventListener('install',e=>{self.skipWaiting();
  e.waitUntil(caches.open(CACHE).then(c=>c.addAll(ASSETS)).catch(()=>{}));});
self.addEventListener('activate',e=>{e.waitUntil(
  caches.keys().then(ks=>Promise.all(ks.filter(k=>k!==CACHE).map(k=>caches.delete(k)))).then(()=>self.clients.claim()));});
self.addEventListener('fetch',e=>{
  if(e.request.method!=='GET')return;
  e.respondWith(
    fetch(e.request).then(r=>{const cp=r.clone();
      caches.open(CACHE).then(c=>c.put(e.request,cp)).catch(()=>{});return r;})
    .catch(()=>caches.match(e.request).then(m=>m||caches.match('./index.html'))));
});
"""


def main():
    out = os.path.join(HERE, "reader")
    if "--out" in sys.argv:
        out = sys.argv[sys.argv.index("--out") + 1]
    os.makedirs(out, exist_ok=True)
    page = build()
    with open(os.path.join(out, "index.html"), "w", encoding="utf-8", newline="\n") as f:
        f.write(page)
    with open(os.path.join(out, "manifest.webmanifest"), "w", encoding="utf-8", newline="\n") as f:
        f.write(_MANIFEST.replace("__PROJECT__", PROJECT))
    with open(os.path.join(out, "icon.svg"), "w", encoding="utf-8", newline="\n") as f:
        f.write(_ICON)
    with open(os.path.join(out, "service-worker.js"), "w", encoding="utf-8", newline="\n") as f:
        f.write(_SW.replace("__PROJECT__", PROJECT).replace("__SLUG__", re.sub(r"[^a-z0-9]+", "-", PROJECT.lower())))
    if PDFS:
        os.makedirs(os.path.join(out, "pdf"), exist_ok=True)
        for src_pdf in PDFS.values():
            shutil.copyfile(src_pdf, os.path.join(out, "pdf", os.path.basename(src_pdf)))
    size = os.path.getsize(os.path.join(out, "index.html"))
    print(f"OK — {PROJECT} reader written to {out}  (index.html {size//1024} KB, "
          f"{len(GUIDES)} guides, {len(PDFS)} PDF download(s))")


if __name__ == "__main__":
    main()
