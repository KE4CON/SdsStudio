# -*- coding: utf-8 -*-
"""
SDS Studio — Hardware Test Checklist builder.

The items live in checklist_data.py (that file is the source of truth for the checklist).
This script lays them out as printable Letter-size HTML and prints each one to PDF with headless
Chromium (Playwright), the same navy + gold house colors as docs/docs_generators/style.py.

Run:   python docs/test-checklist/build.py
Writes docs/published/SdsStudio_Test_Checklist_<OS>.pdf for Windows, macOS, Linux and
RaspberryPi, plus SdsStudio_Test_Checklist_All.pdf. Set KEEP_HTML=1 to keep the HTML beside them
(in docs/test-checklist/out/) for debugging.

Checks it makes before printing (the build stops on any of them):
  * every ★ item names a key of UNVERIFIED;
  * every UNVERIFIED quote is found word for word in CLAUDE.md (so the last page's line numbers
    are real, and a reworded CLAUDE.md line fails the build instead of going stale);
  * no {{token}} is left unreplaced.
"""
import html
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
PUBLISHED = os.path.join(ROOT, "docs", "published")
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(ROOT, "docs", "docs_generators"))

import checklist_data as D  # noqa: E402

# House palette — the same values as docs/docs_generators/style.py (read from it, not retyped).
try:
    import style as _style  # needs python-docx; fall back to the same literal values without it
    NAVY, NAVY_DEEP, GOLD, PANEL, INK, MUTED = (
        "#" + _style.NAVY_HEX, "#" + _style.NAVY_DEEP_HEX, "#" + _style.GOLD_HEX,
        "#" + _style.PANEL_HEX, "#%s" % str(_style.INK), "#%s" % str(_style.MUTED))
except Exception:  # pragma: no cover
    NAVY, NAVY_DEEP, GOLD, PANEL, INK, MUTED = "#1F3A5F", "#17314F", "#D9A521", "#EAF0F6", "#222B38", "#64748B"
GOLD_PALE = "#FFF6DA"

OS_ORDER = ("win", "mac", "linux", "pi")
CODE_STARTS = ("sds ", "& ", "sudo ", "ls ", "curl ", "irm ", "which ", "groups", "uname", "ssh ", "cd ",
               "brew ", "ping ", "xattr ", "systemctl ", "rigctl", "pkill ", "sdsstudio", "lsusb", "Copy-Item", "cp ",
               "mkdir", "open -a", "echo $?", "$LASTEXITCODE", '"hitsCsv"', '"https"')


# ------------------------------------------------------------------------------------------ checks
def _fold(t):
    return re.sub(r"\s+", " ", t)


def resolve_unverified():
    """Find each UNVERIFIED quote in CLAUDE.md; return {key: (label, quote, line)}."""
    path = os.path.join(ROOT, "CLAUDE.md")
    text = open(path, encoding="utf-8").read()
    # Map each position of the whitespace-folded text back to a line number.
    folded, lines, line = [], [], 1
    prev_space = False
    for ch in text:
        if ch.isspace():
            if not prev_space:
                folded.append(" "); lines.append(line)
            prev_space = True
        else:
            folded.append(ch); lines.append(line); prev_space = False
        if ch == "\n":
            line += 1
    folded = "".join(folded)
    start = folded.find("## Unverified on hardware")
    if start < 0:
        sys.exit("CLAUDE.md has no '## Unverified on hardware' section.")
    out, missing = {}, []
    for key, (label, quote) in D.UNVERIFIED.items():
        i = folded.find(_fold(quote), start)
        if i < 0:
            missing.append(f"  {key}: {quote!r}")
        else:
            out[key] = (label, quote, lines[i])
    if missing:
        sys.exit("These UNVERIFIED quotes are not in CLAUDE.md's 'Unverified on hardware' section "
                 "(CLAUDE.md changed? update checklist_data.py):\n" + "\n".join(missing))
    return out


def stars_of(it):
    """An item's star keys: None, one key, or a tuple of keys."""
    st = it["star"]
    return () if not st else ((st,) if isinstance(st, str) else tuple(st))


def check_stars():
    bad = [(s["title"], it["do"][:50]) for s in D.SECTIONS for it in s["items"]
           for k in stars_of(it) if k not in D.UNVERIFIED]
    if bad:
        sys.exit("Unknown star keys: %r" % bad)


