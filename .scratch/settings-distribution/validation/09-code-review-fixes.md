# Code-review fixes verification

**Branch:** `ticket/code-review-fixes` (based on `feat/settings-distribution` tip `89c6564`)
**Scope:** Fix all Standards and Spec review findings from the code review of `feat/settings-distribution` vs `main`.

## Automated verification

- Full headless suite: `C:\Users\prate\.dotnet\dotnet.exe test tests\Stt.Tests\Stt.Tests.csproj --nologo -v q` — PASS, **383 passed, 0 failed, 0 skipped** re-verified on `feat/settings-distribution` tip `c2d39f7` (2026-12-25).
- New/expanded automated coverage for the review fixes:
  - `LocalWhisperBackendTests.Options_provider_is_re_evaluated_before_each_load_attempt` — backend re-reads Transcription Model path/options before loading; first-run activation is usable on next Toggle without restart.
  - `ModelsDiagnosticsPresenterTests.Pre_load_download_does_not_auto_activate_when_usable_active_model_exists` — pre-load download does not steal active Transcription Model when a usable one exists.
  - `ModelsDiagnosticsPresenterTests.Switching_back_to_loaded_model_clears_restart_required`, `InstalledModelStoreTests.Loaded_model_is_protected_from_deletion_after_switch_and_switching_back_clears_restart_required`, `SettingsServiceTests.Restart_required_uses_loaded_backend_baseline_and_switching_back_clears_it` — restart-required baseline uses the loaded backend path and clears when returning to it; activation goes through `SettingsService.SetModelFile`.
  - `SettingsServiceTests.Hotkey_conflict_reload_*`, `Autostart_conflict_reload_*` — Reload keeps runtime hotkey/tray notification/autostart shortcut consistent with reloaded config.
  - `ModelsDiagnosticsPresenterTests.Activation_is_denied_for_non_fitting_model_and_vad_repair_is_guarded`, `ModelRankingTests.Disk_fit_includes_silero_vad_bytes`, catalog SHA-256 assertions — non-fitting activation denial, VAD repair guard, VAD bytes in fit, SHA-256 surfaced.
  - `ModelsDiagnosticsPresenterTests.Download_completion_and_auto_activation_are_dispatched_to_ui_thread`, `Download_progress_raises_progress_event_without_full_state_events`, `Busy_download_rejection_does_not_mutate_active_download_state`, `ModelProvisioningTests.Progress_reports_are_throttled_for_large_payloads_and_include_completion` — UI-thread marshalling, progress throttling, progress-only UI updates, safe busy rejection.
  - `ModelsDiagnosticsPresenterTests.Closing_during_download_confirms_cancels_waits_and_cleans_up_partial`, `SettingsWindowCoordinatorTests.Tray_or_owner_close_guard_confirms_cancels_waits_and_closes_settings_window`, `SettingsPresenterTests.Closing_during_model_download_confirms_and_cancels_download` — close/Exit waits for cancel cleanup.
  - `ModelsDiagnosticsPresenterTests.Failed_activation_write_offers_retry_and_retry_applies`, `Failed_delete_offers_retry_and_retry_deletes` — Retry for failed `model.file` activation/delete.
  - `ThirdPartyNoticesTests.Manifest_describes_GGML_bin_weights_not_GGUF`, `Render_text_inlines_packaged_nvidia_license_texts_when_present_and_falls_back_to_links` — legal notice wording and packaged NVIDIA license texts (inline or link fallback).
  - `HardwareDetectorTests.Windows_probe_falls_back_to_PATH_when_runtime_dlls_are_not_app_local` — runtime detection checks app-local DLLs then PATH, matching README/source/publish behavior; bundled package behavior unchanged.
- v1 tests remain green (no v1 tests removed or weakened).

## Fix notes

- Transcription Backend now resolves options from current settings at each load attempt; production Transcription Model activation routes through `SettingsService.SetModelFile`; `SettingsService` computes restart-required against the backend-loaded baseline (or false before load).
- First-run auto-activation before backend load requires no usable active Transcription Model file.
- Non-fitting Transcription Models are denied on activation as well as download; catalog/ranking includes Silero VAD bytes in disk fit; VAD repair is denied on unsupported/non-fitting hardware.
- Conflict Reload adopts the external value into runtime hotkey binding/tray notification and Startup shortcut sync.
- Download completion/activation/conflict prompts marshal to the UI thread via `UiThreadInvoke`; provisioner throttles progress to percentage changes; Settings Window updates only progress controls on progress events; busy rejection leaves active download state untouched.
- Closing Settings during download confirms, cancels, and awaits cleanup; tray Exit / owner close runs the same close guard before the main form closes; forced OS shutdown remains exempt.
- Active or runtime-loaded Transcription Model deletion protection; Retry controls for failed activation/delete writes; notices use GGML `.bin`; packaged NVIDIA license texts surface in the notices viewer when present.
- Shared helpers extracted: `ByteSizeFormatter`, `ConfigFields`, `DiskSpace`, `VocabularyFile` content/logging helpers; `SettingsForm` Models tab view binding split into `SettingsForm.Models.cs`; `ModelsDiagnosticsPresenter` provisioning/progress/activation split into `ModelsDiagnosticsPresenter.Provisioning.cs`; removed duplicate `FormatBytes`, config validation/name mapping, `-0` no-ops, dead `IHotkeyRegistrar` defaults, `IsDownloading` alias, unused `SileroVadPath` properties; cancellation retry bookkeeping de-duplicated in `SettingsPresenter`.
- Judgement calls deferred with rationale: `ModelArtifact` field duplication (Silero VAD artifact is not a catalog `TranscriptionModelEntry`; interface extraction would churn provisioning APIs for little gain), `SetupGate`/`SetupToggleGate` split kept (thin but public test seams), and manifest/packaging duplication kept test-guarded.

## Remaining manual sign-off (not executed by agent)

**Update 2026-12-26:** interactive WinForms manual sign-off was executed with human guidance and
passed; see `10-manual-winforms-signoff.md`. A tray-Exit close-guard bug found during sign-off was
fixed with `MainFormCloseCoordinator` + 8 tests (391 total passed). The historical list below is
retained for traceability; limitations (no physical no-GPU machine, deliberate hash/disk/network
UI fault injection, non-fitting model Use denial covered headlessly) are recorded in
`10-manual-winforms-signoff.md`.

The historical interactive WinForms checklist was **NOT RUN** before 2026-12-26:

- Close-during-download confirmation/cancel/wait including tray Exit.
- Retry buttons for failed activation/delete writes.
- Non-fitting installed Transcription Model disabled/denied activation and VAD repair guard in UI.
- Pre-load download with usable active Transcription Model not switching the active Transcription Model.
- Switching back clears restart-required banner; A→B keeps A protected from deletion until restart.
- Catalog SHA-256 line and packaged notices viewer inline NVIDIA license texts.
- Existing interactive flows in `manual-winforms-checklist-08.md` and `manual-winforms-checklist-06.md`.
