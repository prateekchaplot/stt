# 07: Validation harness and corpus scaffolding

**What to build:** A repeatable two-tier accuracy validation harness, corpus scripts, strict checks, three-arm prompt/carry runner, and recording kit under the validation area required by the spec.

**Blocked by:** None (can start immediately)

**Status:** closed

- [x] Scripts regenerate the TTS regression corpus with the corrected Written Form numbers reference and reuse the existing content-WER normalization so results stay comparable with the measured baseline.
- [x] Harness runs the shipped configuration (Whisper.net 1.9.1, pinned fp16 GGUF turbo, CUDA, greedy, VAD on), reports the VAD-on vs VAD-off baseline delta explicitly, and records model SHA-256, environment, config used, metrics, and transcripts.
- [x] Strict checks run separately for exact Vocabulary term case/spelling and Written Form number/date/currency tokens; content normalization does not hide strict failures.
- [x] Hard-failure and ear-review checklists cover repetition loops, hallucinated or unspoken phrases, and dropped sentences.
- [x] Three-arm prompt/carry runner supports prompt off, prompt on/carry off, and prompt on/carry on on `jargon_60` and a ≥120-second long clip with the target term near the end.
- [x] Recording script and Written Form reference texts cover the acceptance corpus: ~10 clips spanning command, prose, names/technical jargon, numbers/dates/currency, embedded identifiers/acronyms, long-form ≥120 seconds with a Vocabulary term near the end, no-speech, and trailing-silence clips; audio storage is local-only.
- [x] A regression-tier dry run writes machine-readable results and a report skeleton with pass/fail fields; failures and side effects are recorded rather than hidden.

## Comments

- Closed after dry run, real-mic acceptance, and report completion. Post-review fixes aligned the harness VAD segment trimming with the product `VadSpeechTrimmer` (sort/merge/clamp/splice) and consolidated shared runner/scoring helpers; see report §2/§11 and validation README.
