import itertools, json, os, re, struct, sys
from pathlib import Path
import numpy as np
import onnxruntime as rt
from piper_tts import PiperVoice, SynthesisConfig
from piper_tts.config import PiperConfig

path = Path(__file__).parent / (sys.argv[1] + ".onnx")
options = rt.SessionOptions()
options.intra_op_num_threads = min(5, max(1, (os.cpu_count() or 2) - 1))
options.inter_op_num_threads = 1
options.add_session_config_entry("session.intra_op.allow_spinning", "0")
model = PiperVoice(
    config=PiperConfig.from_dict(json.loads(path.with_suffix(".onnx.json").read_text(encoding="utf-8"))),
    session=rt.InferenceSession(str(path), sess_options=options, providers=["CPUExecutionProvider"]),
)
daniela = sys.argv[1] == "es_AR-daniela-high"
out = sys.stdout.buffer
for line in sys.stdin.buffer:
    request = json.loads(line)
    text = request if isinstance(request, str) else request["text"]
    # Keep the stressed vowel and pause stable in isolated names and vocatives.
    speed = 100 if isinstance(request, str) else request.get("speed", 100)
    name = re.match(r"^\s*[¡¿]?órbita(?:[.!?]?\s*$|,\s+)", text, re.IGNORECASE) if daniela else None
    chunks = ()
    if name:
        text = text[name.end():]
        intro = SynthesisConfig(length_scale=110 / max(85, min(115, speed)),
                                noise_scale=0.0, noise_w_scale=0.0)
        chunks = model.synthesize("[[ˈoːr bita]].", intro)
    if daniela:
        text = re.sub(r"\bÓrbita\b(?=[.!?]|$)", "[[ˈor bita]]", text, flags=re.IGNORECASE)
    if sys.argv[1].startswith("es_"):
        # Separate the stressed syllable to keep the /b/ in the assistant's name.
        text = re.sub(r"\bÓrbita\b", "Ór bita", text, flags=re.IGNORECASE)
    pace = 113 if daniela else 100
    config = SynthesisConfig(speaker_id=1 if sys.argv[1] == "es_ES-sharvard-medium" else None,
                             length_scale=pace / max(85, min(115, speed)),
                             noise_scale=0.55, noise_w_scale=0.38)
    for chunk in itertools.chain(chunks, model.synthesize(text, config) if text else ()):
        # One dry mono signal. Level the phrase without clipping or echo effects.
        samples = chunk.audio_float_array
        if not samples.size:
            continue
        peak = float(np.max(np.abs(samples)))
        rms = float(np.sqrt(np.mean(samples ** 2)))
        samples = samples * min(0.82 / max(peak, 0.001), 0.115 / max(rms, 0.001))
        fade = min(chunk.sample_rate // 200, samples.size // 2)
        if fade:
            ramp = np.linspace(0, 1, fade, dtype=np.float32)
            samples[:fade] *= ramp
            samples[-fade:] *= ramp[::-1]
        data = (samples * 32767).astype("<i2").tobytes()
        if name and text:
            data += bytes(2 * (chunk.sample_rate // 10))
            name = None
        out.write(struct.pack("<ii", len(data), chunk.sample_rate))
        out.write(data)
        out.flush()
    out.write(struct.pack("<ii", 0, 0))
    out.flush()
