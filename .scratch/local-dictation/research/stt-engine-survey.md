# Local STT engine survey for a Windows 11 dictation tool

Ticket: `../decisions/01-stt-engine-survey.md` · Researched 2026-12-18 · Target machine: Windows 11 (build 26300), RTX 4060 Laptop 8 GB VRAM, i7-12650H, 16 GB RAM.

## Question

What local speech-recognition engines and surrounding stacks are viable on Windows 11 for a personal dictation tool — e.g. whisper.cpp, faster-whisper (CTranslate2), Whisper.net, Vosk — and what are the trade-offs between them on: CUDA support for an RTX 4060 Laptop (8 GB VRAM), batch transcription of recorded audio, voice-activity detection integration (e.g. silero-vad), microphone capture on Windows, language ecosystems (Python / C# / Rust), packaging for personal use (PyInstaller vs single-file exe), maintenance health, and license?

Context: personal, Windows-only, offline-first hands-free dictation tool (global toggle hotkey → record → batch transcription of English speech after stop → text inserted into focused app, pluggable local-first backend). This document surfaces facts and trade-offs; it does not make the stack decision (that is the "Decide the implementation stack" ticket).

## Sources

All fetched 2026-12-18 unless noted. Primary = official docs/repos/release pages; secondary = third-party trackers (used only for corroboration, flagged).

- **S1** whisper.cpp README (master) — https://github.com/ggml-org/whisper.cpp — primary
- **S2** whisper.cpp release v1.9.6 (2026-11-23) — https://github.com/ggml-org/whisper.cpp/releases/tag/v1.9.6 — primary
- **S3** whisper.cpp nightly build b5907 assets (2026-11-20), incl. `whisper-bin-win-cuda-11.8.0-x64.zip` (731 MB), `whisper-bin-win-cuda-12.4.0-x64.zip` (701 MB), CUDA 13.5 ARM64, OpenCL Adreno ARM64 — https://github.com/ggml-org/whisper.cpp/releases/expanded_assets/b5907 — primary
- **S4** whisper.cpp v1.9.6 release assets = source code zip/tar.gz only (no Windows binaries on stable tags) — https://github.com/ggml-org/whisper.cpp/releases/expanded_assets/v1.9.6 — primary
- **S5** whisper.cpp issue #4222, "Smart App Control blocks unsigned ggml-cuda.dll" (Windows ARM64, 2026-11-28) — https://github.com/ggml-org/whisper.cpp/issues/4222 — primary
- **S6** whisper.cpp PR #4238, "vad: add support for Silero VAD 6.3" (opened 2026-12-07, still open) — https://github.com/ggml-org/whisper.cpp/pull/4238 — primary
- **S7** whisper.cpp `examples/stream/README.md` (SDL2 mic capture, sliding-window `--step 0` mode, simple energy VAD `-vth`) and `examples/cli/README.md` (`--vad`, `-vm`, VAD tuning options; formats flac/mp3/ogg/wav) — primary
- **S8** Local Model Watch, whisper.cpp release history table (updated 2026-12-18): v1.8.2 2025-10-15 → v1.8.3 2026-01-15 → v1.8.4 2026-03-20 → v1.8.5 2026-05-29 → v1.8.6/7 2026-06 → v1.9.0/1 2026-06 → v1.9.2 2026-08-05 → v1.9.4 2026-09-11 → v1.9.5 2026-10-07 → v1.9.6 2026-11-23 — https://localmodelwatch.tsuchitsuchi.com/en/engine-whisper-cpp-en/ — secondary
- **S9** faster-whisper README (master): benchmarks, requirements, batched transcription, VAD filter, community integrations — https://github.com/SYSTRAN/faster-whisper — primary
- **S10** faster-whisper releases page: latest tag v1.2.1 (2025-10-31); v1.2.0 2025-08-06; v1.1.1 2025-01-01 — https://github.com/SYSTRAN/faster-whisper/releases — primary
- **S11** faster-whisper issue #1738, "PyAV 19 removed av.open(metadata_errors=...), every fresh install of 1.2.1 fails to decode audio" (2026-11-29; fix merged to main 2026-09-30, no release contains it) — https://github.com/SYSTRAN/faster-whisper/issues/1738 — primary
- **S12** faster-whisper issue #1769, Python 3.15 support (onnxruntime wheels cp311–cp314 only; av version-range gap) (2026-12-16) — https://github.com/SYSTRAN/faster-whisper/issues/1769 — primary
- **S13** faster-whisper `faster_whisper/vad.py` (master): bundled `silero_vad_v6.onnx` asset, runs via onnxruntime `CPUExecutionProvider`, lazy import with explicit error; `VadOptions` — https://github.com/SYSTRAN/faster-whisper/blob/master/faster_whisper/vad.py — primary
- **S14** faster-whisper `setup.py` (master): `install_requires` from requirements.txt, MIT, Python >=3.9 — https://github.com/SYSTRAN/faster-whisper/blob/master/setup.py — primary
- **S15** CTranslate2 releases: v4.9.3 published ~2026-12-16 ("2 days ago" at fetch), v4.9.2 prior week; Windows ARM64 experimental build added — https://github.com/OpenNMT/CTranslate2/releases — primary
- **S16** CTranslate2 issue #1267 (2023): maintainer (guillaumekln) on DLL discovery — cuBLAS/cuDNN DLLs must be in the ctranslate2 module directory or on PATH; `os.add_dll_directory` works — https://github.com/OpenNMT/CTranslate2/issues/1267 — primary
- **S17** Whisper.net repo README + releases/tags (sandrohanea/whisper.net): v1.9.1 (2026-06-01), 1.9.2-preview1 (2026-08-31), "Preview NativeLibs" pre-releases tracking whisper.cpp commits (2026-08-30, 2026-09-06, 2026-10-12); v1.9.1 notes: VAD support (`WhisperVadFactory`, `WhisperVadProcessor`, `examples/Vad`), Silero VAD in `WhisperGgmlDownloader` (`SileroVadType`), `Whisper.net.Runtime.Cuda12` added, `whisper_lang_id()` language detection — https://github.com/sandrohanea/whisper.net — primary
- **S18** Whisper.net LICENSE: MIT, "Copyright (c) 2024 sandrohanea" — https://github.com/sandrohanea/whisper.net/blob/master/LICENSE — primary
- **S19** NuGet: Whisper.net 1.9.1 (~551K downloads, 2026-06-01), 1.9.0 (2025-11-16); Whisper.net.Runtime.Cuda 1.9.1 (2026-06-01); runtime package descriptions (CPU / Cuda CUDA-13 / Cuda12 CUDA-12.4+ / Vulkan / CoreML / OpenVino / NoAvx / Parakeet family; auto-selection order and `cudaRuntimeGetVersion` driver probe; prerequisites: VC++ 2022 redist, Windows 11 or Server 2022+, AVX/AVX2/FMA/F16C CPU, "CUDA Toolkit (>= 12.4.1)" for Cuda12, "(>= 13.0.1)" for Cuda) — https://www.nuget.org/packages/Whisper.net — primary
- **S20** Vosk API repo: README (20+ languages, streaming API, bindings for Python/Java/Node/C#/C++/Rust/Go), releases (v0.3.50 = 2024-04-22 latest tag; v0.3.45 2022-12-14), commit history (sporadic through 2026), ~605 open issues, Apache-2.0 — https://github.com/alphacep/vosk-api — primary
- **S21** Vosk PyPI: latest 0.3.45 (2022-12-14); wheels incl. `vosk-0.3.45-py3-none-win_amd64.whl` (14.0 MB, bundles native lib); Apache license; classifiers include Windows — https://pypi.org/project/vosk/ — primary
- **S22** Vosk models page (fetched 2026-12-18): English model list with sizes and WERs — `vosk-model-small-en-us-0.15` 40 MB (WER 9.85 librispeech test-clean / 10.38 tedlium), `vosk-model-en-us-0.22` 1.8 GB (5.69 / 6.05 / 29.78 callcenter), `vosk-model-en-us-0.22-lgraph` 128 MB (7.82 / 8.20, dynamic graph), `vosk-model-en-us-0.42-gigaspeech` 2.3 GB (5.64 / 6.24 / 30.17); most Apache-2.0, some AGPL/LGPL/CC-BY-NC-SA; separate recasepunc punctuation/case models (en 1.6 GB, Apache-2.0); small models ~300 MB runtime RAM, big models up to 16 GB; small models support dynamic vocabulary reconfiguration — https://alphacephei.com/vosk/models — primary
- **S23** vosk-api maintenance measurements: Evidaxis (measured 2026-12-12): 0.5 commits/wk trailing, 5 of last 26 weeks had commits, last release 963 days prior; OpenSSF Scorecard (generated 2026-11-30): "Maintained" 5/10 (4 commits + 2 issue actions in last 90 days), unsigned releases — https://evidaxis.org/e/e_APXQEDT4FGC/ , https://scorecard.dev/viewer/?uri=github.com%2Falphacep%2Fvosk-api — secondary
- **S24** sherpa-onnx: README (master) — streaming + non-streaming ASR, TTS, VAD (silero-vad), diarization, KWS, source separation, enhancement, forced alignment; Windows x64/arm64 supported; 12+ language bindings; releases v2.0.4 (2026-12-09), v2.0.3 (2026-11-22), v2.0.2 (2026-11-19), v2.0.1 (2026-10-26), ~74 release files each incl. win-x64 builds; `asr-models` release updated 2026-12-17; PyPI `sherpa-onnx` 2.0.4 (2026-12-09), Apache-2.0 — https://github.com/k2-fsa/sherpa-onnx , https://pypi.org/project/sherpa-onnx/ — primary
- **S25** sherpa-onnx docs: C# API (NuGet `org.k2fsa.sherpa.onnx`, pre-built native libs for C#, `dotnet-examples/` incl. offline-decode-files with Whisper encoder/decoder options, online-decode-files, speech-recognition-from-microphone); Windows install docs (VS2022 required, MinGW unsupported; CUDA builds: CUDA 12.x + cuDNN 9, pre-built `sherpa-onnx-v2.0.3-cuda-12.x-cudnn-9.x-win-x64-cuda.tar.bz2`); CUDA provider config FAQ (`provider="cuda:config"`, attention caches on GPU for Whisper/FireRedASR, requires PR #4160-era build); CHANGELOG entry "Build libs and Python wheels for CUDA 13 (#3844)" — https://k2-fsa.github.io/sherpa/onnx/csharp-api/index.html , https://k2-fsa.github.io/sherpa/onnx/install/windows/build-cuda.html , https://k2-fsa.github.io/sherpa/onnx/faqs/cuda-provider-config.html — primary
- **S26** silero-vad: repo LICENSE = MIT ("Copyright (c) 2020-present Silero Team"), README "Published under permissive license (MIT)"; PyPI latest silero-vad 6.3; NOTE: PyPI metadata field shows "License: CC BY-NC 4.0" — discrepancy with repo LICENSE, flag before redistributing weights — https://github.com/snakers4/silero-vad/blob/master/LICENSE , https://pypi.org/project/silero-vad/ — primary
- **S27** NAudio: `WasapiCapture` class docs (WASAPI capture, shared/exclusive, event sync) — now marked `[Obsolete]` in NAudio 3 in favor of `WasapiRecorder`/`WasapiRecorderBuilder` (zero-copy `ReadOnlySpan<byte>` callbacks, MMCSS thread priority, `IAsyncEnumerable`, `IAudioClient3` low-latency shared mode); `NAudio.Wasapi` 3.3.0 NuGet (net9.0, Windows-only at runtime, actively modernized) — https://naudio.github.io/NAudio/api/NAudio.CoreAudioApi.WasapiCapture.html , https://naudio.github.io/NAudio/docs/WasapiRecorder.html , https://www.nuget.org/packages/NAudio.Wasapi — primary
- **S28** Microsoft Learn, `SendInput` (winuser.h) — page updated 2025-07-01: synthesizes keystrokes into the input stream; "subject to UIPI. Applications are permitted to inject input only into applications that are at an equal or lesser integrity level" (i.e. cannot type into elevated windows from a non-elevated process); returns 0 when blocked — https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput — primary
- **S29** Microsoft Learn, `RegisterHotKey` (winuser.h): system-wide hotkeys, `WM_HOTKEY` posted to window or thread message queue, `MOD_NOREPEAT`, F12 reserved for debugger — https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey — primary
- **S30** Microsoft Learn, "About WASAPI": shared vs exclusive mode; shared mode is correct for the vast majority of applications; `IAudioClient3` low-latency shared capture — https://learn.microsoft.com/en-us/windows/win32/coreaudio/wasapi — primary
- **S31** python-sounddevice: PyPI 0.5.6 (win_amd64/win32/win_arm64 wheels, 2026-08-17), MIT; docs: pip on Windows bundles PortAudio; host APIs on Windows = MME, Windows DirectSound, Windows WASAPI, Windows WDM-KS (ASIO optional via `SD_ENABLE_ASIO`); `WasapiSettings(exclusive, auto_convert, ...)`; PyAudio (MIT): pip wheels bundle PortAudio 19.7.0 with MME/DirectSound/WASAPI/WDM-KS — https://pypi.org/project/sounddevice/ , https://python-sounddevice.readthedocs.io/en/latest/installation.html , https://people.csail.mit.edu/hubert/pyaudio — primary
- **S32** cpal (Rust audio): Windows default backend = WASAPI (optional ASIO/JACK), Windows 10+ — https://github.com/RustAudio/cpal/blob/master/README.md — primary
- **S33** Rust input/hotkey crates: enigo (enigo-rs/enigo) — Windows backend uses Win32 `SendInput` + `VkKeyScanExW` for Unicode text, `text()` API; global-hotkey v0.11.0 (crates.io) — RegisterHotKey-based, Windows/macOS/Linux-X11, requires a win32 event loop running on the thread that creates the manager — https://github.com/enigo-rs/enigo , https://crates.io/crates/global-hotkey — primary
- **S34** Python input libs: boppreh/keyboard README states "This project is currently unmaintained" (global hooks, hotkeys, `write()`); PyAutoGUI (0.9.54, May 2023 still latest) `write()`/`hotkey()` send to focused window; secondary commentary (fireal.dev, 2026-04-11) argues `keyboard`/`pynput`/PyAutoGUI historically route through legacy `keybd_event` while raw `SendInput` + `KEYEVENTF_UNICODE` is the robust path for games/pointer-lock/Unicode — https://github.com/boppreh/keyboard , https://pyautogui.readthedocs.io/en/latest/keyboard.html , https://fireal.dev/blog/sendinput-vs-keybd-event — primary + secondary
- **S35** PyInstaller usage docs (6.x): `--onefile` (single exe, extracts to temp `_MEIPASS` at launch) vs `--onedir`, `--add-data`, `--add-binary` — https://pyinstaller.org/en/stable/usage.html — primary
- **S36** Community PyInstaller + faster-whisper/CTranslate2 CUDA packaging write-up (Qiita, 2026-05-23): ctranslate2 ships CUDA stub DLLs force-loaded at `import ctranslate2` → access-violation crash on non-CUDA machines; `collect_all` filtering is ineffective (must rewrite `a.binaries` after `Analysis`); DLL load-order issues under PyInstaller; `KMP_DUPLICATE_LIB_OK=TRUE` for OpenMP double-load; MSVCP140 version conflicts — https://qiita.com/KLjp/items/1cd9260ed0e754f3dcc3 — secondary (community)
- **S37** Community local dictation tool "Koe" build notes (zenn.dev, 2026-06-27): faster-whisper large-v3-turbo + CUDA float16; PyInstaller standalone; CTranslate2 loader only searches its own package location and the bundle root, so CUDA DLLs (cuBLAS/cuDNN) must sit at the bundle root; PyInstaller hooks double-collected DLLs (~650 MB saved by dedup); final distribution ~1.2 GB zip; clipboard-paste used for Unicode-safe text insertion — https://zenn.dev/dkamehat/articles/koe-local-voice-dictation — secondary (community)
- **S38** URUWorks/UW_FasterWhisper (updated 2026-11): standalone faster-whisper CLI builds; "CTranslate2 4.x needs CUDA 12 and cuDNN 9. For Windows, `fasterwhisper_cuda_win64.zip` has those DLLs (from the NVIDIA pip packages) ... about 1.3 GB"; GPU probe with CPU fallback — https://github.com/URUWorks/UW_FasterWhisper — secondary (community)
- **S39** ShipBit/wingman-ai `WingmanAiCore.spec`: PyInstaller spec (win32 branch) collecting CUDA DLLs from `nvidia.cublas`, `nvidia.cuda_runtime`, `nvidia.cudnn`, `nvidia.nvrtc` pip packages via `collect_dynamic_libs` — https://github.com/ShipBit/wingman-ai/blob/main/WingmanAiCore.spec — secondary (community)
- **S40** ONNX Runtime docs: CUDA EP requirements (CUDA + cuDNN installed; on Windows the CUDA `bin` and cuDNN `bin` dirs must be on `PATH`); `onnxruntime-gpu` PyPI default = CUDA 12.x since 1.19, and from 1.27 GPU packages default to CUDA 13 (separate CUDA 12.8 builds); `preload_dlls()` since 1.21; `pip install onnxruntime-gpu[cuda,cudnn]`; C# GPU tutorial (install CUDA toolkit + cuDNN matching ORT version) — https://onnxruntime.ai/docs/execution-providers/CUDA-ExecutionProvider.html , https://onnxruntime.ai/docs/install/ , https://onnxruntime.ai/docs/tutorials/csharp/csharp-gpu.html — primary
- **S41** eurokommerz comparison "faster-whisper vs WhisperX vs whisper.cpp on GPUs" (2026-11-02, re-read 2026-11-23): CTranslate2 4.6.3 (2026-01-06) added CUDA 12.8 support and made cuDNN optional; 4.6.2 disabled INT8 for sm_120 (Blackwell); WhisperX 3.8.6 (2026-05-25), BSD-2-Clause; NeMo 3.0.0 (2026-08-07), Apache-2.0 — https://eurokommerz.at/blog/faster-whisper-whisperx-whisper-cpp-compared — secondary
- **S42** ByLiem "Repo Radar" faster-whisper (measured 2026-12-16): 27.6K stars, 16 commits in 90 days, last push 21 days prior, 0 releases in 12 months, median issue resolution 1.7 days, 2 people make half of recent commits — https://byliem.com/en/repos/systran/faster-whisper — secondary
- **S43** forgepc news "whisper.cpp 1.9.6 released" (2026-11-27): maintenance release; ggml 1.0; fixes for segment timings, VAD and model loading; "fix to whisper.cpp's Parakeet speech model code"; Windows-on-ARM CUDA build upgraded to 13.5 — https://forgepc.co.uk/news/whisper-cpp-1-9-6-released — secondary

## Findings

### 1. Engine snapshots

#### whisper.cpp (ggml-org) — C/C++ inference core
- Plain C/C++ port of OpenAI Whisper on ggml; "no dependencies"; C-style API; Windows supported (MSVC and MinGW) [S1].
- **License:** MIT [S1].
- **Version/maintenance:** v1.9.6 released 2026-11-23 [S2]; roughly monthly stable releases through 2026 (v1.8.2 → v1.9.6) [S8]; nightly builds with fresh Windows binaries [S3]. One of the most actively maintained projects in this survey.
- **GPU backends:** NVIDIA CUDA (cuBLAS + custom kernels; build `-DGGML_CUDA=1`, requires CUDA toolkit installed per README), Vulkan (`-DGGML_VULKAN=1`), ROCm, OpenVINO, plus CPU (AVX), Ryzen AI/Ascend NPUs, Moore Threads [S1]. The RTX 4060 (Ada, sm_89) is within CUDA 12 support; README also documents CUDA 11.8 and 13.5 CI builds [S1][S3].
- **Windows binaries:** stable tags ship **source only** (v1.9.6 assets = zip/tar.gz) [S4]; **nightly** pre-releases ship `whisper-bin-win-cuda-11.8.0-x64.zip` (731 MB) and `whisper-bin-win-cuda-12.4.0-x64.zip` (701 MB) — large because CUDA runtime DLLs are bundled [S3]. Also installable via Conan (`conan install --requires=whisper-cpp`) [S1].
- **Known Windows issue:** prebuilt binaries are unsigned; on Windows ARM64, Smart App Control blocked `ggml-cuda.dll` and degraded transcription 15–25× (issue #4222, 2026-11-28) [S5]. x64 not directly implicated, but a signing caveat if the target machine has Smart App Control / WDAC policies.
- **VAD:** first-party. `whisper-cli --vad --vad-model <ggml-silero.bin>`; Silero VAD ggml model (~864 KB, `download-vad-model.sh silero-v6.2.0`); tunables: threshold, min speech/silence duration, max speech duration (auto-split), speech padding, sample overlap [S1][S7]. PR to add Silero VAD 6.3 support open as of 2026-12-07 [S6]. v1.9.6 changelog includes VAD fixes [S43].
- **Batch / real-time:** `whisper-cli` accepts multiple files per invocation (sequential); `whisper-server` offers an OpenAI-like HTTP API [S1]. `whisper-stream` example does naive real-time mic capture via SDL2 (`-DWHISPER_SDL2=ON`), including sliding-window mode (`--step 0`) with a simple energy VAD (`-vth`) [S7]. Inference-only — no mic capture, hotkeys, or text injection built in.
- **Models/memory (README table):** tiny 75 MiB disk / ~273 MB mem … medium 1.5 GiB / ~2.1 GB … large 2.9 GiB / ~3.9 GB; `large-v3-turbo` downloadable; integer quantization (e.g. Q5_0) supported [S1].
- **Bindings:** Rust (whisper-rs), .NET (Whisper.net), Go, Java, Node addon (VAD-aware), Swift, community Python [S1].
- **Emerging:** v1.9.x contains Parakeet (NVIDIA) model code and a related fix [S43] — English-focused, maturity unverified here.

#### faster-whisper (SYSTRAN) — Python on CTranslate2
- Reimplementation of Whisper on CTranslate2; "up to 4 times faster than openai/whisper for the same accuracy while using less memory"; 8-bit quantization on CPU and GPU; no system FFmpeg needed (PyAV decodes) [S9].
- **License:** MIT [S14]. **Python:** >=3.9 [S14].
- **Version/maintenance — the weak spot:** latest tagged release **v1.2.1 (2025-10-31)**; no release in ~13.5 months as of 2026-12-18, although the repo itself receives commits (16 commits/90 days, last push Nov 2026; 2 people make half of recent commits) [S10][S42]. **Concrete consequence:** issue #1738 (2026-11-29) — a fresh `pip install faster-whisper` today resolves PyAV 19.x, whose API change breaks `decode_audio()`; the fix is merged on `main` (2026-09-30) but shipped in no release. Anyone installing from PyPI must pin `av<19` or install from master [S11]. onnxruntime wheels are cp311–cp314 only (no cp315 yet) [S12].
- **Engine underneath:** CTranslate2 is active — v4.9.3 published ~2026-12-16 [S15]. Current CTranslate2 "only support[s] CUDA 12 and cuDNN 9" per faster-whisper README [S9]; CTranslate2 4.6.3 (2026-01-06) added CUDA 12.8 support and made cuDNN optional (secondary source reading the changelog) [S41].
- **GPU requirements:** cuBLAS for CUDA 12 + cuDNN 9 must be installed [S9]. README documents the pip-based NVIDIA library install as **Linux-only** and points Windows users to Purfview's whisper-standalone-win archive [S9]; in practice Windows wheels for `nvidia-cublas-cu12` / `nvidia-cudnn-cu12` / `nvidia-cuda-runtime-cu12` exist and community Windows builds collect DLLs from them (WingmanAI spec [S39]; UW_FasterWhisper ships a ~1.3 GB `fasterwhisper_cuda_win64.zip` "from the NVIDIA pip packages" [S38]).
- **Batch transcription:** first-class. `BatchedInferencePipeline.transcribe(..., batch_size=N)` is a drop-in replacement; VAD filter is enabled by default for batched transcription [S9]. README benchmark (13 min audio, large-v2, **RTX 3070 Ti 8 GB**, CUDA 12.4): openai/whisper fp16 2m23s @ 4708 MB VRAM; whisper.cpp fp16 1m05s @ 4127 MB; faster-whisper fp16 1m03s @ 4525 MB; **faster-whisper batch_size=8 fp16 17s @ 6090 MB; int8 59s @ 2926 MB; int8 batch 16s @ 4500 MB** [S9].
- **VAD:** integrated Silero VAD (`vad_filter=True`, `vad_parameters=...`); implementation bundles `silero_vad_v6.onnx` and runs it via onnxruntime CPU provider (lazy import; raises a clear error if onnxruntime missing) [S9][S13]. onnxruntime appears in faster-whisper's runtime closure as a hard dependency per issue #1769 [S12].
- **Models:** tiny → large-v3, distil-large-v2/v3, and `large-v3-turbo` (alias `turbo`; ~809M params, "8x faster than large-v3" per the model registry) auto-downloaded from HF [S9][S13-adjacent registry via DeepWiki, corroborated by S9 model table].
- **Ecosystem:** speaches (OpenAI-compatible server), WhisperX (diarization + alignment), whisper-ctranslate2, WhisperLive/Whisper-Streaming (real-time), aTrain (Windows GUI) [S9].

#### Whisper.net (sandrohanea) — C#/.NET wrapper over whisper.cpp
- Native .NET wrapper around whisper.cpp (tracked as a submodule; independent semver since 1.8.0; "Preview NativeLibs" pre-releases track whisper.cpp commits) [S17].
- **License:** MIT [S18]. Targets .NET 8 (netstandard2.0 compatible) [S19].
- **Version/maintenance:** v1.9.1 stable (2026-06-01; ~551K downloads), 1.9.2-preview1 (2026-08-31), native-library previews through 2026-10-12 [S17][S19]. Single primary maintainer + AI-assisted commits; active.
- **v1.9.1 additions:** VAD support (`WhisperVadFactory`, `WhisperVadProcessor`, `examples/Vad`), Silero VAD model download (`SileroVadType`), **`Whisper.net.Runtime.Cuda12`** for Windows/Linux, `whisper_lang_id()` + candidate-based `DetectLanguageWithProbability`, whisper.cpp bumped to 1.8.5 [S17].
- **Runtime packages (NuGet):** `Whisper.net.Runtime` (CPU, all platforms), `.Cuda` (CUDA 13 toolchain), `.Cuda12` (CUDA ≥ 12.4.1), `.Vulkan` (Windows x64), `.CoreML`, `.OpenVino`, `.NoAvx`, plus a Parakeet family (`.Runtime.Parakeet`, `.Cuda`, `.Cuda12`, `.Vulkan`). Auto-selection order Cuda → Cuda12 → Vulkan → CoreML → OpenVino → CPU → NoAvx with a `cudaRuntimeGetVersion` driver probe, so CUDA-12-driver machines transparently fall back; runtimes can be forced [S19].
- **Prerequisites (documented):** Windows 11 or Server 2022+; VC++ 2022 redistributable; CPU with AVX/AVX2/FMA/F16C (NoAvx fallback); **CUDA runtime packages list "CUDA Toolkit (>= 12.4.1)" / "(>= 13.0.1)" as a prerequisite** — i.e. CUDA DLL provisioning is the user's or packager's problem [S19]. The Vulkan runtime package is a CUDA-toolkit-free GPU path for the RTX 4060.
- **Audio/batch:** examples integrate NAudio for mp3 decoding and resampled WAV input; `WhisperProcessor` processes files/streams chunk-by-chunk (no multi-file GPU batching like faster-whisper's batched pipeline); simple channel-diarization and Blazor examples exist [S17][S19].
- **Target machine fit:** Win11 build 26300 satisfies the Windows 11 requirement; i7-12650H has AVX2/FMA/F16C.

#### Vosk (alphacep) — Kaldi-based, CPU-only
- Offline toolkit; 20+ languages; "zero-latency response with streaming API"; bindings for Python, Java, Node.js, **C#**, C++, Rust, Go [S20].
- **License:** Apache-2.0 [S20][S21].
- **Version/maintenance — the weak spot:** last tagged release **v0.3.50 (2024-04-22)** (~2.6 years before this survey); PyPI `vosk` still at **0.3.45 (2022-12-14)**; commits sporadic (0.5/wk trailing average; 5 of last 26 weeks had commits); ~605 open issues; OpenSSF "Maintained" score 5/10; releases unsigned [S20][S21][S23].
- **GPU:** none — Kaldi inference is CPU-only (CUDA appears in the repo only for *training* models) [S20][S22]. The RTX 4060 is unusable for Vosk.
- **Windows install:** `vosk-0.3.45-py3-none-win_amd64.whl` (14 MB, bundles the native library) — trivially PyInstaller-able, no CUDA DLLs [S21].
- **Models (English, with vendor-published WERs):** small-en-us-0.15 40 MB (WER 9.85 librispeech test-clean / 10.38 tedlium, ~300 MB runtime RAM); en-us-0.22 1.8 GB (5.69 / 6.05 / 29.78 callcenter, up to 16 GB RAM); en-us-0.22-lgraph 128 MB (7.82 / 8.20, dynamic graph); en-us-0.42-gigaspeech 2.3 GB (5.64 / 6.24). Most Apache-2.0, but several English/other models are AGPL, LGPL, or CC-BY-NC-SA — check per model [S22]. Base output lacks punctuation/casing; separate 1.6 GB recasepunc models exist (Apache-2.0) [S22]. Small models allow dynamic vocabulary reconfiguration [S22].
- **Fit:** attractive only as a CPU-only fallback or where a tiny footprint/streaming partials matter; accuracy on casual dictation is unproven against Whisper-family models here (see Open questions).

#### sherpa-onnx (k2-fsa) — ONNX Runtime toolkit, the streaming option
- C++ core on onnxruntime with 12+ language bindings; supports streaming **and** non-streaming ASR, TTS, VAD (silero-vad ONNX asset), speaker diarization/ID/verification, keyword spotting, language ID, source separation, enhancement, forced alignment — all offline [S24].
- **License:** Apache-2.0 [S24].
- **Version/maintenance:** very active — v2.0.4 (2026-12-09), v2.0.3 (2026-11-22), v2.0.2 (2026-11-19), v2.0.1 (2026-10-26); ~74 release files per version including Windows x64 builds; `asr-models` release continuously updated (2026-12-17) [S24].
- **Model families:** streaming Zipformer transducers **with endpoint detection**; offline: Whisper (ONNX, tiny→large-v3, int8 variants), Paraformer, SenseVoice, NeMo CTC/transducer, Canary, Moonshine, FireRedASR, Qwen3-ASR, Dolphin, Zipformer CTC [S24][S25].
- **GPU:** execution providers CPU, CUDA, TensorRT, CoreML, NNAPI, DirectML, OpenVINO, XNNPACK with CPU fallback; `provider="cuda:config"` keeps Whisper attention caches on GPU (needs a recent build, PR #4160) [S25]. Windows CUDA builds need CUDA 12.x + cuDNN 9; pre-built Windows CUDA tarballs exist (e.g. `sherpa-onnx-v2.0.3-cuda-12.x-cudnn-9.x-win-x64-cuda.tar.bz2`); CUDA 13 wheels in progress [S25][S24]. ONNX Runtime GPU packages: CUDA/cuDNN must be installed and their `bin` dirs on PATH on Windows; `onnxruntime-gpu[cuda,cudnn]` extras + `preload_dlls()` (≥1.21) simplify; from ORT 1.27 PyPI GPU packages default to CUDA 13 [S40].
- **C#:** NuGet `org.k2fsa.sherpa.onnx` with pre-built native libs; examples for offline file decoding (incl. Whisper), streaming file decoding, and **real-time microphone recognition**; `OfflineRecognizer.Decode(IEnumerable<OfflineStream>)` decodes multiple streams per call (batch-ish) [S25].
- **Relevance to dictation:** the only surveyed stack where a streaming recognizer with built-in endpoint detection (auto end-of-utterance) + silero VAD + punctuation restoration ship together — but the ticket's flow is batch-after-stop, so this is optional headroom, and Whisper-accuracy via ONNX adds model-packaging work.

#### silero-vad — the VAD substrate everywhere
- MIT per repo LICENSE and README ("zero strings attached"); latest PyPI release v6.3 [S26]. **Caveat:** PyPI metadata shows "CC BY-NC 4.0" while the repo LICENSE is MIT — trust the repo LICENSE, but verify before bundling/redistributing weights [S26].
- Integration status per engine: whisper.cpp (ggml conversion, v6.2.0 shipped, 6.3 PR open) [S1][S6]; faster-whisper (bundled `silero_vad_v6.onnx`, onnxruntime CPU) [S13]; Whisper.net (v1.9.1 downloader + processor) [S17]; sherpa-onnx (`silero_vad.onnx` asset + VAD API) [S24]. Vosk uses its own endpointing; silero not needed.

### 2. CUDA on the RTX 4060 Laptop (8 GB VRAM)

- **whisper.cpp:** CUDA backend via cuBLAS + custom kernels; build needs CUDA toolkit; nightlies bundle CUDA 11.8/12.4 runtime DLLs for Windows x64 [S1][S3]. Vulkan backend available as toolkit-free alternative [S1]. large model ≈ 3.9 GB system memory per README table; turbo + Q5 quantization smaller [S1].
- **faster-whisper:** needs cuBLAS (CUDA 12) + cuDNN 9 discoverable by CTranslate2 (module dir, PATH, or `os.add_dll_directory` — maintainer guidance [S16]). 8 GB-card benchmark data point: large-v2 fp16 = 4525 MB VRAM, int8 = 2926 MB, batch-8 fp16 = 6090 MB [S9]. **large-v3-turbo (~809M params, half of large-v3) at fp16 or int8_float16 leaves comfortable headroom on 8 GB; large-v3 fp16 fits per the benchmark but is tighter on a laptop GPU that also drives the display** [S9 + model registry]. int8 quantization is the memory lever [S9].
- **Whisper.net:** ships prebuilt whisper.cpp CUDA natives as NuGet runtime packages (CUDA 12 and 13 variants, driver-probed auto-selection) — but documents a CUDA Toolkit prerequisite [S19]. Vulkan runtime package avoids CUDA entirely [S19].
- **Vosk:** no GPU support at all [S20][S22].
- **sherpa-onnx:** CUDA EP via onnxruntime; Windows builds need CUDA 12.x + cuDNN 9 provisioned (prebuilt CUDA tarballs exist) [S25][S40].
- All CUDA 12 toolchains support Ada/sm_89 (RTX 4060); CTranslate2's CUDA-12-only stance [S9] and ORT's CUDA-12/13 split [S40] mean the toolkit version on the machine matters and should be pinned in the spec.

### 3. Batch transcription of recorded audio (the ticket's core flow)

- **faster-whisper:** strongest story — `BatchedInferencePipeline` with `batch_size`, VAD on by default in batch mode, benchmarked ~4× single-stream throughput on an 8 GB card [S9].
- **whisper.cpp:** `whisper-cli` takes a list of files (sequential); `whisper-server` for HTTP inference; no intra-file GPU batching; multiple processes can run in parallel [S1].
- **Whisper.net:** per-file/stream processing through `WhisperProcessor`; chunked internally; no multi-file batch API [S17][S19].
- **Vosk:** decode per file or streaming `AcceptWaveform`; CPU-bound [S20].
- **sherpa-onnx:** offline recognizers decode multiple streams per call; streaming recognizers with endpoint detection as an alternative UX [S25].
- For single-utterance dictation (the actual product flow), batching matters less than latency + model size; turbo-class models make single-utterance latency a non-issue on this GPU [S9 + registry].

### 4. Microphone capture on Windows (per ecosystem)

- **Underlying API:** WASAPI shared mode is the documented correct choice for "the vast majority of applications" [S30].
- **Python:** `sounddevice` (MIT; pip wheels bundle PortAudio with MME, DirectSound, **WASAPI**, WDM-KS host APIs; `WasapiSettings`; ASIO optional) [S31]; `PyAudio` (MIT; wheels bundle PortAudio 19.7 with the same host APIs) [S31]. Record to a NumPy buffer → resample to 16 kHz → hand to the engine. Both are PyInstaller-friendly (small native DLLs).
- **C#:** NAudio — `WasapiCapture` (WASAPI shared/exclusive, event sync) now `[Obsolete]` in NAudio 3 in favor of `WasapiRecorder`/`WasapiRecorderBuilder` (zero-copy spans, MMCSS priority, `IAsyncEnumerable`, `IAudioClient3` low-latency) [S27]; legacy `WaveInEvent` (WinMM) also available. `NAudio.Wasapi` 3.3.0 targets net9.0, actively maintained [S27]. Whisper.net examples already use NAudio [S17].
- **Rust:** `cpal` — Windows default backend is WASAPI (ASIO/JACK optional), Windows 10+ [S32].
- **Engine-provided capture:** whisper.cpp `whisper-stream` example (SDL2) [S7]; sherpa-onnx dotnet microphone example [S25]. faster-whisper and Whisper.net bring no capture — pair with sounddevice / NAudio respectively.
- whisper.cpp CLI consumes wav/flac/mp3/ogg via miniaudio (optional FFmpeg build for more) [S7]; faster-whisper decodes via PyAV (no system FFmpeg) [S9].

### 5. Text insertion into the focused app + global hotkey (product requirements)

- **Primitives (Win32):** `SendInput` synthesizes keystrokes to the focused app; **subject to UIPI — injection only works into windows at equal or lower integrity level**, so a non-elevated dictation tool cannot type into elevated (admin) apps; `KEYEVENTF_UNICODE` sends arbitrary Unicode [S28]. `RegisterHotKey` provides system-wide hotkeys via `WM_HOTKEY` on a window/thread message queue (F12 reserved for debuggers; `MOD_NOREPEAT` avoids auto-repeat) [S29]. Clipboard + `Ctrl+V` paste is the common fallback for apps that reject synthetic input or for Unicode edge cases — community dictation tools use it for "Unicode-safe" insertion [S37].
- **Python:** `keyboard` library (hooks + `add_hotkey` + `write`) self-declares **"currently unmaintained"** [S34]; PyAutoGUI `write()`/`hotkey()` target the focused window (0.9.54, May 2023) [S34]; `pynput` is the commonly cited maintained alternative [S34-adjacent]; robust path = direct `SendInput` via ctypes/pywin32 with `KEYEVENTF_UNICODE` [S28][S34]. Hotkeys via `RegisterHotKey` through ctypes/pywin32 [S29].
- **C#:** `RegisterHotKey` P/Invoke (or WinForms `NativeWindow`); SendInput-based input simulation via P/Invoke or the widely used InputSimulator NuGet family (not fetched here — verify at decision time). NAudio covers capture [S27].
- **Rust:** `enigo` — Windows backend uses `SendInput` + `VkKeyScanExW`, `text()` for Unicode strings [S33]; `global-hotkey` v0.11.0 — RegisterHotKey-based, requires a win32 event loop on the manager's thread [S33].
- Every ecosystem can satisfy the toggle-hotkey + insert-text requirements; the differences are maintenance state of the wrapper libraries, not platform capability.

### 6. Packaging for personal use

- **Python + PyInstaller + faster-whisper (CUDA):** feasible but the fiddliest path. CTranslate2 needs cuBLAS/cuDNN 9 DLLs discoverable at runtime (module dir / PATH / `os.add_dll_directory` [S16]); sources: Purfview archive (README-blessed for Windows [S9]) or nvidia pip wheels (community Windows practice [S38][S39]). Documented pitfalls: CUDA stub DLLs force-loaded at import crash non-CUDA machines; `collect_all` filtering ineffective — rewrite `a.binaries` after `Analysis`; DLL load-order breakage under PyInstaller; OpenMP double-load (`KMP_DUPLICATE_LIB_OK`); MSVCP runtime version conflicts [S36]. CTranslate2's loader only searches its package dir + bundle root, so DLL placement must be exact; hooks double-collect (~650 MB dedup win) [S37]. Realistic outcomes: ~1.2 GB zip (Koe [S37]) or ~1.3 GB CUDA zip (UW_FasterWhisper [S38]). `--onefile` adds temp-extraction startup cost and AV-scan friction; `--onedir` is the safer default [S35]. Plus the unpinned-release hazard: pin `av<19` or vendor master until 1.2.2 ships [S11].
- **Python + PyInstaller + Vosk:** trivial — 14 MB win_amd64 wheel, CPU-only, no CUDA DLLs [S21].
- **C# + Whisper.net:** `dotnet publish -r win-x64 --self-contained` (optionally `-p:PublishSingleFile=true`) yields a genuine single exe; NuGet runtime packages carry the whisper.cpp natives [S19]. CPU runtime = zero extra deps. CUDA runtime packages document a CUDA Toolkit prerequisite [S19] — either accept a toolkit install on the personal machine, ship the CUDA DLLs alongside, or use the **Vulkan runtime package** (GPU acceleration, no CUDA toolkit) [S19]. Self-contained .NET adds ~70–100 MB. NAudio + P/Invoke cover capture/hotkey/inject [S27][S28][S29].
- **Native whisper.cpp:** smallest footprint (exe + ggml DLLs; nightly CUDA zips ~700 MB with DLLs bundled [S3]), but inference-only — the dictation app must wrap it (subprocess to `whisper-cli`/`whisper-server`, or FFI bindings) and supply capture/hotkey/inject itself [S1]. Stable tags have no Windows binaries; nightlies do [S4][S3]. Unsigned DLLs + Smart App Control caveat [S5].
- **Rust:** single native exe via whisper-rs (whisper.cpp FFI, listed as an official binding [S1]) + cpal [S32] + enigo/global-hotkey [S33]; no runtime dependencies. whisper-rs maintenance depth unverified (Open questions).
- **sherpa-onnx:** C# NuGet + pre-built natives [S25]; Windows CUDA requires onnxruntime-gpu + CUDA 12/cuDNN 9 provisioning (prebuilt CUDA tarballs exist [S25][S40]); Python wheels on PyPI (2.0.4, 74 files [S24]).

### 7. License summary

| Component | License | Notes |
|---|---|---|
| whisper.cpp | MIT | [S1] |
| faster-whisper / CTranslate2 | MIT | [S14][S15] |
| Whisper.net | MIT | [S18] |
| Vosk API | Apache-2.0 | [S20][S21] |
| Vosk models | mostly Apache-2.0; **some AGPL / LGPL / CC-BY-NC-SA** | check per model, e.g. daanzu models are AGPL [S22] |
| sherpa-onnx | Apache-2.0 | [S24] |
| silero-vad | MIT (repo LICENSE); **PyPI metadata says CC BY-NC 4.0 — discrepancy** | verify before bundling weights [S26] |
| Whisper model weights | MIT (OpenAI) | implied by whisper.cpp/faster-whisper distribution [S1][S9] |
| NAudio / sounddevice / PyAudio | MIT | [S27][S31] |
| onnxruntime | MIT | [S40] |

All core candidates are permissive (MIT/Apache-2.0) — fine for personal offline use. Watch-items: Vosk model-license variety, silero-vad PyPI metadata discrepancy, unsigned prebuilt binaries vs Smart App Control [S5][S22][S26].

### 8. Maintenance health (as of 2026-12-18)

| Project | Latest release | Cadence / health |
|---|---|---|
| whisper.cpp | v1.9.6 (2026-11-23) | ~monthly stable + nightlies; large org/community [S2][S8][S3] |
| sherpa-onnx | v2.0.4 (2026-12-09) | multiple releases/month; very active [S24] |
| CTranslate2 | v4.9.3 (~2026-12-16) | active [S15] |
| faster-whisper | v1.2.1 (2025-10-31) | **release stall ~13.5 mo**; code active; known unpackaged breakage (#1738) [S10][S11][S42] |
| Whisper.net | 1.9.1 (2026-06-01) + previews | active; single primary maintainer [S17][S19] |
| Vosk | v0.3.50 (2024-04-22); PyPI 0.3.45 (2022) | **patchy**: 0.5 commits/wk, 605 open issues, unsigned releases [S20][S21][S23] |
| silero-vad | 6.3 (PyPI) | active enough; downstream PRs track it [S26][S6] |

### 9. Adjacent options worth knowing

- **WhisperX** (BSD-2-Clause, v3.8.6 2026-05-25): faster-whisper + wav2vec2 alignment + pyannote diarization [S41][S9]. Relevant only if word-level timestamps/diarization ever matter; overkill for dictation.
- **NVIDIA Parakeet / Canary** (English ASR, generally faster + more accurate than Whisper on English per NVIDIA): usable via NeMo (heavy, Apache-2.0 code / CC-BY-4.0 checkpoints [S41]), via sherpa-onnx ONNX (Canary/NeMo families supported [S24][S25]), via whisper.cpp's new Parakeet code (v1.9.x, unverified maturity [S43]), or via Whisper.net's Parakeet runtime packages (1.9.1+ [S19]). Emerging; evaluate only if Whisper accuracy/latency disappoints on English dictation.
- **Server-based options** on faster-whisper: speaches (OpenAI-compatible), WhisperLive/Whisper-Streaming for real-time [S9] — relevant if the UX ever shifts from batch-after-stop to live captions.
- **Moonshine** (supported by sherpa-onnx [S24]): small CPU-oriented English models; license unverified here.

## Implications for the stack decision

Facts the "Decide the implementation stack" ticket must weigh (no decision made here):

1. **All four named engines run Whisper-family models locally; only Vosk cannot use the RTX 4060** (CPU-only) [S20][S22]. If GPU acceleration is a requirement, Vosk is out as the primary backend.
2. **8 GB VRAM is sufficient with room to spare** for large-v3-turbo fp16 (~809M params) or large-v3 int8_float16; the 8 GB-card benchmark shows large-v2 fp16 at 4.5 GB and int8 at 2.9 GB [S9 + model registry]. Model/quantization choice is a latency-accuracy dial, not a feasibility constraint.
3. **VAD is a solved, converging problem:** silero-vad (MIT, v6.3) has first-party integrations in whisper.cpp, faster-whisper, Whisper.net (≥1.9.1), and sherpa-onnx [S1][S13][S17][S24][S26]. No engine choice is blocked by VAD.
4. **The real differentiators are (a) packaging friction on Windows CUDA, (b) maintenance health of the *release channel you'd install from*, and (c) which surrounding-stack pieces (mic capture, hotkey, text injection) each ecosystem hands you.** Python offers the best batch engine and richest libs but the worst Windows-CUDA packaging story (DLL hunting, stub-DLL crashes, ~1.2–1.3 GB artifacts, plus the stalled faster-whisper release with a live PyAV-19 breakage requiring an `av<19` pin) [S9][S11][S16][S36][S37][S38][S42]. C# offers the cleanest single-exe path (NuGet runtime packages incl. a Vulkan option that sidesteps CUDA Toolkit entirely, NAudio for WASAPI capture, P/Invoke for hotkey/inject) at the cost of a single-maintainer project and a documented CUDA Toolkit prerequisite on its CUDA runtimes [S17][S19][S27]. Native whisper.cpp is the most actively maintained core with the smallest footprint but is inference-only and ships Windows binaries only via nightlies [S1][S3][S4]. sherpa-onnx is the only stack with streaming + endpoint detection + VAD + punctuation in one Apache-2.0 package with C# bindings and the highest release cadence [S24][S25].
5. **Text injection has a platform ceiling regardless of stack:** SendInput cannot reach elevated-integrity windows (UIPI) [S28]; a clipboard-paste fallback is community practice [S37]. Global hotkeys via RegisterHotKey are uniform across ecosystems [S29][S33][S34].
6. **Licenses are a non-issue for personal use** (MIT/Apache-2.0 across the board), with watch-items on Vosk model variants and the silero-vad PyPI-metadata discrepancy [S22][S26].
7. **Pluggable-backend design is supported by every candidate** — all expose file/buffer-in → text-out APIs — so the engine can be treated as a swappable component; the surrounding app (capture/hotkey/inject/packaging) is where ecosystem lock-in actually lives.

## Open questions

1. **Latency/accuracy on the actual machine:** benchmark large-v3-turbo (fp16 vs int8_float16) vs large-v3 (int8_float16) vs whisper.cpp Q5 on the RTX 4060 Laptop for real dictation audio (whisper-bench / faster-whisper benchmark scripts); published benchmarks are on an RTX 3070 Ti [S9].
2. **CUDA toolkit policy:** is installing CUDA Toolkit 12.x + cuDNN 9 on the personal machine acceptable, or must the package be self-contained? (Decides between Whisper.net Cuda12 runtime vs Vulkan runtime vs bundling DLLs vs whisper.cpp nightly zips.) [S19][S3][S38]
3. **Smart App Control / WDAC state on the target machine:** unsigned `ggml-cuda.dll` / PyInstaller exes were blocked on ARM64 (issue #4222 precedent); verify x64 behavior before committing to prebuilt binaries. [S5]
4. **faster-whisper risk tolerance:** accept the stalled release channel (pin `av<19`, or vendor master/CTranslate2 directly), or prefer an actively released alternative? [S10][S11][S42]
5. **Vosk accuracy test:** run vosk-model-en-us-0.22 / 0.42-gigaspeech on real dictation samples vs Whisper-family before considering it as a fallback backend; vendor WERs are read-speech numbers. [S22]
6. **UX latency budget:** batch-after-stop (ticket's current spec) vs streaming partials (sherpa-onnx endpoint detection, Vosk streaming, whisper-stream) — affects which engines deserve a spike. [S24][S20][S7]
7. **Text-injection edge cases:** enumerate target apps (browsers, Office, IDEs, terminal, elevated windows); decide SendInput-Unicode vs clipboard-paste strategy per app class; UIPI ceiling is fixed. [S28][S37]
8. **Rust path depth (only if Rust is preferred):** whisper-rs maintenance status, CUDA feature build ergonomics on Windows — unverified in this survey. [S1]
9. **silero-vad redistribution:** confirm MIT applies to the weights if bundling the ONNX/ggml model (PyPI metadata says CC BY-NC 4.0). [S26]
10. **Parakeet evaluation (optional):** if English dictation accuracy/latency underdelivers, spike NVIDIA Parakeet via sherpa-onnx or Whisper.net's Parakeet runtimes; maturity unverified. [S19][S24][S43]