# Final verification and portable-package smoke (ticket 08)

**Date:** 2026-12-25 (local, UTC+05:30)
**Branch:** `ticket/08-final-verification` (merged `feat/settings-distribution` @ `abd947f` before final run)
**Result:** Automated suite PASS; packaged portable-zip fresh-profile smoke PASS for the checks below;
interactive WinForms UI sign-off remains **open for a human** (see `manual-winforms-checklist-08.md`).

**Post-review fixes:** code-review findings and fixes recorded in `09-code-review-fixes.md` (fix commit `863f665`, merged `c2d39f7`); full suite re-verified at `feat/settings-distribution` tip `c2d39f7` — **383 passed, 0 failed, 0 skipped**.

**Manual sign-off update (2026-12-26):** interactive WinForms sign-off completed on rebuilt package SHA-256 `c38130c092ecc15974990f691913a0bea97e37b0ef957fc18d2caacc385d09ac` in isolated profiles; all checklist items passed (limitations noted). Found and fixed a tray-Exit close-guard bug (`MainFormCloseCoordinator` + 8 tests); full suite now **391 passed, 0 failed, 0 skipped**. Details: `10-manual-winforms-signoff.md`; checklist updated in `manual-winforms-checklist-08.md`.

## 1. Full test suite

Command:

```powershell
C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj --nologo -v q
```

Result: **361 passed, 0 failed, 0 skipped** (duration ~1-5 s).
- Starting run on `abd947f`: 359 passed. Ticket 08 added 2 isolation tests in
  `AppPathsTests` (361 total).
- v1 tests unchanged/green: against v1 commit `4412cf2`, all 18 untouched v1 test files are
  byte-identical; `DictationControllerTests.cs` has additive live-apply tests from earlier
  tickets; `AppPathsTests.cs` has the 2 additive ticket-08 isolation tests. No v1 test was
  removed or weakened.
- New headless coverage present and passing: `SettingsConfigStoreTests`, `SettingsServiceTests`,
  `SettingsPresenterTests`, `SettingsWindowCoordinatorTests`, `VocabularyStoreTests`,
  `VocabularyAutoSaverTests`, `ToggleHotkeyManagerTests`, `HotkeyCaptureRulesTests`,
  `SetupStateTests`, `ModelCatalogTests`, `ModelRankingTests`, `HardwareDetectorTests`,
  `ModelProvisioningTests`, `InstalledModelStoreTests`, `ModelsDiagnosticsPresenterTests`,
  `ThirdPartyNoticesTests`, `DistributionPackagingTests`, `AppPathsTests`.

## 2. Ticket-08 code change for isolated-profile verification

`.NET`'s `Environment.GetFolderPath(LocalApplicationData/Startup)` ignores `LOCALAPPDATA`/`APPDATA`
environment overrides, so a packaged-exe smoke could not run with a truly isolated profile without
touching real user data/Startup. Minimal change:

- `src/Stt/AppPaths.cs`: `ForCurrentUser` resolves `LOCALAPPDATA` from the environment when set
  (fallback unchanged); new `ResolveStartupDirectory` resolves `APPDATA` when set (fallback
  unchanged). Tests: `AppPathsTests.Local_app_data_environment_override_isolates_current_user_profile`,
  `AppPathsTests.Startup_directory_honors_app_data_override_for_isolated_profile`.
- `src/Stt/Program.cs`: startup folder uses `AppPaths.ResolveStartupDirectory`.
- `README.md`: runtime-data docs updated for Settings auto-save / app-owned Vocabulary / isolated
  smoke env; evidence links added.
- `.scratch/settings-distribution/spec.md` §10: evidence links added.

### Incident disclosed (real Startup shortcut during first smoke attempt)

The first fresh-profile attempt ran before `APPDATA` isolation was added. It pre-seeded
`autostart:false`; packaged startup called `autostart: shortcut removed (autostart disabled)` and
deleted the real per-user Startup shortcut `stt.lnk`. No other real user file was modified.
The shortcut was recreated with the original target `C:\Users\prate\apps\stt\stt.exe`, working
directory `C:\Users\prate\apps\stt`, description `stt local dictation`, size 1,023 bytes.
Its SHA-256 changed from `DC7A34719D434721470CB394842AD67138221975670FFB91F934621C6E016F60` to
`0A45F4A719E009E315CF8F8A3656D1367AABDF0D65D8B5B59C5444A8C635FDBE` (shortcut metadata differs
despite identical target/working folder/description). After adding `APPDATA` isolation, all
subsequent smoke launches left the real profile and this restored shortcut byte-identical
(SHA-256 before/after verified for `config.json`, `vocabulary.txt`, both Transcription Model files, and
`stt.lnk`). `C:\Users\prate\apps\stt` was never touched.

