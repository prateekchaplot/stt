"""Score a validation harness result against a validation manifest.

Usage:
  python score_validation.py --manifest manifest/regression.json \
      --results results/dry-run/regression-vad-on.json \
      [--vad-off-results results/dry-run/regression-vad-off.json] \
      [--baseline-results <harness results json>] \
      [--ear-review status.json] --out results/scored.json

Reuses content-WER normalization from research/whispernet-harness/wer.py
(via validation_scoring) and evaluates strict Vocabulary and Written Form
checks, hard-failure candidates, VAD delta, and gates separately.
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import validation_scoring as vs  # noqa: E402


def load_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def _result_clip(results, name):
    if not results:
        return None
    clips = results.get("Clips") or results.get("clips") or {}
    return clips.get(name)


def _metadata(results):
    if not results:
        return None
    keys = [
        "Harness", "Model", "ModelSha256", "ModelBytes", "RuntimeForced",
        "RuntimeLoaded", "Beam", "Threads", "WhisperNetVersion", "DotnetVersion",
        "OsVersion", "ModelLoad", "Gpu", "RamPeakRssMb", "VadEnabled",
        "VadModel", "VadModelSha256", "VadThreshold", "Prompt", "Carry",
        "Language", "ConfigUsed", "Environment", "Errors",
    ]
    return {k: results.get(k) for k in keys if k in results}


def _baseline_scores(manifest, baseline_path):
    raw = load_json(baseline_path)
    scores = {}
    for clip in manifest["clips"]:
        rc = _result_clip(raw, clip["name"])
        if rc is None:
            continue
        ref = clip.get("reference") or ""
        hyp = rc.get("Text") or ""
        scores[clip["name"]] = {"wer": vs.wer(ref, hyp), "transcript": hyp}
    return scores


def _vad_off_scores(manifest, results):
    scores = {}
    for clip in manifest["clips"]:
        rc = _result_clip(results, clip["name"])
        if rc is None:
            continue
        ref = clip.get("reference") or ""
        hyp = rc.get("Text") or ""
        scores[clip["name"]] = {
            "wer": vs.wer(ref, hyp),
            "transcript": hyp,
            "wall_warm_s": rc.get("WallWarmS"),
            "duration_s": rc.get("DurationS", clip.get("duration_s")),
        }
    return scores


def score_manifest(manifest, results=None, vad_off_results=None, baseline_path=None,
                   ear_review_status="pending", results_path=None, vad_off_path=None):
    vocabulary = manifest.get("vocabulary") or []
    tier = manifest.get("tier", "unit")
    baseline_scores = None
    if baseline_path:
        baseline_scores = _baseline_scores(manifest, baseline_path)
    elif manifest.get("baseline_results_path"):
        bp = Path(manifest["baseline_results_path"])
        if bp.exists():
            baseline_scores = _baseline_scores(manifest, bp)

    vad_off = _vad_off_scores(manifest, vad_off_results) if vad_off_results else {}

    clips_out = {}
    missing_audio = []
    for clip in manifest["clips"]:
        name = clip["name"]
        ref = clip.get("reference") or ""
        expected_no_speech = bool(clip.get("expected_no_speech")) or clip.get("category") == "no-speech"
        scored = clip.get("scored", True) and not expected_no_speech
        rc = _result_clip(results, name)
        if rc is None:
            status = "not_run" if results is None else "missing_result"
            clips_out[name] = {
                "status": status,
                "category": clip.get("category"),
                "expected_no_speech": expected_no_speech,
                "wav_path": clip.get("wav_path"),
                "reference": ref,
                "transcript": None,
                "wer": None,
                "strict": vs.evaluate_strict(ref, "", vocabulary),
                "hard_failure_flags": None,
                "ear_review": {"status": "pending"},
            }
            if clip.get("wav_path") and not Path(clip["wav_path"]).exists():
                missing_audio.append(name)
            continue

        hyp = rc.get("Text") or ""
        sc = vs.score_clip(ref, hyp, vocabulary, expected_no_speech=expected_no_speech, scored=scored)
        sc.update({
            "status": "scored",
            "category": clip.get("category"),
            "expected_no_speech": expected_no_speech,
            "wav_path": clip.get("wav_path"),
            "reference": ref,
            "transcript": hyp,
            "duration_s": rc.get("DurationS", clip.get("duration_s")),
            "wall_warm_s": rc.get("WallWarmS"),
            "wall_cold_s": rc.get("WallColdS"),
            "rtf_warm": rc.get("RtfWarm"),
            "segments": rc.get("Segments"),
            "peak_vram_mb_warm": rc.get("PeakVramMbWarm"),
            "vad_segments": rc.get("VadSegments"),
            "vad_speech_s": rc.get("VadSpeechS"),
            "vad_detect_warm_s": rc.get("VadDetectWarmS"),
            "process_called": rc.get("ProcessCalled"),
        })
        if name in vad_off:
            sc["vad_off"] = {
                "wer": vad_off[name]["wer"],
                "transcript": vad_off[name]["transcript"],
                "wall_warm_s": vad_off[name]["wall_warm_s"],
                "transcripts_identical": hyp == vad_off[name]["transcript"],
            }
        if baseline_scores and name in baseline_scores:
            sc["baseline_ticket13_wer"] = baseline_scores[name]["wer"]
            sc["baseline_ticket13_transcript"] = baseline_scores[name]["transcript"]
        clips_out[name] = sc

    # ------------------------------------------------------------- strict summary
    vocab_expected = vocab_matched = vocab_exact = vocab_unspoken = 0
    vocab_terms = {}
    for name, sc in clips_out.items():
        if sc.get("status") != "scored":
            continue
        v = sc["strict"]["vocabulary"]
        vocab_expected += v["expected_total"]
        vocab_matched += v["exact_matched_total"]
        vocab_exact += v["exact_total"]
        vocab_unspoken += v["unspoken_total"]
        for term, entry in v["terms"].items():
            agg = vocab_terms.setdefault(term, {"expected": 0, "exact": 0, "exact_matched": 0, "unspoken": 0})
            agg["expected"] += entry["expected"]
            agg["exact"] += entry["exact"]
            agg["exact_matched"] += entry["exact_matched"]
            agg["unspoken"] += entry["extra"]
    written_tokens = []
    written_missing = []
    for name, sc in clips_out.items():
        if sc.get("status") != "scored":
            continue
        wf = sc["strict"]["written_form"]
        for t in wf["tokens"]:
            entry = {"clip": name, **t}
            written_tokens.append(entry)
            if not t["found_exact"]:
                written_missing.append(entry)
    strict_summary = {
        "vocabulary": {
            "expected_occurrences": vocab_expected,
            "exact_occurrences": vocab_exact,
            "exact_matched_occurrences": vocab_matched,
            "exact_rate": round(vocab_matched / vocab_expected, 4) if vocab_expected else None,
            "unspoken_occurrences": vocab_unspoken,
            "terms": vocab_terms,
            "passed_exact_all": vocab_matched == vocab_expected,
            "passed_unspoken": vocab_unspoken == 0,
        },
        "written_form": {
            "tokens_checked": len(written_tokens),
            "tokens_present_exact": len(written_tokens) - len(written_missing),
            "all_present": len(written_missing) == 0,
            "missing": written_missing,
        },
    }

    # ------------------------------------------------------------- VAD delta
    vad_delta = None
    if vad_off or baseline_scores:
        per_clip = {}
        for name, sc in clips_out.items():
            if sc.get("status") != "scored":
                continue
            entry = {
                "wer_vad_on": sc.get("wer"),
                "wall_warm_vad_on_s": sc.get("wall_warm_s"),
                "duration_s": sc.get("duration_s"),
                "vad_segments_on": sc.get("vad_segments"),
                "vad_speech_s_on": sc.get("vad_speech_s"),
            }
            if "vad_off" in sc:
                entry["wer_vad_off"] = sc["vad_off"]["wer"]
                entry["wer_delta_on_minus_off"] = (
                    round(sc["wer"] - sc["vad_off"]["wer"], 4)
                    if sc.get("wer") is not None and sc["vad_off"]["wer"] is not None else None
                )
                entry["wall_warm_vad_off_s"] = sc["vad_off"].get("wall_warm_s")
                entry["transcripts_identical"] = sc["vad_off"]["transcripts_identical"]
            if "baseline_ticket13_wer" in sc:
                entry["baseline_ticket13_wer"] = sc["baseline_ticket13_wer"]
                entry["delta_vs_ticket13_baseline"] = (
                    round(sc["wer"] - sc["baseline_ticket13_wer"], 4)
                    if sc.get("wer") is not None else None
                )
            per_clip[name] = entry

        def _agg_wer(clips_map):
            errs = words = 0
            for n, sc in clips_map.items():
                if sc.get("status") == "scored" and sc.get("reference_words"):
                    errs += sc["errors"]
                    words += sc["reference_words"]
            return round(errs / words, 4) if words else None

        agg_on = _agg_wer(clips_out)
        agg_off = None
        if vad_off:
            errs = words = 0
            for clip in manifest["clips"]:
                n = clip["name"]
                if n not in vad_off:
                    continue
                ref = clip.get("reference") or ""
                texts = vad_off[n]["transcript"]
                e, w = vs.wer_counts(ref, texts)
                errs += e
                words += w
            agg_off = round(errs / words, 4) if words else None
        agg_baseline = None
        if baseline_scores:
            errs = words = 0
            for clip in manifest["clips"]:
                n = clip["name"]
                if n not in baseline_scores:
                    continue
                e, w = vs.wer_counts(clip.get("reference") or "", baseline_scores[n]["transcript"])
                errs += e
                words += w
            agg_baseline = round(errs / words, 4) if words else None
        vad_delta = {
            "aggregate_wer_vad_on": agg_on,
            "aggregate_wer_vad_off": agg_off,
            "aggregate_wer_delta_on_minus_off": (
                round(agg_on - agg_off, 4) if agg_on is not None and agg_off is not None else None
            ),
            "aggregate_wer_ticket13_baseline": agg_baseline,
            "aggregate_wer_delta_on_minus_baseline": (
                round(agg_on - agg_baseline, 4) if agg_on is not None and agg_baseline is not None else None
            ),
            "note": (
                "Ticket-13 baseline is Whisper.net fp16 greedy VAD-off; validation ships VAD on. "
                "Delta is reported explicitly, never folded into the baseline."
            ),
            "per_clip": per_clip,
        }

    # ------------------------------------------------------------- gates
    gates = {}
    scored_clips = {n: sc for n, sc in clips_out.items() if sc.get("status") == "scored"}
    all_not_run = len(scored_clips) == 0

    if tier == "regression":
        tolerance = float(manifest.get("gate", {}).get("max_abs_wer_regression_vs_baseline", 0.02))
        if all_not_run:
            gates["regression_vs_baseline"] = {
                "status": "not_run",
                "passed": False,
                "reason": "no harness results",
                "tolerance_abs_wer": tolerance,
            }
        elif baseline_scores:
            current = {n: {"wer": sc.get("wer")} for n, sc in scored_clips.items()}
            gates["regression_vs_baseline"] = vs.evaluate_regression_gate(
                current, baseline_scores, tolerance
            )
        else:
            gates["regression_vs_baseline"] = {
                "status": "blocked",
                "passed": False,
                "reason": "baseline results unavailable",
            }
    elif tier == "acceptance":
        if all_not_run:
            not_run = lambda name, threshold: {
                "status": "not_run",
                "passed": False,
                "value": None,
                "threshold": threshold,
                "reason": "acceptance audio not recorded / harness not run",
            }
            gates = {
                "aggregate_content_wer": not_run("aggregate", "<= 0.10"),
                "max_clip_content_wer": not_run("max clip", "<= 0.20"),
                "strict_written_form": not_run("strict", "all exact"),
                "vocabulary_exact": not_run("vocab", ">= 0.90"),
                "unspoken_vocabulary": not_run("unspoken", "== 0"),
                "hard_failures": not_run("hard", "none"),
                "ear_review": {"status": "pending", "passed": False, "threshold": "every transcript ear-passed"},
            }
        else:
            gates = vs.evaluate_acceptance_gates(scored_clips, ear_review_status=ear_review_status)

    if not all_not_run:
        flagged = [
            n for n, sc in scored_clips.items()
            if sc.get("hard_failure_flags") and not sc["hard_failure_flags"].get("passed", True)
        ]
        if tier not in ("acceptance",):
            gates["hard_failures_machine"] = {
                "status": "pass" if not flagged else "fail",
                "passed": len(flagged) == 0,
                "flagged_clips": flagged,
                "note": "Machine candidates only; human ear pass is a separate gate.",
            }
            gates["ear_review"] = {
                "status": ear_review_status,
                "passed": ear_review_status == "passed",
                "threshold": "every transcript ear-passed",
            }
    elif tier == "regression":
        gates["hard_failures_machine"] = {
            "status": "not_run",
            "passed": False,
            "flagged_clips": [],
        }
        gates["ear_review"] = {"status": "pending", "passed": False}

    # Overall: all concrete gates must pass; pending/not_run means incomplete.
    concrete = {k: v for k, v in gates.items() if isinstance(v, dict) and "passed" in v}
    overall_passed = bool(concrete) and all(bool(v.get("passed")) for v in concrete.values()) and not all_not_run
    gates["overall"] = {
        "passed": overall_passed,
        "status": "pass" if overall_passed else ("not_run" if all_not_run else "fail_or_pending"),
        "gates_evaluated": list(concrete.keys()),
    }

    return {
        "tier": tier,
        "manifest_path": manifest.get("manifest_path"),
        "results_path": str(Path(results_path).resolve()) if results_path else None,
        "vad_off_results_path": str(Path(vad_off_path).resolve()) if vad_off_path else None,
        "run_metadata": _metadata(results),
        "missing_audio_clips": missing_audio,
        "vocabulary": vocabulary,
        "clips": clips_out,
        "strict_summary": strict_summary,
        "vad_delta": vad_delta,
        "gates": gates,
        "passed": overall_passed,
    }


def _build_parser():
    ap = argparse.ArgumentParser()
    ap.add_argument("--manifest", required=True)
    ap.add_argument("--results", default=None, help="harness results JSON (VAD-on shipped run)")
    ap.add_argument("--vad-off-results", default=None)
    ap.add_argument("--baseline-results", default=None)
    ap.add_argument("--ear-review", default=None, help="JSON with ear review status for the tier")
    ap.add_argument("--out", required=True)
    return ap


def main(argv=None):
    args = _build_parser().parse_args(argv)
    manifest = vs.load_manifest(args.manifest)
    results = load_json(args.results) if args.results else None
    vad_off = load_json(args.vad_off_results) if args.vad_off_results else None
    baseline_path = args.baseline_results or manifest.get("baseline_results_path")
    ear_status = "pending"
    if args.ear_review:
        ear_status = load_json(args.ear_review).get("status", "pending")
    scored = score_manifest(
        manifest,
        results=results,
        vad_off_results=vad_off,
        baseline_path=baseline_path,
        ear_review_status=ear_status,
        results_path=args.results,
        vad_off_path=args.vad_off_results,
    )
    out_path = Path(args.out)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(scored, indent=2, ensure_ascii=False), encoding="utf-8")

    print(f"tier={scored['tier']} passed={scored['passed']}")
    for name, sc in scored["clips"].items():
        if sc.get("status") == "scored":
            print(
                f"  {name:<22} wer={sc.get('wer')} strict_wf={sc['strict']['written_form']['all_present']} "
                f"vocab={sc['strict']['vocabulary']['exact_rate']} unspoken={sc['strict']['vocabulary']['unspoken_total']}"
            )
        else:
            print(f"  {name:<22} {sc.get('status')}")
    for gate, val in scored["gates"].items():
        if isinstance(val, dict):
            print(f"  gate {gate}: passed={val.get('passed')} status={val.get('status')}")
    print(f"-> {out_path.resolve()}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
