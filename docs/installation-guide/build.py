"""
SDS Studio — Installation Guide builder (house doc pipeline).

Markdown is the living source of truth; chapters live in ./chapters/*.json.
Run:  python build.py   -> writes ./SdsStudio_Installation_Guide.md and ../published/SdsStudio_Installation_Guide.docx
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
        file_stem="SdsStudio_Installation_Guide",
        md_title="SDS Studio Installation Guide",
        md_subtitle="Install the app, connect your SDS100 or SDS200, and set up every option — step by step, in plain language.",
        header_title="SDS Studio — Installation Guide",
        header_sub="Uniden SDS100 · SDS200  ·  programming and live control",
        doc_kind="INSTALLATION GUIDE",
        subtitle="Installing and Connecting",
        tagline="Install the app, connect your scanner, and set up every option — step by step.",
        out_env="GUIDE_OUT",
    )
