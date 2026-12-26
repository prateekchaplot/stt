# Manual WinForms sign-off and tray-Exit close-guard fix

**Date:** 2026-12-26
**Branch:** `feat/settings-distribution` (base `7bba762` + uncommitted exit fix)
**Package under test:** fresh build of `stt-1.0.0-win-x64.zip` from the working tree
- Zip bytes: **1,647,380,292**
- Zip SHA-256: `c38130c092ecc15974990f691913a0bea97e37b0ef957fc18d2caacc385d09ac`
- `stt.exe` SHA-256: `22f3d06d8c34debbe08ea9fe355073cca183171af8ecd397c32ea27e1a3bd06b`
- `stt.dll` SHA-256: `ecf15ebf8d49d06b6e0a7b9bf948d3a454e45d5e92b66f21de754305f591b368`
- Zip produced before the exit fix had SHA-256 `fe579a0fbc758547f8234092dd2911d583b6d59fb68baed662da4eb43ec8b473`.

**Method:** human clicked through every interactive stage on the desktop, guided step by step
by the agent; agent verified state via isolated `config.json`, `vocabulary.txt`, `models\`,
Startup folder, and `logs\stt.log` after each stage. This supersedes the prior "MANUAL — NOT
RUN" entries in `manual-winforms-checklist-08.md` (checkboxes updated).

## Environment

- Windows 11 x64, NVIDIA GeForce RTX 4060 Laptop GPU, driver `nvcuda.dll` present.
- Extracted fresh package in `%TEMP%\opencode\manual-verify\app\stt-1.0.0-win-x64`.
- `PATH=C:\Windows\System32;C:\Windows` and `CUDA_PATH` removed for every launch; bundled
  CUDA/cuDNN DLLs loaded from the app folder.
- Isolated runtime profiles (real `%LOCALAPPDATA%\stt` and real Startup shortcut untouched):
  - `profile` — normal profile seeded with fp16 + q8_0 models and Silero VAD, unknown key
    `customUnknown` in config for preservation checks.
  - `profile-fresh` — initially empty `models\`, seeded default missing-model config.
  - `app-unsupported` — temp copy of the package with `cudart64_12.dll` renamed to
    `cudart64_12.dll.disabled`.
- Launches used `LOCALAPPDATA` / `APPDATA` pointed at the isolated profile folders.

## Bug found and fixed during manual verification

**Symptom:** with the Settings Window open, tray **Exit** (or owner close) closed the Settings
Window but left the app running in the tray; no `lifecycle: exit requested` / `shutdown complete`
was logged. Reproduced with Settings open and no download, and with an active Transcription Model
download. Closing Settings via its own **X** correctly left the app in the tray.

**Root cause:** `SettingsForm` is owned by the hidden `MainForm`. WinForms raises
`FormClosing` on owned forms with `CloseReason.FormOwnerClosing` before the owner. `SettingsForm`
did not exempt `FormOwnerClosing`, so its own close guard set `Cancel = true` and closed itself
asynchronously; the cancellation propagated to the owner's `FormClosing`, leaving `MainForm` open
after Settings had already closed. With an active download both guards could also race.

**Fix:**
- Added `src/Stt/Tray/MainFormCloseCoordinator.cs` — testable main-form close orchestration:
  runs the Settings close guard once, cancels the first main-form close while pending, closes
  Settings then re-closes the main form after approval, keeps app alive when the guard refuses,
  skips guard when Settings is closed, exempts forced OS close reasons, deduplicates repeated
  Exit while guard is pending.
- `src/Stt/Program.cs` — uses `MainFormCloseCoordinator` in `MainForm.FormClosing`.
- `src/Stt/Settings/SettingsForm.cs` — exempts `CloseReason.FormOwnerClosing`; Settings **X**
  still runs its normal close guard and leaves the app in the tray.
- Added `tests/Stt.Tests/MainFormCloseCoordinatorTests.cs` (8 tests: active download refusal/
  approval + cancel/wait cleanup + Settings closed before owner re-close, no-download ordering,
  no Settings open, forced close reasons, repeated exit deduplication, Settings X leaves app
  running) and extended `FakeDownloadGuard.WaitOverride`.

**Verification after fix:** rebuilt package (`c38130c0…`) and retested:
- Tray Exit during active fp16 download → dialog → **Yes**: log `models: download cancelled`,
  `settings: window closed`, `hotkey: re-armed`, `lifecycle: exit requested`,
  `lifecycle: shutdown complete`; `models\` contained only q8_0 + VAD (no `.part`); tray icon gone.
- Tray Exit with Settings open and no download: exits cleanly.
- Closing Settings via **X** no longer exits the app.

## Manual results by checklist area

All items in `manual-winforms-checklist-08.md` passed except the explicit limitations in §4 below.

### 1. Entry points and single instance — PASS
- Tray menu shows **Settings…** above **Exit**; opens one modeless Settings Window with tabs
  General / Vocabulary / Models & Diagnostics and no Save/Cancel buttons.
- Tray double-click and tray menu while open focus the existing window (no duplicates).
- Second launch exits `0`, keeps one process, opens/focuses Settings (`second-launch` trigger).
- Closing Settings via **X** leaves app running in tray. Tray Exit exits completely.

### 2. Hotkey suspend/re-arm — PASS
- Toggle hotkey (Ctrl+Alt+D) does nothing while Settings is open; re-armed on close.
- Invalid capture (`K` alone) shows inline error and keeps old hotkey/config unchanged.
- Successful capture `Ctrl+Alt+K` saves; close re-arms new combo; new combo runs a session;
  old combo does nothing. Reset restores Ctrl+Alt+D and old combo works again.

### 3. Active-session refusal — PASS
- During listening session, tray menu, tray double-click and second launch were each refused
  with tray notice and no Settings Window (`settings: open refused ... session active`); after
  stopping, Settings opened normally.

### 4. Setup-needed startup and unsupported hardware — PASS
- Fresh isolated profile with missing Transcription Model/VAD auto-opened Settings
  (`setup: blocked=True modelMissing=True vadMissing=True hardwareUnsupported=False`), tray
  state unchanged; closing Settings left app in tray; Toggle refused with failed state/notice
  (`settings: toggle refused; not set up — open Settings`) and started no session.
- Unsupported-runtime temp copy (`cudart64_12.dll.disabled`) auto-opened Settings with
  `hardwareUnsupported=True`; Models & Diagnostics showed explicit missing-runtime guidance
  and working **Copy guidance**; Toggle refused with not-set-up notice.
- First-run download of q8_0 + Silero VAD in fresh profile auto-activated with
  `restartRequired=False`; closing Settings and pressing Toggle ran a session without restart
  (`backend: Transcription Model loaded runtime=Cuda12`); setup banner cleared.
- Real no-NVIDIA-GPU machine not available for manual run (missing-runtime state exercised in
  temp package copy; headless no-GPU tests cover).

### 5. General auto-save, validation, rollback — PASS
- Silence timeout: `0` shows **Off**; `2.5` saves/live-applies; typed `4000` was clamped by the
  control to `3600` (expected UI constraint); live apply logged per change.
- Autostart on creates isolated Startup `stt.lnk`, off removes it; config updated each time.
- Hotkey write failure, silence config write failure, vocabulary write failure, activation
  write failure and delete failure all showed inline errors; Retry succeeded after clearing
  read-only/failure precondition (see also post-review checks).
- Reset General: confirmation dialog defaulted to **No**; No changed nothing; Yes reset hotkey
  to `Ctrl+Alt+D`, silence to `3 s`, autostart to its default (`true`, shortcut retained) while
  preserving Vocabulary (7 terms), `model.file`, file-only keys (`beamSize`, `silence.rmsThreshold`,
  `vad.threshold`, `backend.runtime`) and unknown key `customUnknown`.

### 6. Vocabulary editor — PASS
- Comments/order/blank lines preserved; stats counted 3 terms; debounce ~500 ms; live bias
  updates logged (no term text logged).
- Pasting >1500 chars showed the orange 1,500-character warning; undo cleared it back to 3 terms.
- Read-only write failure showed inline `could not save vocabulary — retry` + Retry; closing
  with unsaved/failed changes produced both close confirmations (`Vocabulary changes have not
  been saved...`, `Vocabulary could not be saved...`); keeping open with No preserved content.
- Retry saved pending term and live-applied. Reopening after confirmed close flushed pending
  term. External edit to `vocabulary.txt` was overwritten on next app save (`ExternalBogusTerm`
  gone; final terms AlphaTerm/BetaTerm/ZephyrQuokka/GammaTerm/EpsilonTerm/ZetaTerm/EtaTerm).

### 7. Config conflict prompt — PASS
- External edit while Settings open: `silence.timeoutSeconds` 3→8 plus other key `vad.threshold`
  0.5→0.7. Changing timeout in UI prompted **`config.json changed`** with key, loaded/current
  values, **Reload / Overwrite / Cancel** and default Cancel.
- **Cancel**: inline `change cancelled — config.json has a newer value for this setting`; file
  stayed at external 8/0.7.
- **Reload**: external 8 adopted and live-applied; log `reloaded after conflict`; other external
  key preserved.
- Second external edit 8→9 and `vad.threshold` 0.7→0.9; **Overwrite** saved UI value 4 while
  preserving external `vad.threshold: 0.9`, `customUnknown` and `model.file`.
- Hotkey/autostart/model-file conflict paths covered by existing headless tests.

### 8. Models & Diagnostics, downloads, notices — PASS
- Diagnostics showed NVIDIA RTX 4060 Laptop GPU, total VRAM, free disk, runtime status, stt
  version `1.0.0`, active Transcription Model.
- Catalog showed exactly fp16 (Recommended) and q8_0 with exact bytes, SHA-256 lines
  (`1fc70f77…`, `317eb69c…`), labelled RTX 4060 Laptop reference machine/corpus, peak VRAM,
  accuracy (`0.0412 content WER (validation acceptance corpus...)`; q8_0 `not measured`),
  statuses, disabled Download for installed models.
- Installed rows showed sizes/states; active `Delete (active)` disabled; Silero VAD installed
  status; **Open data folder** and **Open logs folder** opened isolated folders.
- Notices box showed `stt - THIRD-PARTY NOTICES`, OpenAI/whisper.cpp weights (GGML `.bin`, not
  GGUF), Silero VAD, Whisper.net, whisper.cpp, .NET 10 runtime, NVIDIA CUDA/cuDNN notices and
  inlined `=== Packaged license text: LICENSE-NVIDIA-CUDA-EULA.txt ===` and
  `=== Packaged license text: LICENSE-NVIDIA-CUDNN-SLA.txt ===`.
- Download flow (fresh profile): explicit Download q8_0 showed progress; Cancel showed inline
  `Download cancelled.` + Retry and `.part` cleanup; Retry + close-during-download showed the
  confirmation dialog, No kept it running, Yes cancelled/waited/cleaned/closed Settings; full
  q8_0 (874,188,075 bytes) + Silero VAD (885,098 bytes) download verified SHA and installed.
- Deliberate hash-mismatch, disk-full and network-failure UI fault injection were not performed
  manually (no safe way to corrupt pinned HTTPS/disk without impacting the machine); covered by
  headless `ModelProvisioningTests` / `ModelsDiagnosticsPresenterTests` (see `08-final-verification.md`).

### 9. Post-review interactive checks — PASS
- Close during download waits for `.part` cleanup including tray **Exit**: verified with
  active fp16 download and rebuilt package; tray Exit fixed and exits cleanly; no `.part` left.
- Activation write failure (config read-only) showed inline error + **Retry**; Retry switched
  active q8_0 → fp16 (`restartRequired=True`).
- Switching A→B kept A (loaded q8_0) protected from deletion until restart; switching back to
  q8_0 cleared restart-required (`restartRequired=False`, banner cleared).
- **Restart stt** relaunched app: new PID, config active fp16, backend loaded fp16 with
  `runtime=Cuda12`; old process exited cleanly.
- Pre-load download with usable active fp16: deleted q8_0 (confirm dialog; `models: deleted`),
  re-downloaded q8_0 (~3.5 min; `models: installed`), active stayed fp16, no `model.file`
  activation write, no restart-required banner.
- Delete failure (q8 file read-only) showed inline error + **Retry**; Retry deleted only
  q8_0, leaving active fp16 + shared Silero VAD.
- Catalog SHA-256 and packaged NVIDIA license texts verified visually (above).
- Non-fitting installed Transcription Model `Use` denial not manually reproducible on this
  RTX 4060 Laptop because both catalog entries fit VRAM + disk; covered by headless tests
  (`ModelsDiagnosticsPresenterTests.Activation_is_denied_for_non_fitting_model_and_vad_repair_is_guarded`,
  `ModelRankingTests`).

### 10. Autostart sync failure rollback — PASS
- Isolated `stt.lnk` set read-only while config `autostart: true`; unchecking autostart showed
  inline error `could not update the startup shortcut`, checkbox rolled back to checked and
  config stayed `true`; clearing read-only and unchecking succeeded (`autostart: false`,
  shortcut removed).

## Automated verification

- Full headless suite after exit fix:
  `C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj --nologo -v q`
  — **391 passed, 0 failed, 0 skipped** (was 383 before the 8 new close-coordinator tests).
- Packaged app tests still green; exit-fix tests in `MainFormCloseCoordinatorTests`.

## Remaining limitations (unchanged/honest)

- No physical no-NVIDIA-GPU machine; unsupported hardware path manual run used missing bundled
  `cudart64_12.dll` in a temp package copy; headless tests cover no-GPU.
- Deliberate hash-mismatch/disk-full/network-failure UI retries were validated headlessly only.
- Non-fitting Transcription Model activation denial was validated headlessly only (both catalog
  models fit the available RTX 4060 Laptop).
- Temp test artifacts under `%TEMP%\opencode\manual-verify\` are disposable and outside the repo.
- Source fix + tests are uncommitted in the working tree pending maintainer approval.

## Sign-off

Human interactive WinForms verification completed and passed on 2026-12-26, with the limitations
above noted. Ticket 08 can close.
