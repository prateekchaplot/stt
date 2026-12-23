"""Scoring primitives for ticket 07 validation (shared by CLI and tests).

Content WER normalization is copied verbatim from
`research/whispernet-harness/wer.py` (which itself copies ticket 10's
`bench.py`) so validation numbers stay directly comparable with the measured
baseline. Strict Vocabulary and Written Form checks are evaluated separately
and never replace or loosen content WER.
"""
from __future__ import annotations

import json
import re
from pathlib import Path

# ---------------------------------------------------------------------------
# Content WER: verbatim semantics from research/whispernet-harness/wer.py
# ---------------------------------------------------------------------------


def norm_words(text):
    text = text.lower()
    text = re.sub(r"[^\w\s']", " ", text)
    return text.split()


def wer_counts(ref, hyp):
    """Return (edit_count, reference_word_count) using Levenshtein DP."""
    r, h = norm_words(ref or ""), norm_words(hyp or "")
    if not r:
        return (0 if not h else 1, 0)
    prev = list(range(len(h) + 1))
    for i, rw in enumerate(r, 1):
        cur = [i]
        for j, hw in enumerate(h, 1):
            cur.append(min(prev[j] + 1, cur[j - 1] + 1, prev[j - 1] + (rw != hw)))
        prev = cur
    return prev[-1], len(r)


def wer(ref, hyp):
    """Word error rate via Levenshtein DP over normalized word lists."""
    edits, n = wer_counts(ref, hyp)
    if n == 0:
        return 0.0 if edits == 0 else 1.0
    return round(edits / n, 4)


# ---------------------------------------------------------------------------
# Strict Vocabulary checks (exact case/spelling; separate from content WER)
# ---------------------------------------------------------------------------


def _term_matches(text, term, ignore_case=False):
    flags = re.IGNORECASE if ignore_case else 0
    pattern = r"(?<![A-Za-z0-9_])" + re.escape(term) + r"(?![A-Za-z0-9_])"
    return list(re.finditer(pattern, text or "", flags))


def check_vocabulary(ref, hyp, vocabulary):
    ref = ref or ""
    hyp = hyp or ""
    seen = set()
    terms = {}
    ordered = []
    for term in vocabulary or []:
        if term not in seen:
            seen.add(term)
            ordered.append(term)

    expected_total = 0
    exact_total = 0
    exact_matched_total = 0
    unspoken = {}
    unspoken_total = 0

    for term in ordered:
        expected = len(_term_matches(ref, term))
        exact = len(_term_matches(hyp, term))
        ci = len(_term_matches(hyp, term, ignore_case=True))
        matched = min(exact, expected)
        extra = max(0, ci - expected)
        terms[term] = {
            "expected": expected,
            "exact": exact,
            "case_insensitive": ci,
            "exact_matched": matched,
            "missing": expected - matched,
            "extra": extra,
        }
        expected_total += expected
        exact_total += exact
        exact_matched_total += matched
        if extra > 0:
            unspoken[term] = extra
            unspoken_total += extra

    exact_rate = round(exact_matched_total / expected_total, 4) if expected_total else None
    passed_exact = exact_matched_total == expected_total
    passed_unspoken = unspoken_total == 0
    return {
        "terms": terms,
        "expected_total": expected_total,
        "exact_total": exact_total,
        "exact_matched_total": exact_matched_total,
        "exact_rate": exact_rate,
        "unspoken": unspoken,
        "unspoken_total": unspoken_total,
        "passed_exact": passed_exact,
        "passed_unspoken": passed_unspoken,
        "passed": passed_exact and passed_unspoken,
    }


# ---------------------------------------------------------------------------
# Strict Written Form checks (numbers, dates, times, currency; exact tokens)
# ---------------------------------------------------------------------------

_MONTHS = (
    "January|February|March|April|May|June|July|August|September|October|"
    "November|December"
)
_RE_CURRENCY = re.compile(r"[$€£]\s?\d(?:[\d,]*\d)?(?:\.\d+)?")
_RE_DATE = re.compile(rf"\b(?:{_MONTHS})\s+\d{{1,2}}(?:,\s*\d{{4}})?\b")
_RE_TIME = re.compile(r"\b\d{1,2}:\d{2}(?:\s?(?:AM|PM|am|pm))?\b")
# Numeric tokens starting with a digit: plain numbers, decimals, comma groups,
# hyphenated phone/ID numbers, percentages; dates already removed. Digits that
# are part of a larger alphanumeric/hyphenated identifier (CVE-2026-1234,
# A12-B34, prod-us-east-1b, 2.14.7-rc1, etc.) are excluded here; identifiers
# stay visible through content WER.
_RE_NUMBER = re.compile(r"(?<![A-Za-z0-9_])\d[\d,]*(?:[.\-]\d+)*%?(?![A-Za-z0-9_])")
_RE_DATE_TOKEN = re.compile(rf"^({_MONTHS}) (\d{{1,2}})(?:, (\d{{4}}))?$")


