"""Tests for the validation scoring contract (ticket 07).

Seam under test: the public functions and CLI of `scripts/validation_scoring.py`,
plus the checked-in validation manifests and Written Form references.
Expected values come from the spec (§6, §9) and the ticket-13 research wer.py.
"""
import importlib.util
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

VALIDATION = Path(__file__).resolve().parents[1]
SCRIPTS = VALIDATION / "scripts"
RESEARCH = VALIDATION.parent / "research" / "whispernet-harness"
sys.dont_write_bytecode = True
sys.path.insert(0, str(SCRIPTS))

import validation_scoring as vs  # noqa: E402


def load_research_wer():
    spec = importlib.util.spec_from_file_location("research_wer", RESEARCH / "wer.py")
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


class ContentWerTests(unittest.TestCase):
    def test_normalization_matches_research_wer_semantics(self):
        rw = load_research_wer()
        samples = [
            "Let's test the API gateway, OAuth2 and €3,082.",
            "last night's pipeline",
            "The quick brown fox jumps over the lazy dog.",
            "A12-B34 447-2913 $12,456.75",
            "Mixed_CASE database_url grpc WebSocket",
        ]
        for text in samples:
            self.assertEqual(vs.norm_words(text), rw.norm_words(text), text)
        self.assertEqual(
            vs.wer("The invoice is 447-2913.", "the invoice is 447 2913"),
            rw.wer("The invoice is 447-2913.", "the invoice is 447 2913"),
        )

    def test_wer_counts_unrounded(self):
        errors, ref_len = vs.wer_counts("the invoice is 447-2913", "the invoice is 447 2913")
        self.assertEqual(ref_len, 5)
        self.assertEqual(errors, 0)

    def test_content_normalization_is_lowercase_punctuation_strip(self):
        # Case and punctuation are hidden by content WER, exactly as in the baseline.
        self.assertEqual(vs.wer("March 3, 2025", "march 3 2025"), 0.0)
        self.assertEqual(vs.wer("march 3 2025", "March 3, 2025"), 0.0)


class StrictVocabularyTests(unittest.TestCase):
    def test_strict_vocab_catches_case_failure_hidden_by_content_wer(self):
        ref = "Update DATABASE_URL and OAuth2 for the Kubernetes cluster."
        hyp = "update database_url and OAuth 2 for the kubernetes cluster."
        # Content WER hides case (and, after normalization, tokenization differences).
        self.assertLessEqual(vs.wer(ref, "update DATABASE_URL and OAuth2 for the Kubernetes cluster."), 0.0)
        strict = vs.check_vocabulary(ref, hyp, ["DATABASE_URL", "OAuth2", "Kubernetes"])
        self.assertEqual(strict["expected_total"], 3)
        self.assertEqual(strict["exact_total"], 0)
        self.assertFalse(strict["passed_exact"])
        self.assertEqual(strict["exact_rate"], 0.0)
        for term in ("DATABASE_URL", "OAuth2", "Kubernetes"):
            self.assertEqual(strict["terms"][term]["exact"], 0)
            self.assertEqual(strict["terms"][term]["expected"], 1)

    def test_strict_vocab_exact_term_counts(self):
        ref = "Deploy microservices to Kubernetes with the ingress controller; the Kubernetes cluster is ready."
        hyp = "Deploy microservices to Kubernetes with the ingress controller. The Kubernetes cluster is ready."
        strict = vs.check_vocabulary(ref, hyp, ["microservices", "Kubernetes", "ingress controller"])
        self.assertEqual(strict["expected_total"], 4)
        self.assertEqual(strict["exact_total"], 4)
        self.assertTrue(strict["passed_exact"])
        self.assertEqual(strict["exact_rate"], 1.0)
        self.assertEqual(strict["unspoken_total"], 0)

    def test_unspoken_vocabulary_terms_flagged(self):
        ref = "Today is a calm day with no special tools."
        hyp = "Today is a calm day with Kubernetes and gRPC special tools."
        strict = vs.check_vocabulary(ref, hyp, ["Kubernetes", "gRPC", "Kubernetes"])
        self.assertEqual(strict["expected_total"], 0)
        self.assertEqual(strict["unspoken"]["Kubernetes"], 1)
        self.assertEqual(strict["unspoken"]["gRPC"], 1)
        self.assertEqual(strict["unspoken_total"], 2)
        self.assertFalse(strict["passed_unspoken"])
        self.assertTrue(strict["passed_exact"])  # no expected occurrences

    def test_extra_occurrence_of_expected_term_counts_as_unspoken(self):
        ref = "Check the Kubernetes cluster."
        hyp = "Check the Kubernetes cluster and Kubernetes again."
        strict = vs.check_vocabulary(ref, hyp, ["Kubernetes"])
        self.assertEqual(strict["expected_total"], 1)
        self.assertEqual(strict["exact_total"], 2)
        self.assertEqual(strict["unspoken_total"], 1)
        self.assertFalse(strict["passed_unspoken"])


