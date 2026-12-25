# Distribution packaging verification (ticket 07)

**Date:** 2026-12-25
**Branch:** `ticket/07-distribution-packaging` (merged `feat/settings-distribution` @ `54deb2d`)
**Result:** PASS for ticket 07 packaging artifacts; Settings Window UI (tickets 05/06) is not on this branch.

## Package command and artifact

- Command: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package.ps1 -DistDirectory <temp>` (verified into a temp folder; did not overwrite `C:\Users\prate\apps\stt`).
- Staged folder: `stt-1.0.0-win-x64\` — 272 files, 2,664,349,950 bytes uncompressed.
- Zip: `stt-1.0.0-win-x64.zip` — 1,647,329,445 bytes (1,571 MB); SHA-256 `d01c5899042336082316b82b807cd2adced00530ae7cebf4bb5d2bcfa18b102a`. Build took 524 s (compression of the ~1.8 GB runtime DLLs dominates).
- Top-level zip folder: `stt-1.0.0-win-x64/`.
- Script verifies each pinned source DLL's size and SHA-256 from `packaging/cuda-runtime.json`, copies them next to `stt.exe`, verifies staged hashes again, and rejects any forbidden driver DLL (`nvcuda.dll`).
- Package includes: self-contained win-x64 app + .NET 10 runtime, `runtimes/win-x64`, `runtimes/cuda12/win-x64`, `runtimes/vulkan/win-x64`, the 13 pinned CUDA/cuDNN runtime DLLs at the app root, `THIRD-PARTY-NOTICES.txt`, `LICENSE-NVIDIA-CUDA-EULA.txt`, `LICENSE-NVIDIA-CUDNN-SLA.txt`, and `README.md`.
- Checked: no `nvcuda*.dll` (driver), no `nvblas64_12.dll`, no `config.json`, `vocabulary.txt`, `logs/`, or `models/` in the zip. Runtime data stays in `%LOCALAPPDATA%\stt\`.

## Bundled CUDA runtime without system CUDA on PATH

- Built a temporary console probe against the app seam (`LocalWhisperBackend.PreloadAsync` with the pinned fp16 Transcription Model + Silero VAD), copied the probe assemblies into the staged package folder, and ran it from a different working directory with `PATH=C:\Windows\System32;C:\Windows` (no `C:\Users\prate\cuda12-runtime\bin`). Output confirmed the pinned Transcription Model loaded with `runtime=Cuda12`, `beamSize=1`, `vad.threshold=0.5`, `ms=16396` -> `PRELOAD OK`, exit 0. Probe files were removed after the run and are not in the package.
- `WhisperRuntimePin` is unchanged: requested runtime is the only runtime in order and readback must match (no silent fallback).
- `WindowsHardwareProbe` checks the app base directory first (where the package script places the runtime DLLs), then falls back to `PATH` for source/publish runs.

## Notices and licenses

- `packaging/THIRD-PARTY-NOTICES.txt` matches `ThirdPartyNotices.RenderText()` (normalized line endings) and covers OpenAI/whisper.cpp weights, Silero VAD, Whisper.net, whisper.cpp, .NET runtime, NVIDIA CUDA EULA, and NVIDIA cuDNN SLA.
- `packaging/licenses/NVIDIA-CUDA-EULA.txt`: 77,027 bytes, SHA-256 `ce35f9df5db780a2c9da6ea0ec994ad3711283b7539f039bdb0de78667ed67d7`; retrieved from `https://docs.nvidia.com/cuda/eula/index.html` (v13.5, last updated January 26, 2026).
- `packaging/licenses/NVIDIA-cuDNN-SLA.txt`: 18,433 bytes, SHA-256 `adb627cc4044315c8def755b23a8b7926d6620c79dbc9c2b8308c082349242a7`; retrieved from `https://docs.nvidia.com/deeplearning/cudnn/latest/reference/eula.html` (v. February 22, 2022).

## Tests

- `C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj --nologo -v q`: **293 passed, 0 failed** (includes 9 new `DistributionPackagingTests` covering pinned CUDA manifest, notices manifest sync, NVIDIA license texts, README requirements/warnings, package script wiring, v1 spec supersession note, `.gitignore`, and external data paths).
- `git merge feat/settings-distribution` fast-forwarded to `54deb2d` before the final test run.

## Privacy / distribution scope

- No new network code in ticket 07. The merged branch's only `HttpClient` is the provisioning downloader (`HttpModelDownloadSource`), used only by explicit provisioning requests; dictation itself makes no network calls.
- No installer, updater, update check, or telemetry added. The package is an unsigned portable zip; SmartScreen / Smart App Control warning and manual folder-replace update are documented in `README.md`.
- Public per-user installer, code signing, and in-app updater remain deferred.

## Limitations / assumptions

- Packaging machine needs the pinned CUDA/cuDNN DLLs (default `C:\Users\prate\cuda12-runtime\bin`; override with `-CudaRuntimeDirectory`). Hashes and sizes are pinned in `packaging/cuda-runtime.json`.
- Compression of the ~1.8 GB runtime DLLs takes several minutes on this machine.
- `Settings Window` / `Models & Diagnostics` UI (tickets 05/06) is not on this branch; notices are ready for that viewer via `ThirdPartyNotices`.
