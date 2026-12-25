# 10: Final published-app verification

**What to build:** The final self-contained published app in its fixed personal folder, verified end to end against the spec, including autostart, the full dictation-to-Insertion path, failure safety nets, and privacy boundaries.

**Blocked by:** 01 — Tray shell, config, logging, autostart, and published skeleton; 02 — First Dictation Session to clipboard via local Transcription Backend; 03 — Silence Rule and no-speech sessions; 04 — Automatic Insertion into Focus App via clipboard and Ctrl+V; 05 — Unicode typing fallback for detectable clipboard-write failures; 06 — Vocabulary prompt biasing; 09 — Accuracy validation, prompt/carry A/B, and checked-in report

**Status:** closed

Verification matrix and evidence: `.scratch/local-dictation/validation/final-verification.md`; two real capture-callback deadlocks found and fixed in TDD commits. Ticket 09 remains waived/known limitations; no numeric PASS claimed. Post-review republish evidence appended to `final-verification.md`.

- [x] Final `dotnet publish -r win-x64 --self-contained` produces a single-directory output in the fixed personal folder; config, model, Vocabulary, and logs remain under `%LOCALAPPDATA%\stt\` outside the app folder and survive re-publish; the pinned model SHA-256 is unchanged.
- [x] Fresh launch from the published exe shows the tray icon, manages the Startup-folder shortcut to the published exe, self-heals or refreshes it on relaunch, and flashes it on a second launch; the Toggle tooltip states the active combo.
- [x] End-to-end smoke from the published exe covers a full Dictation Session with manual stop and Silence Rule stop, Batch Transcription, Insertion into the Focus App, active Vocabulary bias after restart, and transcript remaining on the clipboard.
- [x] Failure smoke covers missing/unreadable model or runtime failure showing failed tray state plus notification, an elevated Focus App degrading to the clipboard safety net, a Toggle press during Batch Transcription being ignored, and logs containing no transcript/audio/clipboard contents. (Elevated Focus App verified by automated insertion-seam tests because no elevated foreground could be created/focused unattended without UAC; see final-verification.md.)
- [x] The published app makes no network calls and requires no installer, updater, or telemetry; the verification record notes any Smart App Control exception needed for the unsigned local build.

## Comments

- Verification evidence (commands, logs, hashes, matrix, limitations, data-restoration checks): `.scratch/local-dictation/validation/final-verification.md`.
- Fixes: `fix(sessions)` — Silence Rule auto-stop and capture-failure cleanup no longer call `capture.Dispose()` on the WASAPI capture callback thread (deadlock reproduced red test -> green).
- Ticket 09 remains `accepted_with_known_failures` / user waiver; no validation numeric PASS was claimed or altered.
- Not live-verifiable unattended: elevated Focus App foreground (covered by 3 passing insertion tests); Smart App Control is off (`VerifiedAndReputablePolicyState=0`), so no SAC exception was needed.
- 2026-12-25 — post-review republish after code-review fixes: 255-file self-contained publish with CPU/CUDA12/Vulkan runtime packages; published runtime readback verified for all three (no fallback), E2E manual + Silence Rule Insertion, missing-model failed state/re-arm, 0 network endpoints, and unchanged config/vocabulary/logs/models/Startup shortcut outside the app folder. Evidence appended to `.scratch/local-dictation/validation/final-verification.md`; ticket 09 remains waived/known limitations, no numeric PASS claimed.
