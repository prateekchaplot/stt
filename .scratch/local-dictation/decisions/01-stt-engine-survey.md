# Survey local STT engines and stacks for Windows

Type: research
Status: resolved

## Question

What local speech-recognition engines and surrounding stacks are viable on Windows 11 for a personal dictation tool — e.g. whisper.cpp, faster-whisper (CTranslate2), Whisper.net, Vosk — and what are the trade-offs between them on: CUDA support for an RTX 4060 Laptop (8 GB VRAM), batch transcription of recorded audio, voice-activity detection integration (e.g. silero-vad), microphone capture on Windows, language ecosystems (Python / C# / Rust), packaging for personal use (PyInstaller vs single-file exe), maintenance health, and license? Surface the facts **Decide the implementation stack** waits on.

## Answer

whisper.cpp (v1.9.6, Nov 2026, MIT, very active) is the most maintained inference core with first-party CUDA, Vulkan, and silero-VAD support, but it is inference-only — mic capture, hotkeys, and text injection need a wrapper language — and stable releases ship no Windows binaries (nightly zips do, CUDA DLLs bundled). faster-whisper (Python/CTranslate2, MIT) has the best batch-transcription story (batched pipeline, ~4× throughput on an 8 GB card in the README benchmark) and built-in silero VAD, but its last release is Oct 2025 with a live unpackaged PyAV-19 breakage (#1738, needs an `av<19` pin), and Windows CUDA packaging means hunting cuBLAS/cuDNN 9 DLLs (~1.2–1.3 GB artifacts in community builds). Whisper.net (C#, MIT, v1.9.1 Jun 2026) wraps whisper.cpp natively with NuGet runtime packages (CPU/CUDA 12/CUDA 13/Vulkan, driver-probed auto-selection), added silero VAD support, and pairs with NAudio's WASAPI capture — the lowest-friction single-exe Windows path, though its CUDA runtimes document a CUDA Toolkit prerequisite. Vosk (Apache-2.0, Kaldi) is CPU-only with sparse maintenance (last release Apr 2024, PyPI 2022) and Kaldi-era English accuracy — viable mainly as a fallback. sherpa-onnx (Apache-2.0, v2.0.4 Dec 2026, very active) is the only surveyed stack offering streaming ASR with endpoint detection plus VAD/punctuation and C# bindings, with Whisper ONNX models and CUDA-on-Windows via onnxruntime. An RTX 4060 Laptop's 8 GB VRAM comfortably fits large-v3-turbo fp16 or large-v3 int8_float16; all candidates are permissively licensed for personal offline use, with watch-items on Vosk model-license variety and the silero-vad PyPI-metadata discrepancy.

Full findings, sources, and open questions: [research/stt-engine-survey.md](../research/stt-engine-survey.md)