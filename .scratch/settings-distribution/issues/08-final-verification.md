# 08: Final verification and manual UI checklist

**What to build:** Evidence that the Settings Window, auto-save, Transcription Model provisioning, bundled runtime, and private portable package meet the spec; run full headless suite + manual WinForms checklist.

**Blocked by:** 05 — Settings Window shell, General and Vocabulary tabs; 06 — Models & Diagnostics tab; 07 — Distribution packaging with bundled CUDA runtime and notices

**Status:** ready-for-human

- [x] Full `Stt.Tests` suite green including new persistence/service/catalog/download tests; v1 tests unchanged/passing.
- [ ] Manual checklist covers tray menu/double-click/second-launch entry, active-session refusal, hotkey suspend/re-arm, auto-save validation/rollback, Reset, conflict prompt, download progress/cancel/hash failure, Transcription Model delete/switch/restart, unsupported-hardware state.
- [x] Fresh-profile smoke from portable zip: missing Transcription Model opens Settings; download Transcription Model + Silero verifies; dictation inserts into Focus App with bundled runtime; no CUDA on PATH; logs contain no transcript/Vocabulary term text.
- [ ] Evidence recorded under `.scratch/settings-distribution/validation/` with commands, package contents/hashes, notices check, limitations signed off.

## Comments

- Automated verification: full `Stt.Tests` suite **383 passed, 0 failed, 0 skipped** at `feat/settings-distribution` tip `c2d39f7` (includes v1 tests unchanged/green and new persistence/service/catalog/download tests).
- Packaged fresh-profile smoke from the portable zip recorded in `.scratch/settings-distribution/validation/08-final-verification.md`: missing Transcription Model/Silero VAD auto-opens **Settings Window**; Toggle refusal; q8_0 + Silero provisioning download/verify through the packaged assembly; dictation **Insertion** into **Focus App** with bundled CUDA runtime and no CUDA on `PATH`; unsupported-runtime state; log privacy and no-dictation-network checks. Real-network download exercised via a temporary probe calling the packaged provisioning service, not a UI button click.
- Consolidated manual checklist exists at `.scratch/settings-distribution/validation/manual-winforms-checklist-08.md` (consolidates `manual-winforms-checklist-05.md` and `manual-winforms-checklist-06.md`). Interactive WinForms items are **NOT RUN** by the agent and remain human manual sign-off: tray menu/double-click, active-session notices, hotkey capture, Reset/conflict/close dialogs, Retry controls, download progress/cancel/close, Transcription Model delete/switch/restart, notices viewer, folder shortcuts, visual states.
- Code-review findings/fixes and re-verification: `.scratch/settings-distribution/validation/09-code-review-fixes.md` (fix commit `863f665`, merged `c2d39f7`).
- Status remains `ready-for-human` pending manual checklist sign-off and limitations sign-off.