class StrictWrittenFormTests(unittest.TestCase):
    NUMBERS_REF = (
        "Let me confirm the details. The invoice number is 447-2913, dated March 3, 2025. "
        "The total amount due is $12,456.75. Please schedule the follow-up call for Tuesday, "
        "November 18, at 2:15 in the afternoon, Eastern Time. The reference code is A12-B34, "
        "and the account balance as of December 31 was €3,082."
    )

    def test_extracts_written_form_tokens(self):
        tokens = vs.extract_written_form_tokens(self.NUMBERS_REF)
        by_token = {t["token"]: t["kind"] for t in tokens}
        self.assertIn("447-2913", by_token)
        self.assertIn("March 3, 2025", by_token)
        self.assertIn("$12,456.75", by_token)
        self.assertIn("November 18", by_token)
        self.assertIn("2:15", by_token)
        self.assertIn("December 31", by_token)
        self.assertIn("€3,082", by_token)
        self.assertEqual(by_token["$12,456.75"], "currency")
        self.assertEqual(by_token["March 3, 2025"], "date")
        self.assertEqual(by_token["2:15"], "time")
        self.assertEqual(by_token["447-2913"], "number")
        # Alphanumeric identifiers are not numeric Written Form tokens.
        self.assertNotIn("OAuth2", by_token)
        self.assertNotIn("A12-B34", by_token)

    def test_alphanumeric_vocabulary_term_not_misclassified_as_number_token(self):
        tokens = vs.extract_written_form_tokens("Refresh OAuth2 and keep A12-B34.")
        kinds = {t["token"]: t["kind"] for t in tokens}
        self.assertNotIn("OAuth2", kinds)
        self.assertNotIn("A12-B34", kinds)

    def test_currency_symbol_failure_not_hidden_by_content_wer(self):
        ref = "The total amount due is $12,456.75."
        hyp = "The total amount due is 12,456.75."
        self.assertEqual(vs.wer(ref, hyp), 0.0)  # content normalization strips '$'
        strict = vs.check_written_form(ref, hyp)
        self.assertFalse(strict["all_present"])
        missing = [t["token"] for t in strict["missing"]]
        self.assertEqual(missing, ["$12,456.75"])

    def test_date_and_time_written_form_failures_detected(self):
        ref = "Dated March 3, 2025 at 2:15."
        hyp = "Dated march 3 2025 at 2.15."
        self.assertEqual(vs.wer(ref, hyp), 0.0)
        strict = vs.check_written_form(ref, hyp)
        missing = {t["token"] for t in strict["missing"]}
        self.assertIn("March 3, 2025", missing)
        self.assertIn("2:15", missing)

    def test_currency_token_excludes_trailing_comma_punctuation(self):
        ref = "The quarterly budget increased by 8.5% to \u20ac3,082,000, and the renewal is due later."
        tokens = vs.extract_written_form_tokens(ref)
        currency = [t for t in tokens if t["kind"] == "currency"]
        self.assertEqual(currency, [{"token": "\u20ac3,082,000", "kind": "currency"}])
        strict = vs.check_written_form(
            ref,
            "The quarterly budget increased by 8.5% to \u20ac3,082,000 and the renewal is due later.",
        )
        self.assertTrue(strict["all_present"], strict["missing"])

    def test_ordinal_date_suffix_accepted_as_same_date_value(self):
        ref = "Dated March 3, 2025, due April 15, and renewed November 18 and December 31, 2026."
        hyp = "Dated March 3rd, 2025, due April 15th, and renewed November 18th and December 31st, 2026."
        strict = vs.check_written_form(ref, hyp)
        self.assertTrue(strict["all_present"], strict["missing"])
        self.assertEqual(strict["missing"], [])
        # Wrong day/month/year values are still strict failures.
        wrong = "Dated March 4th, 2025, due April 16th, and renewed November 19th and December 30th, 2026."
        bad = vs.check_written_form(ref, wrong)
        self.assertFalse(bad["all_present"])
        self.assertEqual(
            {t["token"] for t in bad["missing"]},
            {"March 3, 2025", "April 15", "November 18", "December 31, 2026"},
        )

    def test_ordinal_date_acceptance_does_not_weaken_time_currency_or_number(self):
        ref = (
            "Call at 2:15 about 447-2913 on April 15; invoice $12,456.75, "
            "budget 8.5%, account A12-B34."
        )
        hyp = (
            "Call at 2.15 about 447-2913 on April 15th; invoice 12,456.75, "
            "budget 8.5, account A12-B34."
        )
        strict = vs.check_written_form(ref, hyp)
        self.assertFalse(strict["all_present"])
        self.assertEqual(
            [t["token"] for t in strict["missing"]],
            ["2:15", "$12,456.75", "8.5%"],
        )
        # Phone number and account identifier behavior stays intact (account is
        # not a standalone numeric token; phone remains a numeric token).
        tokens = vs.extract_written_form_tokens(ref)
        self.assertIn({"token": "447-2913", "kind": "number"}, tokens)
        self.assertIn({"token": "8.5%", "kind": "number"}, tokens)
        self.assertIn({"token": "2:15", "kind": "time"}, tokens)
        self.assertIn({"token": "$12,456.75", "kind": "currency"}, tokens)
        self.assertNotIn({"token": "12", "kind": "number"}, tokens)
        self.assertNotIn({"token": "34", "kind": "number"}, tokens)

    def test_identifier_digits_not_extracted_as_standalone_number_tokens(self):
        ref = (
            "Ask about CVE-2026-1234, account A12-B34, tag prod-us-east-1b, "
            "flag ENABLE_ASYNC_V2, digest sha256:9f2c7a1b, port 8080, and version 2.14.7-rc1."
        )
        tokens = vs.extract_written_form_tokens(ref)
        self.assertEqual(
            tokens,
            [{"token": "8080", "kind": "number"}],
        )
        # Identifier errors stay visible in content WER, not mislabeled strict number failures.
        hyp = (
            "Ask about CVE-20261234, account A12B34, tag produs east 1b, "
            "flag enable async v2, digest sha256 colon 9f2c7a1b, port 8080, and version 2.14.7RC1."
        )
        strict = vs.check_written_form(ref, hyp)
        self.assertTrue(strict["all_present"], strict["missing"])
        self.assertGreater(vs.wer("CVE-2026-1234", "CVE-20261234"), 0.0)
        self.assertGreater(vs.wer("A12-B34", "A12B34"), 0.0)

    def test_manifest_reference_strict_tokens_keep_values_and_exclude_identifiers(self):
        regression = vs.load_manifest(VALIDATION / "manifest" / "regression.json")
        acceptance = vs.load_manifest(VALIDATION / "manifest" / "acceptance.json")
        reg_by_name = {c["name"]: c for c in regression["clips"]}
        acc_by_name = {c["name"]: c for c in acceptance["clips"]}
        numbers_tokens = vs.extract_written_form_tokens(reg_by_name["numbers_30"]["reference"])
        number_kinds = {(t["token"], t["kind"]) for t in numbers_tokens}
        for expected in (
            ("447-2913", "number"), ("March 3, 2025", "date"), ("$12,456.75", "currency"),
            ("November 18", "date"), ("2:15", "time"), ("December 31", "date"),
        ):
            self.assertIn(expected, number_kinds)
        ac04 = {(t["token"], t["kind"]) for t in vs.extract_written_form_tokens(acc_by_name["ac04_numbers"]["reference"])}
        for expected in (
            ("March 3, 2025", "date"), ("$12,456.75", "currency"), ("April 15", "date"),
            ("447-2913", "number"), ("November 18", "date"), ("2:15", "time"),
            ("8.5%", "number"), ("December 31, 2026", "date"),
        ):
            self.assertIn(expected, ac04)
        ac05_tokens = vs.extract_written_form_tokens(acc_by_name["ac05_identifiers"]["reference"])
        self.assertEqual(ac05_tokens, [
            {"token": "8080", "kind": "number"},
            {"token": "8443", "kind": "number"},
        ])
        ac10_tokens = vs.extract_written_form_tokens(acc_by_name["ac10_trailing_silence"]["reference"])
        self.assertEqual(ac10_tokens, [{"token": "10:30", "kind": "time"}])

    def test_full_numbers_reference_passes_when_written_form_exact(self):
        hyp = (
            "Let me confirm the details. The invoice number is 447-2913, dated March 3, 2025. "
            "The total amount due is $12,456.75. Please schedule the follow-up call for Tuesday, "
            "November 18, at 2:15 in the afternoon, Eastern Time. The reference code is A12-B34, "
            "and the account balance as of December 31 was €3,082."
        )
        strict = vs.check_written_form(self.NUMBERS_REF, hyp)
        self.assertTrue(strict["all_present"])
        self.assertEqual(strict["missing"], [])

    def test_numbers_30_reference_is_written_form(self):
        ref = (VALIDATION / "references" / "regression" / "numbers_30.txt").read_text(encoding="utf-8")
        for token in ("447-2913", "March 3, 2025", "$12,456.75", "November 18", "2:15", "A12-B34", "December 31", "€3,082"):
            self.assertIn(token, ref)
        for spoken in ("4472913", "March third", "twenty twenty-five", "twelve thousand", "two fifteen", "three thousand", "dash"):
            self.assertNotIn(spoken, ref)