def _overlaps(start, end, spans):
    for s, e in spans:
        if start < e and end > s:
            return True
    return False


def _inside_identifier(text, start, end):
    """True when a numeric match is embedded in a larger identifier with letters.

    Expands across identifier punctuation (alnum, '_', '-', '.', ':') and returns
    True if that surrounding segment contains an ASCII letter. Standalone phone
    numbers like 447-2913 and percentages like 8.5% have no letters and stay.
    """
    identifier_chars = set("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-.:")
    i = start
    while i > 0 and text[i - 1] in identifier_chars:
        i -= 1
    j = end
    while j < len(text) and text[j] in identifier_chars:
        j += 1
    segment = text[i:j]
    return any("A" <= ch <= "Z" or "a" <= ch <= "z" for ch in segment)


def extract_written_form_tokens(text):
    """Extract numbers, dates, times, currency, identifiers containing digits.

    Returns list of {"token", "kind"} in order of appearance. Tokens inside
    already-matched date/time/currency spans are not re-emitted as numbers.
    """
    text = text or ""
    spans = []
    found = []

    def add_matches(regex, kind):
        for m in regex.finditer(text):
            start, end = m.start(), m.end()
            if _overlaps(start, end, spans):
                continue
            spans.append((start, end))
            found.append((start, {"token": m.group(0), "kind": kind}))

    add_matches(_RE_CURRENCY, "currency")
    add_matches(_RE_DATE, "date")
    add_matches(_RE_TIME, "time")
    for m in _RE_NUMBER.finditer(text):
        start, end = m.start(), m.end()
        if _overlaps(start, end, spans):
            continue
        if _inside_identifier(text, start, end):
            continue
        token = m.group(0).rstrip(".,:;/-")
        if not token or not any(ch.isdigit() for ch in token):
            continue
        actual_end = start + len(token)
        spans.append((start, actual_end))
        found.append((start, {"token": token, "kind": "number"}))

    found.sort(key=lambda item: item[0])
    return [item[1] for item in found]


def _date_token_pattern(token):
    """Date token pattern accepting an ordinal suffix on the day (same value).

    April 15 == April 15th; December 31, 2026 == December 31st, 2026.
    """
    match = _RE_DATE_TOKEN.match(token)
    if not match:
        return re.escape(token)
    month, day, year = match.groups()
    ordinal = r"(?i:st|nd|rd|th)?"
    year_part = rf",\s*{re.escape(year)}" if year else ""
    return rf"(?<![A-Za-z0-9_]){re.escape(month)}\s+{day}{ordinal}{year_part}(?![A-Za-z0-9_])"


def token_present_exact(text, token, kind=None):
    if not token:
        return True
    if kind == "date":
        pattern = _date_token_pattern(token)
    else:
        pattern = r"(?<![A-Za-z0-9_])" + re.escape(token) + r"(?![A-Za-z0-9_])"
    return re.search(pattern, text or "") is not None


def check_written_form(ref, hyp):
    tokens = extract_written_form_tokens(ref)
    checked = []
    missing = []
    for item in tokens:
        ok = token_present_exact(hyp, item["token"], item["kind"])
        entry = {"token": item["token"], "kind": item["kind"], "found_exact": ok}
        checked.append(entry)
        if not ok:
            missing.append(entry)
    return {
        "tokens": checked,
        "missing": missing,
        "total": len(checked),
        "all_present": len(missing) == 0,
    }


def evaluate_strict(ref, hyp, vocabulary):
    return {
        "vocabulary": check_vocabulary(ref, hyp, vocabulary),
        "written_form": check_written_form(ref, hyp),
    }


# ---------------------------------------------------------------------------
# Hard-failure machine candidate detectors + ear-review checklist
# ---------------------------------------------------------------------------


