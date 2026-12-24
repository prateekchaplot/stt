# Final published-app verification — ticket 10

**Date:** 2026-12-24 (local, UTC+05:30)
**Result:** PASS for the ticket-10 matrix; two not-live-verifiable items are recorded honestly below
(live elevated Focus App foreground -> automated integration-test coverage; Smart App Control status).
Ticket 09 remains `accepted_with_known_failures` / waived by the user — this record does **not** claim a
ticket-09 numeric PASS.

## Published artifact

- Command: `powershell -ExecutionPolicy Bypass -File scripts\publish.ps1` -> `C:\Users\prate\.dotnet\dotnet.exe publish src\Stt\Stt.csproj -c Release -r win-x64 --self-contained true -o C:\Users\prate\apps\stt` (.NET SDK 10.0.405).
- Output: `C:\Users\prate\apps\stt` — single publish directory; 228 top-level files + `runtimes\cuda12\win-x64\` (5 Whisper/CUDA native files), 233 files total. `stt.exe` 162,304 bytes; `stt.dll` 129,024 bytes (final build after the fix below).
- No runtime data inside the app folder: no `config.json`, `vocabulary.txt`, logs, WAV/GGUF/BIN weights, installers, updaters, telemetry, MSIX/setup artifacts.
- Runtime data stayed outside the app folder under `%LOCALAPPDATA%\stt\`:
  - `config.json` 279 bytes    SHA-256 `EAA99F0910801EE7CC704D1743944A44F6AA0457DE04EF9572D8756F62278DB6`
  - `vocabulary.txt` 156 bytes SHA-256 `F6B1E73CBE6FF16785C7FE05CC1EF05BF6B6E0B6AE797053B8D817147CF92415`
  - `logs\stt.log` (rotating logger; survived re-publish)
  - `models\ggml-large-v3-turbo.bin` 1,624,555,275 bytes SHA-256 `1FC70F774D38EB169993AC391EEA357EF47C88757EF72EE5943879B7E8E2BC69` (pinned fp16 unchanged)
  - `models\ggml-silero-v6.2.0.bin` 885,098 bytes SHA-256 `2AA269B785EEB53A82983A20501DDF7C1D9C48E33AB63A41391AC6C9F7FB6987`
- Re-publish survival: hashes of `config.json`, `vocabulary.txt`, Startup shortcut `stt.lnk`, `stt.log`, and both model files were identical before and after the final re-publish (`unchanged=True` for all six).

## Real defects found and fixed (TDD red -> green)

1. **Silence Rule auto-stop deadlocked in the real published app.**
   - Observed in the first real published smoke: audio played into the default mic, Silence Rule fired (`session: silence rule auto-stop`, `session: capture stopped`), then no transcription/insertion completed and the process stayed stuck in transcribing.
   - Root cause: `RunAutoStopAsync` ran synchronously from `WasapiCapture.DataAvailable` on the capture thread; `StopAndTranscribeAsync` then called `capture.Dispose()`, which waits for that same capture thread to exit.
   - Red test: `Silence_rule_auto_stop_disposes_capture_off_the_capture_callback_thread` (fake capture rejects `Dispose` on its callback thread; timed out in `Listening, Transcribing`).
   - Fix: dispatch auto-stop off the capture callback thread (`Task.Run(() => RunAutoStopAsync(sessionId))`). Real published Silence Rule session then completed transcription + Insertion.
2. **Capture-failure cleanup had the same callback-thread `Dispose` deadlock.**
   - Red test: `Audio_capture_failure_disposes_capture_off_the_capture_callback_thread` (threw `disposing capture from its callback thread would deadlock`).
   - Fix: `HandleCaptureFailed` discards audio and logs immediately, then runs `capture.Stop()` / `Dispose()` on a thread-pool task. Existing failure test updated to wait for the asynchronous disposal (still requires disposed).
3. **Tests:** `C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj` -> **172 passed, 0 failed** (170 prior + 2 new).

**Observed limitation (historical ticket-10 observation; resolved 2026-12-25):** setting `backend.runtime` to `"cpu"` in the ticket-10 published build produced the typed model-load failure (`could not load transcription model: ggml-large-v3-turbo.bin`; failed state path) because that build referenced only `Whisper.net.Runtime.Cuda12.Windows` natives (`runtimes\cuda12\win-x64`), with no CPU/Vulkan native runtime folder. The shipped default `"cuda"` works and is pinned/verified. The post-review republish below ships `Whisper.net.Runtime` 1.9.1 (CPU) and `Whisper.net.Runtime.Vulkan` 1.9.1 alongside Cuda12 and verifies all three explicit runtimes load with no silent fallback.

## Verification matrix

| # | Acceptance item | Evidence / method | Result |
|---|---|---|---|
| 1 | Published single-directory output in fixed folder; config/model/Vocabulary/logs outside and survive re-publish; pinned model SHA unchanged | Publish output above; before/after re-publish hashes above; SHA checks on both models | **PASS** |
| 2 | Fresh launch shows tray icon; manages Startup-folder shortcut; self-heals/refreshes; second launch flashes; Toggle tooltip states active combo | Fresh launch after deleting `stt.lnk`: log `autostart: shortcut created`, shortcut target/working dir `C:\Users\prate\apps\stt\stt.exe` / `C:\Users\prate\apps\stt`. UI Automation on Windows 11 tray overflow exposed the `stt` icon with tooltip text containing `stt - idle (Ctrl+Alt+D)` (UIA name `stt - idle stt - idle (Ctrl+Alt+D)`). Second launch exited 0 with process count 1 and log `single-instance: second launch acknowledged; flashing tray icon`. Stale target `C:\Users\prate\apps\stt-stale\stt.exe` relaunch logged `autostart: refreshed stale shortcut` and restored the target. Original shortcut restored afterward. | **PASS** |
| 3a | E2E manual-stop full Dictation Session, Batch Transcription, Insertion into Focus App, transcript stays on clipboard | Published exe, real default mic (WASAPI `48000Hz/2ch`), TTS WAV played through default speakers, scripted WinForms Focus App window (`STT_FOCUS_TARGET`), Toggle via `Ctrl+Alt+D` SendInput. Logs: `session: listening` -> `backend: loading model ... runtime=Cuda12` -> `backend: model loaded runtime=Cuda12 ... ms=1758` -> `session: capture stopped; samples=...` -> `backend: transcription complete ... chars=36 ms=538` -> `insertion: success; mode=clipboard_paste; chars=36 ... inputs=4` -> `session: insertion complete; returning to idle`. Focus App text and clipboard were identical (`before the team meeting on Thursday.`) and clipboard retained the transcript after Insertion. Final-build session at 23:31 likewise produced `target == clipboard` with `chars=42`. | **PASS** |
| 3b | E2E Silence Rule stop (no manual Toggle) + Batch Transcription + Insertion | Final published build, TTS WAV played, no stop key sent. Logs: `session: silence rule auto-stop; sessionId=1` -> `session: capture stopped; samples=1375680` -> `backend: transcription complete; samples=458560 trimmedSamples=70080 chars=70 ms=1228` -> `insertion: success; mode=clipboard_paste; chars=70` -> `session: insertion complete; returning to idle`. Focus App text and clipboard both `- The lender contract renewal is scheduled for next Tuesday afternoon.`. (Replayed speaker-to-mic audio is imperfect; not an accuracy test. Auto-stop fired after sustained RMS-below-threshold quiet; timing is covered by the SilenceRule unit tests.) | **PASS** |
| 3c | Active Vocabulary bias after restart | Header-only vocab (`prompt=off`): same TTS clip transcribed `update the Kubernetes Ingress controller config and verify the web socket connection with OAuth 2.`. Edited `%LOCALAPPDATA%\stt\vocabulary.txt` with 11 terms and restarted published exe; startup log `vocabulary: terms=11 chars=285 prompt=on`; same clip transcribed `Let's update the Kubernetes ingress controller config and verify the WebSocket connection with OAuth2.` (exact `WebSocket`, `OAuth2`, `ingress controller`). Original vocabulary restored byte-exact afterward. | **PASS** |
| 3d | Toggle press during Batch Transcription ignored; Toggle re-arms after Insertion | 80 s TTS clip, manual stop, 3 Toggle presses sent immediately after capture stopped: log shows 3x `session: toggle ignored during transcription`, then a single `backend: transcription complete ... chars=1287 ms=2128` and a single `insertion: success ... chars=1287`. Focus App and clipboard matched the 1287-char transcript. Subsequent hotkey after completion logged `session: listening; sessionId=2`, then manual stop with no speech logged `capture stopped; no speech detected; returning to idle` (re-armed). | **PASS** |
| 4a | Missing/unreadable model or runtime failure shows failed tray state + notification | `config.json` test copy pointed `model.file` to a missing absolute path; after Toggle: `[ERROR] backend: model load failed | Stt.Backend.TranscriptionModelLoadException: model file not found: ...` and `[ERROR] session: model load failed`. Tray UI Automation showed `stt - failed (Ctrl+Alt+D)`. OS toast notification observed on screen: title `stt`, warning icon, message `could not load transcription model — see log` (screenshot inspected during smoke; not committed to avoid unrelated desktop content). Another Toggle in failed state logged `session: failed state re-armed to idle` and tray returned to idle. Runtime failure (`backend.runtime=cpu`) also produced the typed model-load failure logged above. Config restored byte-exact. | **PASS** |
| 4b | Elevated Focus App degrades to clipboard safety net | **Live elevated-foreground test not run:** current process is Medium integrity (`whoami /groups`), no UAC/privilege escalation attempted; the only visible High-integrity window (`OmApSvcBroker`, PID 26668, integrity 0x3000) could not be foregrounded from the medium-integrity test session. Covered by automated integration tests at the insertion seam: `Elevated_foreground_skips_injection_and_leaves_transcript_on_clipboard`, `Typing_fallback_skips_injection_for_elevated_target_without_claiming_clipboard`, `Insertion_failure_sets_failed_tray_notification_clipboard_and_no_retry_then_toggle_rearms` (3/3 passed). They assert clipboard write succeeds, injection is skipped with `elevated_target`, transcript remains on clipboard, failed state + safety-net notification, no retry. | **PASS (integration tests; live elevated target not-verifiable unattended)** |
| 4c | Logs contain no transcript/audio/clipboard contents | Searched all files in `%LOCALAPPDATA%\stt\logs\` for every smoke transcript phrase/term and a 25-char snippet of the original clipboard: **0 matches**. Logs only record counts/paths/states (`chars=`, `samples=`, `trimmedSamples=`, model/backend state, fixed error messages). Source audit: product disk writes are only `ConfigLoader.cs` default config, `VocabularyFile.cs` header seed, and `RotatingFileLogger.cs` log/rotate moves; audio stays in memory; no WAV/GGUF/transcript files written. Data dir contains only config, vocabulary, log, and the two provisioned model files. | **PASS** |
| 5a | No network calls | Source search of `src/Stt` for `HttpClient`/`WebClient`/`WebRequest`/`Socket`/`Dns`/`NetworkStream`/`Download`/`Telemetry`/`Update`: no network API usage (only `AutostartAction.Updated`). Runtime: during a full final-build Dictation Session on the published exe, polled `Get-NetTCPConnection` and `Get-NetUDPEndpoint` for the `stt` PID every 50 ms for 25 s: **0 endpoints observed**. | **PASS** |
| 5b | No installer, updater, or telemetry; Smart App Control note | Publish output contains only `stt` + .NET 10 self-contained runtime + NAudio + Whisper.net + CUDA native runtime files; no installer/updater/telemetry artifacts or code; autostart is a Startup-folder shortcut only. No app-created scheduled tasks or Run keys. Smart App Control registry `HKLM\SYSTEM\CurrentControlSet\Control\CI\Policy\VerifiedAndReputablePolicyState = 0` (off on this machine); the unsigned local build launched and ran every smoke without any SAC prompt or exception. Per spec §3.6, if SAC is turned on later, a one-time Windows exception may be needed; **none was needed now**. | **PASS** |

## Ticket 09 relationship

Ticket 09's checked-in report remains `accepted_with_known_failures` / explicit user waiver
(2026-12-24): acceptance max-clip WER 0.2174 (`ac05_identifiers`) and Vocabulary exact 17/21 fail
numeric gates; regression strict `2:15`->`2.15` remains recorded. No validation result was altered and
no numeric PASS is claimed. Ticket 10 verification proceeded because the user accepted those known
limitations and declined further re-recording.

## User-data safety / restoration

- Before smoke, backed up: `config.json`, `vocabulary.txt`, Startup `stt.lnk`, exact clipboard text
  (533 chars), and the previous log. Models were verified in place and never copied or modified.
- After smoke: `config.json`, `vocabulary.txt`, `stt.lnk` restored and byte-identical to backups;
  clipboard restored exact (533/533 chars, `-ceq` true); published app closed gracefully (0 `stt`
  processes); logs remain append-only under `%LOCALAPPDATA%\stt\logs\stt.log` with no transcript,
  audio, or clipboard content.
- Smoke audio was TTS WAVs generated/kept in the temporary test folder; no WAVs were added to the
  repository or the app folder. The scripted Focus App was a temporary WinForms window.

## Key commands

```powershell
# tests
C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj

