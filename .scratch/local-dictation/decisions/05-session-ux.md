# Design the dictation session UX

Type: grilling
Status: resolved

## Question

What does one **Dictation Session** feel like end to end? **Toggle** semantics (one hotkey to start, one to stop; what if pressed mid-transcription), how the user knows recording is on / off / failed (tray icon, sounds, on-screen indicator), silence handling (auto-stop after N seconds of silence, or require the hotkey; what counts as done speaking), the latency experience between stop and **Insertion**, hotkey choice and conflicts with existing global hotkeys, and behavior when focus changes or the user switches apps mid-session. Resolve in a grilling session.

## Answer

Resolved in a two-round grilling session; all recommendations accepted.

**Activation**

- Hotkey: `Ctrl+Alt+D` primary, `Ctrl+Alt+Space` fallback; the first that binds wins and the tray tooltip states the active combo. If neither binds: tray error + exit.
- The same combo starts and ends the session (**Toggle**).
- A press during **Batch Transcription** is ignored; the Toggle re-arms after **Insertion** completes. The busy tray icon acknowledges the press.
- A press while the tray is in failed state re-arms: the next Toggle starts a fresh session.

**State feedback**

- Audible cues from Windows system sounds: two rising beeps on start, one on stop. The same stop cue covers manual stop and **Silence Rule** stop.
- Tray icon states: idle / listening / transcribing / failed. Failures (engine load, Insertion failure) also raise a tray notification.
- No on-screen overlay in v1.
- If the default recording device is missing or disabled at start: the session fails immediately (failed state + notification); no session starts.
- Toggle during backend load (cold start): recording starts immediately — capture is independent of the backend — and **Batch Transcription** queues until the backend is ready. If the load fails, the session ends failed with a notification.

**Silence**

- **Silence Rule**: the session ends itself after 3 seconds of detected silence (RMS energy on the capture stream; Whisper.net's VAD works at inference, not live). The Toggle can still stop earlier. The threshold becomes configurable later (config ticket).
- A session that ends with no detected speech skips **Batch Transcription** and **Insertion** entirely — no error, no empty insert.

**Focus and insertion**

- Text goes to the **Focus App** holding keyboard focus at the moment of **Insertion** (glossary rule confirmed): no pinning at start, no abort on app switch.
- If the focus target cannot accept text, that is an Insertion failure → failure feedback above. What happens to the transcript on failure (clipboard safety net vs. discard) is deferred to the insertion decision ticket ([06](06-insertion-decision.md), cross-noted there).

**Latency**

- No progress UI beyond the busy tray icon and the stop beep. No hard session-length cap in v1. First-use-of-day latency (model load) is accepted and not surfaced.

**Microphone**

- v1 captures from the Windows default recording device. No device picker or switching — recorded on the map as out of scope for this effort.

Glossary impact: **Silence Rule** added to `GLOSSARY.md`.