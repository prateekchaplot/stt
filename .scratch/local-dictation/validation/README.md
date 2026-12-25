# Local dictation validation harness (ticket 07)

Two-tier, repeatable accuracy validation for the shipped configuration:

- **Whisper.net 1.9.1** + **Whisper.net.Runtime.Cuda12.Windows 1.9.1**
- pinned fp16 GGUF `ggml-large-v3-turbo.bin` (SHA-256 `1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69`)
- CUDA12 runtime pinned with `RuntimeOptions.RuntimeLibraryOrder = [Cuda12]` + `LoadedLibrary` read-back (no silent fallback)
- greedy decode (`beamSize` 1), language `en`
- **inference VAD on** (`vad.threshold` 0.5), using Whisper.net 1.9.1's separate silero VAD processor
- starts from the ticket-13 `research/whispernet-harness` (WAV loader, GPU poller, result schema) and reuses its content-WER normalization unchanged (`research/whispernet-harness/wer.py`, asserted equivalent by tests)

See [report.md](report.md) for the ticket-09 validation report: both tiers run against the shipped configuration, real-mic acceptance gates, prompt/carry A/B on real `ac06_long`, recorded strict/Vocabulary failures, VAD-on/off delta, and the ear-review disposition. Ticket 09 is closed by explicit user waiver (`accepted_with_known_failures`); failing gates remain recorded as known limitations, not a numeric PASS.

## Layout

```text
validation/
  manifest/regression.json    8 TTS clips, Written Form refs, ticket-13 baseline path, 0.02 WER tolerance
  manifest/acceptance.json    ~10 real-mic clips, categories, Vocabulary, gates (audio local-only)
  manifest/ab.json            three-arm prompt/carry clips (jargon_60 + >=120 s ab_long) and arms
  references/regression/      checked-in Written Form references (numbers_30 corrected)
  references/acceptance/      checked-in Written Form references (~10 clips)
  references/vocabulary.txt   test Vocabulary (15 terms matching acceptance manifest; same format as app)
  scripts/synth_regression.ps1  regenerate TTS regression audio + refs + silence variants
  scripts/synth_ab_fixture.ps1  TTS >=120 s A/B long fixture from ac06_long reference
  scripts/record_acceptance.ps1 recording kit (default Windows mic, 16 kHz mono 16-bit WAV)
  scripts/make_variants.py     +3.0 s trailing-silence variants
  scripts/validation_scoring.py  content WER + strict Vocabulary/Written Form gates + hard-failure candidates + AB gates
  scripts/score_validation.py    score a harness result against a manifest
  scripts/run_tier.py            one-command tier runner (VAD on + VAD off + scoring)
  scripts/ab_runner.py           three-arm prompt/carry A/B runner
  scripts/harness_runner.py      shared harness argv/subprocess runner helpers
  scripts/summary_common.py      shared summary metadata/side-effect helpers
  scripts/summarize_dry_run.py   combine dry-run artifacts into machine-readable summary
  scripts/summarize_validation.py combine ticket-09 regression/acceptance/A/B scored results into results/summary.json
  scripts/synth_common.ps1       shared System.Speech assembly loader for synth scripts
  harness/                       ValidationHarness.csproj + Program.cs (built DLL not committed); links product VadSpeechTrimmer.cs
  tests/test_validation_scoring.py  unittest suite (TDD seam: scoring module/CLI/manifests)
  audio/                         local-only WAVs (gitignored)
  results/dry-run/               checked-in dry-run machine results + summary.json
  report.md                      report skeleton / dry-run evidence
  final-verification.md          ticket-10 final published-app verification matrix + evidence (2026-12-24)
```

## Provisioning (manual; no network code in the product or harness)

### Whisper model (default, already provisioned)

- Source: `https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin`
- Size: 1,624,555,275 bytes
- SHA-256: `1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69`
- Default path: `%LOCALAPPDATA%\stt\models\ggml-large-v3-turbo.bin` (override with `--model` or env `STT_MODEL_PATH`)

### Silero VAD model (CRITICAL finding: separate model, not bundled, not previously on disk)

