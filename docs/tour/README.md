# SDS Studio animated tour

The narrated 21-scene walkthrough published as `docs/published/SdsStudio_Tour.html` (also hosted
as Jim's private artifact "SDS Studio Tour").

- `template.html` — the player (HTML/CSS/JS); `build.py` fills in scenes, highlight positions and
  the embedded images (`img/`, cleaned and redacted copies of `docs/internal/screenshots`).
- `narration.py` — the spoken script, one line per caption step. Abbreviations are spelled out for
  the voice ("S D S two hundred", "M Q T T").
- `render_audio.py` — renders each line with Piper (offline neural TTS, voice `en_US-lessac-high`,
  downloaded from Hugging Face) to 32 kbps mono MP3. Set the voice model path at the top of the file.

Rebuild after a feature or label changes: edit `narration.py` / the scene data, run
`render_audio.py`, then `build.py`. Keep captions grounded in the real UI, as the guides are.
