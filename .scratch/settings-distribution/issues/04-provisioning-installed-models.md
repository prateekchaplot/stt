# 04: Provisioning downloader and installed Transcription Model store

**What to build:** The download/verify service and installed **Transcription Model** manager under `%LOCALAPPDATA%\stt\models\`.

**Blocked by:** 03 — Static Transcription Model catalog, hardware detection, and notices

**Status:** ready-for-agent

- [ ] Downloads start only on explicit request; preflight free disk; stream to `.part` temp with progress, cancellation, and retry support.
- [ ] SHA-256 verified before moving to final filename; mismatch deletes partial and returns typed error; cancellation cleans partial; no background download after window close.
- [ ] Silero VAD downloads/verifies automatically alongside first Transcription Model into `models\`; repair path when Transcription Model exists but VAD missing.
- [ ] Installed Transcription Model scan reports active/inactive/partial state and sizes; inactive delete requires explicit action and removes only that GGML `.bin` file (shared Silero kept); active cannot be deleted.
- [ ] Switching active Transcription Model writes `model.file` (through config layer) and reports restart-required; first-run download before backend load avoids restart.
- [ ] Tests cover preflight, progress/cancel, hash mismatch, cleanup, installation listing, active protection, VAD sibling.