Whisper.net 1.9.1 has **no** VAD option on `WhisperProcessorBuilder`. Silero VAD is a separate
`WhisperVadFactory.FromPath(...)` → `WhisperVadProcessorBuilder` (`WithThreshold`, etc.) →
`WhisperVadProcessor.DetectSpeechAsync(...)` requiring a **separate ggml Silero model**. The NuGet
packages do not bundle it, and no Silero GGML model existed on the target machine. The harness wires it
explicitly: detect speech segments at threshold 0.5 (other silero params at library defaults), then
concatenate the detected speech segments (trimming silence) into one 16 kHz mono float32 buffer before
one `ProcessAsync` call. Zero segments → no transcription (`Text=""`, `ProcessCalled=false`).

Manual provisioning (same policy as the main GGUF: user/operator downloads once, no app download):

- Source repo: `ggml-org/whisper-vad` on Hugging Face
- URL: `https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v6.2.0.bin`
- Size: **885,098 bytes**
- SHA-256: **`2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987`**
- Expected path: `%LOCALAPPDATA%\stt\models\ggml-silero-v6.2.0.bin`
- Harness lookup: `--vad-model <abs path>` else env `STT_VAD_MODEL_PATH` else `%LOCALAPPDATA%\stt\models\ggml-silero-v6.2.0.bin`
- Harness verifies the pinned SHA-256 (`--expected-vad-sha256 <hash|none>` override) and records path/SHA/bytes in result JSON.
- **Dry-run note:** the model was downloaded manually to the expected path
  `C:\Users\prate\AppData\Local\stt\models\ggml-silero-v6.2.0.bin` for the dry run (SHA-256 verified).
  It is outside the repo and not committed. Missing model → harness records an error JSON and exits 1
  with the exact provisioning instructions. Product setup/provisioning must add this Silero prerequisite;
  no product code downloads anything.

### Runtime/tooling paths used by dry run

- .NET 10 SDK/runtime: `C:\Users\prate\.dotnet\dotnet.exe` (override `--dotnet` or env `DOTNET_EXE`)
- CUDA 12 runtime on PATH: `C:\Users\prate\cuda12-runtime\bin` (`cudart64_12.dll` etc.)
- Cached fp16 GGUF used for dry run: `C:\Users\prate\AppData\Local\Temp\opencode\stt-whispernet\models\ggml-large-v3-turbo.bin`
  (passed via `--model`; SHA-256 verified against pinned hash)

## How to run

### 1. Build harness and run tests

```powershell
& 'C:\Users\prate\.dotnet\dotnet.exe' build .scratch\local-dictation\validation\harness\ValidationHarness.csproj -c Release
python -m unittest discover -s .scratch\local-dictation\validation\tests
```

### 2. Regenerate local-only corpus audio

```powershell
# 8 TTS regression clips (bit-identical to stt-measure audio) + Written Form refs + silence variants
powershell -ExecutionPolicy Bypass -File .scratch\local-dictation\validation\scripts\synth_regression.ps1
# >=120 s A/B TTS fixture from ac06_long reference (159.89 s at rate -4)
powershell -ExecutionPolicy Bypass -File .scratch\local-dictation\validation\scripts\synth_ab_fixture.ps1
# record real-mic acceptance corpus (ticket 08; local-only, default Windows mic)
powershell -ExecutionPolicy Bypass -File .scratch\local-dictation\validation\scripts\record_acceptance.ps1 -DryRun
powershell -ExecutionPolicy Bypass -File .scratch\local-dictation\validation\scripts\record_acceptance.ps1
```

Optional path overrides: `synth_regression.ps1 -OutDir <abs> -RefsDir <abs>`,
`synth_ab_fixture.ps1 -RefFile <abs> -OutFile <abs> -Rate -4`,
`record_acceptance.ps1 -Manifest <abs> -OutDir <abs> -Clip <name> -Force -Seconds N`.
Audio stays under `validation/audio/` and is `.gitignore`d (no WAVs in git).

### 3. Run a tier (shipped config VAD on + VAD-off comparison + scoring)

```powershell
$model = 'C:\Users\prate\AppData\Local\Temp\opencode\stt-whispernet\models\ggml-large-v3-turbo.bin'
python .scratch\local-dictation\validation\scripts\run_tier.py --tier regression --model $model `
  --out-dir .scratch\local-dictation\validation\results\dry-run

# acceptance (shipped prompt+carry on; VAD on + VAD off + scoring)
python .scratch\local-dictation\validation\scripts\run_tier.py --tier acceptance --model $model `
  --vocabulary .scratch\local-dictation\validation\references\vocabulary.txt --carry on `
  --out-dir .scratch\local-dictation\validation\results\acceptance
