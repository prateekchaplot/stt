# Accuracy validation report — ticket 09

**Status: VALIDATION RUN COMPLETE — NUMERIC GATES NOT ALL PASS; TICKET 09 RESOLVED BY EXPLICIT USER
WAIVER/DISPOSITION (`accepted_with_known_failures`).** Both tiers were run against the shipped
configuration with VAD on and with the comparison VAD-off runs; the prompt/carry A/B ran on the real
recorded `ac06_long` and `jargon_60`. The user re-recorded `ac03_jargon` and `ac05_identifiers` again
on 2026-12-24 21:39–21:40 local (on top of the earlier re-recordings of `ac03`, `ac04`, `ac05`,
`ac07`); acceptance + VAD-off were re-run against those local-only clips (no product, reference, or
Vocabulary changes; A/B retained because `ac06_long` is unchanged). **User disposition 2026-12-24:**
comfortable with a few recognition errors, wants to proceed using the tool and correct mistakes
manually when needed, declined further re-recording, and accepts proceeding without a numeric gate
pass. Remaining genuine failures are accepted by the user as known limitations. This disposition is a
waiver, **not** a numeric PASS and **not** a claim that the user verified every transcript
line-by-line. Results:

- **Regression tier:** WER gate **PASS** (no clip regresses > 0.02 absolute vs the ticket-13
  Whisper.net fp16 greedy VAD-off baseline); machine hard-failure candidates **PASS**; **human ear
  review `accepted_with_known_failures` / waived by user (not line-by-line verified; passed=false)**;
  strict Written Form has the known `numbers_30` `2:15` vs `2.15` mismatch recorded, not hidden.
  Overall regression tier **WER gate PASS; known strict mismatch and ear waiver recorded**.
- **Acceptance tier (latest takes):** aggregate content WER **PASS** (0.0412 ≤ 0.10); **max clip
  content WER FAIL** (0.2174 for `ac05_identifiers` > 0.20 — latest 21:40 take introduced
  `HTTPS_PROXY_ENVIRMENT`, `GWT-SHURE`, `CVE-221861234`, etc.); **strict Written Form PASS** (12/12
  tokens exact — `ac04_numbers` outputs `€3,082,000` and exact dates; scoring rationale §2); unspoken
  Vocabulary **PASS** (0); machine hard-failure candidates **PASS** (0/10 flagged); **Vocabulary exact
  FAIL** (17/21 = 0.8095 < 0.90); **human ear review `accepted_with_known_failures` / waived by user**
  (not line-by-line verified; passed=false). Overall acceptance tier **numeric FAIL** on max clip WER
  (ac05) and Vocabulary exact — **gate fields remain false**; failures accepted as known limitations
  by the explicit user waiver (not a numeric PASS; proceeding with manual correction accepted).
- **Prompt/carry A/B (real mic, retained):** run 2026-12-24T13:49:43Z on unchanged `ac06_long` +
  `jargon_60`; no repetition loops, hallucination, dropped-sentence or unspoken Vocabulary candidates in
  any arm; prompt-on improved or matched prompt-off exact-term spelling on `jargon_60` (3/10 → 8/10
  exact, WER 0.0792 → 0.0594); prompt-on retained exact `Kubernetes` near the end of real `ac06_long`
  (both prompt-on arms 1/1 exact; prompt-off 0/1 exact, wrote lowercase `kubernetes`). **No fallback
  trigger fired** (`drop_to_initial_only=false`, `remove_terms=false`, `drop_prompt_path=false`); product
  prompt + carry-on path unchanged. The A/B `carry_retains_target` gate is **false as literally worded**
  because initial-only also retained the target on this recording (the "initial-only loses it"
  condition did not occur); recorded honestly, no fallback required by §9.5 triggers.
- **Ear review:** recorded as **`accepted_with_known_failures` / waived by the user (2026-12-24)**
  in `ear-review-disposition.json`; `verified_line_by_line=false` — this is **not** a claim that the
  user verified every transcript line-by-line, and no `{"status":"passed"}` was written. The
  checklist in §8 remains unverified line-by-line and is retained for reference; `ear_review.passed`
  remains false.
- **Prompt-assembly probe (diagnostic, 2026-12-24):** 8 prompt-string formats (current comma+period,
  no trailing period, newline, `Vocabulary:` prefix, `Spell exactly:` prefix, per-term periods,
  repeated terms, semicolon) were run directly on the latest acceptance audio and real A/B clips with
  shipped config otherwise identical. **No variant passed the gates or improved the failing
  max-clip/WER or Vocabulary exact rate**; best variants tied current at max WER 0.2174 and exact 17/21,
  newline broke hard-failure/A-B checks. Product prompt assembly unchanged; details in §10.

This report does not fabricate or soften a pass. Remaining genuine failures — acceptance **max clip
WER 0.2174 (`ac05_identifiers`, 15/69 errors > 0.20)**, acceptance **Vocabulary exact 17/21 = 0.8095**
(needs ≥ 19/21), and TTS regression strict Written Form **`numbers_30` `2:15` → `2.15`** — are
**accepted by the user as known limitations** with the explicit 2026-12-24 disposition; the user
declined further re-recording and accepts proceeding without a numeric gate pass. Numeric gate fields
remain honestly false where thresholds fail; ticket 09 is resolved by this explicit user waiver note,
not by a numeric validation pass. Product code was **not** altered to fake a pass: spec §6 forbids
post-processing/transformation and §4.7 forbids grammar (`WithGrammar`); engine output is reported
as produced.

**Scoring corrections retained from the follow-up re-score (§2):** strict Written Form date matching
accepts ordinal day suffixes as the same standardized Written Form date value (`April 15` ==
`April 15th`), and numeric extraction excludes digits embedded in larger alphanumeric/hyphenated
identifiers (`CVE-2026-1234`, `A12-B34`, `prod-us-east-1b`, version-like `2.14.7-rc1`) so identifier
errors remain in content WER. Time `2:15` vs `2.15`, currency `£` vs `€`, percentages, decimals and
phone-like `447-2913` remain strict. The `ac04_numbers` recording produced exact `€3,082,000` and exact
dates; `ac07_names` is 6/6 exact. Latest `ac03` take produced the same transcript as the previous
updated take (exact 9/11, misses `WebSocket`→`web socket`, `DATABASE_URL`→`database URL`); latest `ac05`
take still misses `HTTPS_PROXY` (`HTTPS_PROXY_ENVIRMENT`) and `ENABLE_ASYNC_V2` (`Enable_ASYNC_V2`) and
worsened content WER to 0.2174.

- Validation dates (UTC): 2026-12-23/24 initial run (`2026-12-23T19:50:53Z` regression,
  `2026-12-23T19:53:39Z` acceptance, `2026-12-23T19:58:12Z` A/B); first updated acceptance run
  `2026-12-24T13:44:16Z` (VAD on) / `2026-12-24T13:46:10Z` (VAD off); A/B re-run
  `2026-12-24T13:49:43Z` (retained; `ac06_long` unchanged); latest acceptance run after 21:39–21:40
  re-record `2026-12-24T16:13:35Z` (VAD on) / `2026-12-24T16:15:15Z` (VAD off); summary
  `2026-12-24T16:15:59Z`
- Spec: `.scratch/local-dictation/spec.md` §4.7–4.9, §6, §8, §9 all, §10; decisions 12, 13, 15, 16
- Machine results:
  - `results/regression/regression-scored.json` (+ `regression-vad-on.json`, `regression-vad-off.json`)
  - `results/acceptance/acceptance-scored.json` (+ `acceptance-vad-on.json`, `acceptance-vad-off.json`)
  - `results/ab/ab-scored.json` (+ raw `ab-prompt_off.json`, `ab-prompt_on_carry_off.json`, `ab-prompt_on_carry_on.json`)
  - `results/summary.json` (combined pass/fail fields, `validation_complete: false`, numeric gate
    fields unchanged/false where thresholds fail, `ear_review.status: accepted_with_known_failures`,
    `user_disposition` waiver recorded)
  - `ear-review-disposition.json` (explicit user disposition/waiver record dated 2026-12-24)
  - Ticket-07 dry-run evidence preserved under `results/dry-run/`
- Local-only audio (gitignored, not committed): `audio/regression/*.wav` regenerated by
  `scripts/synth_regression.ps1`; `audio/acceptance/*.wav` from ticket 08, with the latest re-recorded
  clips copied from the main checkout into this worktree before each run; not committed. Latest local
  clip metadata: `ac03_jargon.wav` 1,428,844 bytes / 44.65 s (SHA-256 prefix `e73a91c10fd2`),
  `ac05_identifiers.wav` 1,440,044 bytes / 45.0 s (`26cd71122b37`); earlier updated `ac04_numbers.wav`
  1,279,982 bytes / 39.998 s (`f9cfc617f602`), `ac07_names.wav` 1,120,044 bytes / 35.0 s
  (`3ff191b98c7a`); unchanged `ac06_long` 165 s `f303e8cdf922`; other clips unchanged.
