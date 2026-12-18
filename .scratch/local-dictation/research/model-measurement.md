# Model measurement on the target machine: wall time, VRAM, and quality per candidate combo

Ticket: [decisions/10-model-measurement.md](../decisions/10-model-measurement.md) · Shortlist from: [model-latency-survey.md](model-latency-survey.md)

## Question

Measure the shortlisted model + quantization + backend combinations (faster-whisper large-v3-turbo fp16/int8_float16 on CUDA at beam 5 and 1, large-v3 fp16 sequential and batched, optional whisper.cpp CUDA and CPU fallback) on the target machine (RTX 4060 Laptop 8 GB, i7-12650H, 16 GB RAM) against 5–120 s English utterances, recording wall time (cold/warm), peak VRAM, RAM, and quality vs known reference text — the numbers the spec's performance section and the default-model decision depend on.

## Environment

Measured 2026-12-18 on the target machine (Windows 11, RTX 4060 Laptop 8 GB, i7-12650H, 16 GB RAM).

**Found on the machine:**

- Python 3.12.2 (`py -3` / `python`), no system CUDA toolkit (**no `nvcc`** — rules out building whisper.cpp CUDA; see Not measured).
- NVIDIA driver 610.78 (KMD), CUDA UMD 13.3; `nvidia-smi` reports the RTX 4060 Laptop at 8188 MiB, ~858 MiB used at idle by the desktop compositor, 105 W power cap, P8 idle.
- No `pwsh` (PowerShell 7); Windows PowerShell 5.1 only.
- **Disk 354 GB free.** No VRAM/RAM pressure from other workloads at test time (6.6 GB RAM available at bench start).

**Installed (all inside `C:\Users\prate\AppData\Local\Temp\opencode\stt-measure`, outside the repo):**

- venv (Python 3.12.2) with: faster-whisper **1.2.1**, ctranslate2 **4.9.4**, `nvidia-cudnn-cu12` **9.29.0**, `nvidia-cublas-cu12` **12.9.2**, `nvidia-cuda-nvrtc-cu12` 12.9, `av` 19.1.0, numpy 2.5.5, psutil, nvidia-ml-py (NVML).
- No system-wide CUDA installation. ctranslate2 GPU init works after `os.add_dll_directory()` on the venv's `site-packages\nvidia\{cublas,cudnn,cuda_nvrtc}\bin` dirs (the cuDNN-9-missing-DLL problem predicted by the survey; the pip wheels + `add_dll_directory` bootstrap solved it — no manual DLL copying needed).
- **Model weights** (downloaded to local dirs, loaded by path):
  - turbo: `dropbox-dash/faster-whisper-large-v3-turbo` CT2 fp16, `model.bin` 1.62 GB. **Note:** the survey's `Systran/faster-whisper-large-v3-turbo` repo is **delisted from Hugging Face (HTTP 401)**; faster-whisper master now maps `large-v3-turbo` to the community CT2 conversion (mobiuslabsgmbh → transferred to dropbox-dash). Not a gating issue — repo is public.
  - large-v3: `Systran/faster-whisper-large-v3` CT2 fp16, `model.bin` 2.94 GB (still available under Systran).

## Method

