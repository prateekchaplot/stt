# 02: First Dictation Session to clipboard via local Transcription Backend

**What to build:** Press the Toggle, speak, press the Toggle again, and the transcript lands on the clipboard for manual insertion. The Dictation Session captures from the default recording device, runs one Batch Transcription through the local Whisper.net Transcription Backend, and shows listening/transcribing/failed tray states with sound cues and failure notifications.

**Blocked by:** 01 — Tray shell, config, logging, autostart, and published skeleton

**Status:** closed

- [x] Toggle registers the configured hotkey with primary `Ctrl+Alt+D` and fallback `Ctrl+Alt+Space`; the first combo that binds wins and the tray tooltip states the active combo. If neither binds, the app shows a tray error and exits. An unparseable configured hotkey falls back with a log line.
- [x] Start Toggle begins audio capture immediately from the Windows default recording device, plays two rising system beeps, and shows the listening tray state. A missing or disabled default device fails the session immediately with failed tray state and notification; no session starts.
- [x] Captured audio is downmixed to mono and resampled to 16 kHz float32; the next Toggle stops capture with one system beep and shows the transcribing tray state.
- [x] The first Toggle lazily starts model loading while capture continues; the model stays resident and the first Batch Transcription waits for readiness. Load failure ends the session failed with notification. The requested `backend.runtime` (`cuda` default, `cpu`/`vulkan` explicit alternatives) is pinned and proven loaded; there is no silent fallback, and missing/unreadable model or runtime init failure is a typed model-load failure.
- [x] Batch Transcription runs one pass on in-memory audio in English with configured greedy/beam decode and inference VAD threshold. The transcript is copied as the Written Form output, unchanged, with no transformation, post-processing, or formatting config.
- [x] Clipboard write uses CF_UNICODETEXT with OpenClipboard retry/backoff and payload sequence-number verification; there is no save/restore of prior clipboard contents, the transcript remains on the clipboard, and an empty transcript writes nothing and returns to idle.
- [x] Transcription failure mid-pass shows failed tray state and notification; cancellation on shutdown/teardown produces no transcript and is not a failure; there is no timeout or watchdog.
- [x] A Toggle during Batch Transcription is ignored while the busy tray icon is shown; Toggle re-arms after clipboard completion; Toggle while failed re-arms for a fresh session; success returns to idle.
- [x] Audio lives only in memory and is discarded after Batch Transcription or any failure path; logs never contain transcript text, audio, or clipboard contents.
- [x] This slice stops at the clipboard. Automatic Insertion into a Focus App lands in ticket 04.

## Comments

- Closed as implemented; automatic Insertion superseded clipboard-only delivery in ticket 04.
