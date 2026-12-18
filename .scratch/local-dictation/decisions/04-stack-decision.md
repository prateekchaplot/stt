# Decide the implementation stack

Type: grilling
Status: resolved
Blocked by: 01, 02

## Question

Given the engine survey and the model/latency data, which implementation stack should the spec target — language/runtime, STT library, VAD, microphone capture, input injection approach, and packaging for personal use on Windows 11? Resolve in a grilling session; the decision and its rationale are recorded here.

## Answer

Stack: **C# / .NET 10 (LTS) + Whisper.net** — whisper.cpp core via NuGet runtime packages, built-in silero VAD, NAudio WASAPI capture, WinForms tray shell, self-contained single-directory publish. **Conditional on verification**: ticket 13 re-runs ticket 10's clip suite against Whisper.net's CUDA path on this machine; if RTF misses the ~0.03 class or accuracy degrades badly, fall back to the measured Python/faster-whisper path.

Decisions:

1. **Runtime**: .NET 10 SDK (current LTS; .NET 8 LTS ended Nov 2026). `dotnet publish -r win-x64 --self-contained`, single-directory output to a fixed personal folder. Smart App Control may flag the unsigned local build — a one-time setting if it bites.
2. **STT**: Whisper.net (MIT) wrapping whisper.cpp; large-v3-turbo GGUF weights — artifact repo/quantization settled by ticket 11, informed by ticket 13; silero VAD on (built-in) trims silence before Batch Transcription; thresholds are config knobs (ticket 07).
3. **GPU**: CUDA 12.4 runtime provisioned once, system-wide — cuBLAS + cuDNN 9 DLLs from the nvidia pip wheels, on PATH (the provisioning ticket 10 already used). Whisper.net Cuda12 runtime is the GPU path; the Vulkan runtime package only as fallback if CUDA misbehaves.
4. **Capture**: NAudio `WasapiCapture` (event-driven, shared mode) at device mix format → software downmix to mono + resample to 16 kHz mono float32. Device-selection UX is ticket 05/fog.
5. **Hotkey mechanism**: `RegisterHotKey` primary (P/Invoke on the UI-thread message pump); `WH_KEYBOARD_LL` hook as documented fallback only if the combo can't be registered. Key choice and semantics: ticket 05.
6. **Insertion**: separate layer; mechanism + fallback chain per ticket 03's layered-pipeline evidence, detailed policy in ticket 06. Not decided here.
7. **Packaging / model files**: self-contained single-directory publish; the model artifact lives at `%LOCALAPPDATA%\stt\models\` (outside the app folder, survives re-publish), manually copied in v1, path overridable via config (ticket 07).
8. **Residency**: model lazy-loads on first Toggle and stays resident; capture buffers audio during the ~5.3 s load, so no session pays visible latency. Ticket 14 (autostart) can revisit an eager-load variant.
9. **UI shell**: WinForms tray app — hidden main form, NotifyIcon, balloon toasts for failures. Icon/sound semantics: ticket 05.

Rejected: Python/faster-whisper as primary — the measured path (ticket 10), but frozen-app CUDA packaging is the documented worst of any option (~1.2 GB bundle, stub-DLL import crashes, PyInstaller hook surgery, `av<19` pin, stalled release channel); retained as the fallback. Native whisper.cpp wrapper (inference-only, most wrapper work, nightly-only Windows binaries). sherpa-onnx (streaming deliberately not chosen; extra ONNX Runtime provisioning). Rust (unverified in survey, no reason to prefer).

Rationale: for a daily-driver personal tool, the cleanest years-of-ops story — one self-contained folder, NuGet-managed natives, first-class Win32 via P/Invoke — outweighs the small, verifiable risk that whisper.cpp's GPU path misses CTranslate2's measured numbers. README parity data (whisper.cpp ≈ faster-whisper on a 3070 Ti, large-v2 fp16) plus ticket 13's verification de-risk it before the spec freezes.

Implementation note for the spec: Whisper.net's processor is file-oriented — the pragmatic handoff is capture buffer → temp WAV → ProcessFile; keep the backend contract (ticket 08) buffer-in/text-out regardless.