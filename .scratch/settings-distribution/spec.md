# Spec: Settings Window and distributed release

Supersedes specific v1 rules in [`.scratch/local-dictation/spec.md`](../local-dictation/spec.md) (listed in §11). Decisions: ADR [0001](../../docs/adr/0001-distribution-bundled-cuda-in-app-provisioning.md), [0002](../../docs/adr/0002-settings-window-file-backed-autosave.md), [0003](../../docs/adr/0003-hardware-aware-transcription-model-catalog.md). Domain vocabulary lives in [`GLOSSARY.md`](../../GLOSSARY.md).

## 1. Scope

### In scope

- **Settings Window** with General, Vocabulary, and Models & Diagnostics tabs.
- Auto-saving edits to `config.json` and `vocabulary.txt`, live apply for safe keys, restart-required handling for Transcription Model/Transcription Backend changes.
- Hardware-aware static **Transcription Model** catalog, guided Transcription Model + Silero VAD setup, installed Transcription Model management.
- Private early distribution: unsigned portable zip, bundled version-matched CUDA/cuDNN runtime DLLs, license/third-party notices.
- Windows-only, English-only, offline dictation; network only for guided provisioning downloads.
- NVIDIA GPU + CUDA only; user supplies the NVIDIA driver.

### Out of scope (this effort)

- Public-release per-user installer, code signing, in-app updater/update check, public download page.
- New **Transcription Model** validation entries beyond large-v3-turbo fp16/q8_0.
- CPU/Vulkan support promises, languages other than English, microphone selection, cloud backends, live transcription, voice commands.
- Automated WinForms UI automation.

## 2. Domain vocabulary

Use canonical terms from `GLOSSARY.md`: **Settings Window**, **Transcription Model**, **Transcription Backend**, **Vocabulary**, **Dictation Session**, **Toggle**, **Silence Rule**, **Batch Transcription**, **Insertion**, **Focus App**, **Insertion Failure**, **Written Form**. Do not use bare "model" where **Transcription Model** or **Transcription Backend** is meant.

## 3. Distribution (private early release)