## 3. Portable package (fresh build into temp, not `C:\Users\prate\apps\stt`)

Command:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package.ps1 `
  -DistDirectory C:\Users\prate\AppData\Local\Temp\opencode\ticket08-dist
```

Artifact:

- Folder: `C:\Users\prate\AppData\Local\Temp\opencode\ticket08-dist\stt-1.0.0-win-x64\`
- Zip: `stt-1.0.0-win-x64.zip` — **1,647,371,041 bytes** (1,571.1 MB reported by script)
- Zip SHA-256: `4d716d68481d262695ad3e8e473046a68bccb6f21cef44c050915321d16a12bc`
  (matches script output and independent `Get-FileHash`)
- Top-level zip folder: `stt-1.0.0-win-x64/`
- Zip entries / extracted files: **272 files**, **2,664,454,863 bytes** uncompressed
- Extracted to `...\ticket08-smoke\app\stt-1.0.0-win-x64` (31,546 ms extract via .NET ZipFile)
- Script verified pinned CUDA/cuDNN source DLLs and staged hashes; independent verification of all
  **13 pinned runtime DLLs** in the extracted package against `packaging/cuda-runtime.json`:
  **0 failures**.
- No `nvcuda*.dll` or `nvblas*` in package; no `config.json`, `vocabulary.txt`, `logs/`, or
  `models/` inside package.

Key hashes (extracted package):

| File | Bytes | SHA-256 |
|---|---:|---|
| `stt.exe` | 162,304 | `914cecf2502e5f3fd8e68fc197a40f86a66f278ddaf85686dd7d689c5f6de613` |
| `stt.dll` | 359,424 | `d95ae739a3c631aa9892aaedeb6ef8fb61a6887c9e2a583f5231df03987c753b` |
| `THIRD-PARTY-NOTICES.txt` | 2,151 | `ce45930471bd4580900206dc20cb32bf30888287012302ffa24649941759143e` |
| `LICENSE-NVIDIA-CUDA-EULA.txt` | 78,594 | `d81ab414a6656209719804c67f2539f67a852f8211dfc276c4004b1ec7a5d38e` |
| `LICENSE-NVIDIA-CUDNN-SLA.txt` | 18,590 | `c8cb6b13294e33d1f05b10cd5b818daadc45b1045a133b9d9f2cf0449f1a2c09` |
| `README.md` | 5,688 | `bb118eccb36c23078af6ab6fd83bcd4ef1bdf530c152ba6e5b8e8207d4f17aee` |

Notices check:

- `THIRD-PARTY-NOTICES.txt` matches `packaging/THIRD-PARTY-NOTICES.txt` and
  `ThirdPartyNotices.RenderText()` (test `DistributionPackagingTests.Packaging_notices_file_matches_the_in_app_third_party_manifest`).
- Legal notice wording uses GGML `.bin` for Transcription Model weights (not GGUF).
- Coverage strings present: OpenAI, whisper.cpp, Silero VAD, Whisper.net, .NET, CUDA, cuDNN; GGML `.bin` wording for weights.
- In the packaged app, `ThirdPartyNotices.RenderText()` also inlines `LICENSE-NVIDIA-CUDA-EULA.txt` and
  `LICENSE-NVIDIA-CUDNN-SLA.txt` next to `stt.exe`; from source/test without those files, license links are the fallback.
- LICENSE files present and content validated by `DistributionPackagingTests.Bundled_nvidia_license_texts_are_present_and_complete`.
  Note: ticket 07 recorded LF byte counts (77,027 / 18,433); this Windows working-tree checkout
  has CRLF (`git ls-files --eol`: `i/lf w/crlf`), hence the larger packaged byte counts above;
  text content is the checked-in text.
- `README.md` in package matches repo `README.md` byte-for-byte.
- `packaging/` notices/license copy in package: 4 files (notices + CUDA EULA + cuDNN SLA + README).

## 4. Fresh-profile smoke from extracted zip

Isolation used for all packaged-exe runs:

```powershell
$env:LOCALAPPDATA = '<temp>\ticket08-smoke\profile-*'
$env:APPDATA      = '<temp>\ticket08-smoke\profile-*\AppDataRoaming'
$env:PATH         = 'C:\Windows\System32;C:\Windows'   # no CUDA on PATH
Remove-Item Env:CUDA_PATH
```

`C:\Windows\System32\cudart64_12.dll` = absent; `PATH` CUDA entries = 0;
`C:\Windows\System32\nvcuda.dll` = present (NVIDIA driver supplies it, as required).
Config in isolated profiles was pre-seeded with default values and `autostart:false` (so no
shortcut would be created even inside the isolated profile); `model.file` uses `%LOCALAPPDATA%`.
Snapshots of real `%LOCALAPPDATA%\stt\config.json`, `vocabulary.txt`, both Transcription Model files and Startup
`stt.lnk` were taken before/after; final result: **unchanged (True)**.

### 4a. Missing Transcription Model/VAD → auto-open Settings; Toggle refusal

Profile `profile-fresh` (empty `stt\models`). Ran extracted `stt.exe` with above env:

- Log: `setup: blocked=True modelMissing=True vadMissing=True hardwareUnsupported=False`
- Log: `autostart: disabled; no shortcut present` (isolated `APPDATA`; real shortcut untouched)
- Log: `settings: opened; hotkey suspended`, then `settings: opening window trigger=setup-auto-open`
- Win32 window enumeration for PID: `stt Settings` Visible=`true`, hidden main `stt` Visible=`false`
  (class `WindowsForms10.Window.8.app...`).
- Settings close (`WM_CLOSE` to Settings window): log `settings: window closed`,
  `hotkey: re-armed Ctrl+Alt+D`, `settings: closed; hotkeyRearmed=True`; process stayed alive.
- Toggle attempt via synthetic `Ctrl+Alt+D` while Settings closed: log
  `settings: toggle refused; not set up — open Settings`; no `session: listening`; no session started.
- Main hidden window `WM_CLOSE`: `lifecycle: exit requested` → `lifecycle: shutdown complete`;
  artifact/log under isolated profile only (`config.json`, `vocabulary.txt`, `logs\stt.log`).

### 4b. Transcription Model + Silero VAD provisioning download/verify

Because UI click automation is out of scope and a multi-GB fp16 download was avoided, the
smaller pinned **q8_0** Transcription Model (874 MB) plus Silero VAD were downloaded through the packaged
assembly's real provisioning service (`ModelProvisioningService.CreateDefault` → real
`HttpModelDownloadSource` + `SystemModelDiskSpaceProbe`) in a temporary probe project built in
`%TEMP%` referencing the extracted package `stt.dll` (probe files never added to package).

Command (isolated `LOCALAPPDATA=...\profile-q8`, no CUDA on PATH):

```powershell
C:\Users\prate\.dotnet\dotnet.exe <temp>\probe.dll provision q8
```

Observed (`provision-q8.log`):

- `status=Installed error=`; elapsed `325324 ms` (~5.4 min)
- `modelFile bytes=874188075 sha256=317eb69c11673c9de1e1f0d459b253999804ec71ac4c23c17ecf5fbe24e259a1`
  (matches `ModelCatalog.Q8Entry` pinned bytes/SHA)
- `vadFile bytes=885098 sha256=2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987`
  (matches `SileroVadArtifact` pinned bytes/SHA)
- `leftoverParts=0`
- `53,443` progress lines including Downloading (0→1.000) and `stage=Verifying` for both
  `TranscriptionModel` and `SileroVad`; service log:
  `models: installed artifact=ggml-large-v3-turbo-q8_0.bin bytes=874188075`,
  `models: installed artifact=ggml-silero-v6.2.0.bin bytes=885098`,
  `models: provisioning complete artifact=ggml-large-v3-turbo-q8_0.bin vad=ggml-silero-v6.2.0.bin`.
- Pinned URL check (`Invoke-WebRequest -Method Head`): fp16 200 / 1,624,555,275 bytes;
  q8_0 200 / 874,188,075 bytes; Silero VAD 200 / 885,098 bytes.
- Automated equivalents cover hash/size mismatch deletion+retry, cancel/close cleanup,
  network errors/preflight, VAD repair, and presenter progress/Retry/close guard
  (`ModelProvisioningTests.*`, `ModelsDiagnosticsPresenterTests.*`).

### 4c. Dictation usage with bundled runtime, no CUDA on PATH

Profile `profile-q8` with `model.file = %LOCALAPPDATA%\stt\models\ggml-large-v3-turbo-q8_0.bin`
(downloaded above), vocabulary `ZephyrQuokka`, restricted PATH above, `nvcuda.dll` driver present.

- Startup log: `setup: blocked=False modelMissing=False vadMissing=False hardwareUnsupported=False`;
  no Settings auto-open.
- Second launch: second `stt.exe` exited code `0`; `sttProcessCount=1`; log
  `single-instance: second launch acknowledged; opening/focusing Settings Window` and
  `settings: opening window trigger=second-launch`; `stt Settings` window visible; closing it
  logged `hotkey: re-armed Ctrl+Alt+D` / `hotkeyRearmed=True`, primary process stayed running.
- Scripted WinForms Focus App (`STT Focus Target` visible, `SetForegroundWindow` verified foreground
  before/during/after dictation), TTS WAV (`Please remind me to review the deployment checklist tomorrow morning.`)
  played through default speakers into default mic. Synthetic Toggle `Ctrl+Alt+D` start/stop.
- Actual log sequence:
  - `session: listening; sessionId=1 format=48000Hz/2ch`
  - Backend load used path `...\profile-q8\stt\models\ggml-large-v3-turbo-q8_0.bin` with `runtime=Cuda12` and VAD `...\ggml-silero-v6.2.0.bin`.
  - Backend ready log: `runtime=Cuda12 beamSize=1 vad.threshold=0.5 ms=925`.
  - `session: capture stopped; samples=...; sessionId=1`
  - `backend: transcription complete; samples=117280 trimmedSamples=51040 chars=69 ms=600`
  - `insertion: success; mode=clipboard_paste; chars=69; modifier_releases=0; inputs=4`
  - `session: insertion complete; returning to idle`
- Clipboard transcript length 69; Focus App textbox content length 69; `focusEqualsClipboard=True`
  (exact text `Please remind me to review the deployment checklist tomorrow morning.`).
- App exited gracefully (`WM_CLOSE` main window): `lifecycle: exit requested` → `shutdown complete`.
- Note: intermediate harness runs 1-3 were discarded (Focus App capture/focus harness issues); run 4
  is the verified result with foreground checks and `focusEqualsClipboard=True`.

### 4d. Unsupported runtime state (packaged executable)

To exercise unsupported-hardware path on this NVIDIA machine without touching installed app,
`cudart64_12.dll` was temporarily renamed only inside the **temp extraction**, with isolated
profile whose `model.file` pointed at the downloaded q8 Transcription Model + sibling VAD:

- Log: `setup: blocked=True modelMissing=False vadMissing=False hardwareUnsupported=True`
- Log: `settings: opening window trigger=setup-auto-open`; visible `stt Settings` window; closed
  gracefully; `cudart64_12.dll` restored and hash matched staged package (`runtimeRestored=True`).
- Automated no-GPU and runtime-missing guidance/copy/disable tests listed in checklist.

### 4e. Privacy and network scan

- Log privacy: searched all isolated logs (including provisioning/usage/unsupported runs) for
  `ZephyrQuokka`, `PRIVATE_CLIPBOARD_MARKER_8472`, and every transcript word/phrase
  (`Please`, `remind`, `review`, `deployment`, `checklist`, `tomorrow`, `morning`): **0 hits**.
  No `.wav`/`.mp3`/`.flac` files under isolated profiles; audio stays in memory.
- Source audit (`src/Stt/**/*.cs`): only network client is `HttpModelDownloadSource` (`HttpClient`)
  used by `ModelProvisioningService` for pinned HTTPS URLs; no telemetry/updater/installer files
  in `src/Stt`, `packaging`, `scripts` (`SetupState.cs` is state code, not an installer).
- Runtime network poll during packaged usage session: `Get-NetTCPConnection -OwningProcess` and
  `Get-NetUDPEndpoint -OwningProcess` every 50 ms for 20 s → `observedEndpoints=0`,
  `uniqueEndpoints=0`.
- Provisioning service performs network access only on explicit `ProvisionAsync` request; no
  network at construction/open (`Construction_starts_no_download_and_makes_no_network_request`).
  The local probe did not itself capture remote socket endpoints; the real download commands above
  used the pinned `huggingface.co` URLs in `ModelCatalog`/`SileroVadArtifact`.

## 5. Limitations / remaining sign-off

- **Interactive WinForms UI not run by the agent**: tray menu/double-click, active-session tray
  notices, hotkey capture control, Reset/conflict/close dialogs, visual error/Retry UX, visual
  guidance/Copy button, notices viewer, folder shortcuts, download progress/cancel/close dialog,
  Transcription Model delete/switch/Restart button relaunch, and all visual checks require a human. See
  `manual-winforms-checklist-08.md` (every interactive item unchecked).
- No physical no-NVIDIA-GPU machine available; unsupported path exercised via missing bundled
  runtime DLL in temp extraction plus headless no-GPU tests.
- Real-network packaged download was exercised through the provisioning service using packaged
  `stt.dll` in a temp probe (not a UI button click) and only for q8_0 (~874 MB); fp16 (~1.6 GB)
  was not downloaded. Hash mismatch/cancel/network failure/disk-full were exercised with automated
  fake-source tests, not by corrupting live network/disk.
- Package is unsigned; SmartScreen/Smart App Control warnings documented in README were not
  re-tested (noted in v1 verification as SAC off on this machine). No installer/code signing/
  updater added.
- Manual human sign-off required before closing ticket 08: run `manual-winforms-checklist-08.md`.