```

Defaults: model `%LOCALAPPDATA%\stt\models\ggml-large-v3-turbo.bin` (env `STT_MODEL_PATH`), VAD model
`%LOCALAPPDATA%\stt\models\ggml-silero-v6.2.0.bin` (env `STT_VAD_MODEL_PATH`), dotnet
`%USERPROFILE%\.dotnet\dotnet.exe` (env `DOTNET_EXE`), manifest `validation/manifest/<tier>.json`,
out dir `validation/results/<tier>`. All support absolute path args.

### 4. Three-arm prompt/carry A/B

```powershell
python .scratch\local-dictation\validation\scripts\ab_runner.py --model $model `
  --out-dir .scratch\local-dictation\validation\results\ab
# use the recorded real-mic >=120 s clip once ticket 08 is done:
python .scratch\local-dictation\validation\scripts\ab_runner.py --model $model `
  --long-clip .scratch\local-dictation\validation\audio\acceptance\ac06_long.wav `
  --out-dir .scratch\local-dictation\validation\results\ab
```

Arms: `prompt_off` (no prompt), `prompt_on_carry_off` (`WithPrompt` only), `prompt_on_carry_on`
(`WithPrompt` + `WithCarryInitialPrompt(true)`), all VAD on / CUDA / greedy. Vocabulary text is assembled
from `references/vocabulary.txt` (one term per line, `#` ignored, joined with `", "` and a trailing `.`,
matching the research harness default prompt). Runner checks clip durations (`jargon_60` ≥50 s, long clip
≥120 s), target term near end (`Kubernetes`, last ≥25% of reference), no repetition loops/hallucination,
carry-vs-initial-only target retention, prompt-on jargon exact-term not worse, and records the three
fallback triggers (`drop_to_initial_only`, `remove_terms`, `drop_prompt_path`).

### 5. Score manually / ear review

```powershell
python .scratch\local-dictation\validation\scripts\score_validation.py `
  --manifest .scratch\local-dictation\validation\manifest\regression.json `
  --results <vad-on.json> --vad-off-results <vad-off.json> --out <scored.json>
```

Ear review: every transcript gets one human ear pass for repetition loop / hallucinated or unspoken
phrase / dropped sentence. Machine candidates are in each scored clip's `hard_failure_flags`; the report
contains the per-clip ear-review checklist. To record a signed-off ear review status for a tier, pass a
JSON file with `{"status": "passed"}` (or `"failed"`) via `--ear-review <json>` to `run_tier.py` /
`score_validation.py`. `overall` gate stays failed/pending until ear review is passed.

## Gates (spec §9.3–9.5)

- **Regression tier:** every clip `current_wer - ticket13_baseline_wer <= 0.02` absolute; baseline is the
  ticket-13 Whisper.net fp16 greedy **VAD-off** transcripts re-scored against the corrected Written Form
  references (numbers_30 expected WER ~0). VAD-on vs VAD-off delta is reported explicitly in
  `vad_delta` (per clip and aggregate) and never folded into the baseline.
- **Acceptance tier numeric gates:** aggregate content WER ≤ 0.10; no clip > 0.20; strict Written Form
  all exact; Vocabulary exact ≥ 0.90 of expected occurrences; zero unspoken Vocabulary occurrences; no
  hard failures; every transcript ear-passed.
- **Strict checks (separate from content WER):**
  - Vocabulary: exact case/spelling boundary match for each expected occurrence; extra/unspoken
    occurrences (`case-insensitive hyp occurrences - expected ref occurrences`) flagged separately.
  - Written Form: exact `currency` (`$12,456.75`, `€3,082`), `date` (`March 3, 2025`, `November 18`),
    `time` (`2:15`), and `number` (tokens starting with a digit: `447-2913`, `8.5%`) tokens, with
    ordinal day suffixes accepted for dates as the same value (`April 15` matches `April 15th`) and
    digits embedded in larger alphanumeric/hyphenated identifiers (`CVE-2026-1234`, `A12-B34`,
    version-like `2.14.7-rc1`) excluded from standalone number tokens (tracked by content WER).
    These strict-gate semantics are ratified in spec §9.2/§12 (amendment 2026-12-25).
    Content normalization cannot hide a strict failure (e.g. `$` stripped, lowercase, `2.15` vs `2:15`,
    `£` vs `€`).
