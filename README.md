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

- `src/Stt/` — tray app shell + Dictation Session slice.
  - `Config/` — config schema, defaults template, parser, `%ENVVAR%` path expansion, hotkey grammar.
  - `Logging/` — Info-level rotating file logger (~1 MB × 3 files).
  - `Autostart/` — Startup-folder shortcut manager and WScript.Shell `.lnk` store.
  - `SingleInstance/` — named mutex + flash event.
  - `Vocabulary/` — write-once `vocabulary.txt` header seeding, term parsing, prompt assembly (join constant + trailing `.`), size-proxy warning.
  - `Tray/` — hidden main form, tray icon states (idle/listening/transcribing/failed), hotkey tooltip, flash, notifications, Exit menu.
  - `Hotkeys/` — `RegisterHotKey` registrar + primary/fallback binding logic.
  - `Audio/` — NAudio WASAPI shared-mode event-driven capture, mono downmix + 16 kHz resample, system sound cues.
  - `Backend/` — `ITranscriptionBackend` contract, typed failures, lazy resident Whisper.net local backend (CUDA12 pinned + silero VAD).
  - `Clipboard/` — `CF_UNICODETEXT` writer with `OpenClipboard` retry/backoff and sequence-number verification.
  - `Insertion/` — automatic Focus App insertion pipeline: foreground capture/re-verify, elevation pre-check, held-modifier release, scan-code Ctrl+V SendInput wrapper, Unicode-mode typing fallback on detectable clipboard-write failure, clipboard safety net.
  - `Sessions/` — Dictation Session lifecycle state machine (idle/listening/transcribing/failed).