# ------------------------------------------------------------------------------------------ text
def subst(text, osd):
    def rep(m):
        k = m.group(1)
        if k not in osd:
            sys.exit(f"Unknown token {{{{{k}}}}} in: {text[:80]}")
        return osd[k]
    out = re.sub(r"\{\{(\w+)\}\}", rep, text)
    if "{{" in out:
        sys.exit("Unreplaced token in: " + out)
    return out


def rich(text):
    """Escape, then show commands (chunks set off by two or more spaces that start like a command)
    in a code font."""
    parts = re.split(r" {2,}", text)
    out = []
    for p in parts:
        if not p:
            continue
        e = html.escape(p)
        out.append(f"<code>{e}</code>" if p.lstrip().startswith(CODE_STARTS) else e)
    return " ".join(out)


def items_for(os_key):
    secs = []
    for s in D.SECTIONS:
        if os_key not in s["os"]:
            continue
        its = [it for it in s["items"] if (it["os"] or s["os"]) and os_key in (it["os"] or s["os"])]
        if its:
            secs.append((s, its))

    def order(x):
        n = x[0]["num"]
        return int(re.match(r"\d+", n).group(0))
    secs.sort(key=order)
    return secs


# ------------------------------------------------------------------------------------------ html
BOX = '<span class="box">☐</span>'


def radio_cells(m):
    na = '<td class="chk na">n/a</td>'
    yes = f'<td class="chk">{BOX}</td>'
    if m == "pc":
        return f'<td class="chk done" colspan="2">{BOX}<span class="donel">done</span></td>'
    if m == "100":
        return yes + na
    if m == "200":
        return na + yes
    return yes + yes


def table_head(title_html=""):
    # The section title is the first header row, so it repeats (with the column headings) at the
    # top of every page the section runs onto, and can never be left alone at the foot of a page.
    title = (f"<tr class='sechead'><th colspan='7'>{title_html}</th></tr>" if title_html else "")
    return ("<thead>" + title + "<tr><th class='c-n'>#</th><th class='c-do'>Action</th><th class='c-ex'>Expected result</th>"
            "<th class='c-r'>SDS100</th><th class='c-r'>SDS200</th><th class='c-pf'>Pass / Fail</th>"
            "<th class='c-no'>Notes</th></tr></thead>")


def colgroup():
    return ("<colgroup><col class='c-n'><col class='c-do'><col class='c-ex'><col class='c-r'><col class='c-r'>"
            "<col class='c-pf'><col class='c-no'></colgroup>")


