# Verify Whisper.net GPU path on the target machine

Type: task
Status: resolved
Blocked by: 04

## Question

AFK task — an agent drives the build and runs, like ticket 10. Verify the stack chosen in ticket 04 before the spec freezes:

1. Identify and pin the large-v3-turbo GGUF weights artifact (repo, quantization options, size, checksum) — the Systran CT2 repos are delisted, so the GGUF source must be chosen and verified.
2. Build a minimal Whisper.net harness on the CUDA 12.4 runtime provisioned per ticket 04, and run ticket 10's 8-clip suite (5–115 s English utterances, known reference text): record time-to-transcribe (RTF), peak VRAM, RAM, and rough accuracy vs the reference.
3. Compare against ticket 10's faster-whisper baseline (turbo fp16 CUDA: RTF ~0.026, 2,915 MB peak VRAM).

Fallback trigger: if RTF misses the ~0.03 class on this machine, or accuracy degrades badly vs ticket 10's numbers, ticket 04's decision reopens — fallback is the measured Python/faster-whisper path. The answer records the measured numbers and the pinned artifact; ticket 11 (default model and quantization) and the spec's performance section depend on them.

Fact pack from [Define the transcription-backend interface contract](08-backend-interface.md) ([backend-api-facts.md](../research/backend-api-facts.md)): Whisper.net's processor has no thread-safety guarantee — parallel `ProcessAsync` crashes (issue #341), reuse across calls is flaky (issue #57). Add to the harness: verify one resident processor survives multiple sequential transcriptions (the resident-backend assumption from ticket 04), and smoke-test `WithPrompt(string)` (EXPERIMENTAL) on the pinned GGUF for ticket 15.

## Answer

**Verdict: the stack verifies — ticket 04 stands, no fallback.** Whisper.net 1.9.1 + the Cuda12 Windows runtime transcribe the pinned GGUF turbo on CUDA0 on this machine. Recommended default decode: **greedy** — RTF 0.032–0.034, in the ~0.03 class, with WER equal to or better than the faster-whisper baseline. Beam 5 misses the class (0.048, 1.8× the anchor) and would trip the fallback trigger if it were the default.

### 1. Pinned artifact

Repo: **`ggerganov/whisper.cpp`** (the official whisper.cpp model repo — the right source for Whisper.net, which consumes GGUF; the delisted Systran repos are CT2-format and irrelevant here). Checksums are the HF LFS oids, verified locally with `Get-FileHash` after download.

| file | size (bytes) | sha256 | measured here |
|---|---|---|---|
| `ggml-large-v3-turbo.bin` (fp16) | 1,624,555,275 | `1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69` | yes |
| `ggml-large-v3-turbo-q8_0.bin` | 874,188,075 | `317eb69c11673c9de1e1f0d459b253999804ec71ac4c23c17ecf5fbe24e259a1` | yes |
| `ggml-large-v3-turbo-q5_0.bin` | 574,041,195 | `394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2` | no (catalogued option) |

### 2. Environment

- .NET 10 SDK **10.0.405**, installed user-local at `%USERPROFILE%\.dotnet` by this ticket — the machine had only the .NET 8.0.2 *runtime* and an empty SDK folder. Spec note: provisioning the product build includes an SDK install step.
- Whisper.net **1.9.1** + `Whisper.net.Runtime.Cuda12.Windows` **1.9.1** (NuGet).
- CUDA 12 runtime dir `C:\Users\prate\cuda12-runtime\bin` (on PATH): cuBLAS **12.9.2**, cuDNN **9.28.1**, cudart **12.9.79** (the last added by this ticket — see gotcha).
- Windows build 26300, driver 610.78.

**Provisioning gotcha (spec must record):** the Cuda12 NuGet package does **not** bundle `cudart64_12.dll`, and nothing else on this machine provided it. Without it on PATH, `WhisperFactory.FromPath` hard-crashes with `GGML_ASSERT(prev != ggml_uncaught_exception) failed` (ggml.cpp:22) — no clean error message. Fix applied: `cudart64_12.dll` from pip wheel `nvidia-cuda-runtime-cu12` 12.9.79 → `cuda12-runtime\bin`. The spec's provisioning step must list cudart alongside cuBLAS/cuDNN.

API note: 1.9.1 has no `RuntimeOptions.ForcedRuntimeLibrary` (post-1.9.1 addition on main). The harness used `RuntimeOptions.RuntimeLibraryOrder = [Cuda12]` (no silent CPU fallback possible) and read back `RuntimeOptions.LoadedLibrary == Cuda12`.

### 3. Method

Mirrors ticket 10 exactly: same 8 TTS clips (`stt-measure\audio`), same reference texts, same WER normalization; cold + warm passes; `vad_filter`-equivalent off (plain `ProcessAsync`); language `en`; VRAM via `nvidia-smi` 200 ms polling; RSS via the process. One **resident processor** served all 16 sequential `ProcessAsync` calls per run. GPU path proven three ways: `LoadedLibrary == Cuda12`, `whisper_backend_init_gpu: using CUDA0 backend` in debug logs, and VRAM/util deltas under load.

### 4. Results (warm; 388 s of audio per pass)

| config | RTF | 120 s clip | 5 s clip | peak VRAM | model load | jargon WER |
|---|---|---|---|---|---|---|
| wn fp16, beam 5 | 0.048 | 5.5 s | 0.56 s | 3,044 MB | 4.4 s | 0.129 |
| **wn fp16, greedy** | **0.034** | **4.2 s** | **0.46 s** | **2,994 MB** | 4.4–5.1 s | **0.089** |
| wn q8_0, greedy | 0.032 | 3.8 s | 0.45 s | 2,312 MB | 2.7 s | 0.119 |
| fw fp16, beam 5 (ticket 10) | 0.027 | 2.9 s | 0.34 s | 2,915 MB | 5.3 s | 0.129 |
| fw fp16, greedy (ticket 10) | 0.025 | 3.2 s | 0.28 s | 2,915 MB | 5.2 s | 0.129 |