class HardFailureAndEarChecklistTests(unittest.TestCase):
    def test_repetition_loop_detected(self):
        text = "We should ship the release on Friday. " + "ship the release on Friday " * 5
        loops = vs.detect_repetition_loops(text)
        self.assertTrue(loops)
        self.assertTrue(any(d["count"] >= 3 for d in loops))

    def test_normal_text_not_repetition_loop(self):
        text = (
            "The quick brown fox jumps over the lazy dog. "
            "Good writing is about clarity first and style second."
        )
        self.assertEqual(vs.detect_repetition_loops(text), [])

    def test_dropped_sentence_candidate(self):
        ref = (
            "The first sentence has enough words to check. "
            "This second sentence disappeared completely from the transcript. "
            "The third sentence stays right here."
        )
        hyp = "The first sentence has enough words to check. The third sentence stays right here."
        dropped = vs.find_dropped_sentence_candidates(ref, hyp)
        self.assertEqual(len(dropped), 1)
        self.assertIn("second sentence", dropped[0]["sentence"].lower())

    def test_no_dropped_sentence_on_normal_transcription(self):
        ref = "The first sentence has enough words to check. The second sentence stays right here."
        dropped = vs.find_dropped_sentence_candidates(ref, ref)
        self.assertEqual(dropped, [])

    def test_hallucination_candidate_detects_unspoken_trailing_phrase(self):
        ref = "The quick brown fox jumps over the lazy dog."
        hyp = "The quick brown fox jumps over the lazy dog. Thank you."
        candidates = vs.find_hallucination_candidates(ref, hyp)
        self.assertTrue(any("thank you" in c["text"].lower() for c in candidates))

    def test_no_hallucination_on_normal_sentence(self):
        ref = "The quick brown fox jumps over the lazy dog."
        self.assertEqual(vs.find_hallucination_candidates(ref, ref), [])

    def test_no_speech_with_nonempty_hyp_is_hallucination(self):
        flags = vs.machine_hard_failure_flags("", "Thank you.", vocabulary=["Kubernetes"], expected_no_speech=True)
        self.assertFalse(flags["passed"])
        self.assertTrue(flags["hallucination_candidates"])

    def test_machine_hard_failure_flags_lists_checklist(self):
        flags = vs.machine_hard_failure_flags(
            "One sentence here. Another sentence follows.",
            "One sentence here. Another sentence follows.",
            vocabulary=[],
        )
        self.assertTrue(flags["passed"])
        self.assertEqual(flags["repetition_loops"], [])
        self.assertEqual(flags["dropped_sentence_candidates"], [])
        self.assertEqual(flags["hallucination_candidates"], [])
        self.assertIn("repetition_loop", flags["checklist"])
        self.assertIn("hallucinated_or_unspoken_phrase", flags["checklist"])
        self.assertIn("dropped_sentence", flags["checklist"])


