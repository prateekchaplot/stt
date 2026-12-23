"""Combine ticket 09 regression, acceptance, and A/B scored results into one
machine-readable summary with explicit pass/fail fields.

Usage:
  python summarize_validation.py [--results-dir results] [--out results/summary.json]
"""
from __future__ import annotations

import argparse
import json
from datetime import datetime, timezone
from pathlib import Path

VALIDATION = Path(__file__).resolve().parent.parent


def _load(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def _meta(results):
    meta = results.get("run_metadata") or {}
    env = meta.get("Environment") or {}
    return {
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
        "vad_threshold": meta.get("VadThreshold"),
        "cuda_runtime_on_path": env.get("CudaRuntimeOnPath"),
        "gpu": meta.get("Gpu"),
    }


def build_summary(reg, acc, ab, generated_at=None):
    reg_meta = reg.get("run_metadata") or {}
    acc_meta = acc.get("run_metadata") or {}
    ab_eval = ab.get("ab_evaluation") or {}

    side_effects = []
    for m in ((reg.get("strict_summary") or {}).get("written_form") or {}).get("missing", []):
        side_effects.append({
            "kind": "strict_written_form_failure",
            "tier": "regression",
            "clip": m.get("clip"),
            "token": m.get("token"),
            "token_kind": m.get("kind"),
        })
    for m in ((acc.get("strict_summary") or {}).get("written_form") or {}).get("missing", []):
        side_effects.append({
            "kind": "strict_written_form_failure",
            "tier": "acceptance",
            "clip": m.get("clip"),
            "token": m.get("token"),
            "token_kind": m.get("kind"),
        })
    vocab = (acc.get("strict_summary") or {}).get("vocabulary") or {}
    if vocab.get("exact_rate") is not None and vocab.get("exact_rate") < 0.90:
        side_effects.append({
            "kind": "acceptance_vocabulary_exact_below_gate",
            "exact_rate": vocab.get("exact_rate"),
            "exact": vocab.get("exact_matched_occurrences"),
            "expected": vocab.get("expected_occurrences"),
        })
    for m in (acc.get("strict_summary") or {}).get("vocabulary", {}).get("terms", {}).items():
        term, entry = m
        if entry.get("expected", 0) != entry.get("exact_matched", 0):
            side_effects.append({
                "kind": "acceptance_vocabulary_term_miss",
                "term": term,
                "expected": entry.get("expected"),
                "exact_matched": entry.get("exact_matched"),
            })
    if (acc.get("gates") or {}).get("hard_failures", {}).get("passed") is False:
        side_effects.append({
            "kind": "acceptance_hard_failure_machine_candidate",
            "flagged_clips": (acc.get("gates") or {}).get("hard_failures", {}).get("flagged_clips", []),
        })
    for name, trig in ((ab.get("fallback_triggers") or {})).items():
        if trig.get("triggered"):
            side_effects.append({"kind": "ab_fallback_trigger", "trigger": name, "detail": trig})
    if not ((ab.get("fallback_triggers") or {}).get("drop_to_initial_only", {}).get("triggered")) and \
       not ((ab.get("fallback_triggers") or {}).get("remove_terms", {}).get("triggered")) and \
       not ((ab.get("fallback_triggers") or {}).get("drop_prompt_path", {}).get("triggered")):
        side_effects.append({
            "kind": "no_ab_fallback_triggered",
            "detail": "Real-mic A/B triggered no fallback; product prompt/carry path unchanged.",
        })
    if not ((ab.get("gates") or {}).get("carry_retains_target", {}).get("passed", True)):
        side_effects.append({
            "kind": "ab_carry_gate_not_satisfied",
            "detail": (ab.get("gates") or {}).get("carry_retains_target"),
        })
    side_effects.append({
        "kind": "ear_review_pending",
        "detail": "Machine hard-failure checks ran; human ear pass is pending for regression, acceptance, and A/B transcripts.",
    })

    all_gates = dict((reg.get("gates") or {}))
    for k, v in (acc.get("gates") or {}).items():
        all_gates["acceptance_" + k] = v
    ear_pending = not (
        ((reg.get("gates") or {}).get("ear_review") or {}).get("passed")
        and ((acc.get("gates") or {}).get("ear_review") or {}).get("passed")
    )
    complete = bool(reg.get("passed")) and bool(acc.get("passed")) and bool(ab.get("passed")) and not ear_pending

    summary = {
        "ticket": "09-accuracy-validation-report",
        "generated_at_utc": generated_at or datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "validation_complete": complete,
        "model_sha256": acc_meta.get("ModelSha256") or reg_meta.get("ModelSha256"),
        "environment": _meta(acc_meta and {"run_metadata": acc_meta} or {"run_metadata": reg_meta}),
        "config_used": {
            "regression": reg_meta.get("ConfigUsed"),
            "acceptance": acc_meta.get("ConfigUsed"),
        },
        "regression": {
            "passed": reg.get("passed"),
            "gates": reg.get("gates"),
            "vad_delta": reg.get("vad_delta"),
            "strict_summary": reg.get("strict_summary"),
        },
        "acceptance": {
            "passed": acc.get("passed"),
            "gates": acc.get("gates"),
            "vad_delta": acc.get("vad_delta"),
            "strict_summary": acc.get("strict_summary"),
        },
        "ab": {
            "passed": ab.get("passed"),
            "requires_fallback": ab.get("requires_fallback"),
            "gates": ab.get("gates"),
            "fallback_triggers": ab.get("fallback_triggers"),
            "jargon_metrics": ab_eval.get("jargon_metrics"),
            "long_metrics": ab_eval.get("long_metrics"),
        },
        "ear_review": {
            "status": "pending" if ear_pending else "passed",
            "passed": not ear_pending,
            "reviewer": None,
            "reviewed_at": None,
            "note": "User ear-review sign-off is required; this agent cannot sign on the user's behalf.",
        },
        "side_effects": side_effects,
        "known_gates": all_gates,
    }
    return summary


def main(argv=None):
    ap = argparse.ArgumentParser()
    ap.add_argument("--results-dir", default=str(VALIDATION / "results"))
    ap.add_argument("--out", default=None)
    args = ap.parse_args(argv)
    d = Path(args.results_dir).resolve()
    reg = _load(d / "regression" / "regression-scored.json")
    acc = _load(d / "acceptance" / "acceptance-scored.json")
    ab = _load(d / "ab" / "ab-scored.json")
    summary = build_summary(reg, acc, ab)
    out_path = Path(args.out).resolve() if args.out else d / "summary.json"
    out_path.write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"validation_complete={summary['validation_complete']} -> {out_path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
