"""Read one framed mono PCM turn at a time. No microphone, network or recording files."""
import json
import struct
import sys
from pathlib import Path

import numpy as np
import onnx_asr
import onnxruntime as rt

folder = Path(__file__).resolve().parents[1] / "modelos" / "parakeet"
for name in ("config.json", "vocab.txt", "nemo128.onnx", "encoder-model.int8.onnx", "decoder_joint-model.int8.onnx"):
    if not (folder / name).is_file():
        raise FileNotFoundError(name)
options = rt.SessionOptions()
options.intra_op_num_threads = min(5, max(1, int(sys.argv[1])))
options.inter_op_num_threads = 1
options.add_session_config_entry("session.intra_op.allow_spinning", "0")
model = onnx_asr.load_model("nemo-parakeet-tdt-0.6b-v3", folder, quantization="int8",
                            providers=["CPUExecutionProvider"], sess_options=options).with_timestamps()


def recognize(data):
    signal = np.frombuffer(data, dtype="<i2").astype(np.float32) / 32768
    signal -= signal.mean()
    frames = signal[:len(signal) // 320 * 320].reshape(-1, 320)
    levels = np.sqrt(np.mean(frames ** 2, axis=1))
    floor = min(np.percentile(levels, 12), np.median(levels[-6:]))
    if np.count_nonzero(levels > max(0.004, floor * 2.0)) < 8:
        return {"text": "", "confidence": 0}
    peak = float(np.max(np.abs(signal)))
    if peak < 0.2:
        signal *= min(8.0, 0.7 / peak)
    result = model.recognize(signal, sample_rate=16000)
    scores = np.exp(result.logprobs or [-100])
    confidence = float(np.mean(scores)) if np.isfinite(scores).all() else 0
    words = [p for word, p in zip(result.tokens or [], scores) if word.strip().isalnum()]
    tail = min(words[-2:], default=0)
    return {"text": result.text.strip(), "confidence": round(confidence, 4), "tail": float(tail)}


print("ready", flush=True)
source = sys.stdin.buffer
while header := source.read(4):
    size, = struct.unpack("<I", header)
    if not 6400 <= size <= 16 * 32000 or size % 2:
        break
    pcm = source.read(size)
    if len(pcm) != size:
        break
    print(json.dumps(recognize(pcm), ensure_ascii=True), flush=True)
    del pcm
