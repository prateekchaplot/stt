# Decide audio retention and privacy policy

Type: grilling
Status: resolved

## Question

What happens to captured audio and transcription output on disk? In-memory buffers only vs persisted recordings; retention window; whether transcripts or logs are kept (and for how long) for debugging; mic-in-use indication; and any privacy boundaries the user wants stated even for a personal tool. Resolve in a grilling session.

## Answer

Resolved in a one-round grilling session; all five recommendations accepted.

1. **Audio lifecycle — in-memory only, never written to disk.** Captured audio lives in the memory buffer until **Batch Transcription** consumes it, then it is discarded. Same on every failure path (**Insertion Failure**, transcription failure): no audio is persisted, not even for retry. Retention window: zero. Ticket 16's accuracy validation uses its own test corpus outside the product; it does not require the product to retain live audio.
2. **Clipboard after successful Insertion — leave the transcript in place.** No clear, no save/restore: it is a single-user machine, restore-after-paste would reintroduce the race conditions ticket 06 warned about, and re-paste is a genuine convenience. Windows clipboard history and cross-device clipboard sync are user-level Windows concerns; the spec states this boundary rather than engineering around it. On **Insertion Failure** the transcript stays on the clipboard per ticket 06.
3. **Logging — yes, with strict content rules.** Rotating log under `%LOCALAPPDATA%\stt\logs\` (~1 MB × 3 files, oldest auto-trimmed), recording events, timings, model/backend state, and exceptions. **Never** transcript text, audio, or clipboard contents. Undiagnosable errors are reproduced manually, not by silently logging dictations.
4. **Mic-in-use indication — sufficient as decided in ticket 05.** Tray states (idle/listening/transcribing/failed) + system sounds + the Windows system mic indicator. No new UI surface. The privacy-relevant guarantee: if the tray says listening, the mic is on, and Windows says so independently.
5. **Privacy boundaries — an explicit spec section.** Stated guarantees: audio and transcripts never leave the machine; the only network access is the one-time model download; any future cloud **Transcription Backend** (the interface exists per ticket 08) is an explicit opt-in exception, off by default. This constrains ticket 08's interface contract.