Per-clip WER: identical to the faster-whisper baseline on every clip except jargon — where wn greedy is *better* (0.089 vs 0.129) and wn beam 5 matches it (0.129) — and numbers_30 (0.447, the known written-form formatting artifact, same as every row in ticket 10). Error pattern on jargon is near-verbatim identical to ticket 10's ("red replica", "rear on", "REITI's cash"/"Reedy's cash", "web socket" splits): same weights, same decode behavior across the two engines.

- **Thread sweep** (beam 5, 8 and 16 threads): RTF 0.049 / 0.048 — no effect; the work is GPU/orchestration-bound, not CPU-thread-bound.
- **No repetition loops** in any config (0 of 16 transcriptions per run across 5 runs) — the large-v3 failure mode from ticket 10 is absent on turbo via whisper.cpp too.
- **Greedy vs beam 5 on this engine**: greedy ~30% faster overall and better jargon WER; transcripts differ on at most one token. fp16 vs q8_0 differs on exactly one token ("database_url" vs "database underscore URL") — a coin-flip token, not systematic degradation.
- **GPU telemetry**: util 41–51%, SM clock 2,077–2,173 MHz (faster-whisper pinned 2,475 MHz), ≤70 °C, 39–44 W of the 105 W cap; RSS 483–519 MB. The GPU is *not* saturated — the 1.3–1.8× gap vs CTranslate2 is per-call orchestration overhead (kernel launches / CPU glue), not kernel speed, and is not tunable via config.
- **q8_0 vs fp16** (whisper.net): −682 MB peak VRAM (2,312 vs 2,994), model load 2.7 s vs 4.4–5.1 s, same speed. Mirrors ticket 10's CT2 int8 finding: quantization is a memory/load play here, not a speed play.
- Cold ≈ warm within noise per clip (e.g. prose_120: 5.58/5.48 s) — no per-clip warm-up cost beyond first model load.

### 5. Fallback trigger assessment

Trigger: "RTF misses the ~0.03 class on this machine, or accuracy degrades badly vs ticket 10."

- With the recommended default (greedy): RTF **0.032–0.034** — the 0.03 class, 1.3× the faster-whisper anchor; accuracy identical or better on every clip. **Trigger not tripped; ticket 04's stack decision stands.**
- Beam 5 (0.048, 1.8×) *would* trip it. If ticket 11 ever picks beam 5 as the default, ticket 04 reopens. Both ticket 10 (faster-whisper) and this ticket (whisper.cpp) found greedy ≥ beam 5 on this machine, so there is no quality argument for beam 5.

### 6. Fact-pack items (tickets 04 and 15)

- **Resident processor**: one processor survived 16 sequential `ProcessAsync` calls per run, across 5 runs and both quantizations, zero crashes. Sequential reuse — the ticket-04 residency assumption — is safe; parallel use remains forbidden (issue #341), which the ticket-08 contract already encodes (single in-flight).
- **Factory/processor lifecycle**: rebuilding a processor from the same factory took 0.00 s — the factory holds the loaded model; `Build()` is cheap. The first `FromPath` (4.4–5.1 s fp16, 2.7 s q8_0) is the only slow step; ticket 05's "recording starts during cold load" UX is unaffected.
- **`WithPrompt` smoke test**: passes on the pinned GGUF, no crash (EXPERIMENTAL flag notwithstanding). Observed effect: it biases tokenization/spelling of prompt terms — `database_url`, `OAuth2`, `WebSocket` come out joined, "API Gateway" capitalized — but it does **not** fix acoustically hard terms: "read replica"→"red replica", "rerun"→"rear on", "Redis cache"→"REITI's cash"/"Reedy's cash" persist with and without the prompt. Prompt biasing is a formatting/spelling nudge, not an acoustic correction. `WithCarryInitialPrompt` not smoke-tested (ticket 15 scope).

### 7. Consequences downstream

- **Ticket 11** (unblocked): the quantization spectrum is measured on the shipped engine — fp16 (2,994 MB, jargon 0.089, load ~4.4–5.1 s) vs q8_0 (2,312 MB, jargon 0.119, load 2.7 s). Both fit 8 GB with wide headroom; the choice is VRAM headroom and load time vs one coin-flip jargon token. Greedy is the default decode candidate.
- **Ticket 15**: prompt-biasing facts above — worth including, scoped to tokenization/formatting gains only.
- **Spec**: provisioning section gains `cudart64_12.dll`; environment section notes the .NET 10 SDK install; backend-interface note that `RuntimeLibraryOrder = [Cuda12]` + `LoadedLibrary` read-back is the 1.9.1-safe way to pin and prove the GPU runtime.
- Known risk unchanged from ticket 08: no timeout/watchdog on the backend interface.

### Assets

- Harness source + results + run logs: [research/whispernet-harness/](../research/whispernet-harness/) (`Program.cs`, `whispernet-harness.csproj`, `wer.py`, `results/*.json`, `results/*.log`)
- Working dir (build, models, wheels): `C:\Users\prate\AppData\Local\Temp\opencode\stt-whispernet\`
- Clips/references: ticket 10's `C:\Users\prate\AppData\Local\Temp\opencode\stt-measure\` (unchanged, reused)