# publish (also scripts\publish.ps1)
C:\Users\prate\.dotnet\dotnet.exe publish src\Stt\Stt.csproj -c Release -r win-x64 --self-contained true -o C:\Users\prate\apps\stt

# model hashes
Get-FileHash -Algorithm SHA256 "$env:LOCALAPPDATA\stt\models\ggml-large-v3-turbo.bin","$env:LOCALAPPDATA\stt\models\ggml-silero-v6.2.0.bin"

# logged smoke helper (temporary): sent Ctrl+Alt+D via SendInput, played TTS WAV via SoundPlayer
# into the real default mic, focused a scripted WinForms textbox, and checked target-vs-clipboard.
```

## Post-review republish (2026-12-25)

After the code-review fixes on `ticket/code-review-fixes` (runtime packaging, start cue, product
refactors, validation harness alignment), the self-contained app was re-published to
`C:\Users\prate\apps\stt` with the same command and re-verified on the real target machine.

- **Published artifact:** 255 files total (previous 233), including all three shipped runtime folders:
  `runtimes\win-x64\whisper.dll` (Whisper.net.Runtime CPU), `runtimes\cuda12\win-x64\whisper.dll`,
  `runtimes\vulkan\win-x64\whisper.dll`; `stt.exe` 162,304 bytes, `stt.dll` 137,728 bytes. No
  `config.json`/`vocabulary.txt`/logs/WAV/GGUF files inside the app folder (only the normal runtime
  metadata `stt.runtimeconfig.json`).
- **Runtime-data survival:** before/after publish and after all smoke runs, SHA-256 was identical for
  `config.json` (`EAA99F09…78DB6`), `vocabulary.txt` (`F6B1E73C…CF92415`), both models
  (`1FC70F77…8E2BC69`, `2AA269B7…7FB6987`) and Startup `stt.lnk` (`DC7A3471…8F60`). Existing log
  content was preserved as a byte prefix (`46925` → `58927` bytes appended); searching the log for
  smoke transcript phrases/terms returned **0 matches**.
- **Explicit runtime smoke (published exe):** with only `backend.runtime` changed and config restored
  byte-exact afterward, all three explicit runtimes loaded and proved readback:
  - `cpu`: `backend: model loaded runtime=Cpu … ms=2287` (listening session started, no fallback);
  - `vulkan`: `backend: model loaded runtime=Vulkan … ms=5079` (Silence Rule auto-stop produced
    `no speech detected; returning to idle`, no fallback);
  - `cuda`: `backend: model loaded runtime=Cuda12 … ms=2407` (shipped default).
  No runtime loaded a different library than requested; mismatch rejection remains covered by
  `Runtime_pin_sets_only_requested_runtime_and_rejects_mismatch_without_fallback` and native asset
  presence by `Shipped_runtime_packages_deploy_cpu_cuda12_and_vulkan_windows_natives`.
- **Published E2E smoke (post-refactor):** manual-stop session completed Listening → Batch
  Transcription → Insertion (`insertion: success; mode=clipboard_paste; chars=86`) with Focus App
  text identical to clipboard; Silence Rule auto-stop session completed without a stop key
  (`silence rule auto-stop` → insertion success `chars=63`, clipboard held the new transcript); the
  reused scripted Focus App textbox contained the prior session text plus the new Insertion (the
  script did not clear the UI textbox). Network-observed manual session ran with
  `networkEndpointsObserved=0` and Focus App text identical to clipboard. Missing-model smoke showed
  the typed model-load failure (`model file not found`), tray failed state, and Toggle re-arm to idle
  (`failed state re-armed to idle`); on this rerun the UIA toast text sampler returned empty rather
  than capturing the OS toast (the notification code path is unchanged from ticket 10's observed
  screenshot evidence).
- **Tests after fixes:** `dotnet test` → **181 passed, 0 failed** (172 prior + 9 new: runtime pin/
  assets 2, system sound cues 2, VAD trimmer 4, non-ASCII hotkey consistency 1); Python validation
  unittests → **46 passed**. Rebuilt validation harness re-run on the local corpus was
  behavior-equivalent (0 transcript/VAD-speech differences; A/B identical), so ticket-09 numeric
  results and the explicit user waiver remain unchanged and no numeric PASS is claimed.
