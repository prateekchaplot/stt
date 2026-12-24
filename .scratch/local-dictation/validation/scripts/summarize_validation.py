"""Combine ticket 09 regression, acceptance, and A/B scored results into one
machine-readable summary with explicit pass/fail fields.

Usage:
  python summarize_validation.py [--results-dir results] [--out results/summary.json]
"""
from __future__ import annotations

import argparse
import json
import sys
from datetime import datetime, timezone
from pathlib import Path

SCRIPT_DIR = Path(__file__).resolve().parent
VALIDATION = SCRIPT_DIR.parent
sys.path.insert(0, str(SCRIPT_DIR))
from summary_common import (  # noqa: E402
    load_json,
    metadata_summary,
    written_form_side_effects,
)
from validation_scoring import VOCABULARY_EXACT_GATE_MIN_RATE  # noqa: E402


def _collection_side_effects(side_effects, reg, acc, ab):
    side_effects.extend(written_form_side_effects("regression", reg, include_tier=True))
    side_effects.extend(written_form_side_effects("acceptance", acc, include_tier=True))

    acc_strict = acc.get("strict_summary") or {}
    vocab = acc_strict.get("vocabulary") or {}
    exact_rate = vocab.get("exact_rate")
    if exact_rate is not None and exact_rate < VOCABULARY_EXACT_GATE_MIN_RATE:
        side_effects.append({
            "kind": "acceptance_vocabulary_exact_below_gate",
            "exact_rate": exact_rate,
            "exact": vocab.get("exact_matched_occurrences"),
            "expected": vocab.get("expected_occurrences"),
        })
    for term, entry in (vocab.get("terms") or {}).items():
        if entry.get("expected", 0) != entry.get("exact_matched", 0):
            side_effects.append({
                "kind": "acceptance_vocabulary_term_miss",
                "term": term,
                "expected": entry.get("expected"),
                "exact_matched": entry.get("exact_matched"),
            })

    acc_hard = (acc.get("gates") or {}).get("hard_failures") or {}
    if acc_hard.get("passed") is False:
        side_effects.append({
            "kind": "acceptance_hard_failure_machine_candidate",
            "flagged_clips": acc_hard.get("flagged_clips", []),
        })

    triggers = ab.get("fallback_triggers") or {}
    for name, trig in triggers.items():
        if trig.get("triggered"):
            side_effects.append({"kind": "ab_fallback_trigger", "trigger": name, "detail": trig})
    if not any((trig or {}).get("triggered") for trig in triggers.values()):
        side_effects.append({
            "kind": "no_ab_fallback_triggered",
            "detail": "Real-mic A/B triggered no fallback; product prompt/carry path unchanged.",
        })
    carry_gate = (ab.get("gates") or {}).get("carry_retains_target") or {}
    if not carry_gate.get("passed", True):
        side_effects.append({
            "kind": "ab_carry_gate_not_satisfied",
            "detail": carry_gate,
        })


def _ear_review_side_effects(side_effects, ear_review):
    if ear_review is None:
        side_effects.append({
            "kind": "ear_review_pending",
            "detail": "Machine hard-failure checks ran; human ear pass is pending for regression, acceptance, and A/B transcripts.",
        })
        return

    ear_status = ear_review.get("status", "pending")
    waived = bool(ear_review.get("waived_by_user")) or ear_status == "accepted_with_known_failures"
    if ear_status == "pending":
        side_effects.append({
            "kind": "ear_review_pending",
            "detail": "Machine hard-failure checks ran; human ear pass is pending for regression, acceptance, and A/B transcripts.",
        })
    elif waived:
        side_effects.append({
            "kind": "ear_review_waived_by_user",
            "status": ear_status,
            "waived_by_user": True,
            "verified_line_by_line": bool(ear_review.get("verified_line_by_line", False)),
            "detail": ear_review.get("notes"),
        })


def _ear_review_summary(ear_review, reg_gates, acc_gates):
    if ear_review is not None:
        status = ear_review.get("status", "pending")
        return status, status == "passed"
    gate_ear_passed = (
        (reg_gates.get("ear_review") or {}).get("passed")
        and (acc_gates.get("ear_review") or {}).get("passed")
    )
    return ("passed" if gate_ear_passed else "pending"), bool(gate_ear_passed)


def build_summary(reg, acc, ab, generated_at=None, ear_review=None):
    reg_meta = reg.get("run_metadata") or {}
    acc_meta = acc.get("run_metadata") or {}
    ab_eval = ab.get("ab_evaluation") or {}
    reg_gates = reg.get("gates") or {}
    acc_gates = acc.get("gates") or {}

    side_effects = []
    _collection_side_effects(side_effects, reg, acc, ab)
    _ear_review_side_effects(side_effects, ear_review)

    all_gates = dict(reg_gates)
    for key, value in acc_gates.items():
        all_gates["acceptance_" + key] = value
    er_status, er_passed = _ear_review_summary(ear_review, reg_gates, acc_gates)
    complete = bool(reg.get("passed")) and bool(acc.get("passed")) and bool(ab.get("passed")) and er_passed

    summary = {
        "ticket": "09-accuracy-validation-report",
        "generated_at_utc": generated_at or datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "validation_complete": complete,
        "model_sha256": acc_meta.get("ModelSha256") or reg_meta.get("ModelSha256"),
        "environment": metadata_summary(acc_meta or reg_meta),
        "config_used": {
            "regression": reg_meta.get("ConfigUsed"),
            "acceptance": acc_meta.get("ConfigUsed"),
        },
        "regression": {
            "passed": reg.get("passed"),
            "gates": reg_gates,
            "vad_delta": reg.get("vad_delta"),
            "strict_summary": reg.get("strict_summary"),
        },
        "acceptance": {
            "passed": acc.get("passed"),
            "gates": acc_gates,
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
            "status": er_status,
            "passed": er_passed,
            "waived_by_user": bool(ear_review.get("waived_by_user")) if ear_review is not None else False,
            "reviewer": ear_review.get("reviewer") if ear_review is not None else None,
            "reviewed_at": ear_review.get("reviewed_at") if ear_review is not None else None,
            "verified_line_by_line": ear_review.get("verified_line_by_line") if ear_review is not None else None,
            "notes": ear_review.get("notes") if ear_review is not None else "User ear-review sign-off is required; this agent cannot sign on the user's behalf.",
        },
        "side_effects": side_effects,
        "known_gates": all_gates,
    }
    if ear_review is not None:
        summary["user_disposition"] = ear_review
    return summary


def main(argv=None):
    ap = argparse.ArgumentParser()
    ap.add_argument("--results-dir", default=str(VALIDATION / "results"))
    ap.add_argument("--out", default=None)
    ap.add_argument("--ear-review", default=None, help="JSON recording user ear-review/disposition status")
    args = ap.parse_args(argv)
    d = Path(args.results_dir).resolve()
    reg = load_json(d / "regression" / "regression-scored.json")
    acc = load_json(d / "acceptance" / "acceptance-scored.json")
    ab = load_json(d / "ab" / "ab-scored.json")
    ear_review = load_json(args.ear_review) if args.ear_review else None
    summary = build_summary(reg, acc, ab, ear_review=ear_review)
    out_path = Path(args.out).resolve() if args.out else d / "summary.json"
    out_path.write_text(json.dumps(summary, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"validation_complete={summary['validation_complete']} -> {out_path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
