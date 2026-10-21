import sys, wave, subprocess, json, os
sys.path.insert(0, '.')
from narration import NARRATION
from piper import PiperVoice, SynthesisConfig
V = os.environ.get('PIPER_VOICE', 'en_US-lessac-high.onnx')  # path to the Piper voice model
voice = PiperVoice.load(V)
cfg = SynthesisConfig(length_scale=1.0)
durs = {}
for sid, lines in NARRATION.items():
    for i, text in enumerate(lines):
        base = f'audio/{sid}-{i}'
        with wave.open(base + '.wav', 'wb') as w:
            voice.synthesize_wav(text, w, syn_config=cfg)
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', base + '.wav', '-ac', '1', '-ar', '22050',
                        '-c:a', 'libmp3lame', '-b:a', '32k', base + '.mp3'], check=True)
        d = float(subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', base + '.mp3'],
                                 capture_output=True, text=True).stdout)
        durs[f'{sid}-{i}'] = round(d, 2)
        os.remove(base + '.wav')
        print(sid, i, d, flush=True)
json.dump(durs, open('audio/durations.json', 'w'), indent=1)
