# 03: Silence Rule and no-speech sessions

**What to build:** A Dictation Session can end itself hands-free after sustained silence, and a session with no speech produces no Batch Transcription and no Insertion. Manual Toggle stop still works.

**Blocked by:** 02 — First Dictation Session to clipboard via local Transcription Backend

**Status:** ready-for-agent

- [x] Silence Rule ends the Dictation Session after the configured silence period measured as RMS energy on the normalized capture stream: default 3 seconds at threshold 0.01; `0` disables auto-stop while manual Toggle stop still works.
- [x] Manual stop and Silence Rule stop use the same single stop beep; capture stops before the normal post-stop transcription path.
- [x] Speech followed by trailing silence auto-stops and still transcribes normally.
- [x] A session with no detected speech skips Batch Transcription and clipboard/Insertion entirely, returns to idle, and produces no error, empty insert, or tray notification.
- [x] Silence settings are read once from startup config; changes apply on restart only.