- Harness source: `harness/Program.cs` (Whisper.net 1.9.1 validation harness)
- Repeatability scripts: `scripts/run_tier.py`, `scripts/ab_runner.py`, `scripts/score_validation.py`,
  `scripts/validation_scoring.py`, `scripts/summarize_validation.py`

## 1. Shipped configuration, model, environment

| field | value |
|---|---|
| Whisper.net | 1.9.1 (`WhisperNetVersion` 1.9.1.0) |
| Runtime | forced `Cuda12`, loaded `Cuda12` (read-back; no silent fallback) |
| Model | `C:\Users\prate\AppData\Local\stt\models\ggml-large-v3-turbo.bin` (provisioned default path) |
| Model bytes | 1,624,555,275 |
| Model SHA-256 | `1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69` (matches pinned fp16 GGUF turbo) |
| Decode | greedy (`beamSize` 1), language `en`, threads default |
| VAD | **on**, threshold 0.5, `VadEnabled=true`; silero model `C:\Users\prate\AppData\Local\stt\models\ggml-silero-v6.2.0.bin`, SHA-256 `2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987` |
| Regression prompt/carry | prompt off / carry off (no Vocabulary; matches ticket-13 baseline decode) |
| Acceptance prompt/carry | prompt on / carry on (shipped `VocabularyBiasPolicy.CarryInitialPrompt = true`), test Vocabulary `references/vocabulary.txt` (15 terms matching `manifest/acceptance.json`) |
| Model load | regression 11.80 s FromPath + 0.04 s Build = 11.83 s; latest acceptance 15.39 s + 0.02 s = 15.40 s (VAD-on run; VAD-off 1.93 s; see JSON) |
| Peak VRAM / RAM | regression 2,735 MB / 498 MB RSS; latest acceptance 2,988 MB / 476 MB RSS (VAD-off 2,902 MB / 517 MB) |
| GPU | RTX 4060 Laptop; regression on avg util 36.3%, SM avg 1,371 MHz, max temp 55 °C, avg 19.4 W; latest acceptance on avg util 24.6%, SM avg 2,217 MHz, max temp 66 °C, avg 30.5 W (VAD-off avg util 32.1%, SM 1,661 MHz, temp 68 °C, 27.9 W) |
| .NET | 10.0.16 (`C:\Users\prate\.dotnet\dotnet.exe`) |
| OS | Microsoft Windows NT 10.0.26300.0 |
| CUDA runtime | `C:\Users\prate\cuda12-runtime\bin\cudart64_12.dll` on PATH |
| Environment config used | `backend.runtime=cuda`, language=en, sampling=greedy, vadEnabled=true, vadThreshold=0.5, promptEnabled=false/carry=false (regression), promptEnabled=true/carryInitialPrompt=true (acceptance) |

Full `config_used` / `environment` fields are in the raw `*-vad-on.json` / `*-vad-off.json` files and
`results/summary.json`.

## 2. Validation-asset corrections made in ticket 09 (TDD)

1. **Test Vocabulary aligned with acceptance manifest (15 terms).** Ticket 07 had 10 jargon terms in
   `references/vocabulary.txt` while `manifest/acceptance.json` scores 15 Vocabulary terms (adding
   `Priya Raman`, `Mateusz Kowalczyk`, `Cloudflare`, `HTTPS_PROXY`, `ENABLE_ASYNC_V2`). An initial
   probe with the 10-term prompt could not fairly exercise the names/identifiers categories and scored
   max clip 0.3768 (ac05), vocabulary exact 0.5714. `references/vocabulary.txt` now contains all 15
   acceptance terms; `tests/Stt.Tests/VocabularyTests.cs` was updated red→green to assert the 15-term
   joined prompt. The A/B and acceptance runs in this report use the 15-term file. This is test-setup
   alignment, not a product change; the 10-term probe result is recorded in §9.
2. **Currency strict-token trailing-comma bug fixed.** `validation_scoring.py` `_RE_CURRENCY` captured
   the comma after `€3,082,000,` in the reference, producing a false missing token. Fixed to
   `[$€£]\s?\d(?:[\d,]*\d)?(?:\.\d+)?` with a red→green unittest. This did **not** remove the genuine
   failure in the original take: the engine had emitted `£3,082,000` (pound sign), not `€3,082,000`;
   strict check flagged it. The updated `ac04_numbers` recording (2026-12-24) outputs exact
   `€3,082,000`, so acceptance strict Written Form now passes 12/12 (§4).
3. **`run_tier.py` supports `--vocabulary` / `--carry`** (tested red→green) so the acceptance tier runs
   with shipped Vocabulary bias and both VAD-on/off runs use the same shipped config. Regression still
   defaults to prompt off for baseline comparability.
4. **`summarize_validation.py`** added (tested red→green) to combine the three scored result files into
   `results/summary.json` with explicit pass/fail fields and optional user ear-review/disposition record.
5. **Ordinal date suffix accepted as same date value (follow-up re-score).** `validation_scoring.py`
   `token_present_exact` / `_date_token_pattern` now accept `st|nd|rd|th` after the day number for date
   tokens only: ref `April 15` matches `April 15th`; ref `December 31, 2026` matches
   `December 31st, 2026`. Wrong day/month/year values still fail; time (`2:15` vs `2.15`), currency
   (`£` vs `€`), percentages (`8.5%` vs `8.5`), decimals and phone-like `447-2913` strictness is
   unchanged. Tests added red→green for ordinal acceptance and preserved strictness.
6. **Identifier digits excluded from standalone number tokens (follow-up re-score).**
   `extract_written_form_tokens` now skips a numeric match when its surrounding identifier segment
   (`alnum`, `_`, `-`, `.`, `:`) contains ASCII letters, so `CVE-2026-1234`, `A12-B34`,
   `prod-us-east-1b`, `ENABLE_ASYNC_V2` and version-like `2.14.7-rc1` do not emit numeric strict
   tokens; identifier/hyphen differences remain visible in content WER. Standalone phone-like
   `447-2913`, ports `8080`/`8443`, decimals and percentages still extract as number tokens. Tests
   added red→green covering CVE exclusion, phone/percentage/decimal retention, and manifest reference
   token expectations. Results were re-scored from existing raw harness JSON (no inference rerun);
   `results/ab/ab-scored.json` carries `rescore_note` and `rescored_at_utc`.
7. **Post-review harness VAD alignment and strict-gate ratification (2026-12-25).** The validation
   harness now links product `VadSpeechTrimmer.cs` (floor/ceil, clamp, sort, merge adjacent/overlapping
   segments, splice) instead of appending raw VAD segments, so silence trimming matches the shipped
   backend; content-WER normalization remains a standalone copy of `wer.py` documented in the script
   and asserted equivalent by tests. Rebuilt harness runs into temporary output dirs produced **0
   transcript and 0 VadSpeechS differences** across all regression and acceptance clips (VAD on and
   off), and the real-mic A/B produced identical transcripts, WER, gates, and fallback triggers;
   checked-in results therefore remain valid and unchanged. Strict-gate semantics already described
   in §2 items 5–6 (ordinal date suffix accepted; digits inside larger alphanumeric identifiers
   excluded from standalone numeric tokens) are ratified in spec §9.2 and §12; genuine failures remain
   recorded and waived, not hidden or converted to PASS.

No product code under `src/Stt` was changed for validation scoring. `VocabularyBiasPolicy.CarryInitialPrompt` remains `true`.

## 3. Regression tier — shipped config (VAD on) vs VAD-off vs ticket-13 baseline

Corpus: 8 TTS clips reused unchanged (regenerated by `scripts/synth_regression.ps1`); `numbers_30`
reference is Written Form. Local audio under `audio/regression/` (gitignored). Baseline is recomputed
from ticket-13 `research/whispernet-harness/results/wn-turbo-greedy.json` transcripts against the
corrected Written Form references (`numbers_30` 0.0 in both on/off).