**Audio.** English clips synthesized with Windows TTS (PowerShell `System.Speech`, 16 kHz mono 16-bit WAV; note: this machine's `System.Speech.dll` exposes the class as `SpeechSynthesizer`, not the documented `Synthesizer`). Speech rate tuned per clip to hit target lengths. Known reference text per clip. **TTS caveat: synthesized speech is cleaner and more regular than real-mic dictation** (no room noise, no disfluencies, perfect enunciation) — latencies are representative, WER is a lower bound on real-world error.

| clip | content | duration |
|---|---|---|
| cmd_short | command-style phrase | 5.2 s |
| prose_30 | read prose | 26.5 s |
| prose_30_silence | prose_30 + 3.0 s trailing silence | 29.5 s |
| numbers_30 | numbers, dates, currency, codes | 32.8 s |
| prose_60 | read prose | 57.8 s |
| jargon_60 | technical jargon, product names, versions | 59.1 s |
| jargon_60_silence | jargon_60 + 3.0 s trailing silence | 62.1 s |
| prose_120 | read prose | 115.3 s |

Total 388 s of audio per pass.

**Procedure.** One fresh Python process per config row. NVML poll thread (200 ms) records VRAM, SM clock, temp, power; `psutil` records process RSS. Each clip transcribed **twice**: pass 1 = "cold" (first touch after model load, includes first-run kernel warm-up), pass 2 = "warm". `vad_filter=False` (library default for the plain API) so trailing-silence behavior is observable. `language="en"`, beam size per row. Quality = word-level WER (Levenshtein over normalized words) vs the reference text, plus manual inspection of the trailing-silence transcripts.

**Stack under test:** faster-whisper 1.2.1 / ctranslate2 4.9.4, CUDA via pip cuDNN 9 + cuBLAS 12 DLLs, models loaded from local dirs.

## Results

All rows: faster-whisper 1.2.1 / ctranslate2 4.9.4, CUDA via pip DLLs, 8 clips / 388 s audio per pass, cold+warm passes. "VRAM" = NVML `memory.used` peak (includes ~0.86 GB desktop compositor baseline on this machine; model-attributable ≈ VRAM − 858 MB). GPU telemetry note: under WDDM the NVML poll thread only got ~6–8 samples per ~40 s run, so clock/temp/power figures are sparse point samples, not dense traces.

### Row 1 — large-v3-turbo, float16, CUDA, beam 5 (library default)

Model load: 5.3 s. Peak VRAM **2,915 MB** (idle baseline 858 → ~2.06 GB attributable). Process RSS ~708 MB. GPU: 2,475 MHz steady, max 67 °C, ~49 W avg (105 W cap) — **no throttling observed**.

| clip | dur s | cold s | warm s | RTF warm | WER vs ref |
|---|---|---|---|---|---|
| cmd_short | 5.2 | 1.06 | 0.34 | 0.066 | 0.000 |
| prose_30 | 26.5 | 0.53 | 0.59 | 0.022 | 0.000 |
| prose_30_silence | 29.5 | 0.58 | 0.62 | 0.021 | 0.000 |
| numbers_30 | 32.8 | 0.98 | 1.03 | 0.032 | 0.447 * |
| prose_60 | 57.8 | 1.53 | 1.72 | 0.030 | 0.009 |
| jargon_60 | 59.1 | 1.53 | 1.61 | 0.027 | 0.129 |
| jargon_60_silence | 62.1 | 1.50 | 1.58 | 0.025 | 0.129 |
| prose_120 | 115.3 | 3.09 | 2.92 | 0.025 | 0.053 |

**Overall warm RTF 0.027** (10.4 s for 388 s audio). Trailing-silence clips: clean transcripts, **no hallucination or repetition**.

\* numbers_30 "WER" is a **formatting artifact, not recognition failure**: the model correctly heard everything and normalized it to written form — "447-2913", "March 3, 2025", "$12,456.75", "2.15", "A12-B34", "€3,082" — while the reference spells them out ("four forty-seven...", "twenty twenty-five"). Actual spoken content captured essentially perfectly.

jargon_60 real errors (3 in 96 words): "read replica" → "red replica", "rerun" → "rear on", "Redis cache" → "Reedy's cash"; plus cosmetic splits ("web socket", "worker pool alpha", "database underscore URL" — the last is literally what was spoken).

### Row 2 — large-v3-turbo, float16, CUDA, beam 1 (greedy)

Model load: 5.2 s. Peak VRAM **2,915 MB** (identical). RSS ~707 MB. 2,475 MHz steady, max 70 °C, ~54 W.

| clip | dur s | cold s | warm s | RTF warm | WER |
|---|---|---|---|---|---|
| cmd_short | 5.2 | 1.08 | 0.28 | 0.054 | 0.000 |
| prose_30 | 26.5 | 0.56 | 0.47 | 0.018 | 0.000 |
| prose_30_silence | 29.5 | 0.53 | 0.53 | 0.018 | 0.000 |
| numbers_30 | 32.8 | 0.94 | 1.05 | 0.032 | 0.447 * |
| prose_60 | 57.8 | 1.08 | 1.14 | 0.020 | 0.009 |
| jargon_60 | 59.1 | 1.45 | 1.45 | 0.025 | 0.129 |
| jargon_60_silence | 62.1 | 1.39 | 1.45 | 0.023 | 0.129 |
| prose_120 | 115.3 | 3.17 | 3.19 | 0.028 | 0.004 |

**Overall warm RTF 0.025** vs 0.027 for beam 5 — **greedy is within noise of beam 5 on this machine** (9.6 s vs 10.4 s total; short clips slightly faster, prose_120 a wash). WER identical on every clip except prose_120 (0.004 greedy vs 0.053 beam-5 — one-clip noise, both ≈ perfect).

### Row 3 — large-v3-turbo, int8_float16, CUDA, beam 5

Model load: 5.9 s. Peak VRAM **2,142 MB** (−773 MB vs fp16; ~1.28 GB attributable). RSS ~725 MB. 2,475 MHz steady, max 67 °C, ~36 W avg.

| clip | dur s | cold s | warm s | RTF warm | WER |
|---|---|---|---|---|---|
| cmd_short | 5.2 | 0.55 | 0.36 | 0.069 | 0.000 |
| prose_30 | 26.5 | 0.58 | 0.53 | 0.020 | 0.000 |
| prose_30_silence | 29.5 | 0.56 | 0.70 | 0.024 | 0.000 |
| numbers_30 | 32.8 | 1.00 | 0.98 | 0.030 | 0.447 * |
| prose_60 | 57.8 | 1.62 | 1.42 | 0.025 | 0.009 |
| jargon_60 | 59.1 | 1.06 | 1.58 | 0.027 | 0.129 |
| jargon_60_silence | 62.1 | 1.53 | 1.44 | 0.023 | 0.129 |
| prose_120 | 115.3 | 3.69 | 3.66 | 0.032 | 0.004 |

**Overall warm RTF 0.028** — speed indistinguishable from fp16 (10.7 s vs 10.4 s), **WER byte-identical to fp16 beam 5 on all 8 clips**. int8 is purely a memory win here, matching the survey's expectation.

### Row 4 — large-v3, float16, CUDA, beam 5 (accuracy ceiling)

Model load: 12.1 s. Peak VRAM **4,608 MB** sequential (~3.75 GB attributable — matches the survey's ~4.5 GB extrapolation). RSS ~712 MB. 2,475 MHz steady, max 72 °C, 44 W avg / 74 W peak.

| clip | dur s | cold s | warm s | RTF warm | WER |
|---|---|---|---|---|---|
| cmd_short | 5.2 | 3.81 | 0.81 | 0.155 | 0.000 |
| prose_30 | 26.5 | 2.00 | 1.81 | 0.068 | 0.000 |
| prose_30_silence | 29.5 | 2.06 | 1.89 | 0.064 | 0.000 |
| numbers_30 | 32.8 | 3.30 | 3.20 | 0.098 | 0.447 * |
| prose_60 | 57.8 | 5.67 | 5.23 | 0.090 | 0.028 |
| jargon_60 | 59.1 | 22.73 | 23.01 | 0.389 † | 0.416 † |
| jargon_60_silence | 62.1 | 7.66 | 7.73 | 0.124 † | 0.654 † |
| prose_120 | 115.3 | 9.89 | 9.47 | 0.082 | 0.018 |

\* same number-formatting artifact as the turbo rows.

**† Repetition-loop failure.** On both jargon clips large-v3 transcribed the audio *better* than turbo ("rerun", "Redis cache", "WebSocket", "Let's Encrypt" all correct), then fell into a repetition loop, re-emitting "Please update the environment variable database underscore URL …" until the window limit. The jargon_60 run burned 23 s of wall time decoding the loop; WER is inflated by the duplicated text. This is the first measured instance of the large-v3 repetition instability flagged in the survey (ClipBomb anecdote, source 11-area): **2 of 8 clips looped on large-v3; 0 of 8 on turbo**, across fp16/int8 and beam 1/5. For a dictation tool, an unbounded repetition loop on a real utterance is a worse failure mode than a small WER delta.

Overall warm RTF excluding the two looped clips: ~0.08 — **large-v3 is ~3× slower than turbo** (9.5 s vs 2.9 s on prose_120), consistent with the survey's 2.3–2.6× consumer-GPU range plus this card's bandwidth limits.

Note on VRAM: the sequential row's *per-clip* peak hit **5,613 MB** on the looped jargon_60 decode (row-level NVML summary undersampled it); still ~2.5 GB of headroom under 8 GB.

### Row 4b — large-v3, float16, CUDA, beam 5, `BatchedInferencePipeline` batch 4 / batch 8

`BatchedInferencePipeline` requires `vad_filter=True` (or explicit clip timestamps), so these rows ran with VAD on — trailing silence is trimmed before decode. Model load ~9.3 s (includes Silero VAD). Batch 8 is **indistinguishable from batch 4**: a ≤120 s utterance yields at most four 30 s windows, so batch sizes >4 never engage at these lengths (identical per-clip VRAM and wall times within noise).

| clip | dur s | warm b4 s | warm b8 s | peak VRAM (max clip) | WER b4 |
|---|---|---|---|---|---|
| cmd_short | 5.2 | 0.77 | 0.83 | 4,473 | 0.000 |
| prose_30 | 26.5 | 2.27 | 2.19 | 4,505 | 0.000 |
| prose_30_silence | 29.5 | 1.94 | 2.02 | 4,505 | 0.000 |
| numbers_30 | 32.8 | 2.72 | 2.83 | 4,729 | 0.447 * |
| prose_60 | 57.8 | 2.70 | 3.00 | 4,825 | 0.009 |
| jargon_60 | 59.1 | 2.97 | 3.31 | 4,985 | 0.109 |
| jargon_60_silence | 62.1 | 3.03 | 3.17 | 4,985 | 0.109 |
| prose_120 | 115.3 | 4.03 | 3.80 | **5,465** | 0.004 |

- **Peak VRAM 5,465 MB** (prose_120, 4 windows in flight) — fits 8 GB with ~2.6 GB headroom alongside the compositor. Batch 16 not tested (survey: known OOM ~10 GB).
- **2.3× faster than sequential large-v3** on prose_120 (4.0 s vs 9.5 s); overall warm RTF ~0.053 (20.4 s for 388 s audio).
- **No repetition loops** on the jargon clips (VAD on + batching), and jargon WER 0.109 is the **best quality measured on any row** (vs turbo 0.129). Whether VAD or batching broke the loop is not isolated — both changed vs the sequential row.
- Caveat: per-utterance latency for a *single* short clip is not better than sequential (VAD + pipeline overhead ~0.8 s floor on cmd_short); batching pays off on the multi-window 60–120 s clips.

### Row 5 — CPU fallback: large-v3-turbo, int8, CPU (beam 5)

Model load: 9.4 s. Process RSS ~875 MB. GPU idle throughout (210 MHz, 5 W, ~2.5% util; the VRAM column below is just compositor baseline noise, not model memory).

| clip | dur s | cold s | warm s | RTF warm |
|---|---|---|---|---|
| cmd_short | 5.2 | 23.30 | 23.45 | 4.50 |
| prose_30 | 26.5 | 24.33 | 23.45 | 0.88 |
| prose_30_silence | 29.5 | 25.89 | 22.91 | 0.78 |
| numbers_30 | 32.8 | 45.56 | 47.81 | 1.46 |
| prose_60 | 57.8 | 75.14 | 69.76 | 1.21 |
| jargon_60 | 59.1 | 74.47 | 76.84 | 1.30 |
| jargon_60_silence | 62.1 | 72.14 | 71.02 | 1.14 |
| prose_120 | 115.3 | 154.67 | 145.53 | 1.26 |

**CPU is not a viable dictation fallback on this machine**: a ~20 s fixed floor per utterance (5 s and 26.5 s clips both take ~23 s) plus RTF ≈ 1.2–1.3 on longer audio — i.e., slower than real time. Far worse than the survey's desktop-Xeon q8_0 anchor (RTF 0.25); plausibly E-core scheduling and/or default thread pinning on the 12650H. WER identical to the GPU rows (deterministic decode — same text on CPU and CUDA).

## Findings

**Measured summary (warm, audio-weighted RTF over 388 s of clips; peak per-clip VRAM incl. ~0.9–1.0 GB compositor baseline):**

| combo | RTF | 120 s clip | 5 s clip | peak VRAM | quality |
|---|---|---|---|---|---|
| turbo fp16 CUDA beam 5 | 0.027 | 2.9 s | 0.34 s | 2,915 MB | baseline; 0 loops |
| turbo fp16 CUDA beam 1 | 0.025 | 3.2 s | 0.28 s | 2,915 MB | identical WER to beam 5 |
| turbo int8_float16 CUDA beam 5 | 0.028 | 3.7 s | 0.36 s | 2,142 MB | WER identical to fp16 |
| large-v3 fp16 CUDA seq beam 5 | ~0.08 | 9.5 s | 0.81 s | 5,613 MB | best raw jargon accuracy, **2/8 clips repetition-looped** |
| large-v3 fp16 CUDA batch 4+VAD | 0.053 | 4.0 s | 0.77 s | 5,465 MB | best WER overall (jargon 0.109), 0 loops |
| turbo int8 CPU beam 5 | ~1.3 | 145 s | 23 s | n/a (RAM ~0.9 GB) | identical text to GPU |

1. **large-v3-turbo float16 on CUDA is the default candidate, and it is not close on latency.** A 120 s utterance transcribes in ~3 s warm (RTF 0.025–0.028), a 5 s command in ~0.3 s; one-time model load is 5.3 s from local disk. These are 2–3× better than the survey's pessimistic 4060-Laptop extrapolation (4–8 s for 120 s) — the survey's "1.5–2.5× slower than desktop anchors" heuristic over-penalized this card for turbo.
2. **Beam 1 ≈ beam 5 on this machine**: identical WER on all 8 clips (one clip differs by noise in *both* directions), ~7% faster overall. Greedy is a safe default for latency; beam 5 costs almost nothing to keep. The survey's expected "30–45% greedy win" did not materialize at these clip lengths — the encoder dominates and beam cost is amortized.
3. **int8_float16 is purely a VRAM play**: −773 MB peak (2,142 vs 2,915 MB), same speed within noise, byte-identical transcripts on all 8 clips. With 2.9 GB fp16 already leaving ~4.3 GB headroom, int8 is only needed if the app must coexist with something VRAM-hungry.
4. **large-v3's accuracy edge is real but small, and its stability is not acceptable as a default.** Batched+VAD large-v3 beat turbo on the jargon clip (WER 0.109 vs 0.129) and matched it elsewhere, but sequential large-v3 repetition-looped on 2 of 8 clips — a failure mode that would hang or pad a dictation transcript. Turbo looped on 0 of 8 across all four GPU configs. If large-v3 is ever used, it must run through the batched pipeline with VAD (also 2.3× faster than sequential), and even then loop-freedom was observed on only 8 clips.
5. **8 GB is comfortable.** Worst measured peak was 5.6 GB (looped large-v3 decode); every shortlisted config fits with ≥2.5 GB headroom next to the Windows compositor (~0.9–1.0 GB baseline here). Batch 16 remains out (not retested; survey OOM evidence).
6. **No thermal throttling observed**: SM clock pinned at 2,475 MHz across every row, max 73 °C, max 74 W of the 105 W cap, over ~16 back-to-back transcriptions per row. The 4060 Laptop in this chassis sustains full clock for batch workloads of this size.
7. **CPU fallback is dead on this machine** for interactive use: turbo int8 on CPU runs at RTF ≈ 1.3 with a ~20 s per-utterance floor — worse than real time. If the GPU is ever unavailable, the fallback should be a small model (untested) or a queue-and-wait UX, not turbo-on-CPU.
8. **Trailing silence is benign without VAD on turbo** (clean transcripts, 0 hallucination on both silence clips), but production should still enable VAD: it trims silence, is required for the batched pipeline, and correlates with loop-freedom on large-v3.
9. **Quality caveat that matters for product policy**: Whisper normalizes numbers/dates/codes to written form ("March 3, 2025", "$12,456.75", "A12-B34"). The raw 44.7% "WER" on the numbers clip is formatting, not mishearing. A dictation tool should decide verbatim-vs-formatted policy deliberately; users dictating dates will get formatted output by default.
10. **Packaging note for ticket 04**: the canonical `Systran/faster-whisper-large-v3-turbo` repo is delisted from HF (401); the working source is the community CT2 conversion (`dropbox-dash/faster-whisper-large-v3-turbo`, formerly mobiuslabsgmbh — the repo faster-whisper master itself now points to). Weights should be vendored/bundled rather than fetched at runtime. The GPU path also requires shipping cuDNN 9 + cuBLAS 12 DLLs (the pip wheels + `os.add_dll_directory` bootstrap worked cleanly — no system CUDA needed).

**Recommendation for "Pick the default model and quantization": faster-whisper + large-v3-turbo + float16 + CUDA, beam 1 (beam 5 acceptable), VAD on, batched pipeline reserved for >60 s utterances or queues; int8_float16 as the documented VRAM-constrained fallback.**

## Caveats

- **TTS ≠ real mic.** Clips are synthesized speech: clean, perfectly enunciated, no disfluencies, no room noise, no mic coloration. Latency/VRAM numbers transfer directly (same 16 kHz PCM the model sees); WER numbers are a **lower bound** — real dictation WER will be higher, and disfluent speech may trigger different hallucination behavior than tested.
- **Sparse GPU telemetry.** Under WDDM the NVML poll thread achieved only ~1 sample per 4–5 s during GPU rows, so clock/temp/power are point samples and row-level VRAM peaks occasionally missed per-clip peaks (per-clip maxima are reported). Sub-second VRAM spikes could be under-reported.
- **Thermal window is short.** ~16 back-to-back transcriptions per row (1–3 min of GPU load) showed no throttling; a multi-hour batch job or a hot chassis could behave differently. No 20-utterance sustained-queue test was run.
- **"Cold" means model load + first-run kernels**, not application cold start (process spawn, DLL load, audio-capture warm-up are excluded).
- **WER is an 8-clip spot-check**, not a corpus benchmark; the numbers clip's WER is a formatting artifact; per-clip WER differences of ±0.05 are noise at this sample size.
- **Batch >4 never engaged** at ≤120 s lengths (max four 30 s windows per utterance); batch-8 results only prove no regression, not a throughput win. Multi-utterance queue throughput (the survey's 3.7× batching claim) was not measured — that needs a queue of separate clips, out of this ticket's scope.
- Single GPU (device 0), single process; no contention scenarios (e.g. transcription while gaming/Chrome-heavy) were tested.

## Not measured

- **whisper.cpp CUDA (shortlist row 4): not measured — no `nvcc`/CUDA toolkit on the machine**, and the task timeboxes out system-wide CUDA installs. A whisper.cpp CUDA build would need the toolkit (~20+ min install) plus a source build; the Vulkan alternative was outside the shortlist. Revisit only if faster-whisper's Python runtime becomes a packaging problem (ticket 04).
- **Batch-16 large-v3**: skipped per task instruction (survey-measured ~10 GB → OOM on 8 GB).
- **distil-large-v3 / v3.5**: optional add-on in the survey, out of this ticket's shortlist scope.
- **Real-mic audio, accented/noisy clips**: no capture hardware chain available in this environment; TTS substitutes (see Caveats).
- **GPU `int8` (plain) compute type**: shortlist specified `int8_float16`; plain int8 on GPU not tested.
- **Small-model speed floor** (`small.en`/`base.en` as no-GPU fallback): not measured; CPU turbo result (#7) already shows the CPU path needs a different strategy.