- Artifact: unsigned portable zip of the self-contained win-x64 app; documented SmartScreen / Smart App Control warning. Manual updates: replace app folder; `%LOCALAPPDATA%\stt\` data survives.
- Target: Windows 11 x64, NVIDIA GPU with compatible driver. CUDA/cuDNN runtime DLLs (`cudart64_12.dll`, `cublas64_12.dll`, `cublasLt64_12.dll`, cuDNN 9 runtime DLLs) are bundled version-matched with the app; no system-wide CUDA runtime or `PATH` setup required. `nvcuda.dll`/drivers are not redistributed.
- Package includes NVIDIA CUDA EULA / cuDNN SLA texts and `THIRD-PARTY-NOTICES` covering OpenAI/whisper.cpp weights, Silero VAD, Whisper.net, whisper.cpp, and .NET runtime notices. Notices surfaced in **Models & Diagnostics**.
- Public-release prerequisites deferred: per-user installer with Start Menu/uninstall, code signing, update decision.

## 4. Settings Window behavior

- In-process WinForms, single-instance, modeless, owned by the app; one window with tabs **General** (`hotkey`, `autostart`, `silence.timeoutSeconds`, Reset), **Vocabulary**, **Models & Diagnostics** (hardware/runtime status, catalog, installed Transcription Models, version, license notices, open data/log folders).
- Entry points: tray menu `Settings…`; tray icon double-click; second app launch opens/focuses the existing window. Single-instance guard still keeps one process.
- Opening while a **Dictation Session** is listening/transcribing is refused with a tray notice. While open, the **Toggle** hotkey is suspended; re-armed on close.
- Setup-needed startup: if the active **Transcription Model** or Silero VAD file is missing, auto-open the Settings Window. No new tray state: closing without setup leaves the app in tray; **Toggle** yields failed tray state + "not set up — open Settings" notice. Same pattern for unsupported hardware (no NVIDIA/CUDA).

## 5. Auto-save, apply, and validation

No Save/Cancel buttons. Changes persist automatically:

- **General**: save on commit.
  - `hotkey`: key-capture control (one or more of Ctrl/Alt/Shift/Win + A–Z or Space). Probe registration before saving; unavailable/invalid combo keeps previous hotkey + inline error. No silent fallback on save.
  - `autostart`: sync Startup shortcut; failure rolls back the value + inline error.
  - `silence.timeoutSeconds`: numeric 0–3600 s, 0.5 s steps; `0` labelled off. Applies live to the next **Silence Rule** evaluation. Config file contract unchanged (any finite ≥ 0).
  - **Reset** (General only): confirmation, then resets `hotkey`, `autostart`, `silence.timeoutSeconds` to defaults; does not touch **Vocabulary**, Transcription Model settings, or file-only keys.
- **Vocabulary**: multiline editor preserving comments, order, blank lines; shows term count and ~1,500-char warning. Saves after ~500 ms idle and flushes on close. Applies live to the next **Batch Transcription** without restart. Prompt assembly/join constants unchanged.
- **Models**: selection/activation auto-saves `model.file`; switching or Transcription Model changes after backend load need restart → `Restart stt` action. First-run download before backend load needs no restart.
- Failed config/vocabulary write: inline error + Retry; closing with unwritten changes warns.
- Closing during a download confirms and cancels it; no background downloads.

## 6. Files, conflicts, and Vocabulary ownership

- `config.json` and `vocabulary.txt` remain canonical under `%LOCALAPPDATA%\stt\`; no new config schema keys. Writes are atomic.
- `config.json` stays hand-editable. While Settings is open, autosave uses per-field read-modify-write: re-read file, change only edited key, preserve unknown keys and external edits to other keys. If the same key changed externally since load: prompt Reload / Overwrite / Cancel; never silently overwrite.
- `vocabulary.txt` is internal app-owned storage. **Settings Window** is the only supported editing path; seeded header drops restart/hand-edit wording. External edits are unsupported and overwritten on the next app save.
- Logging records settings/download/Transcription Model events and errors; never **Vocabulary** term text, transcript text, audio, or clipboard contents.

## 7. Transcription Models, hardware, and provisioning

- Static catalog pinned in each app release (HTTPS URLs, exact bytes, SHA-256, display name, reference measurements). No remote catalog fetch.
- First release catalog: large-v3-turbo fp16 (~1.6 GB, default/recommended when it fits) and q8_0 (~874 MB). No other entries without validation evidence.
- Hardware detection: NVIDIA GPU name, total VRAM, free disk, runtime status. Disable/deny Transcription Models that cannot fit VRAM + disk. Recommend highest-measured-accuracy fitting Transcription Model. Unsupported hardware shows explicit guidance.
- Metrics: exact bytes/SHA-256; peak VRAM/speed labelled to reference machine (RTX 4060 Laptop) and corpus; accuracy from validation corpus; "not measured" for missing corpus measurements. No fabricated per-GPU speed/accuracy.
- Download flow: explicit click required; preflight free disk; download to `.part` temp in `models\`; verify SHA-256; mismatch deletes partial + Retry. Cancellable. Silero VAD downloaded/verified automatically with first **Transcription Model** into `models\`.
- Multiple Transcription Models may be installed in `%LOCALAPPDATA%\stt\models\`; Silero VAD is a shared sibling. Inactive Transcription Models can be deleted after confirmation; active Transcription Model cannot be deleted. Switching active Transcription Model requires restart.
- Diagnostics: detected hardware/runtime status, active/installed Transcription Models, catalog, app version, license/notices, open data/log folders, copyable guidance for unsupported hardware/missing runtime; no automatic driver/CUDA install.

## 8. Failure handling summary

| condition | behavior |
|---|---|
| Model/VAD missing at startup | Auto-open Settings; Toggle → failed tray + "not set up — open Settings". |
| No NVIDIA GPU / runtime unavailable | Unsupported state in Settings; Toggle same not-set-up path. |
| Hotkey combo taken/unregistrable | Reject capture, keep old hotkey, inline error; no save. |
| Autostart shortcut sync failure | Roll back checkbox, inline error. |
| `silence.timeoutSeconds` invalid | UI control constrains 0–3600 / 0.5 step; config parser unchanged. |
| Config/vocabulary write failure | Inline error + Retry; closing with unwritten changes warns. |
| Same-key external `config.json` change | Reload / Overwrite / Cancel prompt. |
| Download network/disk/hash failure | Keep existing state; cancel partial; error + Retry. |
| Settings open during active session | Refuse open; tray notice. |

## 9. Privacy

Dictation remains offline and zero-retention per v1 §7. Network calls happen only for user-initiated provisioning downloads (pinned HTTPS URLs, SHA-256 verification). Logs never contain transcripts, audio, clipboard contents, or **Vocabulary** term text. Transcription Model deletion removes only the selected GGML `.bin` file in `models\`; shared Silero VAD remains.

## 10. Verification

- Headless xUnit coverage: per-field config read-modify-write/unknown-key preservation/conflict detection; atomic writes; Vocabulary save/header/debounce/live bias update; auto-save validation/rollback; hardware fit/recommendation logic; catalog schema/pinned sizes+SHA; download temp/verify/failure/cleanup; installed Transcription Model listing/deletion/active protection; notices presence.
- Manual WinForms checklist: opening from tray/double-click/second launch, active-session refusal, hotkey suspension/re-arm, auto-save UX, Reset, conflict prompt, download progress/cancel, restart action, unsupported hardware state.
- Evidence recorded under `.scratch/settings-distribution/validation/`; existing v1 tests stay green.
- Current evidence: [08-final-verification.md](validation/08-final-verification.md), [09-code-review-fixes.md](validation/09-code-review-fixes.md), [manual-winforms-checklist-08.md](validation/manual-winforms-checklist-08.md), and [10-manual-winforms-signoff.md](validation/10-manual-winforms-signoff.md).

## 11. Supersessions and traceability

Supersedes v1 spec rules:
- §1 out-of-scope distribution/installers (private early distribution now in scope; public installer/signing deferred).
- §3.5 manual-only Transcription Model provisioning (guided in-app Transcription Model/VAD download; catalog; bundle for distributed release).
- §4.1 tray-only UI / second launch flash-only (Settings Window entry points).
- §4.8 hand-maintained Vocabulary, restart-to-apply, no in-app editor (Settings editor, live apply, app-owned file).
- §4.11 write-once/read-once/restart-to-apply and no hot reload (auto-save editor with live apply for safe keys; config schema unchanged).
- §4.13 default autostart behavior unchanged, but autostart now live-toggles from Settings.
- §10 manual Transcription Model provisioning limitation removed for distributed build; CPU/Vulkan still unsupported for distribution.

ADRs: 0001 distribution/CUDA/provisioning, 0002 Settings Window/auto-save/Vocabulary, 0003 Transcription Model catalog/metrics.