| clip | dur (s) | VAD-on WER | VAD-off WER | ticket-13 baseline WER (VAD off) | Δ vs baseline | Δ on−off | wall on (s) | wall off (s) | VAD segs | speech (s) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| cmd_short | 5.21 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 1.09 | 0.67 | 1 | 4.44 |
| jargon_60 | 59.10 | 0.0792 | 0.0891 | 0.0891 | −0.0099 | −0.0099 | 4.49 | 3.34 | 9 | 52.02 |
| jargon_60_silence | 62.10 | 0.0792 | 0.0891 | 0.0891 | −0.0099 | −0.0099 | 3.18 | 3.98 | 9 | 52.02 |
| numbers_30 | 32.75 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 1.60 | 1.94 | 11 | 26.96 |
| prose_120 | 115.25 | 0.0044 | 0.0133 | 0.0133 | −0.0089 | −0.0089 | 8.49 | 9.13 | 28 | 94.88 |
| prose_30 | 26.53 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 1.19 | 1.83 | 5 | 22.30 |
| prose_30_silence | 29.53 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 2.03 | 1.05 | 5 | 22.30 |
| prose_60 | 57.81 | 0.0094 | 0.0094 | 0.0094 | 0.0000 | 0.0000 | 3.79 | 3.74 | 13 | 48.13 |
| **aggregate** | **388.28** | **0.0256** | **0.0312** | **0.0312** | **−0.0056** | **−0.0056** | **25.86** | **25.68** | | |

Warm RTF (these runs): VAD on 25.86 s / 388.28 s = 0.0666; VAD off 25.68 s / 388.28 s = 0.0661.
(VAD detection overhead is included in VAD-on wall.)

### Regression pass/fail fields

| gate | value | threshold | status |
|---|---|---|---|
| regression vs ticket-13 baseline | max Δ = −0.0099; all clips ≤ 0 | no clip regresses > 0.02 absolute | **PASS** |
| machine hard-failure candidates | none flagged (0/8 clips) | none | **PASS** (machine only) |
| human ear review | accepted_with_known_failures / waived by user (not line-by-line verified; passed=false) | every transcript ear-passed | **WAIVED / accepted_with_known_failures (not passed)** |
| overall regression tier | — | all gates pass | **WER gate PASS; strict mismatch + ear waiver accepted by user (not a full numeric pass)** |

### Regression strict checks (separate from content WER)

- **Written Form tokens:** 6/7 exact present. **Failure:** `numbers_30` token `2:15` (kind `time`)
  missing because the engine wrote `2.15`; content WER is 0.0000 (normalization strips `:`), strict check
  reports the failure. This matches the ticket-07 dry-run finding; it is a genuine engine output vs
  Written Form reference mismatch. No post-processing is allowed by spec §6; no grammar per §4.7.
  Remaining tokens (`447-2913`, `March 3, 2025`, `$12,456.75`, `November 18`, `December 31`, `€3,082`)
  are exact. `jargon_60`/`jargon_60_silence` reference version-like `2.14.7-rc1` is no longer emitted
  as a standalone number token after the identifier extraction fix (§2); version spelling differences
  remain in content WER.
