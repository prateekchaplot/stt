"""Combine the regression, acceptance-status, and A/B dry-run artifacts into a
single machine-readable summary with explicit pass/fail fields.

Usage:
  python summarize_dry_run.py --dry-run-dir results/dry-run --out results/dry-run/summary.json
"""
from __future__ import annotations

import argparse
import json
import sys
from datetime import datetime, timezone
from pathlib import Path

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
from summary_common import (  # noqa: E402
    load_json as load,
    metadata_summary,
    written_form_side_effects,
)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dry-run-dir", required=True)
    ap.add_argument("--out", required=True)
    args = ap.parse_args()
    d = Path(args.dry_run_dir)
    reg = load(d / "regression-scored.json")
    acc = load(d / "acceptance-scored.json")
    ab = load(d / "ab" / "ab-scored.json")
    vad_on = load(d / "regression-vad-on.json")

    meta = reg.get("run_metadata") or {}
    side_effects = []
    side_effects.extend(written_form_side_effects(
        "regression", reg,
        detail="Engine output differs from the Written Form reference token (not hidden by content WER).",
    ))
    ab_eval = ab.get("ab_evaluation") or {}
    for name, trig in (ab_eval.get("fallback_triggers") or {}).items():
        if trig.get("triggered"):
            side_effects.append({
                "kind": "ab_fallback_trigger",
                "trigger": name,
                "detail": trig,
            })
    if acc.get("status") == "blocked_missing_audio":
        side_effects.append({
            "kind": "acceptance_not_run",
            "detail": "Real-mic acceptance corpus not recorded (ticket 08 ready-for-human).",
            "missing_clips": acc.get("missing_audio_clips", []),
        })
    side_effects.append({
        "kind": "ear_review_pending",
        "detail": "Machine hard-failure checks ran; human ear pass is pending for every transcript.",
    })
    side_effects.append({
        "kind": "vad_model_provisioned_manually",
        "detail": "ggml-silero-v6.2.0.bin downloaded manually to %LOCALAPPDATA%\\stt\\models\\ for dry run; no product network code.",
    })

    summary = {
        "dry_run": True,
        "ticket": "07-validation-harness",
        "generated_at_utc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "environment": metadata_summary(meta, include_vad_model_bytes=True),
        "config_used": meta.get("ConfigUsed"),
        "regression": {
            "scored_file": str((d / "regression-scored.json").resolve()),
            "results_vad_on_file": str((d / "regression-vad-on.json").resolve()),
            "results_vad_off_file": str((d / "regression-vad-off.json").resolve()),
            "gates": reg.get("gates"),
            "vad_delta": reg.get("vad_delta"),
            "strict_summary": reg.get("strict_summary"),
            "passed": reg.get("passed"),
        },
        "acceptance": {
            "scored_file": str((d / "acceptance-scored.json").resolve()),
            "status": acc.get("status"),
            "gates": acc.get("gates"),
            "missing_audio_clips": acc.get("missing_audio_clips", []),
            "passed": acc.get("passed"),
        },
        "ab": {
            "scored_file": str((d / "ab" / "ab-scored.json").resolve()),
            "passed": ab.get("passed"),
            "requires_fallback": ab.get("requires_fallback"),
            "gates": ab.get("gates"),
            "fallback_triggers": ab.get("fallback_triggers"),
            "jargon_metrics": ab_eval.get("jargon_metrics"),
            "long_metrics": ab_eval.get("long_metrics"),
        },
        "ear_review": {"status": "pending", "passed": False},
        "side_effects_and_failures": side_effects,
        "overall": {
            "dry_run_regression_wer_gate": bool(
                ((reg.get("gates") or {}).get("regression_vs_baseline") or {}).get("passed")
            ),
            "dry_run_regression_overall": reg.get("passed"),
            "dry_run_ab_passed": ab.get("passed"),
            "dry_run_ab_requires_fallback": ab.get("requires_fallback"),
            "acceptance_status": acc.get("status"),
            "note": "Dry run only: regression WER gate + machine hard-failure checks ran; ear review pending, acceptance tier not recorded/run, A/B fallback trigger recorded.",
        },
    }
    out_path = Path(args.out)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"-> {out_path.resolve()}")


if __name__ == "__main__":
    main()