class GateTests(unittest.TestCase):
    def test_regression_gate_uses_absolute_wer_delta(self):
        result = vs.evaluate_regression_gate(
            {"cmd_short": {"wer": 0.02}, "jargon_60": {"wer": 0.10}},
            {"cmd_short": {"wer": 0.0}, "jargon_60": {"wer": 0.0891}},
            tolerance=0.02,
        )
        self.assertTrue(result["passed"])
        self.assertEqual(result["violations"], [])
        result2 = vs.evaluate_regression_gate(
            {"cmd_short": {"wer": 0.03}},
            {"cmd_short": {"wer": 0.0}},
            tolerance=0.02,
        )
        self.assertFalse(result2["passed"])
        self.assertEqual(len(result2["violations"]), 1)

    def test_acceptance_numeric_gates(self):
        clips = {
            "c1": {"wer": 0.05, "reference_words": 50, "errors": 2, "strict_written_form_ok": True,
                   "vocabulary": {"expected_total": 10, "exact_total": 9, "unspoken_total": 0}},
            "c2": {"wer": 0.10, "reference_words": 50, "errors": 5, "strict_written_form_ok": True,
                   "vocabulary": {"expected_total": 10, "exact_total": 10, "unspoken_total": 0}},
        }
        gates = vs.evaluate_acceptance_gates(clips)
        self.assertTrue(gates["aggregate_content_wer"]["passed"])
        self.assertTrue(gates["max_clip_content_wer"]["passed"])
        self.assertTrue(gates["strict_written_form"]["passed"])
        self.assertTrue(gates["vocabulary_exact"]["passed"])
        self.assertTrue(gates["unspoken_vocabulary"]["passed"])

        bad = {
            "c1": {"wer": 0.25, "reference_words": 50, "errors": 12, "strict_written_form_ok": False,
                   "vocabulary": {"expected_total": 10, "exact_total": 8, "unspoken_total": 1}},
        }
        g = vs.evaluate_acceptance_gates(bad)
        self.assertFalse(g["aggregate_content_wer"]["passed"])
        self.assertFalse(g["max_clip_content_wer"]["passed"])
        self.assertFalse(g["strict_written_form"]["passed"])
        self.assertFalse(g["vocabulary_exact"]["passed"])
        self.assertFalse(g["unspoken_vocabulary"]["passed"])

    def test_acceptance_dropped_sentence_and_ear_review_are_gates(self):
        summary = vs.evaluate_acceptance_gates({
            "c1": {"wer": 0.0, "reference_words": 10, "errors": 0, "strict_written_form_ok": True,
                   "vocabulary": {"expected_total": 1, "exact_total": 1, "unspoken_total": 0},
                   "hard_failure_flags": {"passed": False}},
        }, ear_review_status="pending")
        self.assertFalse(summary["hard_failures"]["passed"])
        self.assertEqual(summary["ear_review"]["status"], "pending")
        self.assertFalse(summary["ear_review"]["passed"])


