# Murmur

Windows-only, offline-first hands-free dictation tray app (.NET 10, WinForms, Whisper.net). `Ctrl+Alt+D` toggles a **Dictation Session**; tray `Exit` quits; **Settings Window** manages preferences, **Vocabulary**, **Transcription Models**, and diagnostics.

## Private early release

Unsigned portable zip of the self-contained win-x64 app.

Requirements:

- Windows 11 x64.
- NVIDIA GPU with a compatible NVIDIA display driver (provides `nvcuda.dll`; Murmur bundles version-matched CUDA 12 / cuDNN 9 runtime DLLs, so no system-wide CUDA install or `PATH` entry is needed).
- Disk space for in-app **Transcription Model** and Silero VAD **provisioning** (downloaded from pinned HTTPS URLs with SHA-256 verification). Dictation runs offline; network traffic occurs only when you start a provisioning download.

Warning: this private early release is unsigned. Windows SmartScreen or Smart App Control may warn or block `murmur.exe`; allow it in Windows or run a local build. A public per-user installer, code signing, and an in-app updater are deferred.

Run and update:

- Extract the zip and run `murmur.exe` from the extracted app folder.
- Manual update: extract the new zip and replace the old app folder. Runtime data persists outside the app folder in `%LOCALAPPDATA%\murmur\`.
- Ships without an installer, updater, update check, or telemetry.

Package contents beside `murmur.exe`: bundled CUDA/cuDNN runtime DLLs, `THIRD-PARTY-NOTICES.txt`, `LICENSE-NVIDIA-CUDA-EULA.txt`, `LICENSE-NVIDIA-CUDNN-SLA.txt`, and `packaging/README.md` (copied as `README.md`).

## Runtime data

Stored in `%LOCALAPPDATA%\murmur\`, surviving app folder replacement and re-publishes:

- `config.json` — canonical config. The **Settings Window** auto-saves edits; `hotkey`, `autostart`, and `silence.timeoutSeconds` apply live, while **Transcription Model** and **Transcription Backend** changes apply after restart. Hand edits remain supported (restart to apply); defaults write on first run.
- `vocabulary.txt` — app-owned storage edited through the **Settings Window** Vocabulary tab (auto-saves and applies live). External edits are unsupported and overwritten on the next app save.
- `models\` — downloaded **Transcription Model** weights and shared Silero VAD sibling.
- `logs\murmur.log` (rotated with `murmur.1.log`, `murmur.2.log`; ~1 MB × 3) — records operational metadata only; omits transcripts, audio, clipboard contents, and **Vocabulary** term text.

## Build, test, and package

Gotchas:

- Invoke `C:\Users\prate\.dotnet\dotnet.exe`; the `dotnet` on `PATH` has no SDK.
- `scripts\package.ps1` verifies pinned CUDA 12 / cuDNN 9 DLLs from `C:\Users\prate\cuda12-runtime\bin` (override with `-CudaRuntimeDirectory`), rejects hash mismatches or `nvcuda.dll`, and writes `dist\murmur-<version>-win-x64\` and `.zip` (version comes from `src\Stt\Stt.csproj`).
- Running from source or `scripts\publish.ps1` requires CUDA 12 runtime DLLs on `PATH` (detection checks app-local DLLs first, then `PATH`) and provisioned weights in `%LOCALAPPDATA%\murmur\models\`. Runtime pinning forbids silent fallback across backends.
- Headless smoke tests: launch with `LOCALAPPDATA` and `APPDATA` pointed at temp directories to isolate profile data and autostart shortcuts; close gracefully by posting `WM_CLOSE` to the hidden `Murmur` window.

```powershell
# tests
C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj

# private early-release portable zip
powershell -File scripts\package.ps1

# personal self-contained publish to C:\Users\prate\apps\murmur (no bundled CUDA/notices/licenses)
powershell -File scripts\publish.ps1

# run from source
C:\Users\prate\.dotnet\dotnet.exe run --project src\Stt\Stt.csproj
```

## Sources of truth

Consult these before editing related behavior or docs:

- `GLOSSARY.md` — canonical domain terms to use in code, UI, and docs.
- `docs/adr/` — architecture decisions: bundled CUDA + in-app provisioning (`0001`), file-backed auto-save **Settings Window** (`0002`), static hardware-aware **Transcription Model** catalog (`0003`).
- `src/Stt/Models/ModelCatalog.cs` & `src/Stt/Models/ModelArtifacts.cs` — pinned **Transcription Model** and Silero VAD URLs, sizes, SHA-256s, and reference measurements.
- `packaging/cuda-runtime.json` — pinned CUDA 12 / cuDNN 9 DLLs, sizes, SHA-256s, and forbidden driver list.
- `src/Stt/Notices/ThirdPartyNotices.cs` — canonical notices manifest; keep `packaging/THIRD-PARTY-NOTICES.txt` identical (enforced by test).
- `src/Stt/Config/AppConfig.cs` — default config values and runtime names.