def detect_repetition_loops(text):
    words = norm_words(text or "")
    loops = []
    n_words = len(words)
    for n in range(2, 13):
        i = 0
        while i + n <= n_words:
            j = i + n
            count = 1
            while j + n <= n_words and words[j:j + n] == words[i:i + n]:
                count += 1
                j += n
            if count >= 3:
                loops.append({"words": n, "count": count, "ngram": " ".join(words[i:i + n])})
                i = j
            else:
                i += 1
    # Single-word run (e.g. "no no no no")
    i = 0
    while i < n_words:
        j = i + 1
        while j < n_words and words[j] == words[i]:
            j += 1
        if j - i >= 4:
            loops.append({"words": 1, "count": j - i, "ngram": words[i]})
        i = j
    return loops


def _split_sentences(text):
    parts = re.split(r"(?<=[.!?])\s+", (text or "").strip())
    return [p.strip() for p in parts if p.strip()]


def _multiset_coverage(sentence_words, reference_words):
    if not sentence_words:
        return 1.0
    ref_counts = {}
    for w in reference_words:
        ref_counts[w] = ref_counts.get(w, 0) + 1
    matched = 0
    for w in sentence_words:
        if ref_counts.get(w, 0) > 0:
            ref_counts[w] -= 1
            matched += 1
    return matched / len(sentence_words)


def find_dropped_sentence_candidates(ref, hyp):
    ref_sentences = _split_sentences(ref)
    if not ref_sentences:
        return []
    hyp_words = norm_words(hyp or "")
    candidates = []
    for sentence in ref_sentences:
        words = norm_words(sentence)
        if len(words) < 4:
            continue
        coverage = _multiset_coverage(words, hyp_words)
        if coverage < 0.5:
            candidates.append({
                "sentence": sentence,
                "coverage": round(coverage, 3),
                "reason": "reference sentence largely absent from transcript",
            })
    return candidates


def find_hallucination_candidates(ref, hyp):
    ref = ref or ""
    hyp = hyp or ""
    if not ref.strip():
        if hyp.strip():
            return [{
                "text": hyp.strip(),
                "coverage": 0.0,
                "reason": "non-empty transcript for no-speech reference",
            }]
        return []
    if not hyp.strip():
        return []
    ref_words = norm_words(ref)
    ref_sentences = [norm_words(s) for s in _split_sentences(ref)]
    candidates = []
    for sentence in _split_sentences(hyp):
        words = norm_words(sentence)
        if len(words) < 2:
            continue
        # Exact / near-exact reference sentence is fine.
        if any(words == rs for rs in ref_sentences):
            continue
        coverage = _multiset_coverage(words, ref_words)
        if coverage < 0.6:
            candidates.append({
                "text": sentence,
                "coverage": round(coverage, 3),
                "reason": "transcript sentence has little support in reference",
            })
    return candidates


def machine_hard_failure_flags(ref, hyp, vocabulary=None, expected_no_speech=False):
    loops = detect_repetition_loops(hyp)
    if expected_no_speech:
        dropped = []
    else:
        dropped = find_dropped_sentence_candidates(ref, hyp)
    hallucinations = find_hallucination_candidates(ref, hyp)
    unspoken = {}
    if vocabulary:
        vocab = check_vocabulary(ref, hyp, vocabulary)
        unspoken = vocab["unspoken"]
    checklist = {
        "repetition_loop": {
            "machine_flagged": bool(loops),
            "ear_review_required": True,
            "description": "Any repeated n-gram run (3+ repeats) or word run (4+).",
        },
        "hallucinated_or_unspoken_phrase": {
            "machine_flagged": bool(hallucinations) or bool(unspoken),
            "ear_review_required": True,
            "description": "Unspoken phrase or Vocabulary term appearing in transcript.",
        },
        "dropped_sentence": {
            "machine_flagged": bool(dropped),
            "ear_review_required": True,
            "description": "A reference sentence largely absent from transcript.",
        },
        "ear_pass": {
            "machine_flagged": False,
            "ear_review_required": True,
            "description": "Every transcript receives one human ear pass.",
        },
    }
    passed = not loops and not dropped and not hallucinations and not unspoken
    return {
        "passed": passed,
        "repetition_loops": loops,
        "dropped_sentence_candidates": dropped,
        "hallucination_candidates": hallucinations,
        "unspoken_vocabulary": unspoken,
        "checklist": checklist,
    }


