# Speech To Text

Personal, Windows-only, offline-first hands-free dictation tray app (.NET 10, WinForms, Whisper.net).

Behavior, architecture, configuration, model provisioning, and verification notes live in `.scratch/local-dictation/spec.md`; ticket requirements and evidence are under `.scratch/local-dictation/issues/` and `.scratch/local-dictation/validation/`. Domain terms: `GLOSSARY.md`.

## Run and test

Prerequisites:

- .NET 10 SDK: `C:\Users\prate\.dotnet\dotnet.exe` (the `dotnet` on `PATH` has no SDK).
- Both GGUF models in `%LOCALAPPDATA%\stt\models\` — paths, SHA-256s, and download URLs in spec §3.5.
- CUDA 12 runtime on `PATH` for the default `backend.runtime: "cuda"`: `C:\Users\prate\cuda12-runtime\bin` (spec §3.4).

```powershell
# tests
C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj

# publish to C:\Users\prate\apps\stt
powershell -File scripts\publish.ps1

# run from source
C:\Users\prate\.dotnet\dotnet.exe run --project src\Stt\Stt.csproj
```

Published exe: `C:\Users\prate\apps\stt\stt.exe`. The app runs hidden with a tray icon: `Ctrl+Alt+D` toggles dictation; tray `Exit` quits. For headless smoke tests, close gracefully by posting `WM_CLOSE` to the hidden `stt` window.

## Runtime data

Lives in `%LOCALAPPDATA%\stt\` and survives re-publish:

- `config.json` — read once at startup; first run writes defaults; restart to apply (spec §4.11).
- `vocabulary.txt` — seeded once; restart to apply (spec §4.8).
- `logs\stt.log` (+ `stt.1.log`, `stt.2.log`) — rotating Info log, ~1 MB × 3 (spec §4.12).
- `models\` — manual provisioned model weights (spec §3.5).

## Layout

- `src/Stt/` — tray app shell, config, audio, backend, clipboard/insertion, sessions.
- `tests/Stt.Tests/` — headless xUnit tests.
- `scripts/publish.ps1` — publish helper.
