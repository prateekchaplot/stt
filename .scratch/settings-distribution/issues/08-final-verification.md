# 08: Final verification and manual UI checklist

**What to build:** Evidence that the Settings Window, auto-save, Transcription Model provisioning, bundled runtime, and private portable package meet the spec; run full headless suite + manual WinForms checklist.

**Blocked by:** 05 — Settings Window shell, General and Vocabulary tabs; 06 — Models & Diagnostics tab; 07 — Distribution packaging with bundled CUDA runtime and notices

**Status:** ready-for-human

- [ ] Full `Stt.Tests` suite green including new persistence/service/catalog/download tests; v1 tests unchanged/passing.
- [ ] Manual checklist covers tray menu/double-click/second-launch entry, active-session refusal, hotkey suspend/re-arm, auto-save validation/rollback, Reset, conflict prompt, download progress/cancel/hash failure, Transcription Model delete/switch/restart, unsupported-hardware state.
- [ ] Fresh-profile smoke from portable zip: missing Transcription Model opens Settings; download Transcription Model + Silero verifies; dictation inserts into Focus App with bundled runtime; no CUDA on PATH; logs contain no transcript/Vocabulary term text.
- [ ] Evidence recorded under `.scratch/settings-distribution/validation/` with commands, package contents/hashes, notices check, limitations signed off.
