# Accuracy validation report — ticket 07 skeleton + regression-tier dry run

**Status: DRY RUN ONLY / INCOMPLETE.** Regression tier ran against the shipped configuration (VAD on)
and VAD-off comparison; WER gate passed, machine hard-failure candidates passed, **ear review pending**,
**acceptance tier not run** (real-mic audio not recorded — ticket 08 ready-for-human), **A/B dry run
requires a recorded fallback trigger**. Nothing here is fabricated or smoothed over; failures and side
effects are listed in §9.

- Date of dry run: 2026-12-23/24 UTC (harness timestamp `2026-12-23T18:37:48Z`; digits in JSON)
- Spec: `.scratch/local-dictation/spec.md` §6, §8, §9; decisions 12, 13, 15, 16
- Machine results:
  - `results/dry-run/regression-scored.json` (+ `regression-vad-on.json`, `regression-vad-off.json`)
  - `results/dry-run/acceptance-scored.json` (`status: blocked_missing_audio`)
  - `results/dry-run/ab/ab-scored.json` (+ raw `ab-prompt_off.json`, `ab-prompt_on_carry_off.json`, `ab-prompt_on_carry_on.json`)
  - `results/dry-run/summary.json` (combined pass/fail fields)
- Harness source: `harness/Program.cs` (extends `research/whispernet-harness/Program.cs`; content-WER
  normalization reused verbatim from `research/whispernet-harness/wer.py`)

## 1. Shipped configuration, model, environment

| field | value |
|---|---|
| Whisper.net | 1.9.1 (`WhisperNetVersion` 1.9.1.0) |
| Runtime | forced `Cuda12`, loaded `Cuda12` (read-back; no silent fallback) |
| Model | `C:\Users\prate\AppData\Local\Temp\opencode\stt-whispernet\models\ggml-large-v3-turbo.bin` (cached dry-run copy; default is `%LOCALAPPDATA%\stt\models\ggml-large-v3-turbo.bin`) |
| Model bytes | 1,624,555,275 |
| Model SHA-256 | `1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69` (matches pinned fp16) |
| Decode | greedy (`beamSize` 1), language `en`, threads default |
| VAD | **on**, threshold 0.5, `VadEnabled=true`, `VadModelSha256=2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987` |
| Prompt/carry (regression run) | prompt off / carry off (Vocabulary absent; matches ticket-13 baseline decode) |
| Model load | FromPath 4.32 s, Build 0.01 s, total 4.33 s |
| Peak VRAM / RAM | 2,785 MB peak VRAM (on run), 484 MB peak RSS |
| GPU | RTX 4060 Laptop; 133 samples; avg util 45%, SM clock avg 2,397 MHz, max temp 65 °C, avg 46 W |
| .NET | 10.0.16 (`C:\Users\prate\.dotnet\dotnet.exe`) |
| OS | Microsoft Windows NT 10.0.26300.0 |
| CUDA runtime | `C:\Users\prate\cuda12-runtime\bin\cudart64_12.dll` on PATH |
| Config used | `backend.runtime=cuda`, language=en, sampling=greedy, vadEnabled=true, vadThreshold=0.5, promptEnabled=false, carryInitialPrompt=false |

Full `config_used` / `environment` fields are in `results/dry-run/regression-vad-on.json`.

## 2. VAD provisioning resolution (critical finding)

Whisper.net 1.9.1 has **no** `WithVad*` option on the transcription processor builder. Silero VAD is a
separate processor (`WhisperVadFactory.FromPath` → `WhisperVadProcessorBuilder.WithThreshold(0.5)` →
`WhisperVadProcessor.DetectSpeechAsync`) requiring a **separate GGML Silero model** that is not bundled
by the NuGet packages and was **not on disk** at the start of this ticket.

Manual provisioning (no network code in product or harness):

