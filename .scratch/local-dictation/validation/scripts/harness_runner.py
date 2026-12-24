"""Shared harness invocation helpers for validation runners (ticket 07).

Keeps the harness argv, default tool paths, subprocess execution, and log/JSON
handling in one place so run_tier.py and ab_runner.py cannot drift.
"""
from __future__ import annotations

import json
import os
import subprocess
from pathlib import Path


def default_dotnet():
    env = os.environ.get("DOTNET_EXE")
    if env:
        return env
    local = Path.home() / ".dotnet" / "dotnet.exe"
    if local.exists():
        return str(local)
    return "dotnet"


def default_model():
    env = os.environ.get("STT_MODEL_PATH")
    if env:
        return env
    return str(Path(os.environ.get("LOCALAPPDATA", str(Path.home()))) / "stt" / "models" / "ggml-large-v3-turbo.bin")


def default_vad_model():
    env = os.environ.get("STT_VAD_MODEL_PATH")
    if env:
        return env
    return str(Path(os.environ.get("LOCALAPPDATA", str(Path.home()))) / "stt" / "models" / "ggml-silero-v6.2.0.bin")


def build_harness_cmd(dotnet, harness_dll, manifest, model, vad_model, vad, out_json,
                      threshold=0.5, vocabulary=None, carry=False, beam="greedy"):
    cmd = [
        dotnet, str(harness_dll),
        "--manifest", str(manifest),
        "--model", str(model),
        "--vad", vad,
        "--vad-model", str(vad_model),
        "--vad-threshold", str(threshold),
        "--beam", beam,
        "--out", str(out_json),
    ]
    if vocabulary:
        cmd += ["--vocabulary", str(vocabulary), "--carry", "on" if carry else "off"]
    else:
        cmd += ["--carry", "off"]
    return cmd


def run_harness_cmd(cmd, out_json, log_path, label=""):
    prefix = f"[run] {label}: " if label else "[run] "
    print(prefix + " ".join(cmd))
    proc = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace")
    log_path.write_text(
        f"$ {' '.join(cmd)}\n\n--- stdout ---\n{proc.stdout}\n--- stderr ---\n{proc.stderr}\n",
        encoding="utf-8",
    )
    if proc.returncode != 0:
        tail = "\n".join((proc.stdout + "\n" + proc.stderr).splitlines()[-25:])
        raise RuntimeError(f"harness failed ({label or 'run'}, exit {proc.returncode}); log: {log_path}\n{tail}")
    return json.loads(Path(out_json).read_text(encoding="utf-8"))