def render_os_body(os_key, unv, stars_out):
    osd = D.OS[os_key]
    secs = items_for(os_key)
    parts = []
    parts.append(f"""
<section class="cover">
  <div class="band">
    <div class="kicker">SDS STUDIO · HARDWARE TEST CHECKLIST</div>
    <h1>{html.escape(osd['name'])}</h1>
    <div class="sub">Uniden SDS100 and SDS200 · Checklist {D.REVISION} · {D.DATE}</div>
  </div>
  <div class="gold-rule"></div>
  <div class="howto">
    <h3>How to use this checklist</h3>
    <ul>
      <li><b>Work from top to bottom.</b> Do each step on each radio, then tick that radio's box
        (<b>SDS100</b> {BOX}, <b>SDS200</b> {BOX}). A {BOX}<span class="donel">done</span> box means the step is
        about this computer, not a radio.</li>
      <li><b>Pass / Fail:</b> tick P or F. For anything other than a clean pass, write in <b>Notes</b> exactly what
        you saw — copy messages word for word.</li>
      <li><b>n/a</b> means the step does not apply to that radio (for example network, UDP and audio on the
        SDS100, or battery settings on the SDS200).</li>
      <li><span class="star">★</span> marks a step that confirms something on the project's
        <i>Unverified on hardware</i> list. Write what really happened even when it passes. The last page
        lists every ★ step against the line it settles.</li>
      <li><b>Every address, port, drive, ZIP code and name in a step is an example.</b> Use your own real value —
        write yours in the box below once and use it everywhere.</li>
      <li>No account or extra equipment for a step (RadioReference, Home Assistant, a ham rig…)? Write
        <i>skipped</i> — that is not a failure.</li>
      <li>Report failures at <b>{D.ISSUES_URL}</b> (see the sign-off page).</li>
    </ul>
  </div>
  <table class="vals">
    <tr><th colspan="4">Your real values (examples in gray)</th></tr>
    <tr><td>SDS100 serial port</td><td class="eg">{html.escape(osd['port'])}</td>
        <td>SDS200 serial port</td><td class="eg">{html.escape(osd['port'])}</td></tr>
    <tr><td>SDS100 card location</td><td class="eg">{html.escape(osd['card'])}</td>
        <td>SDS200 card location</td><td class="eg">{html.escape(osd['card2'])}</td></tr>
    <tr><td>SDS200 network address</td><td class="eg">192.168.1.60</td>
        <td>Your ZIP code</td><td class="eg">60098</td></tr>
    <tr><td>Busy channel (MHz)</td><td class="eg">154.4150</td>
        <td>Busy talkgroup</td><td class="eg">STARCOM21 TG 4410</td></tr>
    <tr><td>The sds command here</td><td class="eg" colspan="3">{html.escape(osd['sds'])}</td></tr>
  </table>
</section>""")

    n_items = 0
    for s, its in secs:
        intro = subst(s["intro"], osd)
        title = subst(s["title"], osd)
        rows = []
        for i, it in enumerate(its, 1):
            n_items += 1
            num = f"{s['num']}.{i}" if re.fullmatch(r"\d+", s["num"]) else "abcdefghij"[i - 1]
            do = rich(subst(it["do"], osd))
            ex = rich(subst(it["expect"], osd))
            keys = stars_of(it)
            cls = ""
            mark = ""
            if keys:
                cls = " class='starrow'"
                mark = "<div class='star'>★</div>"
                for star in keys:
                    label, quote, line = unv[star]
                    ex += (f"<div class='starnote'>★ Confirms an unverified item: {html.escape(label)} — "
                           f"CLAUDE.md line {line}</div>")
                    stars_out.append((num, star))
            rows.append(f"<tr{cls}><td class='num'>{num}{mark}</td><td>{do}</td><td>{ex}</td>"
                        f"{radio_cells(it['m'])}<td class='chk pf'>{BOX}&nbsp;P<br>{BOX}&nbsp;F</td><td></td></tr>")
        head = f"<span class='sn'>{html.escape(s['num'])}</span> {html.escape(title)}"
        intro_row = (f"<tr class='introrow'><td colspan='7'>{rich(intro)}</td></tr>" if intro else "")
        parts.append(f"""
<section class="sec">
  <table class="items">{colgroup()}{table_head(head)}<tbody>{intro_row}{''.join(rows)}</tbody></table>
</section>""")

    # Sign-off
    parts.append(f"""
<section class="sec signoff">
  <h2><span class="sn">17</span> Final sign-off</h2>
  <table class="sign">
    <tr><td>Tester (name, call sign)</td><td></td><td>Date(s) tested</td><td></td></tr>
    <tr><td>Operating system and version</td><td colspan="3"></td></tr>
    <tr><td>Computer (model, chip)</td><td colspan="3"></td></tr>
    <tr><td>SDS Studio version (Preferences → Updates)</td><td colspan="3"></td></tr>
    <tr><td>SDS100 firmware (sds card-info)</td><td></td><td>SDS200 firmware</td><td></td></tr>
    <tr><td>SDS100 database date</td><td></td><td>SDS200 database date</td><td></td></tr>
    <tr><td>Items passed / failed / skipped</td><td colspan="3"></td></tr>
  </table>
  <h3>Summary of failures</h3>
  <table class="fails">
    <tr><th class="f-n">Item #</th><th>What went wrong (exact message)</th><th class="f-i">Issue #</th></tr>
    {''.join('<tr><td></td><td></td><td></td></tr>' for _ in range(8))}
  </table>
  <div class="howto send">
    <h3>Where to send the results</h3>
    <p>Open an issue for each failure at <b>{D.ISSUES_URL}</b> (GitHub → KE4CON/SdsStudio → Issues). Include the
    item number, your operating system and version, the radio model and how it was connected (SD card, USB serial
    or network), the SDS Studio version, and the exact message. For the station server add the output of
    <code>sudo journalctl -u sdsstudio-server -n 50</code>. <b>Never post an access token</b> — write
    <code>"token": "(removed)"</code> instead. Send the ★ results (last page) too, pass or fail: they settle the
    project's open questions.</p>
  </div>
  <p class="sigline">Signed: ______________________________________ &nbsp;&nbsp; Date: ________________</p>
</section>""")

    # Unverified page
    by_key = {}
    for num, key in stars_out:
        by_key.setdefault(key, []).append(num)
    rows = []
    for key in sorted(by_key, key=lambda k: (unv[k][2], list(D.UNVERIFIED).index(k))):
        label, quote, line = unv[key]
        rows.append(f"<tr><td class='num'>{', '.join(by_key[key])}</td><td>{html.escape(label)}</td>"
                    f"<td class='q'>“{html.escape(quote)}”</td><td class='ln'>{line}</td>"
                    f"<td class='chk res'>{BOX}&nbsp;Confirmed<br>{BOX}&nbsp;Different<br>{BOX}&nbsp;Not tested</td></tr>")
    parts.append(f"""
<section class="sec unv">
  <h2><span class="sn">★</span> Unverified items this test settles</h2>
  <p class="intro">Each row is a line in CLAUDE.md, section “Unverified on hardware”. The ★ steps listed beside
  it confirm or correct it on real radios. Tick the result; for <b>Different</b>, the step's Notes say what the
  radio really did. The developer then moves the line to “Verified on a real card” or fixes the code.</p>
  <table class="items unvt"><thead><tr><th class='u-n'>★ steps</th><th class='u-a'>Area</th>
  <th>CLAUDE.md says (unverified)</th><th class='u-l'>Line</th><th class='u-r'>Result</th></tr></thead>
  <tbody>{''.join(rows)}</tbody></table>
</section>""")
    return "\n".join(parts), n_items


