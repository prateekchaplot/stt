# 07: Distribution packaging with bundled CUDA runtime and notices

**What to build:** The private early-release package: portable zip with self-contained win-x64 app, bundled version-matched CUDA/cuDNN runtime DLLs, license/notices files, and README updates.

**Blocked by:** 03 — Static Transcription Model catalog, hardware detection, and notices

**Status:** ready-for-agent

- [ ] Package script/publish output produces portable zip including app plus pinned CUDA/cuDNN runtime DLLs (`cudart64_12.dll`, `cublas64_12.dll`, `cublasLt64_12.dll`, cuDNN 9 runtime DLLs), no `nvcuda.dll`/driver.
- [ ] Package includes NVIDIA CUDA EULA / cuDNN SLA texts, `THIRD-PARTY-NOTICES` (OpenAI/whisper.cpp weights, Silero VAD, Whisper.net, whisper.cpp, .NET), and updated README (requirements: Windows 11 x64 + NVIDIA driver; unsigned SmartScreen/Smart App Control warning; manual update; private early release).
- [ ] `%LOCALAPPDATA%\stt\` data/Transcription Model/vocab/log paths survive replacing app folder; no installer/updater/telemetry added.
- [ ] Packaged build loads bundled CUDA runtime on a machine without system CUDA on `PATH`; dictation makes no network calls; network only when user starts provisioning download.
- [ ] README/spec links updated; v1 limitations note manual provisioning superseded for distributed build while public installer/signing/updates remain deferred.
