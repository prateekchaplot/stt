# Speech To Text

Personal, Windows-only, offline-first hands-free dictation tray app (.NET 10, WinForms, Whisper.net).

Behavior and architecture live in `.scratch/local-dictation/spec.md`; Settings Window, guided Transcription Model provisioning, and distribution rules live in `.scratch/settings-distribution/spec.md`. Decisions are in `docs/adr/`. Domain terms: `GLOSSARY.md`.

## Private early release

Private early release: an unsigned portable zip of the self-contained win-x64 app. Not a public release.

Requirements:

- Windows 11 x64.
- NVIDIA GPU with a compatible NVIDIA display driver installed by the user. The driver (`nvcuda.dll`) is not bundled or installed by stt.
- No system-wide CUDA runtime or `PATH` setup is required. Version-matched CUDA 12 / cuDNN 9 runtime DLLs (`cudart64_12.dll`, `cublas64_12.dll`, `cublasLt64_12.dll`, and cuDNN 9 runtime DLLs) are bundled with the app.
- Transcription Model weights and Silero VAD are not bundled. Provisioning is guided in-app from pinned HTTPS URLs with SHA-256 verification per `.scratch/settings-distribution/spec.md` (manual v1 provisioning is superseded for the distributed build). Dictation itself makes no network calls; network access happens only when the user starts a provisioning download.

Unsigned build warning: the package is not code signed. Windows SmartScreen and Smart App Control may warn about or block `stt.exe`. For this private early release, allow the app in Windows or use a local build if Smart App Control blocks it. A public per-user installer, code signing, and an in-app updater are deferred.

Run and update:

- Extract the zip and run `stt.exe` from the extracted app folder.
- Manual update: extract the new package and replace the old app folder with the new one. Runtime data survives because it lives outside the app folder in `%LOCALAPPDATA%\stt\`.
- No installer, updater, update check, or telemetry is included.

The package includes the app and bundled runtime DLLs, `THIRD-PARTY-NOTICES.txt` (OpenAI/whisper.cpp weights, Silero VAD, Whisper.net, whisper.cpp, .NET runtime, NVIDIA CUDA/cuDNN notices), `LICENSE-NVIDIA-CUDA-EULA.txt`, `LICENSE-NVIDIA-CUDNN-SLA.txt`, and this `README.md`.

## Run, test, and package

Prerequisites:

- .NET 10 SDK: `C:\Users\prate\.dotnet\dotnet.exe` (the `dotnet` on `PATH` has no SDK).
- For packaging: CUDA 12 runtime source DLLs (default `C:\Users\prate\cuda12-runtime\bin`; override with `-CudaRuntimeDirectory`). The pinned filenames, sizes, and SHA-256 hashes are in `packaging/cuda-runtime.json`; the package script rejects missing or mismatched DLLs.
- For running from source or `publish.ps1`: Transcription Model weights in `%LOCALAPPDATA%\stt\models\` (paths, SHA-256s, and URLs in v1 spec §3.5) and CUDA 12 runtime DLLs on `PATH` (v1 spec §3.4). Runtime detection checks app-local DLLs first, then `PATH`, mirroring OS DLL resolution. The portable package bundles the runtime DLLs next to `stt.exe`, replacing the `PATH` requirement.

```powershell
# tests
C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj

# portable private early-release package: dist\stt-<version>-win-x64\ and dist\stt-<version>-win-x64.zip
powershell -File scripts\package.ps1

# publish to personal app folder C:\Users\prate\apps\stt (unchanged default behavior)
powershell -File scripts\publish.ps1

# run from source
C:\Users\prate\.dotnet\dotnet.exe run --project src\Stt\Stt.csproj
```

The portable package command publishes the self-contained win-x64 app, verifies and copies the pinned CUDA/cuDNN runtime DLLs next to `stt.exe`, copies the notices/licenses/README, checks that no NVIDIA driver DLL is present, and writes the zip. The default `publish.ps1` output folder `C:\Users\prate\apps\stt\stt.exe` remains usable for development.

The app runs hidden with a tray icon: `Ctrl+Alt+D` toggles dictation; tray `Exit` quits. For headless smoke tests, close gracefully by posting `WM_CLOSE` to the hidden `stt` window.

## Runtime data

Lives in `%LOCALAPPDATA%\stt\` and survives replacing the app folder or re-publishing:

- `config.json` — canonical config; the Settings Window auto-saves general edits and applies safe keys live, while Transcription Model/Transcription Backend changes need a restart. Hand edits remain supported (restart to apply). Defaults are written on first run.
- `vocabulary.txt` — app-owned; seeded on first run and edited through the Settings Window's Vocabulary tab (auto-saves and applies live). External edits are unsupported and overwritten on the next app save.
- `logs\stt.log` (+ `stt.1.log`, `stt.2.log`) — rotating Info log, ~1 MB × 3 (v1 spec §4.12). Logs never include transcripts, audio, clipboard contents, or Vocabulary term text.
- `models\` — Transcription Model weights and Silero VAD (v1 spec §3.5; guided provisioning per `.scratch/settings-distribution/spec.md`).
- For isolated-profile smoke tests, launch `stt.exe` with `LOCALAPPDATA` and `APPDATA` set to temporary directories; runtime data then stays under `<temp>\stt\` and autostart shortcuts under the isolated `APPDATA`.

Validation evidence for the Settings Window and private early-release packaging lives in `.scratch/settings-distribution/validation/` (final verification: `08-final-verification.md`, `09-code-review-fixes.md`; manual checklist/sign-off: `manual-winforms-checklist-08.md`, `10-manual-winforms-signoff.md`).

## Layout

- `src/Stt/` — tray app shell, config, audio, backend, clipboard/insertion, sessions, Transcription Model catalog, hardware detection, notices.
- `tests/Stt.Tests/` — headless xUnit tests.
- `scripts/package.ps1` — private early-release portable zip packaging.
- `scripts/publish.ps1` — personal publish helper.
- `packaging/` — pinned CUDA/cuDNN runtime manifest, `THIRD-PARTY-NOTICES.txt`, and NVIDIA license texts.
