"""
SDS Studio — User Manual builder (house doc pipeline).

Markdown is the living source of truth; chapters live in ./chapters/*.json.
Run:  python build.py   -> writes ./SdsStudio_User_Manual.md and ../published/SdsStudio_User_Manual.docx
Env:  GUIDE_OUT overrides the .docx path (use it when Word has the file locked).
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "docs_generators"))
from guide_build import build_guide  # noqa: E402

if __name__ == "__main__":
    build_guide(
        HERE,
        file_stem="SdsStudio_User_Manual",
        md_title="SDS Studio User Manual",
        md_subtitle="Every screen, button, and option in SDS Studio, explained in plain language.",
        header_title="SDS Studio — User Manual",
        header_sub="Uniden SDS100 · SDS200  ·  programming and live control",
        doc_kind="USER MANUAL",
        subtitle="Programming, Monitoring & Control",
        tagline="Every screen, every button, every option — and what to do when something goes wrong.",
        out_env="GUIDE_OUT",
    )