CSS = f"""
@page {{ size: Letter; margin: 0.72in 0.42in 0.62in 0.42in; }}
* {{ box-sizing: border-box; }}
html, body {{ background: #fff; color: {INK}; font-family: "DejaVu Sans", "Segoe UI", Arial, sans-serif;
  font-size: 8.1pt; line-height: 1.28; margin: 0; }}
code {{ font-family: "DejaVu Sans Mono", Consolas, monospace; font-size: 7.3pt; background: #F1F5F9;
  border: 0.5pt solid #D5DEE8; border-radius: 2px; padding: 0 2px; overflow-wrap: anywhere; }}
.box {{ font-family: "DejaVu Sans", sans-serif; font-size: 11pt; line-height: 1; color: {NAVY}; }}
.donel {{ font-size: 6.8pt; color: {MUTED}; margin-left: 2px; }}
.cover .band {{ background: {NAVY}; color: #fff; padding: 14px 18px 12px; border-radius: 3px 3px 0 0; }}
.cover .kicker {{ color: {GOLD}; font-size: 8pt; letter-spacing: 1.6px; font-weight: bold; }}
.cover h1 {{ margin: 4px 0 2px; font-size: 20pt; }}
.cover .sub {{ color: #C7D6E8; font-size: 9pt; }}
.gold-rule {{ height: 4px; background: {GOLD}; margin-bottom: 10px; }}
.howto {{ background: {PANEL}; border-left: 4px solid {GOLD}; padding: 8px 12px 6px; margin: 0 0 10px; }}
.howto h3 {{ margin: 0 0 4px; color: {NAVY}; font-size: 10pt; }}
.howto ul {{ margin: 0; padding-left: 16px; }} .howto li {{ margin: 0 0 3px; }}
.howto p {{ margin: 0 0 4px; }}
table {{ border-collapse: collapse; width: 100%; }}
table.vals td, table.vals th {{ border: 0.6pt solid #B8C4D2; padding: 5px 6px; height: 22px; }}
table.vals th {{ background: {NAVY_DEEP}; color: #fff; text-align: left; font-size: 8.5pt; }}
table.vals td.eg {{ color: #9AA6B5; font-style: italic; width: 30%; }}
.sec {{ margin-top: 12px; }}
h2 {{ background: {NAVY}; color: #fff; font-size: 11pt; margin: 0 0 0; padding: 5px 10px;
  border-bottom: 3px solid {GOLD}; break-after: avoid; page-break-after: avoid; }}
h2 .sn {{ color: {GOLD}; margin-right: 6px; }}
p.intro {{ margin: 4px 2px 6px; color: {MUTED}; break-after: avoid; page-break-after: avoid; }}
table.items {{ table-layout: fixed; }}
table.items thead {{ display: table-header-group; }}
table.items th {{ background: {NAVY_DEEP}; color: #fff; font-size: 7.6pt; padding: 4px 4px; text-align: left;
  border: 0.6pt solid {NAVY_DEEP}; }}
table.items td {{ border: 0.6pt solid #B8C4D2; padding: 4px 5px; vertical-align: top; overflow-wrap: anywhere; }}
table.items tr {{ break-inside: avoid; page-break-inside: avoid; }}
table.items tbody tr:nth-child(even) td {{ background: #F8FAFC; }}
table.items tr.starrow td {{ background: {GOLD_PALE} !important; }}
col.c-n {{ width: 0.5in; }} col.c-do {{ width: 2.38in; }} col.c-ex {{ width: 2.38in; }}
col.c-r {{ width: 0.52in; }} col.c-pf {{ width: 0.5in; }} col.c-no {{ width: 0.86in; }}
td.num {{ font-weight: bold; color: {NAVY}; text-align: center; }}
tr.sechead th {{ background: {NAVY}; color: #fff; font-size: 11pt; padding: 5px 8px;
  border: none; border-bottom: 3px solid {GOLD}; }}
tr.sechead .sn {{ color: {GOLD}; margin-right: 6px; }}
tr.introrow {{ break-after: avoid; page-break-after: avoid; break-inside: avoid; }}
tr.introrow td {{ background: #fff !important; color: {MUTED}; border-left: none; border-right: none;
  padding: 4px 2px 6px; }}
td.num {{ white-space: nowrap; }}

td.chk {{ text-align: center; vertical-align: middle; }}
td.na {{ color: #8A97A8; font-style: italic; font-size: 7.4pt; background: #EEF2F6 !important; }}
td.pf {{ text-align: left; font-size: 7.4pt; line-height: 1.55; white-space: nowrap; }}
.star {{ color: {GOLD}; font-size: 11pt; line-height: 1; }}
span.star {{ font-size: 10pt; }}
.starnote {{ margin-top: 3px; color: #8A6D00; font-size: 7pt; font-weight: bold; }}
table.sign td {{ border: 0.6pt solid #B8C4D2; padding: 6px; height: 26px; }}
table.sign td:nth-child(odd) {{ background: {PANEL}; width: 24%; font-weight: bold; color: {NAVY}; }}
.signoff h3 {{ color: {NAVY}; margin: 10px 0 4px; font-size: 10pt; }}
table.fails th {{ background: {NAVY_DEEP}; color: #fff; text-align: left; padding: 4px; }}
table.fails td {{ border: 0.6pt solid #B8C4D2; height: 24px; }}
th.f-n {{ width: 0.8in; }} th.f-i {{ width: 0.9in; }}
.send {{ margin-top: 10px; }}
.sigline {{ margin-top: 18px; font-size: 9pt; }}
.signoff {{ break-before: page; page-break-before: always; }}
.unv {{ break-before: page; page-break-before: always; }}
th.u-n {{ width: 0.95in; }} th.u-a {{ width: 1.25in; }} th.u-l {{ width: 0.42in; }} th.u-r {{ width: 0.95in; }}
table.unvt td.q {{ font-style: italic; }}
table.unvt td.ln {{ text-align: center; font-weight: bold; color: {NAVY}; }}
td.res {{ text-align: left; font-size: 7.2pt; line-height: 1.5; white-space: nowrap; }}
.part {{ break-before: page; page-break-before: always; }}
.allcover {{ text-align: left; }}
.allcover table td {{ border: 0.6pt solid #B8C4D2; padding: 6px 8px; }}
"""