class AbGateTests(unittest.TestCase):
    def _arm_clip(self, ref, hyp, vocab):
        return vs.score_clip(ref, hyp, vocab)

    def _manifest(self):
        return {
            "long_target_term": "Kubernetes",
            "long_target_near_end_fraction": 0.75,
            "jargon_clip": "jargon_60",
            "long_clip": "ab_long",
            "jargon_target_terms": ["Kubernetes", "gRPC"],
        }

    def _arms(self, jargon_off, jargon_carry_off, jargon_carry_on,
              long_off, long_carry_off, long_carry_on,
              jargon_name="jargon_60", long_name="ab_long"):
        jref = "Update Kubernetes and gRPC for the cluster."
        lref = ("one two three four five six seven eight nine ten eleven twelve "
                "thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty "
                "Kubernetes cluster ready.")
        vocab = ["Kubernetes", "gRPC"]
        return {
            "prompt_off": {"clips": {
                jargon_name: self._arm_clip(jref, jargon_off, vocab),
                long_name: self._arm_clip(lref, long_off, vocab),
            }},
            "prompt_on_carry_off": {"clips": {
                jargon_name: self._arm_clip(jref, jargon_carry_off, vocab),
                long_name: self._arm_clip(lref, long_carry_off, vocab),
            }},
            "prompt_on_carry_on": {"clips": {
                jargon_name: self._arm_clip(jref, jargon_carry_on, vocab),
                long_name: self._arm_clip(lref, long_carry_on, vocab),
            }},
        }

    def test_carry_retains_target_where_initial_only_loses_passes(self):
        arms = self._arms(
            "Update kubernetes and grpc for the cluster.",
            "Update Kubernetes and gRPC for the cluster.",
            "Update Kubernetes and gRPC for the cluster.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty Kubernetes cluster ready.",
        )
        res = vs.evaluate_ab_gates(arms, self._manifest())
        self.assertTrue(res["passed"])
        self.assertTrue(res["gates"]["no_loops_or_hallucination"]["passed"])
        self.assertTrue(res["gates"]["carry_retains_target"]["passed"])
        self.assertTrue(res["gates"]["prompt_on_jargon_not_worse"]["passed"])
        self.assertFalse(res["fallback_triggers"]["drop_to_initial_only"]["triggered"])
        self.assertFalse(res["fallback_triggers"]["drop_prompt_path"]["triggered"])

    def test_carry_loop_triggers_drop_to_initial_only(self):
        arms = self._arms(
            "Update Kubernetes and gRPC for the cluster.",
            "Update Kubernetes and gRPC for the cluster.",
            "Update Kubernetes and gRPC for the cluster.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty " + "Kubernetes cluster ready " * 6,
        )
        res = vs.evaluate_ab_gates(arms, self._manifest())
        self.assertFalse(res["passed"])
        self.assertFalse(res["gates"]["no_loops_or_hallucination"]["passed"])
        self.assertTrue(res["fallback_triggers"]["drop_to_initial_only"]["triggered"])

    def test_prompt_on_worse_on_jargon_triggers_drop_prompt_path(self):
        arms = self._arms(
            "Update Kubernetes and gRPC for the cluster.",
            "Update koo ber net ees and grpc for the cluster wrong extra words here.",
            "Update koo ber net ees and grpc for the cluster wrong extra words here.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty Kubernetes cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty Kubernetes cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty Kubernetes cluster ready.",
        )
        res = vs.evaluate_ab_gates(arms, self._manifest())
        self.assertFalse(res["gates"]["prompt_on_jargon_not_worse"]["passed"])
        self.assertTrue(res["fallback_triggers"]["drop_prompt_path"]["triggered"])

    def test_ab_gates_use_manifest_named_clips(self):
        arms = self._arms(
            "Update Kubernetes and gRPC for the cluster.",
            "Update Kubernetes and gRPC for the cluster.",
            "Update Kubernetes and gRPC for the cluster.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty Kubernetes cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty Kubernetes cluster ready.",
            jargon_name="custom_jargon",
            long_name="custom_long",
        )
        manifest = self._manifest()
        manifest["jargon_clip"] = "custom_jargon"
        manifest["long_clip"] = "custom_long"
        res = vs.evaluate_ab_gates(arms, manifest)
        self.assertIn("prompt_off", res["jargon_metrics"])
        self.assertEqual(res["long_metrics"]["prompt_off"]["clip_name"], "custom_long")
        self.assertTrue(res["gates"]["carry_retains_target"]["passed"])

    def test_long_target_worsened_by_prompt_triggers_remove_term(self):
        arms = self._arms(
            "Update Kubernetes and gRPC for the cluster.",
            "Update Kubernetes and gRPC for the cluster.",
            "Update Kubernetes and gRPC for the cluster.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty Kubernetes cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty Kubernets cluster ready.",
            "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen twenty Kubernets cluster ready.",
        )
        res = vs.evaluate_ab_gates(arms, self._manifest())
        self.assertTrue(res["fallback_triggers"]["remove_terms"]["triggered"])
        self.assertIn("Kubernetes", res["fallback_triggers"]["remove_terms"]["terms"])

    def test_find_term_near_end(self):
        long_hyp = " ".join(["word"] * 20) + " Kubernetes cluster ready."
        near = vs.find_term_near_end(long_hyp, "Kubernetes", 0.75)
        self.assertTrue(near["present_exact"])
        self.assertTrue(near["near_end"])
        early = vs.find_term_near_end("Kubernetes " + " ".join(["word"] * 20), "Kubernetes", 0.75)
        self.assertTrue(early["present_exact"])
        self.assertFalse(early["near_end"])


