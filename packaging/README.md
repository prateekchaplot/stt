# Murmur

Windows-only, offline-first hands-free dictation tray app. `Ctrl+Alt+D` toggles a **Dictation Session**; tray `Exit` quits; the **Settings Window** manages preferences, **Vocabulary**, **Transcription Models**, and diagnostics.

## Private early release

Unsigned portable zip of the self-contained win-x64 app.

Requirements:

- Windows 11 x64.
- NVIDIA GPU with a compatible NVIDIA display driver (provides `nvcuda.dll`; Murmur bundles version-matched CUDA 12 / cuDNN 9 runtime DLLs, so no system-wide CUDA install or `PATH` entry is needed).
- Disk space for in-app **Transcription Model** and Silero VAD provisioning (downloaded from pinned HTTPS URLs with SHA-256 verification). Dictation runs offline; network traffic occurs only when you start a provisioning download.

Warning: this private early release is unsigned. Windows SmartScreen or Smart App Control may warn or block `murmur.exe`; allow it in Windows. A public per-user installer, code signing, and an in-app updater are deferred.

Run and update:

- Extract the zip and run `murmur.exe` from the extracted app folder.
- Manual update: extract the new zip and replace the old app folder. Runtime data persists outside the app folder in `%LOCALAPPDATA%\murmur\`.
- Ships without an installer, updater, update check, or telemetry.

Package contents beside `murmur.exe`: bundled CUDA/cuDNN runtime DLLs, `THIRD-PARTY-NOTICES.txt`, `LICENSE-NVIDIA-CUDA-EULA.txt`, `LICENSE-NVIDIA-CUDNN-SLA.txt`, and this `README.md`.

## Runtime data

Stored in `%LOCALAPPDATA%\murmur\`, surviving app folder replacement:

- `config.json` — canonical config. The **Settings Window** auto-saves edits; `hotkey`, `autostart`, and `silence.timeoutSeconds` apply live, while **Transcription Model** and **Transcription Backend** changes apply after restart. Hand edits remain supported (restart to apply); defaults write on first run.
- `vocabulary.txt` — app-owned storage edited through the **Settings Window** Vocabulary tab (auto-saves and applies live). External edits are unsupported and overwritten on the next app save.
- `models\` — downloaded **Transcription Model** weights and shared Silero VAD sibling.
- `logs\murmur.log` (rotated with `murmur.1.log`, `murmur.2.log`; ~1 MB × 3) — records operational metadata only; omits transcripts, audio, clipboard contents, and **Vocabulary** term text.
