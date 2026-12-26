# Consolidated manual WinForms checklist — ticket 08

**Date:** 2026-12-25 (automated evidence); manual sign-off 2026-12-26
**Branch:** `ticket/08-final-verification`; manual sign-off on `feat/settings-distribution` + exit fix
**Package under test:** `stt-1.0.0-win-x64.zip` (automated run SHA-256 `4d716d68481d262695ad3e8e473046a68bccb6f21cef44c050915321d16a12bc`; manual sign-off rebuilt package SHA-256 `c38130c092ecc15974990f691913a0bea97e37b0ef957fc18d2caacc385d09ac`)

This consolidates the manual interactive checks from `manual-winforms-checklist-05.md` and
`manual-winforms-checklist-06.md` for final sign-off.

**Status legend**

- `[x] AUTO/EVIDENCE` — covered by executed headless tests, packaged smoke harness, or observed
  packaged-process/log evidence (details in `08-final-verification.md`).
- `[x] MANUAL — PASS (2026-12-26)` — interactive WinForms UI step performed on the desktop by a
  human, guided step by step; details and limitations in `10-manual-winforms-signoff.md`.

**Sign-off note (2026-12-26):** the interactive WinForms checklist was run on a Windows 11 x64
NVIDIA machine against the rebuilt package, using isolated temp profiles. All interactive items
passed; a bug found during the run (tray Exit with Settings open closed Settings but left the app
running) was fixed (see `10-manual-winforms-signoff.md`). Limitations: hash-mismatch/disk-full/
network-failure UI fault injection and non-fitting-model activation denial are covered by
headless tests (not reproducible safely on this machine); real no-NVIDIA-GPU hardware was not
available (missing-runtime state exercised in a temp package copy). Inline historical
"MANUAL — NOT RUN" wording below is superseded by the PASS entries and the sign-off document.

## 1. Entry points and single instance

- [x] Tray menu shows `Settings...` above `Exit`; clicking opens one modeless Settings Window.
  **MANUAL — PASS (2026-12-26)** (tray menu interaction/visual layout). Automated: `SettingsWindowCoordinatorTests.Tray_open_creates_one_modeless_window_suspends_hotkey_and_second_open_focuses_existing`.
- [x] Tray icon double-click opens the same Settings Window (or focuses it if already open).
  **MANUAL — PASS (2026-12-26)** (tray double-click). Automated coordinator focus path: same test above.
- [x] Second launch does not start a second process; existing window is opened/focused.
  **AUTO/EVIDENCE:** `SettingsWindowCoordinatorTests.Second_launch_entry_opens_when_closed_and_focuses_existing_window_when_open`, `SingleInstanceTests`; packaged smoke: second `stt.exe` exited `0`, `sttProcessCount=1`, log `single-instance: second launch acknowledged; opening/focusing Settings Window` + `settings: opening window trigger=second-launch`, window `stt Settings` visible.
- [x] With Settings closed, second launch opens Settings in the running process.
  **AUTO/EVIDENCE:** same packaged smoke run as above.
- [x] Clicking tray icon/menu while Settings is open focuses existing window, never duplicates.
  **MANUAL — PASS (2026-12-26)**; automated: `Tray_open_creates_one_modeless_window_suspends_hotkey_and_second_open_focuses_existing` (`ActivateCalls=1`, single window).
- [x] Closing Settings with the title-bar X leaves the app running in the tray.
  **AUTO/EVIDENCE:** packaged smoke sent `WM_CLOSE` to the Settings window (`settings: window closed`, `hotkey: re-armed`, main process stayed alive; hidden `stt` window remained). **MANUAL — PASS (2026-12-26)** for visual tray presence.
- [x] While listening/transcribing, Settings refuses to open with tray notification and no window.
  **MANUAL — PASS (2026-12-26)** (tray notice visual + real session timing). Automated:
  `SettingsWindowCoordinatorTests.Open_is_refused_during_active_dictation_session_with_tray_notice_and_no_window`,
  `SettingsServiceTests.Opening_settings_is_refused_while_listening_or_transcribing`.

## 2. Hotkey suspend / re-arm

