"""
Shared builder for the three SDS Studio guides (house doc pipeline).

Each guide folder (installation-guide, user-manual, programming-guide) keeps its chapters as
per-chapter JSON under ./chapters/*.json — the living source of truth — and a tiny build.py that
calls build_guide() with its titles. This module writes:
  * a Markdown mirror next to the chapters (regenerated on every build), and
  * the styled navy + gold .docx in ../published/ via style.py, and
  * a printable .pdf beside it via make_pdf.py (Word on Windows, else LibreOffice; Contents page filled in).

It is the same block format as IcomRigControl's installation-guide/build.py
(h1/h2/p/steps/bullets/callout/screenshot/code/table), plus `image` (a real picture, with optional
build-time crop/redact — see style.image), factored into one place so the three
guides cannot drift apart (FieldCommand's copy-pasted generators are the cautionary tale).

Requires: Python 3 + python-docx  (pip install python-docx)
"""
import datetime
import glob
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import style as S  # noqa: E402


def load_chapters(guide_dir):
    out = []
    for path in sorted(glob.glob(os.path.join(guide_dir, "chapters", "*.json"))):
        with open(path, encoding="utf-8") as f:
            raw = json.load(f)
        ch = raw.get("chapter", raw)
        out.append((int(raw.get("order", ch.get("order", 999))), ch))
    out.sort(key=lambda x: x[0])
    return out


def _md_inline(text):
    return re.sub(r"__(.+?)__", r"*\1*", str(text))


def _md_blocks(blocks):
    lines = []
    for blk in blocks:
        if not isinstance(blk, dict):
            continue
        if "h1" in blk:
            lines.append(f"\n## {blk['h1']}\n")
        elif "h2" in blk:
            lines.append(f"\n### {blk['h2']}\n")
        elif "p" in blk:
            lines.append(_md_inline(blk["p"]) + "\n")
        elif "steps" in blk:
            lines += [f"{i}. {_md_inline(s)}" for i, s in enumerate(blk["steps"], 1)]
            lines.append("")
        elif "bullets" in blk:
            lines += [f"- {_md_inline(b)}" for b in blk["bullets"]]
            lines.append("")
        elif "callout" in blk:
            c = blk["callout"] if isinstance(blk["callout"], dict) else {}
            label = c.get("label", c.get("kind", "NOTE").upper())
            lines.append(f"> **{label}** — {_md_inline(c.get('text', ''))}\n")
        elif "screenshot" in blk:
            lines.append(f"> _[Figure: {blk['screenshot']}]_\n")
        elif "image" in blk:
            # Paths are relative to the guide folder, which is where the .md mirror is written.
            # The Markdown links the original file; crop/redact apply to the .docx only.
            im = blk["image"] if isinstance(blk["image"], dict) else {"path": str(blk["image"])}
            cap = _md_inline(im.get("caption", ""))
            lines.append(f"![{cap}]({im.get('path', '')})\n")
            if cap:
                lines.append(f"*Figure: {cap}*\n")
        elif "code" in blk:
            code = blk["code"]
            code = "\n".join(code) if isinstance(code, list) else str(code)
            lines.append("```\n" + code + "\n```\n")
        elif "table" in blk:
            t = blk["table"] if isinstance(blk["table"], dict) else {}
            headers = [str(h) for h in t.get("headers", [])]
            if headers:
                lines.append("| " + " | ".join(headers) + " |")
                lines.append("| " + " | ".join(["---"] * len(headers)) + " |")
                for r in t.get("rows", []):
                    lines.append("| " + " | ".join(_md_inline(c) for c in r) + " |")
                lines.append("")
    return "\n".join(lines)


def build_guide(guide_dir, *, file_stem, md_title, md_subtitle, header_title, header_sub,
                doc_kind, subtitle, tagline, version="v1.0", out_env=None):
    """Builds <guide_dir>/<file_stem>.md and docs/published/<file_stem>.docx."""
    chapters = load_chapters(guide_dir)
    if not chapters:
        print(f"No chapters found in {guide_dir}/chapters/*.json — nothing to build yet.")
        return None

    today = datetime.date.today().strftime("%B %d, %Y")
    parts = [f"# {md_title}\n", f"*{md_subtitle}*\n",
             f"*Generated {today} · Markdown is the living source of truth.*\n", "\n---\n"]
    for number, (_o, ch) in enumerate(chapters, 1):
        parts.append(f"\n# {number}. {ch.get('title', 'Untitled')}\n")
        if ch.get("subtitle"):
            parts.append(f"*{_md_inline(ch['subtitle'])}*\n")
        parts.append(_md_blocks(ch.get("blocks", [])))
    md_path = os.path.join(guide_dir, f"{file_stem}.md")
    with open(md_path, "w", encoding="utf-8") as f:
        f.write("\n".join(parts))

    doc = S.new_document(header_title=header_title, header_sub=header_sub,
                         footer_left="SDS Studio  ·  Open-source (GPL v3)  ·  73 de KE4CON")
    S.cover(doc, kicker="UNIDEN SDS100 · SDS200", big_title="SDS Studio", subtitle=subtitle,
            doc_kind=doc_kind, version=version, tagline=tagline, author="Jim  ·  KE4CON",
            date_str=today)
    S.section_title(doc, "Contents")
    S.toc(doc)
    for number, (_o, ch) in enumerate(chapters, 1):
        S.render_chapter(doc, ch, number, base_dir=guide_dir)
    out = (out_env and os.environ.get(out_env)) or os.path.join(
        guide_dir, "..", "published", f"{file_stem}.docx")
    out = os.path.abspath(out)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    doc.save(out)
    print(f"OK — {len(chapters)} chapter(s)\n  Markdown: {md_path}\n  Word:     {out}")
    # Printable copy beside the .docx (set GUIDE_NO_PDF=1 to skip, e.g. while iterating on text).
    if not os.environ.get("GUIDE_NO_PDF"):
        import make_pdf
        make_pdf.convert([out])
    return out