# ---------------------------------------------------------------------------
# Gate evaluation
# ---------------------------------------------------------------------------


def evaluate_regression_gate(current_clips, baseline_clips, tolerance=0.02):
    per_clip = {}
    violations = []
    for name, current in current_clips.items():
        cur = current.get("wer") if isinstance(current, dict) else current
        base = None
        if name in baseline_clips:
            b = baseline_clips[name]
            base = b.get("wer") if isinstance(b, dict) else b
        if cur is None:
            per_clip[name] = {
                "current_wer": None,
                "baseline_wer": base,
                "delta_abs": None,
                "passed": False,
                "reason": "missing current WER",
            }
            violations.append({"clip": name, "reason": "missing current WER"})
            continue
        if base is None:
            per_clip[name] = {
                "current_wer": cur,
                "baseline_wer": None,
                "delta_abs": None,
                "passed": False,
                "reason": "missing baseline WER",
            }
            violations.append({"clip": name, "reason": "missing baseline WER"})
            continue
        delta = round(cur - base, 4)
        passed = delta <= tolerance + 1e-9
        per_clip[name] = {
            "current_wer": cur,
            "baseline_wer": base,
            "delta_abs": delta,
            "passed": passed,
            "reason": None,
        }
        if not passed:
            violations.append({
                "clip": name,
                "current_wer": cur,
                "baseline_wer": base,
                "delta_abs": delta,
                "tolerance": tolerance,
                "reason": "regressed more than tolerance",
            })
    return {
        "passed": len(violations) == 0,
        "tolerance_abs_wer": tolerance,
        "violations": violations,
        "per_clip": per_clip,
    }


def evaluate_acceptance_gates(clips, ear_review_status="pending"):
    """clips: mapping name -> scored clip dict (scored clips only)."""
    aggregate_errors = 0
    aggregate_words = 0
    max_wer = None
    max_clip = None
    strict_ok = True
    strict_missing = []
    vocab_expected = 0
    vocab_exact = 0
    unspoken_total = 0
    hard_ok = True
    hard_failed_clips = []
    wers = {}

    for name, clip in clips.items():
        if clip.get("scored", True) is False:
            continue
        w = clip.get("wer")
        wers[name] = w
        ref_words = clip.get("reference_words", 0)
        errors = clip.get("errors", 0)
        if ref_words:
            aggregate_errors += errors
            aggregate_words += ref_words
        if w is not None and (max_wer is None or w > max_wer):
            max_wer = w
            max_clip = name
        if not clip.get("strict_written_form_ok", True):
            strict_ok = False
            missing = clip.get("strict_written_form_missing", [])
            strict_missing.extend({"clip": name, "token": t.get("token") if isinstance(t, dict) else t} for t in missing)
        vocab = clip.get("vocabulary", {})
        vocab_expected += vocab.get("expected_total", 0)
        vocab_exact += vocab.get("exact_matched_total", vocab.get("exact_total", 0))
        unspoken_total += vocab.get("unspoken_total", 0)
        flags = clip.get("hard_failure_flags", {})
        if not flags.get("passed", True):
            hard_ok = False
            hard_failed_clips.append(name)

    aggregate_wer = round(aggregate_errors / aggregate_words, 4) if aggregate_words else None
    vocab_rate = round(vocab_exact / vocab_expected, 4) if vocab_expected else None
    ear_passed = ear_review_status == "passed"
    gates = {
        "aggregate_content_wer": {
            "value": aggregate_wer,
            "threshold": "<= 0.10",
            "passed": aggregate_wer is not None and aggregate_wer <= 0.10,
            "detail": f"{aggregate_errors} errors / {aggregate_words} reference words",
        },
        "max_clip_content_wer": {
            "value": max_wer,
            "clip": max_clip,
            "threshold": "<= 0.20",
            "passed": max_wer is not None and max_wer <= 0.20,
            "per_clip": wers,
        },
        "strict_written_form": {
            "value": "all correct" if strict_ok else "missing tokens",
            "threshold": "all numbers/dates/currency/times exact",
            "passed": strict_ok,
            "missing": strict_missing,
        },
        "vocabulary_exact": {
            "value": vocab_rate,
            "threshold": ">= 0.90",
            "passed": vocab_rate is not None and vocab_rate >= 0.90,
            "exact": vocab_exact,
            "expected": vocab_expected,
        },
        "unspoken_vocabulary": {
            "value": unspoken_total,
            "threshold": "== 0",
            "passed": unspoken_total == 0,
        },
        "hard_failures": {
            "value": "none" if hard_ok else "flagged",
            "threshold": "none",
            "passed": hard_ok,
            "flagged_clips": hard_failed_clips,
        },
        "ear_review": {
            "status": ear_review_status,
            "threshold": "every transcript ear-passed",
            "passed": ear_passed,
        },
    }
    return gates


