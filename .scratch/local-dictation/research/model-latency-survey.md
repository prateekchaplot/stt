# Model latency survey: Whisper sizes, quantizations, and backends on an RTX 4060 Laptop (8 GB)

Ticket: [decisions/02-model-latency-survey.md](../decisions/02-model-latency-survey.md) · Resolved 2026-12-18.
Feeds: [04-stack-decision](../decisions/04-stack-decision.md) (grilling) and [10-model-measurement](../decisions/10-model-measurement.md) (benchmarks on the target machine).

## Question

What Whisper-class model sizes (tiny → large-v3, large-v3-turbo) and quantizations (fp16 / int8) are viable on an RTX 4060 Laptop (8 GB VRAM), i7-12650H, 16 GB RAM for batch-transcribing 30–120 s English utterances? Gather published VRAM footprints, real-time factors / time-to-transcribe, and accuracy (WER) deltas — especially for CTranslate2 (faster-whisper) and whisper.cpp/ggml backends — and propose a shortlist of 2–4 model+quantization+backend combinations worth measuring on the target machine.

Target machine (fact, from map.md): Windows 11 Home, NVIDIA RTX 4060 Laptop 8 GB VRAM, Intel i7-12650H, 16 GB RAM.

## Sources

Primary sources (engine repos, official docs, model cards):

1. **openai/whisper README** (current master) — model table: parameters, approximate VRAM for the reference PyTorch implementation, relative speed measured on an A100. https://github.com/openai/whisper
2. **SYSTRAN/faster-whisper README** (current master; benchmark table pinned to faster-whisper v1.1.0, openai/whisper v20240930, whisper.cpp v1.7.2, transformers v4.46.3 — i.e., late-2024 measurements) — GPU + CPU benchmark tables, CUDA 12 / cuDNN 9 requirements, batched-inference pipeline. https://github.com/SYSTRAN/faster-whisper
3. **ggml-org/whisper.cpp README** (current master) — memory/disk table, integer quantization, CUDA/Vulkan build flags, Silero VAD, whisper-bench tool, Windows (MSVC/MinGW) support. https://github.com/ggerganov/whisper.cpp
4. **CTranslate2 quantization docs (v4.9)** — supported compute types, per-GPU compute-capability fallback tables, "little to no degradation in accuracy" claim for quantization. https://opennmt.net/CTranslate2/quantization.html
5. **HF model card `openai/whisper-large-v3-turbo`** — 809M params, decoder pruned 32→4 layers, "way faster, at the expense of a minor quality degradation", chunked-vs-sequential long-form guidance. https://huggingface.co/openai/whisper-large-v3-turbo
6. **HF model card `distil-whisper/distil-large-v3`** — 756M params, English-only, 6.3× faster than large-v3, within 1% WER of large-v3 (sequential long-form). https://huggingface.co/distil-whisper/distil-large-v3
7. **Notebookcheck RTX 4060 Laptop GPU review (2023-02-21) and comparison pages** — 105W RTX 4060 Laptop ≈ RTX 3070 Ti Laptop class, ~33% faster than RTX 3060 Laptop; Time Spy Graphics avg ≈ 9,943 vs desktop RTX 3060 Ti ≈ 10,552. https://www.notebookcheck.net/NVIDIA-GeForce-RTX-4060-Laptop-GPU-Benchmarks-and-Specs.675692.0.html
8. **nanoreview RTX 4060 Laptop vs RTX 3060 Ti** — memory bandwidth 256 GB/s (4060 Laptop) vs 448 GB/s (3060 Ti desktop). https://nanoreview.net/en/gpu-compare/geforce-rtx-4060-mobile-vs-geforce-rtx-3060-ti

Benchmarks with stated methodology (secondary but measured; hardware differs from target — see comparability warning):

