# 04: Automatic Insertion into Focus App via clipboard and Ctrl+V

**What to build:** After a successful Batch Transcription, the transcript is Inserted automatically into the Focus App that has keyboard focus at insertion time. Clipboard paste is the primary mechanism, with an honest safety net on any detectable Insertion Failure.

**Blocked by:** 03 — Silence Rule and no-speech sessions

**Status:** ready-for-agent

- [x] At Insertion start, the foreground window is captured as the Focus App and its HWND is re-verified immediately before injecting. The tool never calls SetForegroundWindow and never holds focus at insertion time.
- [x] Insertion writes the transcript as CF_UNICODETEXT, verifies the payload with the clipboard sequence number, releases held modifiers, and sends synthetic Ctrl+V. The transcript remains on the clipboard after success and failure; there is no save, restore, or clear.
- [x] Focus is not pinned at session start; switching apps during a Dictation Session inserts into whatever app has focus at Insertion time.
- [x] If the foreground process is elevated, injection is skipped and the transcript remains on the clipboard with failed tray state and a notification saying the text is on the clipboard. The tool itself never runs elevated.
- [x] Any detectable Insertion Failure — including focus change before injection or SendInput returning 0 on the paste keystroke — leaves the transcript on the clipboard, shows failed tray state and notification, and does not auto-retry.
- [x] Toggle re-arms after Insertion completes; success returns to idle; presses during Batch Transcription remain ignored with the busy tray icon.
- [x] Undetectable app-level drops are accepted losses with no delivery confirmation; no hostile-environment scanning is added.