# ---------------------------------------------------------------------------
# Prompt/carry A/B gates and fallback triggers (spec §9.5)
# ---------------------------------------------------------------------------


def find_term_near_end(hyp, term, fraction=0.75):
    hyp = hyp or ""
    tokens = hyp.split()
    matches = _term_matches(hyp, term)
    positions = []
    for m in matches:
        prefix_tokens = len(hyp[:m.start()].split())
        positions.append(prefix_tokens / len(tokens) if tokens else 0.0)
    present = len(matches) > 0
    near_end = any(p >= fraction for p in positions)
    return {
        "term": term,
        "present_exact": present,
        "occurrences": len(matches),
        "positions": [round(p, 3) for p in positions],
        "near_end": near_end,
        "fraction_threshold": fraction,
    }


def evaluate_ab_gates(arms, manifest):
    jargon_name = "jargon_60"
    target = manifest.get("long_target_term")
    jargon_terms = manifest.get("jargon_target_terms") or []
    fraction = float(manifest.get("long_target_near_end_fraction", 0.75))
    arm_names = ["prompt_off", "prompt_on_carry_off", "prompt_on_carry_on"]

    def long_clip_for(arm):
        clips = arms[arm]["clips"]
        names = [n for n in clips if n != jargon_name]
        return clips[names[0]] if names else None

    flag_details = []
    for arm in arm_names:
        if arm not in arms:
            flag_details.append({"arm": arm, "issue": "missing arm"})
            continue
        for clip_name, clip in arms[arm]["clips"].items():
            flags = clip.get("hard_failure_flags") or {}
            loops = flags.get("repetition_loops") or []
            hallu = flags.get("hallucination_candidates") or []
            dropped = flags.get("dropped_sentence_candidates") or []
            unspoken = flags.get("unspoken_vocabulary") or {}
            if loops:
                flag_details.append({"arm": arm, "clip": clip_name, "kind": "repetition_loop", "details": loops})
            if hallu:
                flag_details.append({"arm": arm, "clip": clip_name, "kind": "hallucination_candidate", "details": hallu})
            if dropped:
                flag_details.append({"arm": arm, "clip": clip_name, "kind": "dropped_sentence_candidate", "details": dropped})
            if unspoken:
                flag_details.append({"arm": arm, "clip": clip_name, "kind": "unspoken_vocabulary", "details": unspoken})
    no_loops_or_hallucination = {
        "passed": len(flag_details) == 0,
        "issues": flag_details,
        "description": "No repetition loops, hallucination candidates, dropped-sentence candidates, or unspoken Vocabulary in any arm.",
    }

    # Jargon exact-term spelling and WER per arm
    jargon_metrics = {}
    for arm in arm_names:
        if arm not in arms or jargon_name not in arms[arm]["clips"]:
            continue
        clip = arms[arm]["clips"][jargon_name]
        terms = (clip.get("strict") or {}).get("vocabulary", {}).get("terms", {})
        per_term = {t: terms.get(t, {}).get("exact_matched", 0) for t in jargon_terms}
        jargon_metrics[arm] = {
            "exact_matched": sum(per_term.values()),
            "expected": sum(terms.get(t, {}).get("expected", 0) for t in jargon_terms),
            "per_term": per_term,
            "wer": clip.get("wer"),
            "transcript": clip.get("transcript"),
        }

    # Long-clip target term at the end per arm
    long_metrics = {}
    for arm in arm_names:
        if arm not in arms:
            continue
        clip = long_clip_for(arm)
        if clip is None:
            continue
        long_metrics[arm] = {
            "clip_name": [n for n in arms[arm]["clips"] if n != jargon_name][0],
            "target": find_term_near_end(clip.get("transcript", ""), target, fraction) if target else None,
            "wer": clip.get("wer"),
            "hard_flags_passed": (clip.get("hard_failure_flags") or {}).get("passed"),
            "transcript": clip.get("transcript"),
        }

    off_long_target = (long_metrics.get("prompt_off", {}).get("target") or {}).get("near_end", False)
    init_target = (long_metrics.get("prompt_on_carry_off", {}).get("target") or {}).get("near_end", False)
    carry_target = (long_metrics.get("prompt_on_carry_on", {}).get("target") or {}).get("near_end", False)
    carry_gate = {
        "passed": (not init_target) and carry_target,
        "initial_only_retained_target": init_target,
        "carry_on_retained_target": carry_target,
        "prompt_off_retained_target": off_long_target,
        "description": "Carry retains the target term spelling near the end of the long clip where initial-only loses it.",
    }

    off_jargon = jargon_metrics.get("prompt_off", {})
    off_exact = off_jargon.get("exact_matched", 0)
    off_wer = off_jargon.get("wer")
    comparisons = {}
    for arm in ("prompt_on_carry_off", "prompt_on_carry_on"):
        m = jargon_metrics.get(arm)
        if not m:
            continue
        comparisons[arm] = {
            "exact_matched": m["exact_matched"],
            "off_exact_matched": off_exact,
            "not_worse_exact": m["exact_matched"] >= off_exact,
            "wer": m["wer"],
            "off_wer": off_wer,
            "worse_wer": (m["wer"] is not None and off_wer is not None and m["wer"] > off_wer + 1e-9),
        }
    prompt_gate_passed = bool(comparisons) and all(c["not_worse_exact"] for c in comparisons.values())
    prompt_gate = {
        "passed": prompt_gate_passed,
        "comparisons": comparisons,
        "description": "Prompt-on improves or at least matches prompt-off exact-term spelling on jargon_60.",
    }

    # Fallback triggers (spec 9.5)
    carry_arm_issues = []
    if "prompt_on_carry_on" in arms:
        for clip_name, clip in arms["prompt_on_carry_on"]["clips"].items():
            if clip_name == jargon_name:
                continue
            flags = clip.get("hard_failure_flags") or {}
            if flags.get("repetition_loops"):
                carry_arm_issues.append({"clip": clip_name, "kind": "repetition_loop", "details": flags["repetition_loops"]})
            if flags.get("hallucination_candidates"):
                carry_arm_issues.append({"clip": clip_name, "kind": "hallucination_candidate", "details": flags["hallucination_candidates"]})
            if flags.get("unspoken_vocabulary"):
                carry_arm_issues.append({"clip": clip_name, "kind": "unspoken_vocabulary", "details": flags["unspoken_vocabulary"]})
            if flags.get("dropped_sentence_candidates"):
                carry_arm_issues.append({"clip": clip_name, "kind": "dropped_sentence_candidate", "details": flags["dropped_sentence_candidates"]})
    drop_to_initial = {
        "triggered": len(carry_arm_issues) > 0,
        "issues": carry_arm_issues,
        "action": "drop carry, ship prompt initial-only (WithCarryInitialPrompt(false))",
    }

    worse_terms = set()
    if off_jargon:
        for arm, m in jargon_metrics.items():
            if arm == "prompt_off":
                continue
            for term, off_count in off_jargon.get("per_term", {}).items():
                if m["per_term"].get(term, 0) < off_count:
                    worse_terms.add(term)
    if target:
        off_long_target = (long_metrics.get("prompt_off", {}).get("target") or {})
        off_exact_end = off_long_target.get("near_end", False)
        if off_exact_end:
            for arm in ("prompt_on_carry_off", "prompt_on_carry_on"):
                arm_target = (long_metrics.get(arm, {}).get("target") or {})
                if not arm_target.get("near_end", False):
                    worse_terms.add(target)
    remove_terms = {
        "triggered": len(worse_terms) > 0,
        "terms": sorted(worse_terms),
        "action": "remove the worsened term(s) from the test Vocabulary and record as a known limitation",
    }

    drop_prompt_comparisons = {}
    for arm, c in comparisons.items():
        drop_prompt_comparisons[arm] = {"worse": c["worse_wer"], "wer": c["wer"], "off_wer": c["off_wer"]}
    drop_prompt = {
        "triggered": any(v["worse"] for v in drop_prompt_comparisons.values()),
        "comparisons": drop_prompt_comparisons,
        "action": "drop the prompt path (ship prompt off) rather than ship a harmful nudge",
    }

    gates = {
        "no_loops_or_hallucination": no_loops_or_hallucination,
        "carry_retains_target": carry_gate,
        "prompt_on_jargon_not_worse": prompt_gate,
    }
    passed = all(g["passed"] for g in gates.values())
    fallback = {
        "drop_to_initial_only": drop_to_initial,
        "remove_terms": remove_terms,
        "drop_prompt_path": drop_prompt,
    }
    return {
        "passed": passed,
        "gates": gates,
        "fallback_triggers": fallback,
        "requires_fallback": any(f["triggered"] for f in fallback.values()),
        "jargon_metrics": jargon_metrics,
        "long_metrics": long_metrics,
    }