class ManifestAndCorpusContractTests(unittest.TestCase):
    def _load(self, name):
        return vs.load_manifest(VALIDATION / "manifest" / name)

    def test_regression_manifest_has_eight_clips_and_references(self):
        m = self._load("regression.json")
        names = [c["name"] for c in m["clips"]]
        self.assertEqual(
            set(names),
            {
                "cmd_short", "jargon_60", "jargon_60_silence", "numbers_30",
                "prose_120", "prose_30", "prose_30_silence", "prose_60",
            },
        )
        for clip in m["clips"]:
            self.assertTrue(Path(clip["reference_path"]).exists(), clip["name"])
            self.assertIsNotNone(clip["reference"], clip["name"])
            self.assertTrue(clip["wav_path"].endswith(".wav"))

    def test_silence_variants_inherit_parent_reference(self):
        m = self._load("regression.json")
        by_name = {c["name"]: c for c in m["clips"]}
        self.assertEqual(by_name["prose_30_silence"]["reference"], by_name["prose_30"]["reference"])
        self.assertEqual(by_name["jargon_60_silence"]["reference"], by_name["jargon_60"]["reference"])

    def test_acceptance_manifest_covers_required_categories_and_refs(self):
        m = self._load("acceptance.json")
        clips = m["clips"]
        self.assertGreaterEqual(len(clips), 10)
        categories = {c["category"] for c in clips}
        required = {
            "command", "prose", "names-technical-jargon", "numbers-dates-currency",
            "embedded-identifiers-acronyms", "long-form", "no-speech", "trailing-silence",
        }
        self.assertTrue(required.issubset(categories), sorted(required - categories))
        long_clips = [c for c in clips if c["category"] == "long-form"]
        self.assertTrue(long_clips)
        vocab = m["vocabulary"]
        for clip in long_clips:
            self.assertGreaterEqual(clip.get("min_duration_s", 0), 120)
            self.assertTrue(Path(clip["reference_path"]).exists())
            ref = clip["reference"]
            target = m["long_target_term"]
            self.assertIn(target, vocab)
            self.assertIn(target, ref)
            # target term must be near the end and not appear earlier
            words = ref.split()
            positions = [i for i, w in enumerate(words) if target in w]
            self.assertGreaterEqual(len(positions), 1)
            self.assertGreater(positions[0] / len(words), 0.75)
        for clip in clips:
            if clip["category"] == "no-speech":
                self.assertTrue(clip.get("expected_no_speech"))
                self.assertEqual(clip["reference"], "")
            else:
                self.assertTrue(Path(clip["reference_path"]).exists(), clip["name"])
                self.assertTrue(clip["reference"].strip(), clip["name"])

    def test_acceptance_references_have_no_spoken_form_numbers(self):
        m = self._load("acceptance.json")
        spoken = ["twelve thousand", "four hundred", "twenty twenty", "dash", "dollars", "euros", "percent", "two fifteen", "March third", "November eighteenth"]
        for clip in m["clips"]:
            ref = clip["reference"].lower()
            for phrase in spoken:
                self.assertNotIn(phrase, ref, f"{clip['name']}: {phrase}")

    def test_ab_manifest_has_three_arms_and_two_clips(self):
        m = self._load("ab.json")
        self.assertEqual([a["name"] for a in m["arms"]], ["prompt_off", "prompt_on_carry_off", "prompt_on_carry_on"])
        names = {c["name"] for c in m["clips"]}
        self.assertIn("jargon_60", names)
        self.assertEqual(m["jargon_clip"], "jargon_60")
        self.assertEqual(m["long_clip"], "ab_long")
        long_clips = [c for c in m["clips"] if c["name"] == "ab_long"]
        self.assertEqual(len(long_clips), 1)
        long_clip = long_clips[0]
        self.assertGreaterEqual(long_clip["min_duration_s"], 120)
        ref = Path(long_clip["reference_path"]).read_text(encoding="utf-8")
        target = m["long_target_term"]
        words = ref.split()
        positions = [i for i, w in enumerate(words) if target in w]
        self.assertGreater(positions[0] / len(words), 0.75)
        self.assertTrue(Path(m["vocabulary_path"]).exists())

    def test_acceptance_manifest_gate_rate_matches_shared_scoring_constant(self):
        m = self._load("acceptance.json")
        self.assertEqual(m["gates"]["vocabulary_exact"]["min_rate"], vs.VOCABULARY_EXACT_GATE_MIN_RATE)

    def test_recording_script_and_synth_script_exist(self):
        self.assertTrue((VALIDATION / "scripts" / "record_acceptance.ps1").exists())
        self.assertTrue((VALIDATION / "scripts" / "synth_regression.ps1").exists())


