# 05: Settings Window shell, General and Vocabulary tabs

**What to build:** In-process WinForms **Settings Window** shell plus General and Vocabulary tabs with auto-save and validation behavior.

**Blocked by:** 02 — Live-apply plumbing and settings service

**Status:** closed

- [x] Modeless single-instance window owned by app; opens from tray `Settings…`, tray double-click, and second launch opens/focuses it; single-instance guard unchanged.
- [x] Refuses to open while a **Dictation Session** is listening/transcribing with tray notice; suspends **Toggle** hotkey while open and re-arms on close.
- [x] Auto-opens on startup when active Transcription Model or Silero VAD file missing; no new tray state; closing without setup leaves app in tray; Toggle gives failed tray + "not set up — open Settings".
- [x] Tabs **General** / **Vocabulary** / **Models & Diagnostics**; no Save/Cancel buttons; inline error areas with Retry where persistence fails.
- [x] General: key-capture hotkey control with probe/reject/rollback; autostart checkbox with rollback; timeout numeric 0–3600 step 0.5 with `0` labelled off; Reset confirmed and General-only.
- [x] Vocabulary: multiline editor preserving comments/order/blank lines; term count + ~1,500-char warning; ~500 ms debounce + flush on close; live apply to next **Batch Transcription**; closing with unwritten changes warns.
- [x] Headless presenter/view-model tests for validation/rollback/debounce/reset; manual checklist notes for WinForms controls.

## Comments

- Closed. Implemented in `bb9fd82` (merged `ac1296d`); headless coverage in `SettingsPresenterTests`, `SettingsWindowCoordinatorTests`, `ToggleHotkeyManagerTests`, `HotkeyCaptureRulesTests`, `SetupStateTests`; WinForms manual checklist in `manual-winforms-checklist-05.md` (consolidated in `validation/manual-winforms-checklist-08.md`). Interactive WinForms sign-off remains tracked under ticket 08. Full suite green at integration tip `c2d39f7` (383 passed, 0 failed).