- **Hard failures (any occurrence fails):** repetition loop (repeated n-gram runs ≥3 / word runs ≥4),
  hallucinated/unspoken phrase (sentence with <60% reference word support; unspoken Vocabulary terms;
  any transcript on no-speech), dropped sentence (<50% of a ≥4-word reference sentence present). These
  are machine **candidates**; the ear pass is the authoritative check and is recorded separately.
- **A/B pass:** no loops/hallucination in any arm; carry retains target spelling near the end of the long
  clip where initial-only loses it; prompt-on improves or matches prompt-off exact-term spelling on
  `jargon_60`. Fallback triggers are recorded with actions (`drop_to_initial_only`, `remove_terms`,
  `drop_prompt_path`).

## Dry-run result (ticket 07, 2026-12-23/24 UTC — historical)

Regression tier ran shipped configuration (VAD on) and VAD off; regression WER gate **PASS**, machine
hard-failure check **PASS**, ear review **PENDING**; acceptance tier **BLOCKED (audio not recorded)**;
A/B dry run **FAIL carry gate / requires_fallback=true (`remove_terms: Kubernetes`)**. Details in
[report.md](report.md), machine results in `results/dry-run/` (`regression-scored.json`,
`acceptance-scored.json`, `ab/ab-scored.json`, `summary.json`, raw VAD on/off harness results).

## Ticket 09 result (2026-12-24 updated recordings)

Both tiers and real-mic A/B were run; user re-recorded ac03/ac05 again (21:39–21:40) and acceptance +
VAD-off were re-run on 2026-12-24; A/B retained (ac06 unchanged). See [report.md](report.md) and
`results/{regression,acceptance,ab}/` plus `results/summary.json` and `ear-review-disposition.json`.
Regression WER gate PASS; acceptance
aggregate WER 0.0412 PASS, **max clip WER 0.2174 (`ac05_identifiers`) FAIL (>0.20)**, strict Written
Form 12/12 PASS, unspoken 0 PASS, machine hard-failure candidates PASS, **Vocabulary exact FAIL
17/21 = 0.8095** (misses WebSocket, DATABASE_URL, HTTPS_PROXY, ENABLE_ASYNC_V2). A/B no fallback
trigger fired. **User disposition 2026-12-24:** comfortable with a few recognition errors, proceeding
to use the tool and correct mistakes manually; declined further re-recording; accepts proceeding
without a numeric gate pass. Remaining failures are accepted as known limitations; gate fields remain
false where thresholds fail. Ear review recorded as `accepted_with_known_failures` / waived by user in
`ear-review-disposition.json` (`verified_line_by_line: false`, not a line-by-line transcript
verification); ticket 09 resolved by this explicit user waiver, not a numeric PASS. Test Vocabulary
has all 15 acceptance terms; currency regex trailing-comma bug fixed; ordinal date suffix accepted for
date tokens only and identifier digits excluded from standalone numeric tokens; `run_tier.py` accepts
`--vocabulary`/`--carry`; `summarize_validation.py` accepts `--ear-review` disposition JSON.

**Prompt-assembly probe (2026-12-24, diagnostic only):** 8 formats of the single prompt string built
from the 15 Vocabulary terms (current comma+period, comma no period, newline, `Vocabulary:` prefix,
`Spell exactly:` prefix, per-term periods, repeated terms, semicolon) were run directly on latest
acceptance audio + real A/B clips with shipped config otherwise identical. No variant passed gates or
improved max clip WER (best 0.2174 ac05) / Vocabulary exact (best 17/21 = 0.8095); clean variants miss
the same WebSocket, DATABASE_URL, HTTPS_PROXY, ENABLE_ASYNC_V2; newline caused loops/hallucination and
triggered fallbacks. Product/harness prompt assembly unchanged. Evidence: `results/prompt-probe/`,
report §10.

**Post-review validation harness alignment (2026-12-25):** the harness now links the product
`VadSpeechTrimmer.cs` so VAD segment handling floors/ceils sample ranges, clamps, sorts, merges
adjacent/overlapping segments, and splices speech exactly like the shipped backend; content-WER
normalization remains a standalone copy of `wer.py` asserted equivalent by tests. Rebuilt harness
re-runs against the local corpus were behavior-equivalent (0 transcript or VAD-speech differences
across regression + acceptance VAD-on/off; A/B transcripts, gates, and fallback triggers identical),
so checked-in numeric results and the ticket-09 waiver are unchanged. Strict-gate semantics
(ordinal date acceptance, identifier-digit exclusion) are ratified in spec §9.2/§12; genuine failures
remain waived, not converted to PASS.