- [x] Opening Settings suspends Toggle hotkey; closing re-arms it (new or old gesture).
  **AUTO/EVIDENCE:** `SettingsWindowCoordinatorTests.Window_close_rearms_hotkey_with_current_gesture_and_next_open_creates_new_window`,
  `SettingsServiceTests.Opening_settings_suspends_hotkey_and_closing_rearms_it`,
  `SettingsServiceTests.Hotkey_change_while_settings_open_probes_saves_and_rearms_new_binding_on_close`,
  `ToggleHotkeyManagerTests.Suspend_unregisters_active_binding_and_rearm_restores_it`,
  `ToggleHotkeyManagerTests.Hotkey_change_while_suspended_probes_and_defers_registration_until_rearm`;
  packaged smoke logs `hotkey: suspended; active=Ctrl+Alt+D` on settings open and `hotkey: re-armed Ctrl+Alt+D` on close.
- [x] Pressing Toggle while Settings is open does not start a session; changing hotkey then closing
  re-arms the new combo; unchanged hotkey re-arms old combo.
  **MANUAL — PASS (2026-12-26)** (physical hotkey + UI capture). Automated service/manager tests above.
- [x] While Settings is open, tray/entry focus attempt brings window to front.
  **MANUAL — PASS (2026-12-26)**; automated `ActivateExisting` call evidence in coordinator test.

## 3. Active-session refusal

- [x] Start a listening session then try tray menu, tray double-click, and second launch: each is
  refused, tray notice appears, no Settings Window is created; stop session then open succeeds.
  **MANUAL — PASS (2026-12-26)** (real tray notices and live session UI). Automated:
  `SettingsWindowCoordinatorTests.Open_is_refused_during_active_dictation_session_with_tray_notice_and_no_window`,
  `SettingsServiceTests.Opening_settings_is_refused_while_listening_or_transcribing`,
  `SettingsServiceTests.Hotkey_change_refused_while_session_listening_or_transcribing`.

## 4. Setup-needed startup and unsupported hardware