9. **x2q.net "Whisper backend shootout" (2026-06-10)** — RTX 4070 Ti 12 GB, i5-13400F, faster-whisper 1.2.1 / CTranslate2 4.8.0, Danish telephony audio, RTF + WER. https://www.x2q.net/post/whisper-backend-shootout/
10. **ComputingForGeeks whisper.cpp CPU-vs-CUDA benchmark (2026-12-09)** — RTX 4090 + Xeon Platinum 8481C, 600 s English audiobook, beam 5, per-model wall time / RTF / peak VRAM, greedy-vs-beam. https://computingforgeeks.com/whisper-cpp-linux-cuda
11. **mypcrig.com whisper benchmark (2026)** — RTX 4070 12 GB (WSL2) + Mac mini M4, 8.6 min English audio, whisper.cpp vs faster-whisper fp16 vs batch-16, VRAM max and increment. (Internal publish/measurement dates are inconsistent in the archived copy; treated as 2026.) https://mypcrig.com/blog/whisper-transcription-benchmark-2026/
12. **oinf.org/stt (measured through 2026-12-03)** — large-v3-turbo on RTX 3090: vLLM FP16 vs FP16-CT2 vs INT8-CT2, RTF, latency, card use; WER on AMI/VoxPopuli/Earnings-22 (single run per quant, datasets not pinned → noisy). https://oinf.org/stt/whisper-large-v3-turbo/rtx-3090
13. **RunPod "Best GPU for Whisper" (2026-09-18)** — large-v3-turbo int8 (faster-whisper) across 23 GPUs: peak VRAM 1.1–1.8 GB, realtime factors 27–58×. https://www.runpod.io/articles/guides/best-gpu-for-whisper
14. **GigaGPU RTX 4090 Whisper benchmark (2026-05-04)** — per-model VRAM/RTF table; methodology thin, int8-vs-fp16 speed claim inconsistent with other sources → used only as a weak corroborator. https://gigagpu.com/rtx-4090-24gb-whisper-benchmark

WER references:

15. **Open ASR Leaderboard snapshots** via three secondary writeups with different snapshot dates: SuprFlow (2026-10-01, leaderboard 2026-09-25), blablascribe (2026-11-29, leaderboard 2026-11-06), FluidVox/Amical (2026-12-06). Numbers drift between snapshots; quoted as ranges.
16. **FLEURS English WER** compiled by sablate.com (2026-11-10) citing OpenAI's own sources (whisper README per-language chart, openai/whisper discussion #2363 for turbo, Whisper paper appendix). https://sablate.com/blog/whisper-supported-languages

Aggregator blogs (localaimaster, NexGPU, ai-hardware-zukan, eurokommerz, biegao) were used **only** to corroborate weight-file sizes and OpenAI's VRAM guidance, not as benchmark sources.

**Comparability warning:** no published Whisper benchmark in this survey was run on an RTX 4060 Laptop or any laptop GPU. Anchors are desktop RTX 3070 Ti / 4070 / 4090 / 3090 and datacenter cards (A100, A10G, L4). The 4060 Laptop has ~256 GB/s memory bandwidth vs 448 GB/s (desktop 3060 Ti), 608 GB/s (3070 Ti), ~500 GB/s (4070/4070 Ti) — and Whisper decoding is memory-bandwidth-bound. **Numbers from different GPUs are not directly comparable; treat all wall-clock figures below as anchors to be re-measured in ticket 10.**

## Findings

### 1. Model lineup and footprints

openai/whisper README (primary, source 1). "Required VRAM" is for the **reference PyTorch implementation** and is approximate; relative speed measured on an A100 transcribing English:

| Size | Params | English-only | Required VRAM (ref. impl.) | Relative speed (A100) |
|---|---|---|---|---|
| tiny | 39 M | tiny.en | ~1 GB | ~10× |
| base | 74 M | base.en | ~1 GB | ~7× |
| small | 244 M | small.en | ~2 GB | ~4× |
| medium | 769 M | medium.en | ~5 GB | ~2× |
| large (v1–v3) | 1550 M | — | ~10 GB | 1× |
| turbo (large-v3-turbo) | 809 M | — | ~6 GB | ~8× |

- turbo = large-v3 with decoder layers cut 32 → 4 (encoder untouched); "way faster, at the expense of a minor quality degradation" (source 5). Not trained for the translation task — irrelevant here (English-only dictation).
- The ~10 GB / ~6 GB figures are PyTorch-implementation guidance, not hard limits; optimized runtimes (CTranslate2, ggml) need substantially less (see §2).

