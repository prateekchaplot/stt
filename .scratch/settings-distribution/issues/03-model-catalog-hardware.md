# 03: Static Transcription Model catalog, hardware detection, and notices

**What to build:** The pinned Transcription Model catalog, hardware/runtime detection, fit/recommendation logic, and license/notices manifest used by **Models & Diagnostics**.

**Blocked by:** None (can start immediately)

**Status:** closed

- [x] Static catalog ships two validated entries (large-v3-turbo fp16, q8_0) with HTTPS URL, exact bytes, SHA-256, display name, peak VRAM, reference speed/load measurements labelled to reference machine/corpus, and accuracy with corpus or "not measured"; no remote fetch.
- [x] Catalog schema is extensible for later validated entries; adding an unvalidated entry fails catalog validation tests.
- [x] Hardware detector reports NVIDIA GPU name, total VRAM, free disk, runtime status; unsupported state when no NVIDIA GPU/CUDA runtime.
- [x] Ranking disables non-fitting Transcription Models (VRAM + disk) and recommends highest-measured-accuracy fitting Transcription Model (fp16 if fits, else q8_0); tests cover fit/no-fit/unsupported.
- [x] Third-party notices manifest covers OpenAI/whisper.cpp weights, Silero VAD, Whisper.net, whisper.cpp, .NET, CUDA EULA, cuDNN SLA with source links; exposed for Models & Diagnostics display.

## Comments

- Closed. Implemented in `9571131` (integrated into `feat/settings-distribution` via `87143ec`); coverage in `ModelCatalogTests`, `ModelRankingTests`, `HardwareDetectorTests`, `ThirdPartyNoticesTests`. Full suite green at integration tip `c2d39f7` (383 passed, 0 failed).
