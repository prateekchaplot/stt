# 10: Final published-app verification

**What to build:** The final self-contained published app in its fixed personal folder, verified end to end against the spec, including autostart, the full dictation-to-Insertion path, failure safety nets, and privacy boundaries.

**Blocked by:** 01 — Tray shell, config, logging, autostart, and published skeleton; 02 — First Dictation Session to clipboard via local Transcription Backend; 03 — Silence Rule and no-speech sessions; 04 — Automatic Insertion into Focus App via clipboard and Ctrl+V; 05 — Unicode typing fallback for detectable clipboard-write failures; 06 — Vocabulary prompt biasing; 09 — Accuracy validation, prompt/carry A/B, and checked-in report

**Status:** ready-for-agent

- [ ] Final `dotnet publish -r win-x64 --self-contained` produces a single-directory output in the fixed personal folder; config, model, Vocabulary, and logs remain under `%LOCALAPPDATA%\stt\` outside the app folder and survive re-publish; the pinned model SHA-256 is unchanged.
- [ ] Fresh launch from the published exe shows the tray icon, manages the Startup-folder shortcut to the published exe, self-heals or refreshes it on relaunch, and flashes it on a second launch; the Toggle tooltip states the active combo.
- [ ] End-to-end smoke from the published exe covers a full Dictation Session with manual stop and Silence Rule stop, Batch Transcription, Insertion into the Focus App, active Vocabulary bias after restart, and transcript remaining on the clipboard.
- [ ] Failure smoke covers missing/unreadable model or runtime failure showing failed tray state plus notification, an elevated Focus App degrading to the clipboard safety net, a Toggle press during Batch Transcription being ignored, and logs containing no transcript/audio/clipboard contents.
- [ ] The published app makes no network calls and requires no installer, updater, or telemetry; the verification record notes any Smart App Control exception needed for the unsigned local build.
