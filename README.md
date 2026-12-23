# Speech To Text

Personal, Windows-only, offline-first hands-free dictation tool. See `.scratch/local-dictation/spec.md` for the full spec and `GLOSSARY.md` for domain terms.

## Stack

- C# / .NET 10 (`net10.0-windows`), WinForms tray app, self-contained `win-x64` publish.
- .NET 10 SDK on this machine: `C:\Users\prate\.dotnet\dotnet.exe` (10.0.405). The `dotnet` on `PATH` has no SDK.
- Tests: xUnit (`tests/Stt.Tests`). Run with:

```powershell
C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj
```

## Layout

- `src/Stt/` — tray app shell.
  - `Config/` — config schema, defaults template, parser, `%ENVVAR%` path expansion, hotkey grammar.
  - `Logging/` — Info-level rotating file logger (~1 MB × 3 files).
  - `Autostart/` — Startup-folder shortcut manager and WScript.Shell `.lnk` store.
  - `SingleInstance/` — named mutex + flash event.
  - `Vocabulary/` — write-once `vocabulary.txt` header seeding.
  - `Tray/` — hidden main form, tray icon states (idle/listening/transcribing/failed), flash, notifications, Exit menu.
- `tests/Stt.Tests/` — headless tests for the testable core (config, logging, autostart, single instance, vocabulary, paths/icons).
- `scripts/publish.ps1` — publish helper.

## Publish

Fixed personal app folder: `C:\Users\prate\apps\stt` (single directory, self-contained `win-x64`):

```powershell
C:\Users\prate\.dotnet\dotnet.exe publish src\Stt\Stt.csproj -c Release -r win-x64 --self-contained true -o C:\Users\prate\apps\stt
```

or `powershell -File scripts\publish.ps1`.

Published exe: `C:\Users\prate\apps\stt\stt.exe`.

## Runtime data (outside the app folder, survives re-publish)

- `%LOCALAPPDATA%\stt\config.json` — JSON config. First run writes the defaults template once; never rewritten or reordered. Read once at startup; changes apply on restart.
- `%LOCALAPPDATA%\stt\vocabulary.txt` — seeded once with a comment header; never rewritten.
- `%LOCALAPPDATA%\stt\logs\stt.log` (+ `stt.1.log`, `stt.2.log`) — rotating Info log, ~1 MB × 3 files. Never logs transcript text, audio, or clipboard contents.
- `%LOCALAPPDATA%\stt\models\` — model weights (manual provisioning, not downloaded by the app).

## Behavior notes

- Hidden main form + `NotifyIcon`. Tray context menu has `Exit`. Tray states idle/listening/transcribing/failed; ticket 01 starts idle.
- Single instance: named mutex `Local\SttLocalDictation.Instance` + flash event `Local\SttLocalDictation.Flash`. A second launch exits immediately and flashes the running instance's tray icon (acknowledgement, not an error).
- Config invalid values fall back per key to defaults, are logged, and trigger one "config invalid — using defaults" tray notification. Unknown keys are ignored with a log line.
- Autostart defaults on: Startup-folder shortcut `stt.lnk` pointing at the published exe (`Environment.SpecialFolder.Startup`). `"autostart": false` removes it. Missing shortcuts self-heal and stale targets refresh on next launch.
- App runs hidden headlessly for smoke testing; close gracefully by posting `WM_CLOSE` to the hidden `stt` window (or use tray `Exit`).
