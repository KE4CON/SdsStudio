"""
SDS Studio — Programming Guide builder (house doc pipeline).

Markdown is the living source of truth; chapters live in ./chapters/*.json.
Run:  python build.py   -> writes ./SdsStudio_Programming_Guide.md and ../published/SdsStudio_Programming_Guide.docx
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
        file_stem="SdsStudio_Programming_Guide",
        md_title="SDS Studio Programming Guide",
        md_subtitle="How SDS Studio works inside, and why it was built that way — the maintainer's book.",
        header_title="SDS Studio — Programming Guide",
        header_sub="Uniden SDS100 · SDS200  ·  programming and live control",
        doc_kind="PROGRAMMING GUIDE",
        subtitle="How It Works, and Why",
        tagline="The code book: what each part does, why it was built this way, and how it works.",
        out_env="GUIDE_OUT",
    )
