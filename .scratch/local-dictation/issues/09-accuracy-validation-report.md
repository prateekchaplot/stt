# 09: Accuracy validation, prompt/carry A/B, and checked-in report

**What to build:** Both validation tiers run against the shipped configuration, the prompt/carry A/B is evaluated with its fallback triggers applied if needed, and the checked-in report records the evidence and pass/fail result for every gate.

**Blocked by:** 06 — Vocabulary prompt biasing; 07 — Validation harness and corpus scaffolding; 08 — Record real-mic acceptance corpus

**Status:** ready-for-agent

- [ ] Both tiers run against the shipped configuration with VAD on; the VAD-on vs VAD-off delta is reported explicitly and not folded into the baseline.
- [ ] Regression tier meets its gate: no clip regresses more than 0.02 absolute content WER versus the Whisper.net fp16 greedy VAD-off baseline.
- [ ] Acceptance tier meets its gates: aggregate content WER ≤ 10%; no single clip > 20%; all number/date/currency values correct on the strict Written Form check; Vocabulary terms exact in ≥ 90% of occurrences; zero unspoken Vocabulary terms.
- [ ] Any repetition loop, hallucinated/unspoken phrase, or dropped sentence fails the run on occurrence; every transcript receives a user ear pass.
- [ ] Three-arm prompt/carry A/B is run. If carry causes a repetition loop or unspoken content on a long clip, drop to initial-only; if a specific term is worsened, remove it and record a known limitation; if prompt-on is worse overall on the jargon clip, drop the prompt path. Any resulting product change is re-run before acceptance.
- [ ] The checked-in report includes metrics, transcripts, ear-review checklist, model SHA-256, environment, config used, pass/fail per gate, and recorded failures or side effects.
- [ ] The ticket completes only after the user ear-review sign-off.