# ---------------------------------------------------------------------------
# Manifest loading
# ---------------------------------------------------------------------------


def _load_vocabulary_file(path):
    terms = []
    for line in Path(path).read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        terms.append(line)
    return terms


def load_manifest(path):
    path = Path(path).resolve()
    base = path.parent
    data = json.loads(path.read_text(encoding="utf-8"))
    data["manifest_path"] = str(path)
    data["base_dir"] = str(base)

    if "vocabulary_file" in data and data["vocabulary_file"]:
        vf = (base / data["vocabulary_file"]).resolve()
        data["vocabulary_path"] = str(vf)
        file_terms = _load_vocabulary_file(vf)
        merged = list(data.get("vocabulary") or [])
        for term in file_terms:
            if term not in merged:
                merged.append(term)
        data["vocabulary"] = merged
    else:
        data.setdefault("vocabulary", [])

    if "baseline_results" in data and data["baseline_results"]:
        data["baseline_results_path"] = str((base / data["baseline_results"]).resolve())

    if "long_target_term" in data:
        data["long_target_term"] = data["long_target_term"]

    clips = data.get("clips")
    if isinstance(clips, dict):
        clip_list = []
        for name, c in clips.items():
            c = dict(c)
            c.setdefault("name", name)
            clip_list.append(c)
    else:
        clip_list = [dict(c) for c in (clips or [])]

    by_name = {}
    for clip in clip_list:
        if clip.get("wav"):
            clip["wav_path"] = str((base / clip["wav"]).resolve())
        if clip.get("reference_file"):
            ref_path = (base / clip["reference_file"]).resolve()
            clip["reference_path"] = str(ref_path)
            clip["reference"] = ref_path.read_text(encoding="utf-8").strip()
        clip.setdefault("reference", None)
        by_name[clip["name"]] = clip

    for clip in clip_list:
        parent_name = clip.get("reference_from")
        if parent_name and parent_name in by_name:
            parent = by_name[parent_name]
            clip["reference"] = parent.get("reference")
            if parent.get("reference_path"):
                clip["reference_path"] = parent["reference_path"]
        if clip.get("reference") is None and "reference_path" not in clip:
            # no-speech clips may carry reference: "" explicitly
            clip["reference"] = clip.get("reference") or ""

    data["clips"] = clip_list
    data["clips_by_name"] = by_name
    return data


