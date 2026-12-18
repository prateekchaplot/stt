# Survey model sizes, quantization, and latency data

Type: research
Status: resolved

## Question

What Whisper-class model sizes (tiny → large-v3, large-v3-turbo) and quantizations (fp16 / int8) are viable on an RTX 4060 Laptop (8 GB VRAM), i7-12650H, 16 GB RAM for batch-transcribing 30–120 s English utterances? Gather published VRAM footprints, real-time factors / time-to-transcribe, and accuracy (WER) deltas — especially for CTranslate2 (faster-whisper) and whisper.cpp/ggml backends. Surface the facts **Decide the implementation stack** and **Measure candidate models on the target machine** wait on.

## Answer

Every Whisper size from tiny through large-v3 fits in 8 GB VRAM with CTranslate2 or whisper.cpp when run sequentially: measured peaks on an 8 GB RTX 3070 Ti are ~4.5 GB for large-v2 fp16 and ~2.9 GB int8, with batched fp16 (batch 8) reaching ~6.1 GB — so large-v3-turbo (~2–3 GB expected) and even sequential large-v3 fp16 (~4.5 GB) are safe, while batched large-v3 approaches the ceiling and batch-16 (~10 GB) OOMs. large-v3-turbo runs ~2.3–2.6× faster than large-v3 on consumer GPUs at a cost of only ~0.3–0.5 WER points on English short-form (Open ASR Leaderboard; FLEURS 4.4% vs 4.1%), and OpenAI ships it as the English default; GPU int8 saves ~35% VRAM with speed parity and WER impact within published noise. All published wall-clock anchors come from desktop 3070 Ti/4070/4090 and datacenter cards, and the 4060 Laptop has ~0.4–0.6× their memory bandwidth, so expect ~1.5–2.5× slower times than those tables suggest — ticket 10's measurements are the source of truth. Recommended shortlist to measure: faster-whisper turbo fp16, turbo int8_float16, large-v3 fp16 (plus a batched-pipeline trial at batch 4/8), and whisper.cpp CUDA turbo f16/q8_0, against real-mic English clips at 5–10/30/60/120 s in single-utterance and queued-batch modes, recording wall time, peak VRAM, RAM, and WER vs reference text.

Findings: [research/model-latency-survey.md](../research/model-latency-survey.md)