- [x] Missing active Transcription Model/VAD auto-opens Settings; tray state is not a new state.
  **AUTO/EVIDENCE:** packaged fresh-profile smoke (`profile-fresh`, empty `models\`, isolated `LOCALAPPDATA`/`APPDATA`, `PATH=C:\Windows\System32;C:\Windows`):
  log `setup: blocked=True modelMissing=True vadMissing=True hardwareUnsupported=False`,
  `settings: opened; hotkey suspended`, `settings: opening window trigger=setup-auto-open`;
  Win32 enumeration showed visible `stt Settings` window and hidden `stt` main window.
  Automated: `SettingsWindowCoordinatorTests.Auto_open_entry_opens_settings_without_changing_tray_state_or_notifying_when_idle`,
  `SetupStateTests.Setup_is_required_when_active_model_is_missing`,
  `SetupStateTests.Setup_is_required_when_silero_vad_is_missing`.
  **MANUAL — PASS (2026-12-26):** visual tray icon idle state and rendered setup banner.
- [x] Closing Settings without setup leaves app in tray; Toggle gives failed tray state +
  `not set up — open Settings`; no session starts.
  **AUTO/EVIDENCE:** packaged fresh-profile smoke closed Settings window (process stayed alive),
  sent `Ctrl+Alt+D`, observed log `settings: toggle refused; not set up — open Settings` and no
  session start. Automated:
  `SetupStateTests.Setup_gate_blocks_toggle_with_not_set_up_message_until_ready`,
  `SetupStateTests.Setup_toggle_gate_sets_failed_tray_state_and_not_set_up_notification`.
  **MANUAL — PASS (2026-12-26):** visual tray failed icon/toast text.
- [x] Unsupported hardware/missing bundled runtime state shows blocked setup + guidance and Toggle
  refusal.
  **AUTO/EVIDENCE:** packaged smoke with `cudart64_12.dll` temporarily renamed in the temp
  extraction: log `setup: blocked=True modelMissing=False vadMissing=False hardwareUnsupported=True`,
  visible `stt Settings` auto-open. Automated:
  `HardwareDetectorTests.No_nvidia_gpu_reports_unsupported_state_with_explicit_guidance`,
  `HardwareDetectorTests.Missing_cuda_runtime_reports_unsupported_state_with_missing_files_and_guidance`,
  `HardwareDetectorTests.Windows_probe_checks_required_cuda_runtime_files_in_the_supplied_directory`,
  `SetupStateTests.Setup_marks_unsupported_hardware_and_carries_guidance`,
  `SetupStateTests.Setup_gate_blocks_toggle_for_unsupported_hardware`,
  `ModelsDiagnosticsPresenterTests.Unsupported_hardware_shows_copyable_guidance_without_auto_install`,
  `ModelsDiagnosticsPresenterTests.Missing_runtime_guidance_is_shown_for_bundled_runtime_problem`,
  `ModelRankingTests.Unsupported_hardware_disables_all_models_returns_no_recommendation_and_exposes_guidance`.
  **MANUAL — PASS (2026-12-26):** missing-runtime guidance box + `Copy guidance` verified in packaged unsupported-runtime state; real no-NVIDIA-GPU machine not available (covered by headless tests).
- [x] First-run install makes Toggle usable without restart (setup gate refresh).
  **AUTO/EVIDENCE:** `ModelsDiagnosticsPresenterTests.Download_starts_only_on_explicit_request_installs_model_and_vad_and_refreshes_setup`,
  `ModelsDiagnosticsPresenterTests.First_run_download_before_backend_load_activates_without_restart_then_post_load_switch_requires_restart`,
  `SetupStateTests.*`, `SettingsPresenterTests.Presenter_exposes_setup_message_for_unsupported_hardware`.
  **MANUAL — PASS (2026-12-26):** actual click Download, close Settings, press Toggle.

## 5. General tab auto-save, validation, rollback

- [x] No Save/Cancel buttons; tabs are General / Vocabulary / Models & Diagnostics; modeless shell.
  **AUTO/EVIDENCE:** source/UI structure in `SettingsForm.cs` (`SettingsTabs` pages `General`,
  `Vocabulary`, `Models & Diagnostics`; no Save/Cancel); presenter/coordinator tests.
  **MANUAL — PASS (2026-12-26):** visual inspection of tabs/controls.
- [x] Hotkey capture accepts supported combos, normalizes, probes, saves; unavailable/invalid
  rejects and keeps previous hotkey with inline error; write failure rolls back + Retry.
  **AUTO/EVIDENCE:** `HotkeyCaptureRulesTests.Capture_formats_supported_modifiers_with_letters_or_space`,
  `HotkeyCaptureRulesTests.Capture_rules_accept_only_supported_gesture_strings`,
  `SettingsPresenterTests.Hotkey_capture_probes_saves_normalizes_and_clears_error`,
  `SettingsPresenterTests.Hotkey_unavailable_keeps_previous_hotkey_and_shows_inline_error_without_fallback`,
  `SettingsPresenterTests.Hotkey_invalid_combo_is_rejected_without_probing_and_keeps_previous`,
  `SettingsPresenterTests.Hotkey_write_failure_reverts_display_offers_retry_and_retry_saves`,
  `SettingsServiceTests.Hotkey_change_probes_swaps_and_saves_normalized_hotkey` and siblings;
  `ToggleHotkeyManagerTests.Probe_failure_keeps_previous_binding_and_does_not_save_or_fallback`,
  `ToggleHotkeyManagerTests.Registration_failure_after_probe_restores_previous_binding`.
  **MANUAL — PASS (2026-12-26):** real key-capture control interaction and visual inline error.
- [x] Autostart checkbox syncs Startup shortcut; failure rolls back + inline error + Retry.
  **AUTO/EVIDENCE:** `SettingsPresenterTests.Autostart_sync_failure_rolls_back_checkbox_and_offers_retry`,
  `SettingsPresenterTests.Autostart_write_failure_rolls_back_and_retry_succeeds`,
  `SettingsServiceTests.Autostart_change_syncs_shortcut_and_saves_config`,
  `SettingsServiceTests.Autostart_sync_failure_keeps_previous_effective_value_and_does_not_save`,
  `SettingsServiceTests.Autostart_config_write_failure_rolls_back_shortcut_to_previous_value`,
  `AutostartTests`. **MANUAL — PASS (2026-12-26):** checkbox click + real Startup folder read-only failure.
- [x] Silence timeout 0-3600, 0.5 steps, `0` labelled Off; invalid rejected; live apply next rule.
  **AUTO/EVIDENCE:** `SettingsPresenterTests.Silence_timeout_validates_range_and_step_then_applies_live_and_labels_zero_off`,
  `SettingsPresenterTests.Silence_timeout_write_failure_reverts_and_retry_applies_live`,
  `SettingsServiceTests.Silence_timeout_update_applies_live_to_next_rule_evaluation_without_restart`,
  `SettingsServiceTests.Silence_timeout_update_mid_session_applies_on_next_evaluation`,
  `SettingsServiceTests.Zero_silence_timeout_update_disables_auto_stop_without_restart`,
  `SettingsServiceTests.Invalid_silence_timeout_is_rejected_without_changing_effective_value`,
  `DictationControllerTests.Live_silence_timeout_update_applies_to_next_rule_evaluation_without_restart`,
  `DictationControllerTests.Live_zero_silence_timeout_disables_auto_stop_without_restart`.
  **MANUAL — PASS (2026-12-26):** numeric spinner UX/typed invalid input.
- [x] Config/vocabulary write failure shows inline error + Retry; closing with unwritten changes warns.
  **AUTO/EVIDENCE:** `SettingsPresenterTests.Vocabulary_write_failure_shows_inline_error_and_retry_saves_pending_content`,
  `SettingsPresenterTests.Closing_with_pending_vocabulary_warns_and_confirmed_close_flushes_vocabulary`,
  `SettingsPresenterTests.Closing_with_failed_vocabulary_save_warns_again_and_can_stay_open_for_retry`,
  `SettingsConfigStoreTests.Write_failure_returns_typed_failure_and_leaves_original_and_no_temp_file`,
  `SettingsConfigStoreTests.Malformed_or_unreadable_config_surfaces_typed_failure_without_clobbering`.
  **MANUAL — PASS (2026-12-26):** lock files in Explorer and observe dialogs/Retry buttons.
- [x] Vocabulary editor preserves comments/order/blank lines, counts terms, ~1,500-char warning,
  ~500 ms debounce, flush on close, live bias without restart.
  **AUTO/EVIDENCE:** `SettingsPresenterTests.Vocabulary_update_preserves_raw_content_shows_stats_warns_over_limit_and_debounces_live`,
  `VocabularyStoreTests.*`, `VocabularyAutoSaverTests.*`,
  `SettingsServiceTests.Vocabulary_update_applies_live_to_next_batch_transcription_without_restart`,
  `SettingsServiceTests.Closing_settings_flushes_pending_vocabulary_and_applies_it_live`,
  `DictationControllerTests.Live_vocabulary_bias_update_is_used_by_next_batch_transcription_without_restart`,
  `VocabularyStoreTests.Size_warning_triggers_only_over_1500_chars_and_logs_counts_not_terms`.
  **MANUAL — PASS (2026-12-26):** multiline editor interaction, visual warning, close prompt buttons.

## 6. Reset

- [x] Reset prompts for confirmation and resets only General keys (`hotkey`, `autostart`,
  `silence.timeoutSeconds`); Cancel leaves everything; Transcription Model/Vocabulary/file-only/unknown keys
  untouched; hotkey probe failure keeps old hotkey while other fields reset.
  **AUTO/EVIDENCE:** `SettingsPresenterTests.Reset_requires_confirmation_and_resets_only_general_settings`,
  `SettingsPresenterTests.Reset_hotkey_failure_keeps_previous_hotkey_with_inline_error_and_still_resets_other_general_fields`.
  **MANUAL — PASS (2026-12-26):** real confirmation dialog buttons and visual inspection.

## 7. Config conflict prompt

- [x] Same-key external `config.json` change prompts Reload / Overwrite / Cancel; Reload adopts
  external value; Overwrite writes only that field preserving unknown keys/other external edits;
  Cancel leaves external file untouched + inline message; applies to hotkey, autostart, silence,
  and `model.file` activation.
  **AUTO/EVIDENCE:** `SettingsConfigStoreTests.Same_key_external_change_returns_conflict_and_never_overwrites`,
  `SettingsConfigStoreTests.Conflict_cancel_leaves_external_file_untouched`,
  `SettingsConfigStoreTests.Conflict_overwrite_writes_target_and_preserves_unknown_keys`,
  `SettingsConfigStoreTests.Conflict_reload_adopts_external_config_and_updates_snapshot`,
  `SettingsConfigStoreTests.Nested_same_key_conflict_is_detected_for_model_file`,
  `SettingsConfigStoreTests.Per_field_edits_preserve_external_edits_to_other_keys`,
  `SettingsPresenterTests.External_same_key_conflict_prompts_and_reload_overwrite_cancel_are_honored`,
  `SettingsPresenterTests.External_conflict_prompt_is_also_wired_for_silence_timeout_and_autostart`,
  `ModelsDiagnosticsPresenterTests.Activating_with_same_key_config_conflict_prompts_and_cancel_leaves_external_value`.
  **MANUAL — PASS (2026-12-26):** real dialog title/default Cancel and visual inline message.

## 8. Models & Diagnostics, downloads, and notices

- [x] Hardware/runtime diagnostics show GPU/VRAM/disk/runtime/app version/active Transcription Model and
  guidance; folder/notices actions use shell seam with inline errors.
  **AUTO/EVIDENCE:** `ModelsDiagnosticsPresenterTests.Diagnostics_show_gpu_vram_free_disk_runtime_version_and_active_model`,
  `ModelsDiagnosticsPresenterTests.License_viewer_data_and_log_folder_actions_use_notices_and_shell_seam`,
  `ModelsDiagnosticsPresenterTests.Folder_or_clipboard_failure_is_reported_inline_without_throwing`,
  `ThirdPartyNoticesTests.*`, `DistributionPackagingTests.Packaging_notices_file_matches_the_in_app_third_party_manifest`.
  **MANUAL — PASS (2026-12-26):** visual layout, `Open data folder`, `Open logs folder`, notices viewer scrolling.
- [x] Catalog has exactly fp16 and q8_0; exact bytes/VRAM reference labels/accuracy; fit disables
  non-fitting; recommendation; no network on construction/open.
  **AUTO/EVIDENCE:** `ModelCatalogTests.*`, `ModelRankingTests.*`,
  `ModelsDiagnosticsPresenterTests.Catalog_shows_exact_sizes_reference_measurements_accuracy_and_recommendation`,
  `ModelsDiagnosticsPresenterTests.Catalog_disables_non_fitting_models_with_reason_and_keeps_highest_measured_fitting_recommended`,
  `ModelsDiagnosticsPresenterTests.Catalog_disables_models_when_free_disk_insufficient`,
  `ModelProvisioningTests.Construction_starts_no_download_and_makes_no_network_request`.
  **MANUAL — PASS (2026-12-26):** visual catalog cards.
- [x] Explicit Download only; progress/verifying; Transcription Model + shared Silero VAD installed; cancel
  cleans `.part`; network/disk/hash failure inline + Retry; close during download confirms/cancels.
  **AUTO/EVIDENCE:** `ModelProvisioningTests.*` (preflight, explicit download+progress+verify,
  hash/size mismatch cleanup+retry, cancellation/pre-cancel/close/dispose, network retry/failure,
  VAD repair, coexistence, pinned Silero),
  `ModelsDiagnosticsPresenterTests.Download_starts_only_on_explicit_request_installs_model_and_vad_and_refreshes_setup`,
  `ModelsDiagnosticsPresenterTests.Download_shows_progress_and_cancel_stops_and_cleans_partial`,
  `ModelsDiagnosticsPresenterTests.Hash_mismatch_is_shown_inline_and_retry_installs`,
  `ModelsDiagnosticsPresenterTests.Network_error_is_shown_inline_and_retry_installs`,
  `ModelsDiagnosticsPresenterTests.Preflight_insufficient_disk_is_shown_inline_without_network_request`,
  `ModelsDiagnosticsPresenterTests.Download_is_rejected_for_non_fitting_or_unknown_model_with_inline_error_and_no_network`,
  `ModelsDiagnosticsPresenterTests.Model_installed_but_vad_missing_surfaces_repair_path_that_downloads_only_vad`,
  `ModelsDiagnosticsPresenterTests.Settings_presenter_close_guard_confirms_and_cancels_real_model_download`,
  `SettingsPresenterTests.Closing_during_model_download_confirms_and_cancels_download`.
  Packaged real-network service evidence: q8_0 + Silero VAD downloaded/verified into isolated profile
  (`08-final-verification.md`).
  **MANUAL — PASS (2026-12-26):** clicking Download/Cancel/Retry buttons, progress bar, close-download
  dialog, and close-during-download including tray Exit verified. Deliberate corrupt source/disk-full/
  network-failure UI fault injection not run manually; covered by headless tests.
- [x] Installed Transcription Models list/state/sizes; inactive delete confirmation; active delete disabled and
  protected; switching active Transcription Model auto-saves `model.file`, restart-required, Restart action
  enabled only idle/no download and coordinator errors inline.
  **AUTO/EVIDENCE:** `InstalledModelStoreTests.*`,
  `ModelsDiagnosticsPresenterTests.Installed_models_list_reports_sizes_states_and_active_protection`,
  `ModelsDiagnosticsPresenterTests.Inactive_delete_requires_confirmation_and_active_delete_is_disabled_and_protected`,
  `ModelsDiagnosticsPresenterTests.Switching_active_model_auto_saves_model_file_and_requires_restart_after_backend_load`,
  `ModelsDiagnosticsPresenterTests.First_run_download_before_backend_load_activates_without_restart_then_post_load_switch_requires_restart`,
  `ModelsDiagnosticsPresenterTests.Restart_action_is_enabled_only_when_idle_and_no_download_and_invokes_coordinator`,
  `SettingsServiceTests.Restart_is_requested_only_when_idle`,
  `SettingsServiceTests.Model_file_change_persists_and_exposes_restart_required`.
  **MANUAL — PASS (2026-12-26):** Delete confirmation, Use/switch, restart-required banner, clicking
  `Restart stt` and observing relaunch; real second Transcription Model install click flow.

- [x] Model/view vocabulary check: user-facing strings and docs use Transcription Model / Transcription Backend; "GGUF" replaced by GGML `.bin` in notices/spec/checklists.
  **AUTO/EVIDENCE:** source/docs review on `ticket/code-review-fixes`; see `.scratch/settings-distribution/validation/09-code-review-fixes.md`.
  **MANUAL — PASS (2026-12-26):** visual scan of rendered strings.
- [x] Post-review interactive checks (also listed in `09-code-review-fixes.md`): close during download waits for
  `.part` cleanup including tray Exit; activation/delete write failures show Retry; switching A→B keeps A
  protected from deletion until restart; switching back clears restart-required; non-fitting installed
  Transcription Model `Use` disabled/denied; pre-load download with a usable active Transcription Model does
  not auto-switch; catalog shows SHA-256; packaged notices viewer shows NVIDIA license texts.
  **MANUAL — PASS (2026-12-26):** close-during-download waits for `.part` cleanup including tray Exit;
  activation/delete write failures show Retry; switching A→B keeps A protected from deletion until
  restart; switching back clears restart-required; pre-load download with usable active Transcription
  Model does not auto-switch; catalog shows SHA-256; packaged notices viewer shows NVIDIA license texts.
  Non-fitting installed Transcription Model `Use` denial not manually reproducible on this RTX 4060
  Laptop because both catalog entries fit VRAM + disk; covered by headless tests. See
  `10-manual-winforms-signoff.md`.

## 9. Remaining human sign-off checklist

Run the app interactively on a Windows 11 x64 NVIDIA machine:

1. Tray menu `Settings...`, tray double-click, second launch focus, close/leave-in-tray.
2. Active-session refusal and visual tray notices.
3. Hotkey capture/debounce/error/rollback/Retry and suspend/re-arm while Settings open.
4. Autostart checkbox rollback on read-only Startup folder; Reset confirmation dialog.
5. External `config.json` edit conflict dialog (Reload / Overwrite / Cancel, default Cancel).
6. Vocabulary editor debounce/stats/warning/close-write warnings/Retry.
7. Models & Diagnostics visuals, guidance/copy for no-GPU/missing runtime, open folders, notices viewer
   (including packaged NVIDIA license texts).
8. Download progress/cancel/close dialog (including tray Exit wait), deliberate hash failure/disk-full/network
   retry, Delete inactive/active/loaded protection, Use/restart banner + `Restart stt` relaunch, retry
   activation/delete write failures, non-fitting activation denial, SHA-256 display.
9. Visual check that no Save/Cancel buttons exist and all inline errors/labels appear where expected.

Record sign-off notes in this file or alongside `08-final-verification.md`.

## 10. Human sign-off (2026-12-26)

Completed on Windows 11 x64 NVIDIA RTX 4060 Laptop against rebuilt package SHA-256
`c38130c092ecc15974990f691913a0bea97e37b0ef957fc18d2caacc385d09ac`, isolated temp profiles, no CUDA
on `PATH`. All checklist items passed, including Stage 10a retest after fixing the tray-Exit
close-guard bug (full details, root cause, fix, tests, limitations in
`10-manual-winforms-signoff.md`). Headless suite after fix: 391 passed, 0 failed, 0 skipped.