| field | value |
|---|---|
| Source | `ggml-org/whisper-vad` on Hugging Face |
| URL | `https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v6.2.0.bin` |
| Size | 885,098 bytes |
| SHA-256 | `2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987` |
| Expected path | `%LOCALAPPDATA%\stt\models\ggml-silero-v6.2.0.bin` |
| Harness lookup | `--vad-model <abs>` → env `STT_VAD_MODEL_PATH` → `%LOCALAPPDATA%\stt\models\ggml-silero-v6.2.0.bin`; pinned SHA checked (`--expected-vad-sha256`) |
| Dry-run action | downloaded manually once to `C:\Users\prate\AppData\Local\stt\models\ggml-silero-v6.2.0.bin`; SHA-256 verified; outside repo, not committed |
| Failure mode | if missing, harness writes an error JSON (clear message with URL/size/SHA/path) and exits 1; never silently falls back to VAD-off |

Harness VAD behavior: reset state; detect speech segments (threshold 0.5, other silero params at library
defaults); concatenate speech slices into one 16 kHz mono float32 buffer; one `ProcessAsync` call; zero
segments → skip transcription (`ProcessCalled=false`, `Text=""`). Product setup/provisioning must add
this Silero model prerequisite; the app itself must not download it.

## 3. Regression tier — shipped config (VAD on) vs VAD-off vs ticket-13 baseline

Corpus: 8 TTS clips reused unchanged (audio regenerated bit-identically by `synth_regression.ps1`,
SHA-256 equal for all 8 WAVs); `numbers_30` reference replaced with Written Form. Local audio lives under
`validation/audio/regression/` (gitignored).

| clip | dur (s) | VAD-on WER | VAD-off WER | ticket-13 baseline WER (VAD off) | Δ vs baseline | Δ on−off | wall on (s) | wall off (s) | VAD segs | speech (s) |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| cmd_short | 5.21 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.46 | 0.49 | 1 | 4.44 |
| jargon_60 | 59.10 | 0.0792 | 0.0891 | 0.0891 | −0.0099 | −0.0099 | 1.72 | 1.94 | 9 | 52.02 |
| jargon_60_silence | 62.10 | 0.0792 | 0.0891 | 0.0891 | −0.0099 | −0.0099 | 1.80 | 1.86 | 9 | 52.02 |
| numbers_30 | 32.75 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.88 | 1.29 | 11 | 26.96 |
| prose_120 | 115.25 | 0.0044 | 0.0133 | 0.0133 | −0.0089 | −0.0089 | 3.17 | 4.18 | 28 | 94.88 |
| prose_30 | 26.53 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.77 | 0.75 | 5 | 22.30 |
| prose_30_silence | 29.53 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.0000 | 0.76 | 0.73 | 5 | 22.30 |
| prose_60 | 57.81 | 0.0094 | 0.0094 | 0.0094 | 0.0000 | 0.0000 | 1.59 | 1.54 | 13 | 48.13 |
| **aggregate** | **388.28** | **0.0256** | **0.0312** | **0.0312** | **−0.0056** | **−0.0056** | **11.15** | **12.78** | | |

Baseline is recomputed from ticket-13 `research/whispernet-harness/results/wn-turbo-greedy.json`
transcripts against the corrected Written Form references (`numbers_30` now 0.0 in both on and off).
Overall warm RTF VAD on 0.0287 (11.15 s for 388.28 s audio); VAD detection overhead 0.72 s total.

### Pass/fail fields (regression)

| gate | value | threshold | status |
|---|---|---|---|
| regression vs ticket-13 baseline | max Δ = −0.0099 (all clips ≤ 0) | no clip regresses > 0.02 absolute | **PASS** |
| machine hard-failure candidates | none flagged (0/8 clips) | none | **PASS** (machine only) |
| human ear review | pending | every transcript ear-passed | **PENDING** |
| overall regression tier | — | all gates pass | **INCOMPLETE (ear pending)** |

### Strict checks (separate from content WER)

