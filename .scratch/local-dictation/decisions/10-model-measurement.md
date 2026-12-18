# Measure candidate models on the target machine

Type: task
Status: resolved
Blocked by: 01, 02

## Question

Work, not decision: using the shortlist from the two surveys, run candidate model + quantization combinations on this machine (RTX 4060 Laptop 8 GB, i7-12650H, 16 GB RAM) against representative 30–120 s English utterances, and record time-to-transcribe, VRAM/RAM usage, and rough accuracy impressions per combination. AFK: an agent can drive the builds and runs. The answer records the measured numbers **Pick the default model and quantization** and the spec's performance section depend on.

## Answer

Measured on the target machine (faster-whisper 1.2.1 / ctranslate2 4.9.4, CUDA via pip cuDNN 9 + cuBLAS 12 DLLs, 8 TTS clips of 5–115 s with known reference text, cold+warm passes): **large-v3-turbo float16 CUDA runs at RTF 0.025–0.028 — a 120 s utterance transcribes in ~3 s warm, a 5 s command in ~0.3 s, model load 5.3 s — at 2,915 MB peak VRAM** (~0.9–1.0 GB of that is the Windows compositor baseline). Beam 1 measured identical to beam 5 (same WER on all clips, ~7% faster), and int8_float16 cut peak VRAM to 2,142 MB with byte-identical transcripts and no speed loss. Large-v3 fp16 was ~3× slower (9.5 s on 120 s, 5,613 MB peak) and **repetition-looped on 2 of 8 clips**; its batched+VAD variant was the quality leader (jargon WER 0.109 vs turbo's 0.129, no loops, 4.0 s on 120 s, 5,465 MB peak) but batch >4 never engages at ≤120 s lengths. No throttling anywhere (2,475 MHz pinned, ≤73 °C, ≤74 W of 105 W); CPU fallback is unusable (turbo int8 on CPU ≈ RTF 1.3 with a ~20 s floor). Recommended default: **faster-whisper + large-v3-turbo + float16 + CUDA, beam 1, VAD on** (batched pipeline for >60 s utterances/queues, int8_float16 as VRAM-constrained fallback); note the canonical Systran turbo repo is delisted from HF — vendor the community CT2 weights (dropbox-dash/mobiuslabsgmbh). Caveats: TTS audio (cleaner than real mic, so WER is a lower bound; numbers/dates get written-form normalization), sparse WDDM GPU telemetry, and whisper.cpp CUDA not measured (no nvcc; no system CUDA install per constraints). Full numbers, method, and per-clip tables: [../research/model-measurement.md](../research/model-measurement.md).