- `tests/Stt.Tests/` — headless tests for config, logging, autostart, single instance, vocabulary, hotkeys, audio pipeline, clipboard writer, local backend failures, session state machine, log redaction.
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
- `%LOCALAPPDATA%\stt\vocabulary.txt` — seeded once with a comment header; never rewritten. One term per line (`#` comments ignored), read once at startup, assembled into the Vocabulary prompt by a code constant (`", "` join + trailing `.`); missing/empty means no prompt/default decode; edits apply on restart only. Backend applies `WithPrompt` + `WithCarryInitialPrompt(true)` when present; no app-side truncation. Startup log warns above ~1,500 chars (size/count only, never term text).
- `%LOCALAPPDATA%\stt\logs\stt.log` (+ `stt.1.log`, `stt.2.log`) — rotating Info log, ~1 MB × 3 files. Never logs transcript text, audio, or clipboard contents.
- `%LOCALAPPDATA%\stt\models\` — model weights (manual provisioning, not downloaded by the app).

## Model provisioning (manual, no app download)

Both GGUF files live under `%LOCALAPPDATA%\stt\models\` (or next to the configured `model.file` for the VAD model):

| artifact | default path | size (bytes) | SHA-256 |
|---|---|---:|---|
| Transcription model (fp16 `large-v3-turbo`) | `%LOCALAPPDATA%\stt\models\ggml-large-v3-turbo.bin` | 1,624,555,275 | `1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69` |
| Inference VAD (silero) | `%LOCALAPPDATA%\stt\models\ggml-silero-v6.2.0.bin` | 885,098 | `2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987` |

Sources:

- Transcription model: `https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin`
- Silero VAD: `https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v6.2.0.bin`

Verify each with `Get-FileHash -Algorithm SHA256` before placing it. Whisper.net 1.9.1 has no
transcription-builder VAD option; silero is a separate `WhisperVadFactory`/`WhisperVadProcessor`
model, and VAD is on by default (`vad.threshold`, default 0.5; other silero parameters at
library defaults). The VAD model path convention is a **sibling of the configured `model.file`**
(`ggml-silero-v6.2.0.bin`); there is no config key. A missing/unreadable VAD model surfaces as a
typed model-load failure (failed tray state + notification), never a silent VAD disable.

CUDA 12 runtime: `C:\Users\prate\cuda12-runtime\bin` on `PATH` with cuBLAS 12, cuDNN 9, and
`cudart64_12.dll` (the Cuda12 NuGet package does not bundle cudart). Shipped runtime packages are
`Whisper.net.Runtime` 1.9.1 (CPU), `Whisper.net.Runtime.Cuda12.Windows` 1.9.1, and
`Whisper.net.Runtime.Vulkan` 1.9.1. Runtime is pinned via `RuntimeOptions.RuntimeLibraryOrder` to
`backend.runtime` (`cuda` -> Cuda12, `cpu` -> Cpu, `vulkan` -> Vulkan) and proven with
`RuntimeOptions.LoadedLibrary`; mismatch is a model-load failure (no silent fallback).

## Behavior notes

- Hidden main form + `NotifyIcon`. Tray context menu has `Exit`. Tray states idle/listening/transcribing/failed; tooltip includes the active hotkey combo.
- Single instance: named mutex `Local\SttLocalDictation.Instance` + flash event `Local\SttLocalDictation.Flash`. A second launch exits immediately and flashes the running instance's tray icon (acknowledgement, not an error).
- Config invalid values fall back per key to defaults, are logged, and trigger one "config invalid — using defaults" tray notification. Unknown keys are ignored with a log line.
- Autostart defaults on: Startup-folder shortcut `stt.lnk` pointing at the published exe (`Environment.SpecialFolder.Startup`). `"autostart": false` removes it. Missing shortcuts self-heal and stale targets refresh on next launch.
- Hotkey: configured combo (default `Ctrl+Alt+D`) binds first, then `Ctrl+Alt+Space`; tray tooltip shows the active combo. Neither binding -> tray error + exit. Unparseable configured hotkey falls back with a log line.
- Toggle (ticket 02): starts default-device capture immediately, two rising system-beep cues, listening state; next Toggle stops capture with one beep, transcribing state. First Toggle lazily starts model loading while capture continues; the resident model waits for readiness on first Batch Transcription. Missing/disabled default recording device fails immediately (failed state + notification, no session starts).
- Transcription is one in-memory pass on 16 kHz mono float32 (no temp WAV), English `WithLanguage("en")`, greedy/beam per `beamSize`, inference VAD per `vad.threshold`; transcript is the Written Form output unchanged, no post-processing.
- Automatic Insertion (ticket 04): after a successful Batch Transcription, capture the foreground window HWND at insertion start, write the transcript to the clipboard as `CF_UNICODETEXT` (retry/backoff + `GetClipboardSequenceNumber` verification, no save/restore/clear; transcript stays on the clipboard), skip injection for elevated foreground processes, release held modifiers, re-verify focus immediately before injecting, and send scan-code synthetic Ctrl+V via `SendInput`. Never activates or steals focus. Focus is taken at insertion time, not pinned at session start. Any detectable Insertion Failure (`focus_lost`, `elevated_target`, `no_foreground_window`, `send_input_failed`) after a successful clipboard write leaves the transcript on the clipboard, sets failed tray state + notification, and does not auto-retry. Empty transcript writes nothing and returns idle.
- Typing fallback (ticket 05): fires only when the clipboard write detectably fails (`OpenClipboard` exhausted after retry/backoff, clipboard write failed, or `GetClipboardSequenceNumber` verification failed); never on a successful clipboard write or undetectable Ctrl+V drop. Sends Unicode-mode `SendInput` (`KEYEVENTF_UNICODE`) events in chunks of at most 32 `INPUT` structs, surrogate pairs as two consecutive key-downs with no key-up between, held modifiers released before typing, no length cap. Foreground HWND is re-verified before typing and between chunks; focus change aborts with `focus_lost` and a notification notes partial text may have landed. `SendInput` failure aborts with `send_input_failed`; failed tray state + notification, no auto-retry. If the clipboard write failed, failure notifications do not claim text is on the clipboard. No UIAutomation or app-specific paths.
- Toggle during transcription is ignored (busy icon); Toggle in failed state re-arms to idle; success returns to idle. Cancellation on shutdown/teardown produces no transcript and is not a failure.
- Audio lives only in memory and is zeroed/discarded after transcription or any failure/teardown. Logs never contain transcript text, audio, clipboard contents, or Vocabulary term text.
- Vocabulary prompt biasing (ticket 06): startup loads `vocabulary.txt` once, joins non-comment terms with `", "` and appends `.` (matching the ticket 07 validation harness), passes it through `ITranscriptionBackend.TranscribeAsync`'s `vocabularyBias`, and the local backend applies `WithPrompt` + `WithCarryInitialPrompt(true)` (code constant) only when bias is present. Missing/empty file produces no prompt, no warning, no notification; no terms => `null` => default decode. No app-side truncation; startup Logs warn when the file exceeds 1,500 chars. Changes apply on restart only.
- App runs hidden headlessly for smoke testing; close gracefully by posting `WM_CLOSE` to the hidden `stt` window (or use tray `Exit`).

## Final published verification (ticket 10)

Final self-contained `win-x64` publish verified in `C:\Users\prate\apps\stt` (published exe `stt.exe`)
with runtime data outside the app folder under `%LOCALAPPDATA%\stt\` and unchanged across re-publish
(model SHA-256 pinned fp16 + silero verified; config/vocabulary/logs/Startup shortcut preserved).
Real-published smoke covered tray icon/tooltip, Startup shortcut self-heal/refresh, second-launch tray
flash, manual-stop and Silence Rule-stop Dictation Sessions, Batch Transcription, clipboard+Ctrl+V
Insertion into a scripted Focus App, active Vocabulary bias after restart, Toggle ignored during
transcription, failed tray state + OS notification on missing model, no transcript/audio/clipboard in
logs, no network endpoints during a session, and no installer/updater/telemetry (Smart App Control off
on this machine; no exception needed). Two real capture-callback deadlocks (Silence Rule auto-stop and
capture-failure cleanup disposing WASAPI capture on its own callback thread) were fixed TDD; full test
suite 172 passed. Ticket 09 remains waived with known limitations (no numeric PASS claimed). Full
evidence, commands, limitations, and restoration checks: `.scratch/local-dictation/validation/final-verification.md`.

**Post-review republish (2026-12-25):** re-published after code-review fixes (255 files) with all
three runtime packages (`cpu`, `cuda12`, `vulkan` -> `runtimes\win-x64`, `runtimes\cuda12\win-x64`,
`runtimes\vulkan\win-x64`). Verified published CPU/Vulkan/CUDA runtime readback with no fallback,
manual-stop + Silence Rule E2E Insertion, missing-model failed state/re-arm, 0 network endpoints,
and unchanged config/vocabulary/logs/models/Startup shortcut outside the app folder (log preserved and
append-only; no transcript/audio/clipboard content). Full tests 181 passed; Python validation 46
passed; validation harness VAD alignment verified behavior-equivalent with no change to the ticket-09
waived results. Details appended to `final-verification.md`.