Weight-file sizes (derived from params × dtype; corroborated by aggregator writeups and measured disk sizes):

| Model | fp16 weights | int8 weights | whisper.cpp ggml f16 (disk) |
|---|---|---|---|
| large-v3 | ~3.09 GB | ~1.55 GB | ~2.9 GB (source 3 memory table: 2.9 GiB, ~3.9 GB RAM on CPU) |
| large-v3-turbo | ~1.62 GB | ~0.81 GB | ~1.6 GB (source 10) |
| medium | ~1.53 GB | ~0.77 GB | 1.5 GiB, ~2.1 GB RAM (source 3) |
| small | ~0.48 GB | ~0.24 GB | 466 MiB, ~852 MB RAM (source 3) |
| base | ~0.15 GB | ~0.07 GB | 142 MiB, ~388 MB RAM (source 3) |
| tiny | ~0.08 GB | ~0.04 GB | 75 MiB, ~273 MB RAM (source 3) |

whisper.cpp integer quantization (source 3): q5_0 / q5_1 / q8_0 etc. shrink files roughly 40–65% (large-v3 2.9 GB → q8_0 1.6 GB → q5_0 1.1 GB; turbo 1.6 GB → q8_0 834 MB → q5_0 548 MB, per source 10).

CTranslate2 quantization (source 4): `int8` quantizes embedding/linear-layer weights (Wu et al. 2016 symmetric per-row scaling); ~4× smaller on disk with "little to no degradation in accuracy". On NVIDIA GPUs with compute capability ≥ 8.0 (RTX 4060 Laptop is Ada, CC 8.9) the natively optimized types are `float16`, `bfloat16`, `int8_float16`, `int8_bfloat16`, and `int8` (CC ≥ 7.0); `int16` is not optimized on GPU (falls back to float16). faster-whisper exposes these as `compute_type`.

### 2. VRAM on 8 GB-class cards (the decisive constraint)

**Measured, faster-whisper README (source 2), large-v2, 13 min audio, beam 5, CUDA 12.4, RTX 3070 Ti 8 GB (desktop):**

| Implementation | Precision | Time | VRAM |
|---|---|---|---|
| openai/whisper | fp16 | 2m23s | 4,708 MB |
| whisper.cpp (Flash Attention) | fp16 | 1m05s | 4,127 MB |
| transformers (SDPA) | fp16 | 1m52s | 4,960 MB (OOM for batch > 1) |
| faster-whisper | fp16 | 1m03s | 4,525 MB |
| faster-whisper (batch_size=8) | fp16 | 17s | 6,090 MB |
| faster-whisper | int8 | 59s | 2,926 MB |
| faster-whisper (batch_size=8) | int8 | 16s | 4,500 MB |

Derived constant: measured peak − weight size ≈ **~1.4 GB runtime overhead** regardless of precision (4,525 − 3,100 ≈ 1,425; 2,926 − 1,550 ≈ 1,376). This overhead is CUDA context + encoder activations + beam-search state.

**Measured on other cards (corroborating):**

