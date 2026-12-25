"""Shared helpers for validation summary scripts (ticket 07/09)."""
from __future__ import annotations

import json
from pathlib import Path


def load_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def metadata_summary(meta, include_vad_model_bytes=False):
    meta = meta or {}
    env = meta.get("Environment") or {}
    out = {
        "model": meta.get("Model"),
        "model_sha256": meta.get("ModelSha256"),
        "model_bytes": meta.get("ModelBytes"),
        "runtime_forced": meta.get("RuntimeForced"),
        "runtime_loaded": meta.get("RuntimeLoaded"),
        "whisper_net_version": meta.get("WhisperNetVersion"),
        "dotnet_version": meta.get("DotnetVersion"),
        "os_version": meta.get("OsVersion"),
        "vad_model": meta.get("VadModel"),
        "vad_model_sha256": meta.get("VadModelSha256"),
    }
    if include_vad_model_bytes:
        out["vad_model_bytes"] = meta.get("VadModelBytes")
    out.update({
        "vad_threshold": meta.get("VadThreshold"),
        "cuda_runtime_on_path": env.get("CudaRuntimeOnPath"),
        "gpu": meta.get("Gpu"),
    })
    return out


def written_form_side_effects(tier, scored, include_tier=False, detail=None):
    missing = ((scored.get("strict_summary") or {}).get("written_form") or {}).get("missing", [])
    effects = []
    for m in missing:
        entry = {
            "kind": "strict_written_form_failure",
            "clip": m.get("clip"),
            "token": m.get("token"),
            "token_kind": m.get("kind"),
        }
        if include_tier:
            entry["tier"] = tier
        if detail is not None:
            entry["detail"] = detail
        effects.append(entry)
    return effects