class RunTierCliTests(unittest.TestCase):
    def test_harness_command_includes_vocabulary_and_carry_when_given(self):
        import run_tier
        cmd = run_tier.build_harness_cmd(
            "dotnet", "harness.dll", "manifest.json", "model.bin", "vad.bin",
            "on", "out.json", threshold=0.5, vocabulary="vocab.txt", carry=True,
        )
        self.assertIn("--vocabulary", cmd)
        self.assertEqual(cmd[cmd.index("--vocabulary") + 1], "vocab.txt")
        self.assertEqual(cmd[cmd.index("--carry") + 1], "on")
        off = run_tier.build_harness_cmd(
            "dotnet", "harness.dll", "manifest.json", "model.bin", "vad.bin",
            "off", "out.json", threshold=0.5, vocabulary=None, carry=False,
        )
        self.assertNotIn("--vocabulary", off)
        self.assertEqual(off[off.index("--carry") + 1], "off")


class ValidationSummaryTests(unittest.TestCase):
    def test_summary_rolls_up_gates_fallback_and_pending_ear_review(self):
        import summarize_validation as sv
        reg = {"gates": {"regression_vs_baseline": {"passed": True}, "ear_review": {"status": "pending", "passed": False}},
               "passed": False, "run_metadata": {"ModelSha256": "abc", "ConfigUsed": {"VadEnabled": True}},
               "strict_summary": {"written_form": {"missing": [{"clip": "numbers_30", "token": "2:15"}]}}}
        acc = {"gates": {"strict_written_form": {"passed": False}, "ear_review": {"status": "pending", "passed": False}},
               "passed": False, "run_metadata": {"ModelSha256": "abc", "ConfigUsed": {"PromptEnabled": True, "CarryInitialPrompt": True}},
               "strict_summary": {"written_form": {"missing": [{"clip": "ac04_numbers", "token": "April 15"}]},
                                  "vocabulary": {"exact_rate": 0.6667}}}
        ab = {"gates": {}, "passed": False, "requires_fallback": False,
              "fallback_triggers": {"drop_to_initial_only": {"triggered": False},
                                    "remove_terms": {"triggered": False},
                                    "drop_prompt_path": {"triggered": False}}}
        out = sv.build_summary(reg, acc, ab, generated_at="2026-01-01T00:00:00Z")
        self.assertFalse(out["validation_complete"])
        self.assertEqual(out["ear_review"]["status"], "pending")
        self.assertFalse(out["ear_review"]["passed"])
        self.assertTrue(out["regression"]["gates"]["regression_vs_baseline"]["passed"])
        self.assertFalse(out["acceptance"]["gates"]["strict_written_form"]["passed"])
        self.assertFalse(out["ab"]["requires_fallback"])
        self.assertEqual(out["model_sha256"], "abc")
        self.assertEqual(out["ticket"], "09-accuracy-validation-report")
        self.assertTrue(out["side_effects"])


    def test_summary_records_user_waiver_without_fabricating_pass(self):
        import summarize_validation as sv
        reg = {"gates": {"regression_vs_baseline": {"passed": True}, "ear_review": {"status": "accepted_with_known_failures", "passed": False}},
               "passed": False, "run_metadata": {"ModelSha256": "abc", "ConfigUsed": {"VadEnabled": True}},
               "strict_summary": {"written_form": {"missing": [{"clip": "numbers_30", "token": "2:15"}]}}}
        acc = {"gates": {"aggregate_content_wer": {"passed": True}, "max_clip_content_wer": {"passed": False},
                         "strict_written_form": {"passed": True}, "vocabulary_exact": {"passed": False},
                         "ear_review": {"status": "accepted_with_known_failures", "passed": False}},
               "passed": False, "run_metadata": {"ModelSha256": "abc", "ConfigUsed": {"PromptEnabled": True, "CarryInitialPrompt": True}},
               "strict_summary": {"written_form": {"missing": []},
                                  "vocabulary": {"exact_rate": 0.8095, "terms": {"WebSocket": {"expected": 1, "exact_matched": 0}}}}}
        ab = {"gates": {"carry_retains_target": {"passed": False}}, "passed": False, "requires_fallback": False,
              "fallback_triggers": {k: {"triggered": False} for k in ("drop_to_initial_only", "remove_terms", "drop_prompt_path")}}
        ear = {
            "status": "accepted_with_known_failures",
            "waived_by_user": True,
            "reviewer": "user",
            "reviewed_at": "2026-12-24",
            "verified_line_by_line": False,
            "notes": "User accepted known limitations and waived further re-recording.",
            "known_failures": [{"gate": "vocabulary_exact", "value": 0.8095, "threshold": ">= 0.90"}],
        }
        out = sv.build_summary(reg, acc, ab, generated_at="2026-01-01T00:00:00Z", ear_review=ear)
        self.assertFalse(out["validation_complete"])
        self.assertEqual(out["ear_review"]["status"], "accepted_with_known_failures")
        self.assertFalse(out["ear_review"]["passed"])
        self.assertTrue(out["ear_review"]["waived_by_user"])
        self.assertFalse(out["ear_review"]["verified_line_by_line"])
        self.assertEqual(out["user_disposition"]["status"], "accepted_with_known_failures")
        self.assertTrue(out["user_disposition"]["waived_by_user"])
        self.assertFalse(out["acceptance"]["gates"]["max_clip_content_wer"]["passed"])
        self.assertFalse(out["acceptance"]["gates"]["vocabulary_exact"]["passed"])
        self.assertTrue(any(s["kind"] == "ear_review_waived_by_user" for s in out["side_effects"]))
        self.assertFalse(any(s["kind"] == "ear_review_pending" for s in out["side_effects"]))


