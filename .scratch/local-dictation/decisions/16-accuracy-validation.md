# Define the accuracy validation approach

Type: grilling
Status: resolved

## Question

What does "good enough" accuracy mean for this tool, and how is it validated? Define the test corpus (phrases/utterances: names, technical terms, numbers/dates, code-switching, long-form), the reference-text discipline, and the pass criteria — per-clip WER thresholds, or spot-check by ear? How the criteria interact with ticket 13's verification numbers and with ticket 12's number/date formatting decisions (spoken-form normalization affects reference text). Resolve in a grilling session; the spec's validation section assembles from it.

Settled by [Decide number and date formatting policy](12-number-date-formatting.md): the shipped policy is written-form normalization verbatim — reference texts for numbers, dates, and currency must be written in written form, or the numbers clip scores a phantom ~45% WER (its spoken-form reference measured 44.7% in ticket 10 despite perfect recognition).

## Answer

Resolved in a grilling session (2026-12-23); all six recommendations accepted. **"Good enough" is a two-tier, repeatable validation gate: a TTS regression tier tied to the measured baseline, plus a real-mic acceptance tier with hard failure classes, numeric gates, and a Vocabulary A/B arm.**

### 1. Validation corpus

Two tiers:

- **Regression tier** — the existing 8 TTS clips from [Measure candidate models on the target machine](10-model-measurement.md) (5–115 s), reused unchanged except for the Written Form numbers reference (section 2).
- **Acceptance tier** — ~10 **self-recorded real-mic clips** on the target machine, 5–120 s, covering: command, prose, names/technical jargon, numbers/dates/currency, embedded identifiers/acronyms ("code-switching" here means spoken identifiers and technical tokens inside English, not another language), long-form ≥120 s with a **Vocabulary** term near the end, plus no-speech and trailing-silence clips.

TTS is a lower bound (clean, regular, perfectly enunciated); acceptance requires real microphone audio. The clips are recorded before final validation; the corpus is part of the validation asset, not the product.

### 2. Reference-text discipline

- References are the **intended utterance in Written Form** per [Decide number and date formatting policy](12-number-date-formatting.md) — written-form numbers, dates, times, and currency; no spoken-form spellings. The existing `numbers_30` spoken-form reference is replaced, removing its ~45% phantom WER.
- Quantitative clips are **clean scripted speech**, so the reference is deterministic.
- **Content WER** keeps the ticket 10/13 normalization (`wer.py`: lowercase, strip punctuation) so numbers remain comparable with the baseline.
- **Strict checks run separately** and are not hidden by content normalization: exact case/spelling of **Vocabulary** terms; Written Form tokens for numbers, dates, and currency.
- Unscripted natural speech is **spot-checked by ear only**, not WER-scored.

### 3. Pass criteria — what "good enough" means

**Hard failures (regardless of WER, any occurrence fails the run):**

- any repetition loop;
- any hallucinated/unspoken phrase;
- any dropped sentence.

Every transcript gets one **ear pass** by the user — WER alone cannot detect a fluent hallucination.

**Numeric gates on the real-mic acceptance tier:**

- aggregate content WER **≤ 10%**;
- no single clip **> 20%** content WER;
- **all** number/date/currency values correct (strict Written Form check);
- **Vocabulary**-listed terms exact in **≥ 90%** of occurrences;
- **zero** unspoken Vocabulary terms appearing.

**TTS regression tier:** no clip may regress **> 0.02 absolute WER** versus the [Verify Whisper.net GPU path on the target machine](13-verify-whispernet-gpu.md) greedy baseline.

### 4. Relation to the measured baseline and formatting decision

- Validation runs use the **shipped configuration exactly**: Whisper.net 1.9.1, pinned fp16 GGUF turbo, CUDA, greedy decode, **VAD on**.
- The [Verify Whisper.net GPU path on the target machine](13-verify-whispernet-gpu.md) greedy rows are the **regression baseline only**, not the human-speech acceptance ceiling.
- Correcting `numbers_30` to Written Form makes its expected WER ~0.
- Ticket 13 measured VAD **off**; validation measures VAD **on**. The VAD-on-vs-off delta is reported explicitly, not folded into the baseline silently.

### 5. Vocabulary biasing A/B and fallback trigger

Three arms on the `jargon_60` clip **and** a ≥120 s long clip with the target term near the end:

1. prompt off;
2. prompt on / carry off (initial-only);
3. prompt on / carry on.

Pass requires:

- **no** repetition loops or hallucination in any arm;
- carry retains target-term spelling at the end of the long clip where initial-only loses it;
- prompt-on **improves or at least matches** prompt-off exact-term spelling on the jargon clip.

Fallback triggers:

- **carry on any long clip causes a repetition loop or unspoken content → drop to initial-only** (the fallback trigger from [Decide vocabulary biasing for names and technical terms](15-vocabulary-biasing.md));
- a specific term made worse by the prompt is removed from the test Vocabulary and recorded as a known limitation;
- if prompt-on is worse than prompt-off overall on the jargon clip, **drop the prompt path** rather than ship a harmful nudge.

### 6. Harness, reporting, and repeatability

- Validation is a **repeatable script** plus a checked-in report under `.scratch/local-dictation/validation/`: metrics, transcripts, ear-review checklist, model sha256, environment, config used, and pass/fail per gate.
- Re-run whenever the model, decode settings (`beamSize`), VAD, or **Vocabulary** changes.
- TTS clips are regenerated by script; self-recorded WAVs live in `.scratch/local-dictation/validation/audio/` (local-only, no remote), with reference texts and recording script checked in.
- The report is the validation evidence the spec's validation section points at; side effects and failures are recorded, not hidden.

### Downstream consequences

- **Spec**: validation section assembles from sections 1–6; performance section keeps ticket 13's measured numbers; known-limitations section adds real-mic WER is higher than TTS, no streaming partials, and Vocabulary prompt is a spelling/tokenization nudge only.
- **Validation assets**: replay/extend `research/whispernet-harness/` and its `wer.py`; add strict term/number checks and the three-arm prompt/carry runner.
- **Constraints**: written-form reference applies to all new corpus clips; no product change from this ticket.

## Comments

- 2026-12-20, scope note from [Decide vocabulary biasing for names and technical terms](15-vocabulary-biasing.md) (resolved): validation gains a prompt-biasing arm — A/B `WithPrompt` on/off × `WithCarryInitialPrompt` on/off on the jargon clip plus one long clip (≥120 s, past the ~2-window prompt-eviction point), with an explicit repetition-loop check (carry's documented risk; ticket 13 found zero loops without a prompt). Fallback trigger: repetition/hallucination with carry on a long clip → drop to initial-only. If a Vocabulary file is part of the test setup, its terms are written as they should be spelled; reference texts stay Written Form (ticket 12). Harness and clips from tickets 10/13 are reusable.