# ---------------------------------------------------------------------------
# Clip scoring
# ---------------------------------------------------------------------------


def score_clip(ref, hyp, vocabulary, expected_no_speech=False, scored=True):
    ref = ref or ""
    hyp = hyp or ""
    errors, ref_words = wer_counts(ref, hyp) if (scored and not expected_no_speech) else (0, 0)
    if expected_no_speech:
        w = None
    elif ref_words == 0:
        w = 0.0 if not norm_words(hyp) else 1.0
    else:
        w = round(errors / ref_words, 4)
    vocab = check_vocabulary(ref, hyp, vocabulary)
    written = check_written_form(ref, hyp)
    flags = machine_hard_failure_flags(ref, hyp, vocabulary, expected_no_speech=expected_no_speech)
    return {
        "wer": w,
        "errors": errors,
        "reference_words": ref_words,
        "transcript": hyp,
        "scored": bool(scored) and not expected_no_speech,
        "vocabulary": vocab,
        "strict_written_form_ok": written["all_present"],
        "strict_written_form_missing": [t["token"] for t in written["missing"]],
        "strict": {
            "vocabulary": vocab,
            "written_form": written,
        },
        "hard_failure_flags": flags,
        "ear_review": {
            "status": "pending",
            "reviewer": None,
            "reviewed_at": None,
            "repetition_loop": None,
            "hallucinated_or_unspoken_phrase": None,
            "dropped_sentence": None,
            "notes": None,
        },
    }