class CliTests(unittest.TestCase):
    def test_cli_scores_valid_fixture_results_and_writes_machine_json(self):
        # Synthetic minimal harness result + manifest in a temp dir.
        with tempfile.TemporaryDirectory() as td:
            td = Path(td)
            (td / "refs").mkdir()
            (td / "refs" / "a.txt").write_text("Update DATABASE_URL on Kubernetes.", encoding="utf-8")
            manifest = {
                "tier": "unit",
                "vocabulary": ["DATABASE_URL", "Kubernetes"],
                "clips": [{"name": "a", "wav": "a.wav", "reference_file": "refs/a.txt", "duration_s": 1.0, "category": "command"}],
            }
            (td / "manifest.json").write_text(json.dumps(manifest), encoding="utf-8")
            result = {
                "ModelSha256": "abc", "RuntimeLoaded": "Cuda12", "Beam": "greedy", "VadEnabled": False,
                "Clips": {"a": {"DurationS": 1.0, "WallWarmS": 0.1, "RtfWarm": 0.1, "Text": "Update DATABASE_URL on Kubernetes."}},
            }
            (td / "results.json").write_text(json.dumps(result), encoding="utf-8")
            out = td / "scored.json"
            cp = subprocess.run(
                [sys.executable, str(SCRIPTS / "score_validation.py"), "--manifest", str(td / "manifest.json"),
                 "--results", str(td / "results.json"), "--out", str(out)],
                capture_output=True, text=True,
            )
            self.assertEqual(cp.returncode, 0, cp.stderr + cp.stdout)
            scored = json.loads(out.read_text(encoding="utf-8"))
            self.assertIn("clips", scored)
            self.assertIn("gates", scored)
            self.assertIn("strict", scored["clips"]["a"])
            self.assertTrue(scored["clips"]["a"]["strict"]["written_form"]["all_present"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