def page(body, title):
    return (f"<!doctype html><html lang='en'><head><meta charset='utf-8'><title>{html.escape(title)}</title>"
            f"<style>{CSS}</style></head><body>{body}</body></html>")


def header_footer(label):
    font = "font-family:'DejaVu Sans',Arial,sans-serif;font-size:7.5pt;"
    header = (f"<div style=\"{font}width:100%;margin:0 0.42in;padding-bottom:3px;border-bottom:1.5px solid {GOLD};"
              f"color:{NAVY};display:flex;justify-content:space-between;-webkit-print-color-adjust:exact;\">"
              f"<span style='font-weight:bold'>SDS Studio — Hardware Test Checklist — {html.escape(label)}</span>"
              f"<span style='color:{MUTED}'>Checklist {D.REVISION} · {D.DATE}</span></div>")
    footer = (f"<div style=\"{font}width:100%;margin:0 0.42in;padding-top:3px;border-top:0.8px solid #B8C4D2;"
              f"color:{MUTED};display:flex;justify-content:space-between;\">"
              f"<span>SDS Studio — Hardware Test Checklist — {html.escape(label)}</span>"
              f"<span>Page <span class='pageNumber'></span> of <span class='totalPages'></span></span></div>")
    return header, footer


def browser_channel():
    """
    Which Chromium to print with. CHECKLIST_BROWSER overrides ("msedge", "chrome", or "chromium" for
    Playwright's own download). Default: on Windows, the Microsoft Edge every Windows 10/11 PC already
    has — so only `pip install playwright` is needed, no `playwright install` browser download;
    elsewhere, Playwright's bundled Chromium.
    """
    choice = os.environ.get("CHECKLIST_BROWSER", "").strip().lower()
    if choice:
        return None if choice == "chromium" else choice
    return "msedge" if sys.platform == "win32" else None