- **Vocabulary (prompt off in this regression run; test Vocabulary in `references/vocabulary.txt`):**
  6 / 20 expected occurrences exact = **0.30** (Kubernetes 2/2, microservices 2/2, ingress controller 2/2;
  gRPC, Redis cache, WebSocket, OAuth2, DATABASE_URL, Let's Encrypt, read replica 0 each). Unspoken
  Vocabulary occurrences = **0**. This is the prompt-off baseline spelling rate; prompt/carry effect is
  measured in §5. Content WER hides case/tokenization differences; strict check does not.
- **Written Form tokens:** 8 / 9 exact present. **Failure:** `numbers_30` token `2:15` (kind `time`) is
  missing because the engine wrote `2.15` — content WER is 0.0000 (normalization strips `:`) but strict
  check reports the failure. All numbers/dates/currency tokens (`447-2913`, `March 3, 2025`,
  `$12,456.75`, `November 18`, `December 31`, `€3,082`, and others) are exact. Strict failures are not
  hidden by content normalization.
- **Machine hard-failure candidates:** every clip passed `hard_failure_flags.passed`:
  no repetition loops, no dropped-sentence candidates, no hallucination candidates, no unspoken
  Vocabulary. Ear pass still required.

## 4. VAD-on vs VAD-off delta (explicit, not folded into baseline)

- Aggregate content WER: VAD on **0.0256** vs VAD off **0.0312**, delta **−0.0056** (VAD improves).
- Per-clip changes: `jargon_60` and `jargon_60_silence` 0.0891 → 0.0792 (VAD fixed `REDIs cash` → `REDIs cache`); `prose_120` 0.0133 → 0.0044 (VAD fixed `feed` → `feet`; removed trailing `Thank you.` hallucination present in VAD-off transcript; converted `thirty` → `30`, which content WER counts as one error against the unchanged reference); other 5 clips identical transcripts/WER.
- Wall time: VAD on 11.15 s vs VAD off 12.78 s total warm (VAD trims silence; detection overhead 0.72 s).
- VAD trims speech duration per clip (e.g. `jargon_60` 59.1 s → 52.02 s speech over 9 segments; `prose_120` 115.25 s → 94.88 s over 28 segments).
- Ticket-13 baseline is VAD off; validation ships VAD on. The baseline remains the separate VAD-off reference; VAD delta is reported above and in `regression-scored.json.vad_delta`.

## 5. Three-arm prompt/carry A/B (dry run)

`manifest/ab.json`; Vocabulary `references/vocabulary.txt` (10 terms); target term near end of
`ab_long` = `Kubernetes` at 93.9% of reference words (only occurrence). `ab_long` is a 159.89 s TTS
fixture synthesized from the `ac06_long` Written Form reference (`synth_ab_fixture.ps1`) so the runner
runs before ticket-08 real-mic audio; use `ab_runner.py --long-clip audio/acceptance/ac06_long.wav` once
recorded. All arms: VAD on, CUDA, greedy, model SHA as §1.

| arm | jargon_60 WER | jargon exact terms | jargon unspoken | ab_long WER | ab_long exact target `Kubernetes` near end | loops / hallucination |
|---|---:|---:|---:|---:|---|---|
| prompt_off | 0.0792 | 3 / 10 | 0 | 0.0000 | **yes** (position 0.939) | none / none |
| prompt_on_carry_off | 0.0594 | 8 / 10 | 0 | 0.0305 | no — `Cubernets` | none / none |
| prompt_on_carry_on | 0.0594 | 8 / 10 | 0 | 0.0102 | no — `Kubernets` | none / none |

### A/B pass/fail fields

| gate | result | status |
|---|---|---|
| no repetition loops / hallucination / unspoken content in any arm | no issues in any arm/clip | **PASS** |
| carry retains target-term spelling at end of long clip where initial-only loses it | initial-only lost; carry-on also lost target (neither retained `Kubernetes` exact; carry reduced long WER 0.0305 → 0.0102 but misspelling remained; prompt-off actually retained it 1/1) | **FAIL** |
| prompt-on improves or matches prompt-off exact-term spelling on jargon_60 | 3/10 → 8/10 exact (WER 0.0792 → 0.0594 for both prompt-on arms) | **PASS** |
| overall A/B | — | **FAIL / requires fallback** |

### Fallback triggers recorded (spec §9.5)

| trigger | triggered | detail / action |
|---|---|---|
| `drop_to_initial_only` (carry causes loop/unspoken content on long clip) | **false** | no loops/hallucination/unspoken in carry arm; do not drop carry on this evidence alone |
| `remove_terms` (specific term made worse by prompt) | **true** | `Kubernetes`: prompt-off retained exact target on `ab_long` (WER 0.0), both prompt-on arms mis-spelled it near the end (`Cubernets` / `Kubernets`); remove Kubernetes from the test Vocabulary / record known limitation per spec; note TTS fixture and real-mic `ac06_long` still required |
| `drop_prompt_path` (prompt-on worse overall on jargon clip) | **false** | jargon exact 3/10 → 8/10, WER 0.0792 → 0.0594; prompt helps jargon tokenization but can backfire on the long target (turbo tokenizer divergence risk from decision 15) |

No product code changed by this ticket. Ticket 09 must re-run A/B on the real recorded `ac06_long` and
apply the fallback decision (initial-only vs drop prompt path vs remove term) before acceptance.

## 6. Acceptance tier — NOT RUN (blocked on real-mic corpus, ticket 08)

All 10 acceptance clips in `manifest/acceptance.json` are missing local-only WAVs under
`validation/audio/acceptance/`; `run_tier.py --tier acceptance --allow-missing` wrote
`results/dry-run/acceptance-scored.json` with `status: blocked_missing_audio` and missing clips:
`ac01_command`, `ac02_prose`, `ac03_jargon`, `ac04_numbers`, `ac05_identifiers`, `ac06_long`,
`ac07_names`, `ac08_prose_short`, `ac09_no_speech`, `ac10_trailing_silence`.

Recording kit: `scripts/record_acceptance.ps1` (default Windows mic, 16 kHz mono 16-bit PCM, prints the
Written Form reference per clip, fixed duration from manifest, `-DryRun` verified with 1 device), and
checked-in Written Form references in `references/acceptance/`. Coverage: command (`ac01`), prose
(`ac02`, `ac08`), names/technical jargon (`ac03`, `ac07`), numbers/dates/currency (`ac04`),
embedded identifiers/acronyms (`ac05`), long-form ≥120 s with Vocabulary term `Kubernetes` near the end
(`ac06`; 295 words, target at 93.9%), no-speech (`ac09`), trailing-silence (`ac10`). Audio storage is
local-only and `.gitignore`d.

| acceptance gate | threshold | dry-run status |
|---|---|---|
| aggregate content WER | ≤ 0.10 | **NOT RUN** (missing audio) |
| max clip content WER | ≤ 0.20 | **NOT RUN** |
| strict Written Form numbers/dates/currency/times | all exact | **NOT RUN** |
| Vocabulary exact occurrences | ≥ 0.90 | **NOT RUN** |
| unspoken Vocabulary occurrences | == 0 | **NOT RUN** |
| hard failures (loops/hallucination/dropped sentence) | none | **NOT RUN** |
| ear review | every transcript ear-passed | **PENDING** |
| overall acceptance | all gates pass | **NOT RUN** |

## 7. Hard-failure and ear-review checklist

Definitions: **repetition loop** = repeated n-gram run (≥3 repeats) or word run (≥4); **hallucinated /
unspoken phrase** = transcript sentence with <60% reference word support, unspoken Vocabulary term, or
non-empty transcript on no-speech; **dropped sentence** = ≥4-word reference sentence with <50% of its
words present. Machine candidates are aids; the human ear pass is authoritative for every transcript.

### Regression tier (dry run — machine candidates)

| clip | repetition loop | hallucinated/unspoken phrase | dropped sentence | machine verdict | ear pass (user) |
|---|---|---|---|---|---|
| cmd_short | none | none | none | PASS | ☐ pending |
| jargon_60 | none | none | none | PASS | ☐ pending |
| jargon_60_silence | none | none | none | PASS | ☐ pending |
| numbers_30 | none | none | none | PASS | ☐ pending |
| prose_120 | none | none | none | PASS (VAD-off transcript had trailing `Thank you.`; VAD-on removed it) | ☐ pending |
| prose_30 | none | none | none | PASS | ☐ pending |
| prose_30_silence | none | none | none | PASS | ☐ pending |
| prose_60 | none | none | none | PASS | ☐ pending |

### Acceptance tier (not recorded)

| clip | category | recording | machine check | ear pass (user) |
|---|---|---|---|---|
| ac01_command | command | ☐ not recorded | ☐ pending | ☐ pending |
| ac02_prose | prose | ☐ not recorded | ☐ pending | ☐ pending |
| ac03_jargon | names-technical-jargon | ☐ not recorded | ☐ pending | ☐ pending |
| ac04_numbers | numbers-dates-currency | ☐ not recorded | ☐ pending | ☐ pending |
| ac05_identifiers | embedded-identifiers-acronyms | ☐ not recorded | ☐ pending | ☐ pending |
| ac06_long | long-form ≥120 s, target near end | ☐ not recorded | ☐ pending | ☐ pending |
| ac07_names | names-technical-jargon | ☐ not recorded | ☐ pending | ☐ pending |
| ac08_prose_short | prose | ☐ not recorded | ☐ pending | ☐ pending |
| ac09_no_speech | no-speech | ☐ not recorded | ☐ pending | ☐ pending |
| ac10_trailing_silence | trailing-silence | ☐ not recorded | ☐ pending | ☐ pending |

Ear-review sign-off fields live in each scored clip under `ear_review` (`status`, `reviewer`,
`reviewed_at`, `repetition_loop`, `hallucinated_or_unspoken_phrase`, `dropped_sentence`, `notes`).
Pass an ear-review JSON `{"status":"passed"|"failed"}` with `--ear-review` to `run_tier.py` /
`score_validation.py`; until then `ear_review` / `overall` gates remain pending/failed.

## 8. A/B transcripts (dry run)

### jargon_60

- prompt_off: `For the microservices deployment, we need to migrate the API gateway from the legacy REST endpoints to grpc with protocol buffers version 3. The Kubernetes cluster runs on node pools tagged worker pool alpha, and the ingress controller is configured with TLS termination using let's encrypt certificates. Please update the environment variable database_url to point at the red replica, bump the container image to version 2.14.7 RC1, and rear on the integration test suite, especially the tests covering OAuth 2 token refresh and the web socket streaming layer. Also file a ticket about the memory leak in the REDIs cache eviction policy.`
- prompt_on_carry_off: `For the microservices deployment, we need to migrate the API gateway from the legacy REST endpoints to gRPC with protocol buffers version 3. The Kubernetes cluster runs on node pools tagged worker pool alpha, and the ingress controller is configured with TLS termination using Let's Encrypt certificates. Please update the environment variable database_URL to point at the red replica, bump the container image to version 2.14.7RC1, and rear on the integration test suite, especially the tests covering OAuth2 token refresh and the WebSocket streaming layer. Also file a ticket about the memory leak in the Redis cache eviction policy.`
- prompt_on_carry_on: same wording as prompt_on_carry_off (WER 0.0594, exact 8/10; `database_URL` and `2.14.7RC1` remain strict misses).

### ab_long (target near end)

- prompt_off tail: `... Finally, before you close the laptop, add a short handover note reminding the team to verify the Kubernetes cluster after the overnight maintenance window and to confirm that the rollback plan is easy to find.` (exact Kubernetes at 0.939; WER 0.0)
- prompt_on_carry_off tail: `... add a short handover note reminding the team to verify the "Cubernets cluster after the overnight maintenance window and to confirm that the rollback plan is easy to find." The rollback plan is easy to find.` (WER 0.0305; target misspelled; note duplicated final phrase)
- prompt_on_carry_on tail: `... add a short handover note reminding the team to verify the Kubernets cluster after the overnight maintenance window and to confirm that the rollback plan is easy to find.` (WER 0.0102; target misspelled)

Full transcripts for all arms are in `results/dry-run/ab/ab-scored.json` and raw
`ab-*.json` results.

## 9. Recorded failures and side effects

1. **VAD model provisioning gap:** Whisper.net 1.9.1 Silero VAD requires a separate GGML model not
   bundled/on disk. Manually downloaded `ggml-silero-v6.2.0.bin` (885,098 bytes, SHA-256
   `2aa269…6987`) to `%LOCALAPPDATA%\stt\models\`; harness/setup docs updated; no product or harness
   network code.
2. **Strict Written Form failure not hidden by WER:** `numbers_30` content WER 0.0000 but strict time
   token `2:15` missing (engine output `2.15`). Recorded as strict failure; decide in ticket 09 whether
   reference time punctuation should match engine output convention or remain strict Written Form.
3. **Prompt-off regression Vocabulary strict rate is 0.30** (6/20 exact) because regression run has no
   prompt; the Vocabulary A/B is where prompt effect is measured. Reported separately, not hidden.
4. **A/B fallback trigger:** prompt-on worsened `Kubernetes` spelling on `ab_long` (prompt-off exact
   WER 0.0 vs prompt-on `Cubernets`/`Kubernets`, WER 0.0305/0.0102). `remove_terms` triggered for
   `Kubernetes`; carry gate failed (neither initial-only nor carry retained target; prompt-off did).
   Does not trigger `drop_to_initial_only` (no loops/unspoken) or `drop_prompt_path` (jargon improved).
5. **TTS caveat:** regression and `ab_long` audio is clean TTS; it is a lower bound and cannot accept
   real-mic accuracy. Acceptance corpus (ticket 08) and real-mic `ac06_long` A/B (ticket 09) still required.
6. **Acceptance tier not run:** all 10 audio files missing; `acceptance-scored.json` records
   `blocked_missing_audio`, all gates `not_run`/`pending`, no PASS fabricated.
7. **Ear review pending:** run-level `overall` stays false/incomplete until the user completes the ear
   checklist for every transcript (regression now; acceptance after recording).
8. **VAD on/off side effects:** VAD-on `prose_120` converted `thirty` → `30` (counted as a content error
   against the unchanged prose_120 reference) while fixing `feed` → `feet` and removing trailing
   `Thank you.`; VAD-on `jargon_60` fixed `cash` → `cache`. VAD on/off delta reported explicitly.
9. **Local audio only:** regenerated TTS WAVs, `ab_long.wav`, and future self-recorded WAVs live under
   `validation/audio/` (gitignored); references/manifests/scripts/results-sans-logs are checked in.

## 10. How to rerun

```powershell
# build + tests
& 'C:\Users\prate\.dotnet\dotnet.exe' build .scratch\local-dictation\validation\harness\ValidationHarness.csproj -c Release
python -m unittest discover -s .scratch\local-dictation\validation\tests

# regenerate local-only TTS corpus and A/B long fixture
powershell -ExecutionPolicy Bypass -File .scratch\local-dictation\validation\scripts\synth_regression.ps1
powershell -ExecutionPolicy Bypass -File .scratch\local-dictation\validation\scripts\synth_ab_fixture.ps1

# regression tier (VAD on + VAD off + scoring)
$model = 'C:\Users\prate\AppData\Local\Temp\opencode\stt-whispernet\models\ggml-large-v3-turbo.bin'
python .scratch\local-dictation\validation\scripts\run_tier.py --tier regression --model $model `
  --out-dir .scratch\local-dictation\validation\results\dry-run

# acceptance tier after recording (ticket 08)
powershell -ExecutionPolicy Bypass -File .scratch\local-dictation\validation\scripts\record_acceptance.ps1
python .scratch\local-dictation\validation\scripts\run_tier.py --tier acceptance --model $model `
  --out-dir .scratch\local-dictation\validation\results\acceptance

# three-arm prompt/carry A/B (dry run fixture, then real recorded long clip)
python .scratch\local-dictation\validation\scripts\ab_runner.py --model $model `
  --out-dir .scratch\local-dictation\validation\results\dry-run\ab
python .scratch\local-dictation\validation\scripts\ab_runner.py --model $model `
  --long-clip .scratch\local-dictation\validation\audio\acceptance\ac06_long.wav `
  --out-dir .scratch\local-dictation\validation\results\ab

# combined dry-run summary
python .scratch\local-dictation\validation\scripts\summarize_dry_run.py `
  --dry-run-dir .scratch\local-dictation\validation\results\dry-run `
  --out .scratch\local-dictation\validation\results\dry-run\summary.json
```

Paths can be overridden with absolute path args (`--model`, `--vad-model`, `--dotnet`, `--harness`,
`--out-dir`, `--manifest`, `--long-clip`, `--long-reference`) or env (`STT_MODEL_PATH`,
`STT_VAD_MODEL_PATH`, `DOTNET_EXE`). Defaults documented in `README.md`.

## Appendix A — regression transcripts (VAD on, shipped config)

### cmd_short
Open the project dashboard and show me the build status for last night's pipeline.

### jargon_60
For the microservices deployment, we need to migrate the API gateway from the legacy REST endpoints to grpc with protocol buffers version 3. The Kubernetes cluster runs on node pools tagged worker pool alpha, and the ingress controller is configured with TLS termination using let's encrypt certificates. Please update the environment variable database_url to point at the red replica, bump the container image to version 2.14.7 RC1, and rear on the integration test suite, especially the tests covering OAuth 2 token refresh and the web socket streaming layer. Also file a ticket about the memory leak in the REDIs cache eviction policy.

### jargon_60_silence
For the microservices deployment, we need to migrate the API gateway from the legacy REST endpoints to grpc with protocol buffers version 3. The Kubernetes cluster runs on node pools tagged worker pool alpha, and the ingress controller is configured with TLS termination using let's encrypt certificates. Please update the environment variable database_url to point at the red replica, bump the container image to version 2.14.7 RC1, and rear on the integration test suite, especially the tests covering OAuth 2 token refresh and the web socket streaming layer. Also file a ticket about the memory leak in the REDIs cache eviction policy.

### numbers_30
Let me confirm the details. The invoice number is 447-2913, dated March 3, 2025. The total amount due is $12,456.75. Please schedule the follow-up call for Tuesday, November 18, at 2.15 in the afternoon, Eastern Time. The reference code is A12-B34, and the account balance as of December 31 was €3,082.

### prose_120
Consider the morning routine of a knowledge worker in the modern era. The alarm goes off, and before the feet touch the floor, the assistant has already summarized overnight messages and flagged the two items that actually need a decision today. Coffee brews while the commute scrolls through a briefing that reads like it was written by a very well-read colleague. At the desk, the first hour is protected for deep work, no meetings, no notifications, just the hardest problem on the list. This ritual, once a luxury of authors and researchers, is now a standard recommendation in productivity books, because the evidence is clear that context-switching costs more than most people realize. The tools that enable it keep getting quieter and more capable. Transcription, once a separate chore performed by a dedicated assistant, is now a ambient feature that simply happens while you talk. You dictate a thought into the air, and 30 seconds later it is a paragraph in your document, punctuated correctly, with the technical terms spelled the way you would have spelled them. The friction between thinking and writing keeps dissolving, and what remains is the thinking itself. That is the promise, and the measure of any tool in this space is how honestly it keeps that promise on an ordinary Tuesday, with an ordinary voice, in an ordinary room.

### prose_30
The quick brown fox jumps over the lazy dog while the rest of the world keeps turning. Good writing is about clarity first and style second, and a good transcript should capture every word that was actually spoken, in the order it was spoken, without adding or dropping anything.

### prose_30_silence
The quick brown fox jumps over the lazy dog while the rest of the world keeps turning. Good writing is about clarity first and style second, and a good transcript should capture every word that was actually spoken, in the order it was spoken, without adding or dropping anything.

### prose_60
The history of computing is full of machines that were ahead of their time. From mainframes filling entire rooms to the pocket devices we carry today, the trend has always been towards smaller, faster, and more accessible tools. What changed most recently is that these tools became intelligent enough to understand us, not just the commands we type. Speech recognition crossed a threshold a few years ago where the errors became rare enough that people started trusting it with real work, drafting documents, writing code, taking notes in meetings. That shift from novelty to utility happened faster than almost anyone predicted, and it is still accelerating.