- RTX 4070 12 GB (source 11), 8.6 min English audio, peak VRAM (increment over idle in parentheses): whisper.cpp large-v3 4,636 MiB (+4,159); faster-whisper fp16 large-v3 5,791 MiB (+5,387); **faster-whisper fp16 batch-16 large-v3 10,111 MiB (+9,707) → would OOM an 8 GB card**; whisper.cpp turbo 2,534 MiB (+2,057); faster-whisper fp16 turbo 2,719 MiB (+2,315); faster-whisper fp16 batch-16 turbo 4,767 MiB (+4,363).
- large-v3-turbo int8 (source 13, faster-whisper, 23 GPUs): peak VRAM 1.1–1.8 GB everywhere.
- large-v3-turbo on RTX 3090 (source 12): FP16-CT2 2.3 GB card use, INT8-CT2 1.3 GB (vLLM FP16's 23.4 GB is a reservation, not a need).
- RTX 4090 (source 10, whisper.cpp, 600 s audio, peak VRAM): base.en 818 MiB; small 1,280 MiB; large-v3 f16 4,426 / q8_0 3,040 / q5_0 2,492 MiB; turbo f16 2,324 / q8_0 1,594 / q5_0 1,308 MiB. (VRAM footprint is roughly card-independent; wall time is not.)

**Extrapolated estimates for the RTX 4060 Laptop 8 GB** (weights + ~1.4 GB overhead; my derivation, not measured — ticket 10 verifies):

| Config | Expected peak VRAM | Fits 8 GB? |
|---|---|---|
| large-v3 fp16 (sequential) | ~4.5 GB | Yes, comfortably |
| large-v3 int8_float16 | ~3.0 GB | Yes |
| large-v3 fp16, batch 8 | ~6.1 GB (3070 Ti measured) | Tight — WDDM desktop compositor takes ~0.3–1 GB; probably fits, verify |
| large-v3 fp16, batch 16 | ~10 GB (4070 measured) | **No — OOM** |
| turbo fp16 | ~3.0 GB | Yes |
| turbo int8 | ~2.2 GB | Yes, plenty of headroom |
| medium fp16 | ~2.9 GB | Yes |
| small / base / tiny fp16 | ~1.9 / ~1.6 / ~1.5 GB | Yes |

Note: on an 8 GB card the practical ceiling is batched large-v3; everything sequential fits. Turbo batch-8/16 (~4.5–4.8 GB) also fits.

### 3. Speed (real-time factors and time-to-transcribe)

RTF = transcription time ÷ audio duration (lower is better). **All rows are different hardware; do not compare across rows.**

| Source / hardware | Config | RTF | Notes |
|---|---|---|---|
| fw README (source 2), RTX 3070 Ti | large-v2 fp16, beam 5 | ~0.081 (63s/13min) | 4,525 MB |
| fw README (source 2), RTX 3070 Ti | large-v2 int8, beam 5 | ~0.076 (59s) | speed ≈ fp16, −35% VRAM |
| fw README (source 2), RTX 3070 Ti | large-v2 fp16 batch 8 | ~0.022 (17s) | batching ≈ 3.7× throughput |
| fw README (source 2), RTX 3070 Ti | whisper.cpp fp16 | ~0.083 (65s) | comparable to fw fp16 |
| x2q (source 9), RTX 4070 Ti | fw turbo CUDA | 0.018 (56×) | fastest overall in that test |
| x2q (source 9), RTX 4070 Ti | fw large-v3 CUDA | 0.043 (23×) | turbo ≈ 2.4× faster than large-v3 |
| x2q (source 9), RTX 4070 Ti | whisper.cpp turbo CUDA | 0.025 (40×) | |
| x2q (source 9), RTX 4070 Ti | whisper.cpp large-v3 CUDA | 0.067 (15×) | |
| ComputingForGeeks (source 10), RTX 4090 | whisper.cpp turbo f16, beam 5 | 0.017 (9.9s/600s) | greedy: 5.5s → 0.009 |
| ComputingForGeeks (source 10), RTX 4090 | whisper.cpp large-v3 f16, beam 5 | 0.039 (23.4s) | greedy: 15.7s → 0.026 (33% faster) |
| ComputingForGeeks (source 10), Xeon 8481C | whisper.cpp turbo q8_0 CPU | 0.245 | best CPU row; q5_0 was *slower* than f16 on CPU (trap) |
| mypcrig (source 11), RTX 4070 | whisper.cpp turbo | 0.0197 | + fw fp16 turbo 0.016; fw batch-16 turbo 0.0059 |
| mypcrig (source 11), RTX 4070 | whisper.cpp / fw large-v3 | 0.096 / 0.092 | fw batch-16 large-v3 0.0114 but 10.1 GB VRAM |
| OpenAI README (source 1), A100 | turbo vs large | ~8× | relative-speed column; datacenter anchor |
| Open ASR Leaderboard RTFx (source 15) | large-v3 ~470 vs turbo ~797 | — | A100 batch-64 harness; different metric, same ordering |

Key speed facts:

- **turbo is ~2.3–2.6× faster than large-v3** on consumer GPUs in matched tests (sources 9, 10); up to ~5.5× in one harness (source 11) and ~8× on A100 (source 1) — the spread comes from beam search, decode length, and harness. OpenAI's own framing: turbo is "way faster" with minor quality loss (source 5).
- **GPU int8 ≈ fp16 in speed** (59s vs 63s on the 3070 Ti, source 2). int8's win is memory, not time. (One outlier — source 14, RTX 4090 — claims int8 ~1.8× faster; methodology unstated, contradicts source 2; disregarded.)
- **Batching is faster-whisper's throughput lever**: batch-8 cut 13-min transcription 63s → 17s on the 3070 Ti (source 2). `BatchedInferencePipeline` is a drop-in replacement and enables the VAD filter by default. whisper.cpp is single-stream (no batched pipeline).
- **Greedy beats beam 5 by 33–46% on GPU** (source 10, RTX 4090); faster-whisper defaults to beam 5, openai/whisper defaults to beam 1 — always compare like-for-like (source 2 explicitly warns about this).
- **CPU fallback is real**: whisper.cpp turbo q8_0 ran at RTF ~0.25 on a desktop Xeon (source 10); faster-whisper CPU table (source 2, i7-12700K): small model int8 1m42s and batch-8 int8 51s for 13 min audio. A laptop i7-12650H will be slower than both anchors, but short (30–120 s) utterances should still land in the seconds range on CPU — worth measuring as a no-GPU fallback.
- Suspicious row excluded: source 9 reports whisper.cpp turbo *CPU* at RTF 0.026 (39×), contradicting every other CPU measurement (RTF ≥ 0.2). Treated as an error in that writeup.

**Translation to the target machine (estimate, not measured):** the 4060 Laptop is roughly RTX 3060 Ti-desktop-class in compute (Time Spy Graphics ~9,943 vs ~10,552, source 7) but at ~256 GB/s bandwidth vs 448–608 GB/s on the desktop anchors (source 8). Since Whisper decoding is bandwidth-bound, expect wall times **~1.5–2.5× slower than the 3070 Ti/4070 rows above**. Rough expectations for a 120 s utterance (4 × 30 s windows): large-v3 fp16 ≈ 15–25 s; turbo fp16 ≈ 4–8 s; turbo int8 similar; batched runs faster per-utterance at higher VRAM. **Ticket 10 replaces these estimates with measurements.**

### 4. Accuracy (WER deltas)

**turbo vs large-v3 (English):**

- FLEURS English (OpenAI's own numbers, source 16): large-v3 **4.1%**, turbo **4.4%**, small 6.1%, tiny 12.4%.
- Open ASR Leaderboard English short-form averages (source 15, snapshots drift): large-v3 7.44–8.24% vs turbo 7.83–8.75% → **turbo costs ~0.3–0.5 WER points on English short-form**. Per-dataset gaps vary: small on LibriSpeech/AMI/GigaSpeech (+0.1–0.3), larger on VoxPopuli (+2.5 to +5 depending on snapshot) and on non-English languages (multilingual avg 8.19 vs 10.57, source 15).
- One secondary single-file test (ClipBomb, M4 Mac, 2026-11-18) measured turbo 2.5% vs large-v3 9.7% WER on one 8.6-min file — but large-v3 hit a repetition loop on that file; single-file WER is noise, noted only as an illustration of turbo's stability.
- Net: for English dictation, turbo's accuracy penalty is small and OpenAI itself ships turbo as the CLI default for English (source 1).

**Quantization WER impact:**

- CTranslate2 docs (source 4): quantization has "little to no degradation in accuracy"; faster-whisper README (source 2): "same accuracy" while using less memory.
- Measured (source 12, RTX 3090, single run per quant, unpinned datasets → noisy): large-v3-turbo mean WER over AMI/VoxPopuli/Earnings-22 — FP16 9.4 ± 1.1, FP16-CT2 7.9 ± 1.1, INT8-CT2 8.5 ± 0.9. Deltas are within confidence intervals; **no reliable WER penalty for int8 is established in published data**, but neither is proof of zero penalty on dictation audio.
- whisper.cpp q5/q8: no primary quantified WER claim found; widely used, and source 10 confirms q5_0/q8_0 change speed/size but did not measure WER.

**Small models (for completeness):** FLEURS English (source 16): small 6.1%, tiny 12.4% vs large-v3 4.1% — a 2–8 point penalty. English-only `.en` variants help most at tiny/base (source 1). medium is not in that table; secondary impressions (source 11-area writeups) put small ≈ medium on clean speech. For a dictation tool where every utterance is inserted into the user's documents, the small-model WER penalty is probably not acceptable as a default, but they are free to measure as speed fallbacks.

**distil-large-v3 (out of ticket scope, flagged as an option):** English-only, 756M params, **6.3× faster than large-v3**, within 1% WER of large-v3 on sequential long-form and 1.5% on OOD short-form (source 6, primary). Runs in faster-whisper and whisper.cpp (ggml weights exist). A `distil-large-v3.5` successor is referenced on the card. If English-only speed matters more than multilingual robustness, this deserves a slot in ticket 10.

### 5. Windows / backend practicalities (relevant to ticket 04)

- **faster-whisper / CTranslate2**: Windows x86-64 wheels support GPU (source 4 installation page); requires **CUDA 12 + cuDNN 9** for current ctranslate2 (≥ 4.5); on Windows the cuDNN/cuBLAS DLLs must be installed manually or taken from Purfview's whisper-standalone-win bundle (source 2). Models auto-download from HF on first run (~3.1 GB for large-v3 fp16, ~1.6 GB for turbo). Python dependency; PyInstaller-packaging is ticket 04's problem, not this survey's.
- **whisper.cpp**: builds on Windows with MSVC/MinGW (source 3); CUDA via `cmake -DGGML_CUDA=1` (needs a local CUDA toolkit build — release binaries are CPU-only); Vulkan as an alternative GPU path; Silero VAD built in (`--vad`); single self-contained exe, C API, no Python runtime.
- Both are offline-first: models are local files, no network at inference time.
- VAD matters for dictation: faster-whisper enables `vad_filter` by default in batched mode; trailing silence in a captured utterance otherwise gets transcribed (hallucination/repetition risk — see open questions).

## Recommended measurement shortlist

For ticket 10 (measure candidates on the target machine). Four combinations, two backends:

1. **faster-whisper + large-v3-turbo + `float16`** (CUDA) — the presumed default. Expect ~3 GB peak, lowest-latency high-accuracy option. Measure beam 5 (library default) and beam 1 (greedy; expect 30–45% faster).
2. **faster-whisper + large-v3-turbo + `int8_float16`** (CUDA) — the VRAM-headroom variant. Expect ~2.2 GB peak. Check for any WER/quality regression on real dictation audio vs row 1.
3. **faster-whisper + large-v3 + `float16`** (CUDA) — the accuracy ceiling. Expect ~4.5 GB peak sequential. Additionally trial `BatchedInferencePipeline` with batch_size 4 and 8 to see whether batching fits in 8 GB alongside the Windows desktop compositor (3070 Ti measured 6.1 GB at batch 8; batch 16 OOMs at ~10 GB).
4. **whisper.cpp (CUDA build) + large-v3-turbo**, f16 first, then q8_0 — the native-backend cross-check. Expect ~2.3–2.6 GB (f16) / ~1.6 GB (q8_0). No batching; measure single-utterance latency and sustained queue throughput.

Optional add-ons if time permits: `distil-large-v3` (fp16, faster-whisper) as an English-only speed candidate; `small.en`/`base.en` as speed-floor references; a CPU-only run of row 1 (`device="cpu"`, `int8`) to size the no-GPU fallback.

**Utterances and lengths to measure:**

- Lengths: ~5–10 s (latency floor), 30 s, 60 s, 120 s — spanning the spec's 30–120 s batch window plus the short-utterance case.
- Content: **real microphone-captured English** through the actual capture chain (not just clean datasets): (a) read prose, (b) command-style short phrases, (c) technical vocabulary / code-switching (names, jargon, alphanumeric strings), (d) numbers and dates, (e) one accented or slightly noisy clip if available. Include trailing silence in some clips to exercise VAD.
- Two modes: **single-utterance latency** (hotkey-stop → text, cold start with model load, and warm) and **batch throughput** (queue of 10–20 utterances, 30–120 s mixed).

**Metrics to record per combination:** wall time to transcript (cold and warm), peak VRAM (nvidia-smi / NVML), system RAM, quality spot-check vs reference transcripts on ~10 clips (WER or manual diff), hallucination/repetition observations, and behavior over ~20 back-to-back runs (laptop thermal throttling).

## Implications

- **8 GB VRAM is not a blocker.** Every model from tiny through large-v3 fits with CTranslate2 or ggml when run sequentially: measured 8 GB-card peaks are ~4.5 GB (large-v2 fp16) and ~2.9 GB (int8); turbo lands ~2–3 GB. Only *batched* large-v3 fp16 (batch ≥ 8) pushes toward the 8 GB ceiling, and batch-16 large-v3 (~10 GB) is out.
- **large-v3-turbo is the strongest default candidate**: ~2.3–2.6× faster than large-v3 on consumer GPUs, ~0.3–0.5 WER points worse on English short-form, and OpenAI itself defaults English transcription to it. For a toggle-dictation tool where perceived latency after stop matters, this trade looks favorable — but the final call belongs to ticket 04/11 with ticket 10 numbers.
- **GPU int8 is a memory play, not a speed play** (59s vs 63s on the 3070 Ti), with WER impact within published noise. Its value here is headroom for batching and coexisting with the desktop compositor, not latency.
- **Backend shape matters more than model shape for the stack decision**: faster-whisper brings `BatchedInferencePipeline` (measured 3.7× throughput win) and trivial Python scripting, at the cost of a Python runtime + CUDA 12/cuDNN 9 DLL management on Windows; whisper.cpp brings a single self-contained exe, lower VRAM, built-in VAD, and no Python, but no batched inference. Both run offline.
- **A CPU fallback is viable** for short utterances (whisper.cpp turbo q8_0 ≈ RTF 0.25 on a desktop Xeon; faster-whisper CPU int8 similar class), which de-risks GPU-busy or driver-failure scenarios.
- **All published wall-clock numbers come from other GPUs**; the 4060 Laptop is bandwidth-limited relative to the desktop anchors, so ticket 10's measurements — not this survey's tables — are the source of truth for the spec's performance section.

## Open questions

1. **What is this laptop's 4060 TGP?** OEM configs range ~35–115 W; sustained clocks (and thus wall time) vary materially. Ticket 10 should record clocks/power during runs.
2. **How much VRAM does the Windows desktop compositor (WDDM) consume on this machine?** Determines real headroom for batched large-v3 (3070 Ti measured 6.1 GB at batch 8).
3. **WER on the user's own dictation audio** — leaderboard/FLEURS numbers are not dictation audio. Hallucination behavior on trailing silence, domain vocabulary, and number formatting need a local eval (ticket 10 spot-checks; "accuracy validation approach" is a listed not-yet-specified item in map.md).
4. **Is distil-large-v3 / v3.5 in scope?** English-only, ~6× faster than large-v3, within ~1% WER — outside this ticket's tiny→turbo scope but cheap to add to ticket 10; the map's English-only scoping makes it a legitimate candidate.
5. **Does the whisper.cpp CUDA build work on this machine's toolchain?** Compute capability 8.9 is supported by current ggml-CUDA, but a Windows + CUDA 12 build should be smoke-tested before committing to it as a backend option.
6. **Beam size policy**: faster-whisper defaults to beam 5; greedy is 33–46% faster on GPU. Decide after ticket 10 measures the quality/speed delta on real clips.
7. **large-v2 vs large-v3**: some community reports (cited by aggregator writeups, not primary) claim v2 is steadier on certain audio; turbo is large-v3-based, so this only matters if the accuracy-ceiling row (large-v3) regresses on the user's audio.
8. **Sustained-load behavior**: laptop GPUs throttle; single-utterance benchmarks may overstate batch-run speed. Ticket 10 should measure a 20-utterance queue, not just single shots.