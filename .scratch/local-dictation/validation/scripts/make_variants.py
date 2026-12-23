"""Create trailing-silence variants for the regression corpus.

Adapted from stt-measure/make_variants.py (same 3.0 s padding, 16 kHz mono
16-bit PCM WAV). Audio stays local-only (audio/ is gitignored).

Usage:
  python make_variants.py --audio-dir <dir> [--silence-seconds 3.0]
"""
import argparse
import wave
from pathlib import Path

PAIRS = [
    ("prose_30.wav", "prose_30_silence.wav"),
    ("jargon_60.wav", "jargon_60_silence.wav"),
]


def pad_silence(src: Path, dst: Path, secs: float):
    with wave.open(str(src), "rb") as r:
        params = r.getparams()
        frames = r.readframes(params.nframes)
        rate = params.framerate
    silence = b"\x00\x00" * int(rate * secs)
    with wave.open(str(dst), "wb") as w:
        w.setparams(params)
        w.writeframes(frames + silence)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--audio-dir", required=True)
    ap.add_argument("--silence-seconds", type=float, default=3.0)
    args = ap.parse_args()
    audio_dir = Path(args.audio_dir)
    for src_name, dst_name in PAIRS:
        src = audio_dir / src_name
        dst = audio_dir / dst_name
        if not src.exists():
            raise SystemExit(f"missing source wav: {src}")
        pad_silence(src, dst, args.silence_seconds)
        with wave.open(str(dst), "rb") as r:
            dur = r.getnframes() / r.getframerate()
        print(f"{dst_name}: {dur:.2f}s (+{args.silence_seconds:.1f}s silence)")


if __name__ == "__main__":
    main()
