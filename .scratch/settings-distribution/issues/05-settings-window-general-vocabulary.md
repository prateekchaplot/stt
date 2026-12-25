# 05: Settings Window shell, General and Vocabulary tabs

**What to build:** In-process WinForms **Settings Window** shell plus General and Vocabulary tabs with auto-save and validation behavior.

**Blocked by:** 02 — Live-apply plumbing and settings service

**Status:** ready-for-agent

- [ ] Modeless single-instance window owned by app; opens from tray `Settings…`, tray double-click, and second launch opens/focuses it; single-instance guard unchanged.
- [ ] Refuses to open while a **Dictation Session** is listening/transcribing with tray notice; suspends **Toggle** hotkey while open and re-arms on close.
- [ ] Auto-opens on startup when active Transcription Model or Silero VAD file missing; no new tray state; closing without setup leaves app in tray; Toggle gives failed tray + "not set up — open Settings".
- [ ] Tabs **General** / **Vocabulary** / **Models & Diagnostics**; no Save/Cancel buttons; inline error areas with Retry where persistence fails.
- [ ] General: key-capture hotkey control with probe/reject/rollback; autostart checkbox with rollback; timeout numeric 0–3600 step 0.5 with `0` labelled off; Reset confirmed and General-only.
- [ ] Vocabulary: multiline editor preserving comments/order/blank lines; term count + ~1,500-char warning; ~500 ms debounce + flush on close; live apply to next **Batch Transcription**; closing with unwritten changes warns.
- [ ] Headless presenter/view-model tests for validation/rollback/debounce/reset; manual checklist notes for WinForms controls.
