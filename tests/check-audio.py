"""Verify the optional playback smoke test with FFmpeg, ffprobe and NumPy."""
import json
import subprocess
import sys
from pathlib import Path

import numpy as np


# Keep the device sample grid so brief high tones align across the pause splice.
RATE = 48000


def decode(path):
    pcm = subprocess.check_output([
        "ffmpeg", "-v", "error", "-i", str(path), "-map", "0:a:0",
        "-ac", "1", "-ar", str(RATE), "-f", "f32le", "-"
    ])
    return np.frombuffer(pcm, dtype="<f4").astype(float)


def check_alignment(recorded, reference, start, cut, gap):
    # Locate short decoded excerpts in the uninterrupted capture. Their reference
    # positions must jump by the exact pause duration at the splice.
    checked = [0, 0]
    for t in np.arange(.18, len(recorded) / RATE - .18, .08):
        if t <= cut <= t + .09:
            continue
        post = int(t > cut)
        expected = t + start + post * gap
        index = round(t * RATE)
        excerpt = recorded[index:index + round(.08 * RATE)]
        energy = excerpt @ excerpt
        if energy < len(excerpt) * 1e-8:
            continue
        left = max(0, round((expected - .075) * RATE))
        right = min(len(reference), round((expected + .075) * RATE) + len(excerpt))
        window = reference[left:right]
        # Subtracting cumulative sums loses tiny energies near silence and
        # can produce impossible correlation scores above one.
        powers = np.correlate(window * window, np.ones(len(excerpt)), "valid")
        scores = np.correlate(window, excerpt, "valid") / np.sqrt(np.maximum(1e-20, powers * energy))
        peak = int(np.argmax(scores))
        error = abs((peak + left) / RATE - expected)
        assert scores[peak] > .70 and error < .05, f"Audio mismatch at {t:.3f}s ({scores[peak]:.2f}, {error:.3f}s)"
        checked[post] += 1
    assert min(checked) >= 4, "Insufficient audible playback on either side of pause"


def verify(folder, preset, kbps):
    path = folder / f"audio-{preset}.mp4"
    streams = json.loads(subprocess.check_output([
        "ffprobe", "-v", "error", "-show_streams", "-of", "json", str(path)
    ]))["streams"]
    video, = [s for s in streams if s["codec_type"] == "video"]
    audio = [s for s in streams if s["codec_type"] == "audio"]
    if kbps == 0:
        assert not audio, "Off produced an audio stream"
        return
    stream, = audio
    assert stream["codec_name"] == "aac" and stream["channels"] == 2
    assert stream["sample_rate"] == "48000"
    assert abs(float(stream["duration"]) - float(video["duration"])) < .10
    assert abs(int(stream["bit_rate"]) / 1000 - kbps) < kbps * .15
    times = [float(v) for v in (folder / f"sync-{preset}.txt").read_text().split()]
    check_alignment(decode(path), decode(folder / f"reference-{preset}.mp4"), *times)
    print(f"{preset}: {stream['bit_rate']} bps; video {video['duration']}s, audio {stream['duration']}s")


if __name__ == "__main__":
    for name, rate in (("Off", 0), ("Compact", 96), ("Balanced", 128), ("High", 192)):
        verify(Path(sys.argv[1]), name, rate)
