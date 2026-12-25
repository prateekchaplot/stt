# 06: Models & Diagnostics tab

**What to build:** The Models & Diagnostics tab UI: hardware/runtime status, Transcription Model catalog/recommendation, download and install management, restart action, notices, and folder shortcuts.

**Blocked by:** 03 — Static Transcription Model catalog, hardware detection, and notices; 04 — Provisioning downloader and installed Transcription Model store; 05 — Settings Window shell, General and Vocabulary tabs

**Status:** closed

- [x] Shows detected NVIDIA GPU/VRAM/disk/runtime status, app version, active Transcription Model, and copyable guidance for unsupported hardware/missing runtime.
- [x] Catalog lists fp16 + q8_0 with exact size, labelled reference speed/VRAM, accuracy or "not measured"; non-fitting Transcription Models disabled; recommendation clearly marked.
- [x] Explicit Download button with progress, cancel, retry; hash mismatch/cancel/network error shown inline; closing during download confirms cancellation.
- [x] Installed Transcription Models list with sizes; inactive delete confirmation; active delete disabled; switching active Transcription Model auto-saves and shows restart-required affordance.
- [x] `Restart stt` action only enabled when idle/no download; restarts app.
- [x] License / `THIRD-PARTY-NOTICES` viewer, open data folder, open logs folder.
- [x] Headless view-model tests for states/messages/actions; manual WinForms checklist notes.

## Comments

- Closed. Implemented in `48b2384` (merged `abd947f`); headless coverage in `ModelsDiagnosticsPresenterTests`, `InstalledModelStoreTests`, `ThirdPartyNoticesTests`; WinForms manual checklist in `manual-winforms-checklist-06.md` (consolidated in `validation/manual-winforms-checklist-08.md`). Interactive WinForms sign-off remains tracked under ticket 08. Code-review fixes recorded in `validation/09-code-review-fixes.md`. Full suite green at integration tip `c2d39f7` (383 passed, 0 failed).
