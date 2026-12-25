# 02: Live-apply plumbing and settings service

**What to build:** A testable settings service that connects persistence to runtime: hotkey probe/swap, immediate autostart sync with rollback, live `silence.timeoutSeconds` updates for the next **Silence Rule**, live **Vocabulary** bias for the next **Batch Transcription**, restart-required tracking, and `Restart stt` request. No WinForms UI yet.

**Blocked by:** 01 — Settings persistence layer

**Status:** closed

- [x] Hotkey change probes registration, swaps the active hotkey atomically, and restores the previous binding if registration fails; no silent fallback on save.
- [x] `autostart` change syncs the Startup-folder shortcut immediately; failure rolls back the effective value and reports an error.
- [x] Updated `silence.timeoutSeconds` is read per session/rule without app restart; `0` disables auto-stop.
- [x] Updated **Vocabulary** bias is used by the next **Batch Transcription** without restart (reuse/replace `DictationController` bias; backend already rebuilds processor on bias change).
- [x] Model/backend changes expose `restartRequired`; `Restart stt` cleanly shuts down only when idle and relaunches the app.
- [x] Active-session guard: settings open/apply hooks respect listening/transcribing state; hotkey can be suspended and re-armed while Settings is open.
- [x] Tests cover swap/rollback, live silence/vocabulary, restart-required, session-guard behavior.

## Comments

- Closed. Implemented in `3293368` (merged `54deb2d`); live-apply coverage in `SettingsServiceTests`, `DictationControllerTests`, `ToggleHotkeyManagerTests`. Full suite green at integration tip `c2d39f7` (383 passed, 0 failed).
