# 09: Accuracy validation, prompt/carry A/B, and checked-in report

**What to build:** Both validation tiers run against the shipped configuration, the prompt/carry A/B is evaluated with its fallback triggers applied if needed, and the checked-in report records the evidence and pass/fail result for every gate.

**Blocked by:** 06 — Vocabulary prompt biasing; 07 — Validation harness and corpus scaffolding; 08 — Record real-mic acceptance corpus

**Status:** ready-for-human

- [ ] Both tiers run against the shipped configuration with VAD on; the VAD-on vs VAD-off delta is reported explicitly and not folded into the baseline.
- [ ] Regression tier meets its gate: no clip regresses more than 0.02 absolute content WER versus the Whisper.net fp16 greedy VAD-off baseline.
- [ ] Acceptance tier meets its gates: aggregate content WER ≤ 10%; no single clip > 20%; all number/date/currency values correct on the strict Written Form check; Vocabulary terms exact in ≥ 90% of occurrences; zero unspoken Vocabulary terms.
- [ ] Any repetition loop, hallucinated/unspoken phrase, or dropped sentence fails the run on occurrence; every transcript receives a user ear pass.
- [ ] Three-arm prompt/carry A/B is run. If carry causes a repetition loop or unspoken content on a long clip, drop to initial-only; if a specific term is worsened, remove it and record a known limitation; if prompt-on is worse overall on the jargon clip, drop the prompt path. Any resulting product change is re-run before acceptance.
- [ ] The checked-in report includes metrics, transcripts, ear-review checklist, model SHA-256, environment, config used, pass/fail per gate, and recorded failures or side effects.
- [ ] The ticket completes only after the user ear-review sign-off.

## Comments

- 2026-12-23/24 UTC — implementer: validation runs complete against shipped config; evidence in `.scratch/local-dictation/validation/report.md` and `results/summary.json`. Regression WER gate PASS; acceptance aggregate WER 0.0518 PASS, max clip 0.1884 PASS, unspoken 0 PASS, machine hard-failure candidates PASS; acceptance strict Written Form and Vocabulary exact (14/21 = 0.6667) FAIL genuinely, product not altered to fake pass; A/B no fallback trigger fired, carry gate literal false (initial-only also retained target). Ear review PENDING for regression/acceptance/A/B; ticket 09 NOT complete pending user ear sign-off and disposition of failing strict/Vocabulary gates.
- 2026-12-23/24 UTC — implementer follow-up re-score (same raw outputs, no inference rerun): strict Written Form now accepts ordinal date suffixes as same date value (`April 15` == `April 15th`) and excludes digits inside larger identifiers (`CVE-2026-1234`, `A12-B34`, version tokens) from standalone numeric strict tokens. Acceptance strict Written Form now fails only genuine currency `£3,082,000` vs `€3,082,000` on `ac04_numbers`; Vocabulary exact still fails 14/21 = 0.6667; all other gates unchanged. Tests added via TDD; report/summary/result JSON updated; status stays ready-for-human / ear review pending.
- 2026-12-24 — implementer re-ran acceptance + VAD-off on latest user re-recorded ac03_jargon and ac05_identifiers (21:39–21:40 takes; ac04/ac07 from earlier updated takes; ac06_long unchanged, A/B retained). Updated acceptance: aggregate WER 0.0412 PASS, **max clip WER 0.2174 (`ac05_identifiers`) FAIL (>0.20)**, strict Written Form 12/12 PASS, unspoken 0 PASS, machine hard-failure candidates PASS, Vocabulary exact 17/21 = 0.8095 FAIL (misses WebSocket, DATABASE_URL, HTTPS_PROXY, ENABLE_ASYNC_V2), ear review PENDING. A/B unchanged: no fallback trigger fired, carry gate literal false. No product/reference/Vocabulary changes. Ticket 09 remains ready-for-human and NOT complete pending ear sign-off and failing-gate disposition (max clip WER + Vocabulary exact).