def print_pdfs(jobs):
    from playwright.sync_api import sync_playwright
    os.environ.setdefault("PLAYWRIGHT_BROWSERS_PATH", "/opt/pw-browsers")
    channel = browser_channel()
    with sync_playwright() as p:
        browser = p.chromium.launch(channel=channel) if channel else p.chromium.launch()
        print("printing with", channel or "Playwright's Chromium")
        pg = browser.new_page()
        for html_text, label, out in jobs:
            pg.set_content(html_text, wait_until="load")
            h, f = header_footer(label)
            pg.pdf(path=out, format="Letter", print_background=True, display_header_footer=True,
                   header_template=h, footer_template=f, prefer_css_page_size=True)
            print("wrote", os.path.relpath(out, ROOT))
        browser.close()


def main():
    check_stars()
    unv = resolve_unverified()
    os.makedirs(PUBLISHED, exist_ok=True)
    jobs, bodies, stats = [], {}, {}
    for k in OS_ORDER:
        stars = []
        body, n = render_os_body(k, unv, stars)
        bodies[k] = body
        stats[k] = (n, len({num for num, _ in stars}), len({s for _, s in stars}))
        osd = D.OS[k]
        jobs.append((page(body, f"SDS Studio Test Checklist — {osd['name']}"), osd["name"],
                     os.path.join(PUBLISHED, f"SdsStudio_Test_Checklist_{osd['file']}.pdf")))

    rows = "".join(f"<tr><td><b>{html.escape(D.OS[k]['name'])}</b></td><td>{stats[k][0]} steps</td>"
                   f"<td>{stats[k][1]} ★ steps</td></tr>" for k in OS_ORDER)
    allbody = (f"""<section class="cover allcover"><div class="band"><div class="kicker">SDS STUDIO · HARDWARE TEST
    CHECKLIST</div><h1>All operating systems</h1><div class="sub">Uniden SDS100 and SDS200 · Checklist {D.REVISION}
    · {D.DATE}</div></div><div class="gold-rule"></div>
    <div class="howto"><h3>What is in this book</h3><p>The four checklists, one after another. Each is complete on
    its own — with its own “How to use” box, sign-off page and list of the unverified items it settles. Print only
    the part for the computer you are testing on, or use the separate PDF for it.</p></div>
    <table>{rows}</table></section>"""
               + "".join(f"<div class='part'>{bodies[k]}</div>" for k in OS_ORDER))
    jobs.append((page(allbody, "SDS Studio Test Checklist — All"), "All operating systems",
                 os.path.join(PUBLISHED, "SdsStudio_Test_Checklist_All.pdf")))

    if os.environ.get("KEEP_HTML"):
        od = os.path.join(HERE, "out"); os.makedirs(od, exist_ok=True)
        for h, label, out in jobs:
            open(os.path.join(od, os.path.basename(out)[:-4] + ".html"), "w", encoding="utf-8").write(h)
    print_pdfs(jobs)
    for k in OS_ORDER:
        n, s, u = stats[k]
        print(f"{D.OS[k]['name']:32s} {n:4d} steps  {s:3d} ★ steps  {u:3d} unverified lines")
    unused = [k for k in D.UNVERIFIED if not any(k in stars_of(it) for s in D.SECTIONS for it in s["items"])]
    if unused:
        print("NOTE: UNVERIFIED keys with no ★ step:", ", ".join(unused))


if __name__ == "__main__":
    main()