- **Vocabulary (regression run has prompt off, no Vocabulary):** 6/20 expected occurrences exact = 0.30
  (Kubernetes 2/2, microservices 2/2, ingress controller 2/2; gRPC, Redis cache, WebSocket, OAuth2,
  DATABASE_URL, Let's Encrypt, read replica 0 each). Unspoken Vocabulary occurrences = 0. Reported
  separately; prompt effect is measured by A/B and acceptance.
- **Machine hard-failure candidates:** 0/8 clips flagged; ear pass still required.

## 4. Acceptance tier — shipped config (VAD on, prompt on, carry on) — latest takes

Corpus: 10 real-mic clips recorded in ticket 08, local-only under `audio/acceptance/` (16 kHz mono
16-bit PCM WAV, not committed). Latest user re-recordings: `ac03_jargon` and `ac05_identifiers` on
2026-12-24 21:39–21:40 local (on top of `ac04`/`ac07` from 19:09–19:11); copied from the main checkout
before this run. `ac06_long` and other six clips unchanged. Re-run 2026-12-24T16:13:35Z VAD on /
16:15:15Z VAD off, shipped config (CUDA, greedy, VAD on threshold 0.5, prompt on/carry on, test
Vocabulary 15 terms). VAD-off comparison uses the same prompt/carry config.

| clip | category | dur (s) | VAD-on WER | VAD-off WER | Δ on−off | wall on (s) | wall off (s) | VAD segs | speech (s) | strict WF | Vocab exact | unspoken | machine hard |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|---|
| ac01_command | command | 14.67 | 0.0000 | 0.0000 | 0.0000 | 0.83 | 0.94 | 2 | 9.15 | pass | 1/1 | 0 | pass |
| ac02_prose | prose | 35.00 | 0.0000 | 0.0370 | −0.0370 | 2.00 | 1.53 | 6 | 18.85 | pass | 0/0 | 0 | pass |
| ac03_jargon | names-technical-jargon | 44.65 | 0.0769 | 0.1346 | −0.0577 | 2.12 | 6.73 | 7 | 23.23 | pass | 9/11 | 0 | pass |
| ac04_numbers | numbers-dates-currency | 40.00 | 0.0370 | 0.0370 | 0.0000 | 1.69 | 1.75 | 8 | 29.68 | pass | 0/0 | 0 | pass |
| ac05_identifiers | embedded-identifiers-acronyms | 45.00 | 0.2174 | 0.2029 | +0.0145 | 3.17 | 2.72 | 9 | 40.45 | pass | 0/2 | 0 | pass |
| ac06_long | long-form ≥120 s, target near end | 165.00 | 0.0068 | 0.0203 | −0.0135 | 5.79 | 25.82 | 28 | 85.25 | pass | 1/1 | 0 | pass |
| ac07_names | names-technical-jargon | 35.00 | 0.0455 | 0.0000 | +0.0455 | 1.19 | 1.57 | 8 | 17.85 | pass | 6/6 | 0 | pass |
| ac08_prose_short | prose | 25.00 | 0.0323 | 0.0000 | +0.0323 | 0.80 | 0.93 | 3 | 10.46 | pass | 0/0 | 0 | pass |
| ac09_no_speech | no-speech | 8.00 | n/a (empty) | n/a (`.` wordless) | — | 0.02 | 0.62 | 0 | 0 | pass (expected empty) | 0/0 | 0 | pass |
| ac10_trailing_silence | trailing-silence | 35.00 | 0.0333 | 0.0333 | 0.0000 | 1.15 | 1.23 | 3 | 9.07 | pass | 0/0 | 0 | pass |
| **aggregate** | | **447.32** | **0.0412** | **0.0488** | **−0.0076** | **18.76** | **43.84** | | | **PASS** | **17/21 = 0.8095** | **0** | **pass** |

Warm RTF (latest run): VAD on 18.76 s / 447.32 s = 0.0419; VAD off 43.84 s / 447.32 s = 0.0980
(VAD-on trims silence; VAD-off `ac03_jargon` took 6.73 s and `ac06_long` 25.82 s).

### Acceptance pass/fail fields (spec §9.3, latest takes)

| gate | value | threshold | status |
|---|---|---|---|
| aggregate content WER | 0.0412 (27 errors / 656 reference words) | ≤ 0.10 | **PASS** |
| max clip content WER | **0.2174 (`ac05_identifiers`; 15/69 errors)** | ≤ 0.20 | **FAIL** |
| strict Written Form numbers/dates/currency/times | 12/12 exact; none missing (`ac04_numbers` outputs `€3,082,000` and exact dates) | all exact | **PASS** |
| Vocabulary exact occurrences | 17/21 = 0.8095 | ≥ 0.90 | **FAIL** |
| unspoken Vocabulary occurrences | 0 | == 0 | **PASS** |
| hard failures (machine candidates) | none flagged | none | **PASS** (machine only; ear review authoritative) |
| ear review | accepted_with_known_failures / waived by user; not line-by-line verified (`passed=false`) | every transcript ear-passed | **WAIVED / accepted_with_known_failures (not passed)** |
| overall acceptance | — | all gates pass | **NUMERIC FAIL** (max clip WER + Vocabulary exact) — **gate fields remain false**; accepted as known limitations by explicit user waiver (not a numeric PASS) |

### Remaining acceptance failures (recorded, not hidden)

- **Max clip content WER FAIL — `ac05_identifiers` 0.2174 (15/69 errors) > 0.20.** The latest 21:40
  take still misses vocabulary terms and introduced additional content errors: `HTTPS_PROXY_ENVIRMENT`
  (ref `HTTPS_PROXY`), `HTTPSAPI.example.com/v2` (ref `https://api.example.com/v2`), `GWT-SHURE` (ref
  `JWT issuer`), `HTTPSlogin.example.com` (ref `https://login.example.com`), `CVE-221861234` (ref
  `CVE-2026-1234`), `AWS IAM rule` (ref `AWS IAM role`). Strict Written Form still passes because only
  numeric strict tokens are ports `8080`/`8443` (both exact) and `CVE-2026-1234` is an identifier in
  content WER. `ac05` WER is above the 0.20 single-clip ceiling; aggregate WER remains well within
  0.10 at 0.0412.
- **Vocabulary exact 17/21 = 0.8095 (< 0.90):** 4 misses:
  - `ac03_jargon`: `WebSocket` → `web socket`; `DATABASE_URL` → `database URL` (latest `ac03` take has
    the same transcript as the prior updated take; `OAuth2` and `Priya Raman` exact).
  - `ac05_identifiers`: `HTTPS_PROXY` → `HTTPS_PROXY_ENVIRMENT` (strict boundary/case mismatch);
    `ENABLE_ASYNC_V2` → `Enable_ASYNC_V2` (case mismatch).
  - Exact matches: Kubernetes 2/2, gRPC 1/1, Redis cache 1/1, OAuth2 1/1, Let's Encrypt 1/1,
    microservices 1/1, read replica 1/1, ingress controller 1/1, Priya Raman 4/4, Mateusz Kowalczyk
    2/2, Cloudflare 2/2. Unspoken occurrences = 0.
- **Strict Written Form: PASS (12/12)** across all clips. `ac04_numbers` matches `$12,456.75`,
  `April 15`, `447-2913`, `November 18`, `2:15`, `8.5%`, `€3,082,000`, `December 31, 2026`; `ac03`
  has no strict numeric tokens; `ac05` strict tokens `8080`/`8443` exact; `ac10` `10:30` exact.
- **Hard-failure candidates:** 0/10 clips flagged by machine checks. `ac09_no_speech` empty with VAD on
  (`ProcessCalled=false`); VAD off produced `.`. Ear review must confirm all clips; latest `ac05`
  errors, `ac07_names` `rollback steps` → `rolled back steps` (WER 0.0455), `ac08_prose_short` dropped
  `A`, and `ac04` `A12-B34`→`A12B34` remain ear-review items; none are machine hard-failure flags.

### Remaining failures and user disposition (2026-12-24)

**User disposition (recorded in `ear-review-disposition.json` and `results/summary.json`):**
comfortable with a few recognition errors, wants to proceed using the tool and correct mistakes
manually when needed; declined further re-recording; accepts proceeding without a numeric gate pass.
The remaining failures below are accepted by the user as known limitations. This is not a numeric
PASS and not a line-by-line ear verification. Numeric detail retained for the record; **no further
re-recording is requested**.

- **Max clip content WER** needs `ac05_identifiers` ≤ 0.20 (currently 0.2174; 1 error reduction below
  threshold, e.g. 14/69 = 0.2029 still >0.20, 13/69 = 0.1884 passes). The latest `ac05` take regressed
  relative to the 19:10 take (was 0.1884 pass) with `GWT-SHURE`, `CVE-221861234`, `HTTPSAPI`, `AWS IAM
  rule`; a clearer take following the unchanged Written Form reference could recover this.
- **Vocabulary exact** needs ≥ 90% = at least 19/21 (currently 17/21, so 2 more exact occurrences). The
  four misses are `WebSocket`/`DATABASE_URL` in `ac03_jargon` and `HTTPS_PROXY`/`ENABLE_ASYNC_V2` in
  `ac05_identifiers`; re-covering any 2 (e.g. a cleaner `ac05` that also fixes its WER, or `ac03`
  terms) could reach 19/21, but prompt biasing is a spelling/tokenization nudge, not acoustic
  correction. No Vocabulary removal/reference edit is assumed; §9.5 triggers did not fire.
- **Other gates** currently pass: aggregate WER 0.0412 (27/656), strict Written Form 12/12, unspoken 0,
  machine hard-failure candidates 0. Any further take must keep these passing and preserve
  `ac09_no_speech` empty under VAD on. **Ear review status is `accepted_with_known_failures` /
  waived by user (not line-by-line verified)**; ticket 09 is resolved by the explicit user waiver note
  dated 2026-12-24, not by a numeric pass.

## 5. VAD-on vs VAD-off delta (explicit; never folded into baseline)

Baseline remains the ticket-13 Whisper.net fp16 greedy **VAD-off** transcripts scored against the
corrected references. Validation ships **VAD on**; deltas are reported separately in
`vad_delta` for both tiers.

- **Regression:** aggregate WER VAD on **0.0256** vs VAD off **0.0312**, delta **−0.0056**;
  aggregate vs ticket-13 baseline **−0.0056**. Per clip: `jargon_60` and `jargon_60_silence`
  0.0891 → 0.0792 (VAD fixed `REDIs cash` → `REDIs cache`); `prose_120` 0.0133 → 0.0044 (VAD fixed
  `feed` → `feet`, removed trailing `Thank you.`, converted `thirty` → `30` which is a content error
  against the unchanged prose reference); other 5 clips identical transcripts/WER. Wall time on/off
  25.86 s / 25.68 s.
- **Acceptance (latest takes):** aggregate WER VAD on **0.0412** vs VAD off **0.0488**, delta
  **−0.0076**. Per clip: VAD on improved `ac02_prose` 0.0370 → 0.0000 (VAD-off trailing `Mm-hmm.`
  hallucination removed), `ac03_jargon` 0.1346 → 0.0769 (VAD-off appended hallucinated phrase
  `"The Redis cache"`; VAD-off wall 6.73 s), and `ac06_long` 0.0203 → 0.0068 (VAD-off trailing
  `Thank you. Thank you.` removed; VAD-off wall 25.82 s); VAD on slightly worsened `ac05_identifiers`
  0.2029 → 0.2174 (`CVE-20261234` → `CVE-221861234`, `GWT issuer` → `GWT-SHURE`, etc.), `ac07_names`
  0.0000 → 0.0455 (`rollback steps` → `rolled back steps`; VAD-off trailing `.`), and
  `ac08_prose_short` 0.0000 → 0.0323 (dropped `A`); `ac01`, `ac04`, `ac10` WER unchanged; `ac09_no_speech`
  VAD on empty / VAD off `.`. VAD-on transcripts are not identical to VAD-off on most clips; raw
  VAD-off transcripts are in `results/acceptance/acceptance-vad-off.json`. Wall time on/off 18.76 s /
  43.84 s.
- VAD-on vs VAD-off is reported in `results/regression/regression-scored.json` and
  `results/acceptance/acceptance-scored.json` under `vad_delta`.

## 6. Three-arm prompt/carry A/B (real-mic `ac06_long` + `jargon_60`)

`manifest/ab.json`; `references/vocabulary.txt` (15 terms); long clip is the real recorded
`audio/acceptance/ac06_long.wav` (165 s; target `Kubernetes` near end at 0.939 fraction of reference
words). All arms: shipped config, VAD on, CUDA, greedy, greedy/fp16 model SHA as §1.

| arm | jargon_60 WER | jargon exact terms | jargon unspoken | ac06_long WER | ac06_long exact target `Kubernetes` near end | loops / hallucination / dropped / unspoken |
|---|---:|---:|---:|---:|---|---|
| prompt_off | 0.0792 | 3 / 10 | 0 | 0.0237 | no — lowercase `kubernetes` (0/1 exact) | none / none / none / none |
| prompt_on_carry_off | 0.0594 | 8 / 10 | 0 | 0.0102 | **yes** (1/1, position 0.936) | none / none / none / none |
| prompt_on_carry_on | 0.0594 | 8 / 10 | 0 | 0.0068 | **yes** (1/1, position 0.939) | none / none / none / none |

Prompt-on improves jargon exact spelling 3/10 → 8/10 and WER 0.0792 → 0.0594; carry-on removes the
trailing extra `you` seen in the initial-only `ac06_long` transcript (`WER 0.0102 → 0.0068`). Both
prompt-on arms retain exact `Kubernetes` near the end; prompt-off wrote lowercase `kubernetes`.

### A/B pass/fail fields

| gate | result | status |
|---|---|---|
| no repetition loops / hallucination / unspoken content in any arm | none in any arm/clip | **PASS** |
| carry retains target-term spelling at end of long clip where initial-only loses it | initial-only retained target (1/1), carry-on retained target (1/1); prompt-off 0/1 exact | **FAIL as literally worded** (condition "initial-only loses it" did not occur; carry did not regress/damage) |
| prompt-on improves or matches prompt-off exact-term spelling on jargon_60 | 3/10 → 8/10 exact; WER 0.0792 → 0.0594 | **PASS** |
| overall A/B | — | **not a clean pass** (literal carry gate false); **no fallback trigger fired** |

### Fallback triggers recorded (spec §9.5)

| trigger | triggered | evidence / action |
|---|---|---|
| `drop_to_initial_only` (carry causes loop/unspoken content on long clip) | **false** | carry-on arm had no loops, hallucination, dropped-sentence or unspoken Vocabulary on `ac06_long` or `jargon_60`; carry-on was cleanest long WER (0.0068). Product stays carry-on (`VocabularyBiasPolicy.CarryInitialPrompt = true`). |
| `remove_terms` (specific term made worse by prompt) | **false** | prompt-off long target exact 0/1 (`kubernetes` lowercase); both prompt-on arms exact 1/1; jargon exact 3/10 → 8/10. No tested term worsened vs prompt-off in this real-mic run. Dry-run TTS had triggered Kubernetes removal; real-mic evidence supersedes it. No vocabulary term removed; test Vocabulary expanded to 15 terms per §2. |
| `drop_prompt_path` (prompt-on worse overall on jargon clip) | **false** | jargon WER improved 0.0792 → 0.0594 in both prompt-on arms; exact improved 3/10 → 8/10. Prompt path stays. |

No product code change resulted from the A/B; therefore no product-code re-run was required. The A/B
was last re-run on 2026-12-24T13:49:43Z with the updated branch (unchanged real `ac06_long` +
`jargon_60`), with identical metrics and triggers; it is retained for the latest acceptance run (only
`ac03`/`ac05` changed, `ac06_long` unchanged). Acceptance uses the same unchanged prompt+carry product
path and 15-term test Vocabulary.

## 7. Strict checks summary (all tiers)

- Regression: Written Form 6/7 exact, missing `2:15` (`numbers_30` output `2.15`); Vocabulary exact
  6/20 (prompt off by design); unspoken 0.
- Acceptance (latest takes): Written Form **12/12 exact, all pass** (no strict Written Form
  failures); Vocabulary exact 17/21 = 0.8095; unspoken 0.
- A/B: strict Written Form passes on all arms/clips (the `jargon_60` reference `2.14.7-rc1` is an
  identifier, not a strict number token; `2.14.7RC1` spelling difference remains in content WER). A/B
  gates do not use Written Form strict; full detail preserved in `results/ab/ab-scored.json`.
- Currency strict bug fix (§2) changes `€3,082,000,` reference token to `€3,082,000`; the updated
  `ac04_numbers` recording now outputs `€3,082,000` exact so acceptance strict Written Form passes.
- Follow-up scoring fixes (§2 items 5–6) remain in `validation_scoring.py` (ordinal dates accepted;
  identifier digits excluded); latest acceptance raw results were produced by the shipped harness on
  the latest re-recorded clips and scored with the corrected checks; A/B raw results retained because
  `ac06_long` is unchanged (2026-12-24T13:49:43Z run); regression raw results unchanged and retained.
  No product/audio/reference/Vocabulary change was made. The strict-gate interpretation is ratified
  in spec §9.2/§12, and post-review harness VAD alignment (§2 item 7) was verified behavior-equivalent
  on the corpus without changing checked-in numeric results.

## 8. Ear-review disposition (accepted_with_known_failures / waived by user — not line-by-line verified)

Definitions: **repetition loop** = repeated n-gram run (≥3 repeats) or word run (≥4); **hallucinated /
unspoken phrase** = phrase not spoken / not supported by reference, unspoken Vocabulary term, or
non-empty transcript on no-speech; **dropped sentence** = reference sentence largely absent. Machine
candidates are aids; the human ear pass is authoritative for **every transcript**. **User disposition
2026-12-24:** ear review is recorded as `accepted_with_known_failures` / waived by the user with
`verified_line_by_line=false`; the user did **not** claim to verify every transcript line-by-line, and
no `{"status":"passed"}` was written. The checklist rows below are retained for reference and are
marked waived (not line-by-line verified); `results/summary.json.ear_review.passed` is false.

### Regression tier (8 transcripts)

| clip | repetition loop | hallucinated/unspoken phrase | dropped sentence | machine verdict | ear pass (user) |
|---|---|---|---|---|---|
| cmd_short | none | none | none | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| jargon_60 | none | none | none | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| jargon_60_silence | none | none | none | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| numbers_30 | none | none | none | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| prose_120 | none | none | none | PASS (VAD-on removed VAD-off trailing `Thank you.`) | waived — accepted_with_known_failures (not line-by-line verified) |
| prose_30 | none | none | none | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| prose_30_silence | none | none | none | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| prose_60 | none | none | none | PASS | waived — accepted_with_known_failures (not line-by-line verified) |

### Acceptance tier (10 transcripts)

| clip | category | machine check | ear pass (user) |
|---|---|---|---|
| ac01_command | command | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| ac02_prose | prose | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| ac03_jargon | names-technical-jargon | PASS (latest 21:39 take; same transcript, Vocab exact 9/11) | waived — accepted_with_known_failures (not line-by-line verified) |
| ac04_numbers | numbers-dates-currency | PASS (updated recording; strict WF pass) | waived — accepted_with_known_failures (not line-by-line verified) |
| ac05_identifiers | embedded-identifiers-acronyms | PASS (latest 21:40 take; strict WF pass; **max clip WER 0.2174 FAIL**, Vocab exact 0/2) | waived — accepted_with_known_failures (not line-by-line verified) |
| ac06_long | long-form ≥120 s | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| ac07_names | names-technical-jargon | PASS (updated recording; Vocab exact 6/6) | waived — accepted_with_known_failures (not line-by-line verified) |
| ac08_prose_short | prose | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| ac09_no_speech | no-speech | PASS (empty with VAD on) | waived — accepted_with_known_failures (not line-by-line verified) |
| ac10_trailing_silence | trailing-silence | PASS | waived — accepted_with_known_failures (not line-by-line verified) |

### A/B tier (6 transcripts)

| arm / clip | machine check | ear pass (user) |
|---|---|---|
| prompt_off / jargon_60 | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| prompt_off / ac06_long | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| prompt_on_carry_off / jargon_60 | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| prompt_on_carry_off / ac06_long | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| prompt_on_carry_on / jargon_60 | PASS | waived — accepted_with_known_failures (not line-by-line verified) |
| prompt_on_carry_on / ac06_long | PASS | waived — accepted_with_known_failures (not line-by-line verified) |

**User disposition recorded (2026-12-24):** the user accepted the remaining genuine failures as known
limitations — acceptance max clip WER `ac05_identifiers` 0.2174 > 0.20, acceptance Vocabulary exact
17/21 = 0.8095 < 0.90 (misses `WebSocket`, `DATABASE_URL`, `HTTPS_PROXY`, `ENABLE_ASYNC_V2`), and TTS
regression strict Written Form `2:15`→`2.15` — declined further re-recording, and accepts proceeding
without a numeric gate pass (comfortable correcting recognition mistakes manually). This was recorded
as `accepted_with_known_failures` / waived by user with `verified_line_by_line=false`; it is **not** a
line-by-line transcript verification or numeric PASS. Ticket 09 is resolved by this explicit user
waiver note; numeric failures remain documented and gate `passed` fields remain false. Transcripts in
Appendix A/B remain available if the user later chooses to do a line-by-line pass.

## 9. Recorded failures, side effects, and dry-run history

1. **Acceptance strict Written Form: PASS on latest takes (no remaining strict failure).**
   `ac04_numbers` outputs exact `€3,082,000`, exact dates, and all 12/12 strict tokens pass; latest
   `ac05_identifiers` strict tokens are ports `8080`/`8443` (both exact) with identifier differences
   (`CVE-221861234`, `CVE-2026-1234`, `A12B34` vs `A12-B34`) tracked in content WER. Ordinal dates and
   identifier digits are classified per §2.
2. **Acceptance max clip content WER FAIL — `ac05_identifiers` 0.2174 (15/69 errors) > 0.20.** Latest
   21:40 take introduced `HTTPS_PROXY_ENVIRMENT`, `HTTPSAPI.example.com/v2`, `GWT-SHURE`,
   `HTTPSlogin.example.com`, `CVE-221861234`, `AWS IAM rule`; aggregate WER 0.0412 passes. Earlier
   19:10 `ac05` take scored 0.1884 (pass); latest take regressed. No post-processing/grammar allowed
   (spec §6/§4.7); output left as produced. **Accepted by the user as a known limitation (2026-12-24);
   numeric gate remains FAIL.**
3. **Acceptance Vocabulary exact FAIL (17/21 = 0.8095 < 0.90):** remaining misses are `WebSocket`
   (`web socket`) and `DATABASE_URL` (`database URL`) in `ac03_jargon`; `HTTPS_PROXY`
   (`HTTPS_PROXY_ENVIRMENT`) and `ENABLE_ASYNC_V2` (`Enable_ASYNC_V2`) in `ac05_identifiers`. Latest
   `ac03` take has the same transcript as the previous updated take; `OAuth2` and all names in `ac07`
   remain exact. Prompt biasing is a spelling/tokenization nudge; tokenizer/formatting divergences
   persist. Unspoken Vocabulary = 0. **Accepted by the user as a known limitation (2026-12-24);
   numeric gate remains FAIL.**
3. **Regression strict Written Form failure:** `numbers_30` `2:15` → `2.15` (content WER 0.0). Recorded
   from ticket-07 dry run and unchanged; not hidden. Regression WER gate still PASS. Version-like
   `2.14.7-rc1` in `jargon_60` is an identifier, no longer a strict number token after the follow-up
   re-score. **Accepted by the user as a known limitation (2026-12-24).**
4. **Prompt-length/tokenization side effect:** with 10-term ticket-07 Vocabulary probe (original
   recordings), acceptance aggregate WER was 0.0732, max clip 0.3768 (ac05), Vocabulary exact 0.5714
   (9/21). After aligning test Vocabulary to the full 15 acceptance terms and re-running on the latest
   takes, aggregate WER 0.0412, max clip 0.2174 (ac05), strict Written Form pass, Vocabulary exact
   0.8095 (17/21). Prompt outputs still tokenize `WebSocket`→`web socket`,
   `DATABASE_URL`→`database URL`, `HTTPS_PROXY`→`HTTPS_PROXY_ENVIRMENT`,
   `ENABLE_ASYNC_V2`→`Enable_ASYNC_V2`. The 15-term test Vocabulary matches the manifest and is the
   shipped-config test setup; measurements are recorded honestly. No product change was made.
5. **A/B carry gate literal false:** initial-only retained `Kubernetes` too, so the spec's conditional
   "where initial-only loses it" was not demonstrated; no carry loop/unspoken issue; no fallback
   trigger fired. `prompt_on_carry_off` produced trailing `you` on `ac06_long`; carry-on did not.
   Dry-run TTS A/B had `remove_terms: Kubernetes`; real-mic A/B did not (prompt-off 0/1 exact, prompt-on
   1/1 exact), so that dry-run trigger is superseded by real-mic evidence.
6. **VAD-off hallucinations observed (context for VAD delta):** acceptance VAD-off produced `Mm-hmm.`
   (`ac02_prose`), trailing `"The Redis cache"` (`ac03_jargon`), `Thank you. Thank you.` (`ac06_long`),
   trailing `.` (`ac07_names`, `ac09_no_speech`, `ac10_trailing_silence`), and `.` on no-speech. VAD-on
   eliminated these and made no-speech empty (`ProcessCalled=false`), but also changed some
   transcripts/errors as listed in §5 (latest `ac05` VAD-on .2174 vs VAD-off .2029). VAD delta is
   reported explicitly and never folded into the ticket-13 baseline.
7. **Scorer bugs classified/fixed via TDD:** currency regex captured trailing comma (§2 item 2);
   ordinal date suffixes accepted for date tokens only (§2 item 5); digits embedded in
   alphanumeric/hyphenated identifiers excluded from standalone numeric strict tokens (§2 item 6).
   Acceptance strict Written Form passes 12/12 on the latest takes; regression strict Written Form 6/7
   (only `2:15`); A/B strict Written Form all pass. Genuine failures not hidden; numeric gates remain
   false; remaining failures accepted as known limitations by explicit user waiver (2026-12-24).
8. **Test Vocabulary expanded:** `references/vocabulary.txt` now 15 terms to match
   `manifest/acceptance.json`; product test updated via TDD red→green. No product code changes.
9. **Ear review / user disposition (2026-12-24):** recorded as `accepted_with_known_failures` /
   waived by user in `ear-review-disposition.json`; `verified_line_by_line=false`. The user accepted
   the remaining known failures (acceptance max clip WER `ac05` 0.2174, acceptance Vocabulary exact
   17/21 = 0.8095, regression strict `2:15`→`2.15`), declined further re-recording, and accepts
   proceeding without a numeric gate pass. No `{"status":"passed"}` sign-off was fabricated; numeric
   gate fields remain false where thresholds fail. Ticket 09 resolved by explicit user waiver note.
10. **Local audio only:** regenerated regression TTS WAVs, original ticket-08 acceptance WAVs, and the
    updated re-recorded acceptance WAVs (latest `ac03`/`ac05` 21:39–21:40 takes) were copied into this
    worktree's gitignored `audio/` for the runs; no WAVs committed. Volatile run wall times are from
    these runs (machine/GPU load varies; not a validation gate).

## 10. Prompt assembly format probe (diagnostic; product unchanged)

Date 2026-12-24. Motivation: after the latest re-record fixed strict Written Form (12/12) but left
max clip content WER `ac05_identifiers` 0.2174 > 0.20 and Vocabulary exact 17/21 < 0.90, probe whether
the Vocabulary prompt-string assembly format (spec §4.8: one prompt string assembled from terms by a
code constant) can legitimately improve exact-term retention on the existing real-mic audio. No audio,
references, Vocabulary terms, product code, or harness code were changed. Shipped config otherwise
identical: Whisper.net 1.9.1, pinned fp16 GGUF turbo, Cuda12 loaded, greedy, VAD on threshold 0.5,
carry on; A/B also ran prompt-on/carry-off per variant and reused existing prompt-off. Harness was
invoked directly with `--prompt <variant string> --carry on` (acceptance full 10 clips + A/B
`jargon_60` and real `ac06_long`, 12 clips) and `--carry off` on the 2 A/B clips. All variants are one
prompt string built from the same 15 test Vocabulary terms; sizes 187–403 chars / 21–42 words, well
under the engine ~224-token cap. Scoring used the corrected strict check; at probe time ear review was
pending, subsequently recorded as `accepted_with_known_failures` / waived by the user (2026-12-24, not
signed as passed). Evidence: `results/prompt-probe/summary.json` + `result-<variant>.json`.

| variant | prompt shape | chars / words | acc agg WER | acc max clip WER | strict WF | Vocab exact | unspoken | machine hard | A/B loops/hallu | A/B jargon prompt-on exact (WER) vs off 3/10 (0.0792) | carry target gate | A/B fallback triggers |
|---|---|---:|---:|---:|---|---:|---:|---|---|---|---|---|
| **current** | `t1, t2, …, tN.` | 201 / 21 | 0.0412 | **0.2174** (ac05) | pass | **17/21 = 0.8095** | 0 | pass | pass | carry-off 8/10 (0.0594); carry-on 8/10 (0.0594) | false (both arms retain target) | none |
| comma_no_period | `t1, t2, …, tN` | 200 / 21 | 0.0442 | 0.2319 (ac05) | pass | 17/21 = 0.8095 | 0 | pass | pass | carry-off 8/10 (0.0594); carry-on 8/10 (0.0594) | false | none |
| newline | `t1\nt2\n…\ntN.` | 187 / 21 | 0.2165 | 1.0000 (ac01) | pass | 9/21 = 0.4286 | 0 | **fail** | **fail** (ab_long loop `when a new idea arrives` ×3; jargon_60 dropped-sentence candidates in carry-on) | carry-off 3/10 (0.0792); carry-on 3/10 (0.4653) | false | **drop_to_initial_only=true; drop_prompt_path=true**; remove_terms=false |
| vocab_prefix | `Vocabulary: t1, t2, …, tN.` | 213 / 22 | 0.0412 | 0.2174 (ac05) | pass | 17/21 = 0.8095 | 0 | pass | pass | carry-off 7/10 (0.0693); carry-on 7/10 (0.0693) | false | none |
| spell_prefix | `Spell exactly: t1, t2, …, tN.` | 216 / 23 | 0.0412 | 0.2174 (ac05) | pass | 17/21 = 0.8095 | 0 | pass | pass | carry-off 8/10 (0.0594); carry-on 8/10 (0.0594) | false | none |
| per_term_periods | `t1. t2. … tN.` | 201 / 21 | 0.0457 | 0.2319 (ac05) | pass | 17/21 = 0.8095 | 0 | pass | pass | carry-off 7/10 (0.0693); carry-on 7/10 (0.0693) | false | none |
| repeated | `t1, …, tN. t1, …, tN.` | 403 / 42 | 0.0457 | 0.2319 (ac05) | pass | 17/21 = 0.8095 | 0 | pass | pass | carry-off 7/10 (0.0693); carry-on 7/10 (0.0693) | false | none |
| semicolon | `t1; t2; …; tN.` | 201 / 21 | 0.0457 | 0.2319 (ac05) | pass | 16/21 = 0.7619 | 0 | pass | pass | carry-off 7/10 (0.0693); carry-on 7/10 (0.0693) | false | none |

Findings:

- **No variant passed acceptance gates.** Every variant failed max clip content WER (best 0.2174
  `ac05_identifiers`; others 0.2319) and Vocabulary exact (best 17/21 = 0.8095; semicolon 16/21;
  newline 9/21). No variant reached the required ≥19/21 exact or recovered the missing terms.
- **The four remaining vocabulary misses persist across the clean variants**: `WebSocket` and
  `DATABASE_URL` in `ac03_jargon`; `HTTPS_PROXY` (mangled toward `HTTPS_PROXY_ENVIRMENT` /
  `HTTPS_ProxyEnvironment` / `HTTPSProxyEnvironment`) and `ENABLE_ASYNC_V2` (mostly
  `Enable_ASYNC_V2`) in `ac05_identifiers`. `vocab_prefix`, `spell_prefix`, and current produced
  identical aggregate/max/Vocab metrics (0.0412 / 0.2174 / 17/21); `spell_prefix` matched current on
  A/B too, while other variants reduced jargon exact 8/10→7/10.
- **Newline format is harmful and triggered §9.5 fallbacks on this probe:** hard-failure candidates
  failed (`ab_long` repetition loop; `jargon_60` dropped sentences), carry-on jargon WER 0.4653, and
  `drop_to_initial_only` + `drop_prompt_path` triggers fired. This confirms the format is a real prompt
  tokenization input, but it does not yield a passing alternative.
- **Carry gate:** all variants produce `carry_retains_target=false` as literally worded because
  prompt-on initial-only also retained the target in the A/B rows (except newline, where neither
  retained target); no fallback trigger fired for any clean variant.
- **Conclusion:** prompt string assembly format is not the limiting factor; the residual errors are
  acoustic/model recognition/tokenization failures on these real-mic takes (especially ac05
  identifiers/acronyms and two ac03 terms). **Product and harness prompt assembly were NOT changed**;
  current `VocabularyFile.JoinPrompt` constant (`", "` join + `"."`) remains. No product-code TDD was
  needed. Next step is user decision (accept/waive/disposition gates, or further recording/engine
  revisit), not a prompt-format change. User disposition 2026-12-24 accepted the known limitations
  and declined further re-recording; no prompt-format change made. Ear review is recorded as
  `accepted_with_known_failures` / waived by user (not line-by-line verified), not passed.

## 11. How to rerun

```powershell
# build + tests
& 'C:\Users\prate\.dotnet\dotnet.exe' build .scratch\local-dictation\validation\harness\ValidationHarness.csproj -c Release
& 'C:\Users\prate\.dotnet\dotnet.exe' test tests\Stt.Tests\Stt.Tests.csproj
python -m unittest discover -s .scratch\local-dictation\validation\tests

# regenerate local-only TTS regression audio (real-mic acceptance audio must exist locally)
powershell -ExecutionPolicy Bypass -File .scratch\local-dictation\validation\scripts\synth_regression.ps1

$model = "$env:LOCALAPPDATA\stt\models\ggml-large-v3-turbo.bin"
$vad = "$env:LOCALAPPDATA\stt\models\ggml-silero-v6.2.0.bin"

# regression tier (prompt off, VAD on + VAD off + scoring)
python .scratch\local-dictation\validation\scripts\run_tier.py --tier regression `
  --model $model --vad-model $vad --out-dir .scratch\local-dictation\validation\results\regression

# acceptance tier (shipped prompt+carry on, VAD on + VAD off + scoring)
python .scratch\local-dictation\validation\scripts\run_tier.py --tier acceptance `
  --model $model --vad-model $vad `
  --vocabulary .scratch\local-dictation\validation\references\vocabulary.txt --carry on `
  --out-dir .scratch\local-dictation\validation\results\acceptance

# three-arm prompt/carry A/B on real recorded ac06_long + jargon_60
python .scratch\local-dictation\validation\scripts\ab_runner.py --model $model --vad-model $vad `
  --long-clip .scratch\local-dictation\validation\audio\acceptance\ac06_long.wav `
  --long-reference .scratch\local-dictation\validation\references\acceptance\ac06_long.txt `
  --out-dir .scratch\local-dictation\validation\results\ab

# combined machine-readable summary
python .scratch\local-dictation\validation\scripts\summarize_validation.py `
  --results-dir .scratch\local-dictation\validation\results `
  --out .scratch\local-dictation\validation\results\summary.json
```

Ear review is recorded only by the user; `ear-review-disposition.json` records the 2026-12-24
`accepted_with_known_failures` / waived disposition (`waived_by_user: true`, `verified_line_by_line:
false`). Pass an ear-review JSON via `--ear-review <json>` to `run_tier.py` / `score_validation.py` /
`summarize_validation.py`; only `status: "passed"` sets the ear gate passed. Do not commit audio WAVs
(`validation/.gitignore` ignores `audio/**/*.wav`).

## Appendix A — regression and acceptance transcripts (VAD on, shipped config)

### Regression (prompt off, VAD on)

**cmd_short** (WER 0.0000):
Open the project dashboard and show me the build status for last night's pipeline.

**jargon_60** (WER 0.0792):
For the microservices deployment, we need to migrate the API gateway from the legacy REST endpoints to grpc with protocol buffers version 3. The Kubernetes cluster runs on node pools tagged worker pool alpha, and the ingress controller is configured with TLS termination using let's encrypt certificates. Please update the environment variable database_url to point at the red replica, bump the container image to version 2.14.7 RC1, and rear on the integration test suite, especially the tests covering OAuth 2 token refresh and the web socket streaming layer. Also file a ticket about the memory leak in the REDIs cache eviction policy.

**jargon_60_silence** (WER 0.0792): same transcript as `jargon_60`.

**numbers_30** (WER 0.0000; strict `2:15` missing, output `2.15`):
Let me confirm the details. The invoice number is 447-2913, dated March 3, 2025. The total amount due is $12,456.75. Please schedule the follow-up call for Tuesday, November 18, at 2.15 in the afternoon, Eastern Time. The reference code is A12-B34, and the account balance as of December 31 was €3,082.

**prose_120** (WER 0.0044):
Consider the morning routine of a knowledge worker in the modern era. The alarm goes off, and before the feet touch the floor, the assistant has already summarized overnight messages and flagged the two items that actually need a decision today. Coffee brews while the commute scrolls through a briefing that reads like it was written by a very well-read colleague. At the desk, the first hour is protected for deep work, no meetings, no notifications, just the hardest problem on the list. This ritual, once a luxury of authors and researchers, is now a standard recommendation in productivity books, because the evidence is clear that context-switching costs more than most people realize. The tools that enable it keep getting quieter and more capable. Transcription, once a separate chore performed by a dedicated assistant, is now a ambient feature that simply happens while you talk. You dictate a thought into the air, and 30 seconds later it is a paragraph in your document, punctuated correctly, with the technical terms spelled the way you would have spelled them. The friction between thinking and writing keeps dissolving, and what remains is the thinking itself. That is the promise, and the measure of any tool in this space is how honestly it keeps that promise on an ordinary Tuesday, with an ordinary voice, in an ordinary room.

**prose_30** (WER 0.0000):
The quick brown fox jumps over the lazy dog while the rest of the world keeps turning. Good writing is about clarity first and style second, and a good transcript should capture every word that was actually spoken, in the order it was spoken, without adding or dropping anything.

**prose_30_silence** (WER 0.0000): same transcript as `prose_30`.

**prose_60** (WER 0.0094):
The history of computing is full of machines that were ahead of their time. From mainframes filling entire rooms to the pocket devices we carry today, the trend has always been towards smaller, faster, and more accessible tools. What changed most recently is that these tools became intelligent enough to understand us, not just the commands we type. Speech recognition crossed a threshold a few years ago where the errors became rare enough that people started trusting it with real work, drafting documents, writing code, taking notes in meetings. That shift from novelty to utility happened faster than almost anyone predicted, and it is still accelerating.

### Acceptance (prompt on, carry on, VAD on)

**ac01_command** (WER 0.0000, strict WF pass, Vocab 1/1):
Remind me to send the quarterly report to Priya Raman before the team meeting on Thursday and add a note to follow up about the vendor contract.

**ac02_prose** (WER 0.0000, strict WF pass):
Every morning the city wakes slowly, one window at a time. Bakers unlock their doors, buses pull out of the depot, and the first trains carry people toward offices and classrooms. If you stand still for a minute, you can hear the rhythm of all those separate routines lining up into a single day.

**ac03_jargon** (WER 0.0769, strict WF pass, Vocab 9/11 — latest 21:39 take, same transcript; misses WebSocket, DATABASE_URL):
Deploy the microservices update through the Kubernetes ingress controller, rotate the OAuth2 client secret and verify that the gRPC health check and the web socket connection both recover after the read replica failover. Ask Priya Raman to confirm the Let's Encrypt certificate renewal and the Redis cache eviction settings before we update database URL.

**ac04_numbers** (WER 0.0370, strict WF pass 12/12 — updated recording; only content error is identifier A12-B34 → A12B34):
The invoice for March 3, 2025 is $12,456.75 and is due on April 15. Call the billing office at 447-2913 on Tuesday, November 18 at 2:15 or reference account A12B34. The quarterly budget increased by 8.5% to €3,082,000 and the renewal is dated December 31, 2026.

**ac05_identifiers** (WER 0.2174 — **max clip FAIL >0.20**; strict WF pass; Vocab 0/2 misses HTTPS_PROXY, ENABLE_ASYNC_V2; latest 21:40 take):
Set the HTTPS_PROXY_ENVIRMENT variable to HTTPSAPI.example.com/v2. Update the GWT-SHURE to HTTPSlogin.example.com and check that the UDP and TCP ports 8080 and 8443 are open. The service tag is PROD_US_EAST_1B. The image digest is SHA256:9F2C7A1B and the feature flag is Enable_ASYNC_V2. Ask the SRE on call about the CVE-221861234 patch and the AWS IAM rule.

**ac06_long** (WER 0.0068, strict WF pass, Vocab 1/1 Kubernetes):
Before the workday begins, take a few minutes to look at the calendar and decide what actually deserves your attention. Most people start with the inbox because it feels urgent, but the messages will still be there after the first focused hour. Write down the three outcomes that would make today feel worthwhile, then pick the hardest one and work on it before anyone else is awake enough to interrupt you. Keep the desk simple, a notebook, a glass of water and the one document you need for the current task. When a new idea arrives, jot it in the notebook instead of opening another tab because switching between tasks quietly drains the energy you need for careful thinking. Around midday, step away from the screen for 10 minutes, walk to the window, stretch your shoulders and let your eyes rest on something far away. After lunch, handle the small items that piled up during the morning, answer the messages that need a short reply and update the plan for tomorrow. Save the last part of the afternoon for reviewing your own work. Read the important paragraph out loud, check the numbers twice, ask whether a colleague could follow the steps without asking a question. Keep the shared calendar updated so nobody waits for a meeting that moved and leave a short note for the next person who picks up the task. Small habits like these make a busy week feel calmer than it looks from the outside and they cost almost nothing to maintain once they become routine. Finally, before you close the laptop, add a short handover note reminding the team to verify the Kubernetes cluster after the overnight maintenance window and to confirm that the rollback plan is easy to find.

**ac07_names** (WER 0.0455, strict WF pass, Vocab 6/6 — updated recording):
On Wednesday, Mateusz Kowalczyk from Cloudflare will join the architecture review with Priya Raman and the platform team. Please send the agenda to Mateusz Kowalczyk before noon and remind Priya Raman that the Cloudflare migration checklist still needs an owner for the rolled back steps.

**ac08_prose_short** (WER 0.0323, strict WF pass):
Good writing is about clarity first and style second. Clear sentence respects the reader's time and a little patience during revision usually saves everyone a great deal of confusion later.

**ac09_no_speech** (expected no speech; VAD on empty transcript, `ProcessCalled=false`):
`` (empty)

**ac10_trailing_silence** (WER 0.0333, strict WF pass):
Please cancel the afternoon meeting and move the discussion to Friday morning at 10:30. After you finish speaking, remain quiet for at least 5 seconds before stopping the recording.

## Appendix B — A/B transcripts (real-mic `ac06_long` + `jargon_60`, VAD on)

### jargon_60

**prompt_off** (WER 0.0792, exact 3/10): For the microservices deployment, we need to migrate the API gateway from the legacy REST endpoints to grpc with protocol buffers version 3. The Kubernetes cluster runs on node pools tagged worker pool alpha, and the ingress controller is configured with TLS termination using let's encrypt certificates. Please update the environment variable database_url to point at the red replica, bump the container image to version 2.14.7 RC1, and rear on the integration test suite, especially the tests covering OAuth 2 token refresh and the web socket streaming layer. Also file a ticket about the memory leak in the REDIs cache eviction policy.

**prompt_on_carry_off** (WER 0.0594, exact 8/10): For the microservices deployment, we need to migrate the API gateway from the legacy REST endpoints to gRPC with protocol buffers version 3. The Kubernetes cluster runs on node pools tagged worker pool alpha, and the ingress controller is configured with TLS termination using Let's Encrypt certificates. Please update the environment variable database_url to point at the red replica, bump the container image to version 2.14.7RC1, and rear on the integration test suite, especially the tests covering OAuth2 token refresh and the WebSocket streaming layer. Also file a ticket about the memory leak in the Redis cache eviction policy.

**prompt_on_carry_on** (WER 0.0594, exact 8/10): same transcript as `prompt_on_carry_off`.

### ac06_long (target `Kubernetes` near end)

**prompt_off** (WER 0.0237, target exact 0/1 — lowercase `kubernetes`):
the aw before the workday begins take a few minutes to look at the calendar and decide what actually deserves your attention most people start with the inbox because it feels urgent but the messages will still be there after the first focused hour write down the three outcomes that would make today feel worthwhile then pick the hardest one and work on it before anyone else is awake enough to interrupt you keep the desk simple a notebook a glass of water and the one document you need for the current task when a new idea arrives is jotted in the notebook instead of opening another tab because switching between tasks quietly drains the energy you need for careful thinking around midday step away from the screen for 10 minutes walk to the window stretch your shoulders and let your eyes rest on something far away after lunch handle the small items that piled up during the morning answer the messages that need a short reply and update the plan for tomorrow save the last part of the afternoon for reviewing your own work read the important paragraph out loud check the numbers twice ask whether a colleague could follow these steps without asking a question keep the shared calendar updated so nobody waits for a meeting that moved and leave a short note for the next person who picks up the task small habits like these make a busy week feel calmer than it looks from the outside and they cost almost nothing to maintain once they become routine finally before you close the laptop add a short handover note reminding the team to verify the kubernetes cluster after the overnight maintenance window and to confirm that the rollback plan is easy to find

**prompt_on_carry_off** (WER 0.0102, target exact 1/1 at 0.936; trailing extra `you`):
Before the workday begins, take a few minutes to look at the calendar and decide what actually deserves your attention. Most people start with the inbox because it feels urgent, but the messages will still be there after the first focused hour. Write down the three outcomes that would make today feel worthwhile, then pick the hardest one and work on it before anyone else is awake enough to interrupt you. Keep the desk simple, a notebook, a glass of water and the one document you need for the current task. When a new idea arrives, jot it in the notebook instead of opening another tab because switching between tasks quietly drains the energy you need for careful thinking. Around midday, step away from the screen for 10 minutes, walk to the window, stretch your shoulders and let your eyes rest on something far away. After lunch, handle the small items that piled up during the morning, answer the messages that need a short reply and update the plan for tomorrow. Save the last part of the afternoon for reviewing your own work. Read the important paragraph out loud, check the numbers twice, ask whether a colleague could follow the steps without asking a question. Keep the shared calendar updated so nobody waits for a meeting that moved and leave a short note for the next person who picks up the task. Small habits like these make a busy week feel calmer than it looks from the outside and they cost almost nothing to maintain once they become routine. Finally, before you close the laptop, add a short handover note reminding the team to verify the Kubernetes cluster after the overnight maintenance window and to confirm that the rollback plan is easy to find. you

**prompt_on_carry_on** (WER 0.0068, target exact 1/1 at 0.939):
Before the workday begins, take a few minutes to look at the calendar and decide what actually deserves your attention. Most people start with the inbox because it feels urgent, but the messages will still be there after the first focused hour. Write down the three outcomes that would make today feel worthwhile, then pick the hardest one and work on it before anyone else is awake enough to interrupt you. Keep the desk simple, a notebook, a glass of water and the one document you need for the current task. When a new idea arrives, jot it in the notebook instead of opening another tab because switching between tasks quietly drains the energy you need for careful thinking. Around midday, step away from the screen for 10 minutes, walk to the window, stretch your shoulders and let your eyes rest on something far away. After lunch, handle the small items that piled up during the morning, answer the messages that need a short reply and update the plan for tomorrow. Save the last part of the afternoon for reviewing your own work. Read the important paragraph out loud, check the numbers twice, ask whether a colleague could follow the steps without asking a question. Keep the shared calendar updated so nobody waits for a meeting that moved and leave a short note for the next person who picks up the task. Small habits like these make a busy week feel calmer than it looks from the outside and they cost almost nothing to maintain once they become routine. Finally, before you close the laptop, add a short handover note reminding the team to verify the Kubernetes cluster after the overnight maintenance window and to confirm that the rollback plan is easy to find.
