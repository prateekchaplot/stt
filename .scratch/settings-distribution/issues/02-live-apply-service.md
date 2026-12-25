# 02: Live-apply plumbing and settings service

**What to build:** A testable settings service that connects persistence to runtime: hotkey probe/swap, immediate autostart sync with rollback, live `silence.timeoutSeconds` updates for the next **Silence Rule**, live **Vocabulary** bias for the next **Batch Transcription**, restart-required tracking, and `Restart stt` request. No WinForms UI yet.

**Blocked by:** 01 — Settings persistence layer

**Status:** ready-for-agent

- [ ] Hotkey change probes registration, swaps the active hotkey atomically, and restores the previous binding if registration fails; no silent fallback on save.
- [ ] `autostart` change syncs the Startup-folder shortcut immediately; failure rolls back the effective value and reports an error.
- [ ] Updated `silence.timeoutSeconds` is read per session/rule without app restart; `0` disables auto-stop.
- [ ] Updated **Vocabulary** bias is used by the next **Batch Transcription** without restart (reuse/replace `DictationController` bias; backend already rebuilds processor on bias change).
- [ ] Model/backend changes expose `restartRequired`; `Restart stt` cleanly shuts down only when idle and relaunches the app.
- [ ] Active-session guard: settings open/apply hooks respect listening/transcribing state; hotkey can be suspended and re-armed while Settings is open.
- [ ] Tests cover swap/rollback, live silence/vocabulary, restart-required, session-guard behavior.
