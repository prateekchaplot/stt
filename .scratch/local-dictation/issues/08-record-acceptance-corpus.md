# 08: Record real-mic acceptance corpus

**What to build:** Self-recorded real-microphone clips on the target machine, covering the acceptance corpus and ready for validation, stored local-only.

**Blocked by:** 07 — Validation harness and corpus scaffolding

**Status:** closed

- [x] About 10 clips of 5–120 seconds recorded on the target machine with a real microphone following the recording script and local-only storage convention; audio is not uploaded or stored remotely.
- [x] Coverage includes command, prose, names/technical jargon, numbers/dates/currency, embedded identifiers/acronyms, long-form ≥120 seconds with a Vocabulary term near the end, no-speech, and trailing-silence clips.
- [x] Quantitative clips are clean scripted speech; references are the intended Written Form and are checked in, with no spoken-form spellings.
- [x] Clips are usable by the validation harness and ready for the user ear review; any recording issues are noted in the validation assets.

## Comments

- Closed: acceptance corpus recorded locally (local-only WAVs under `validation/audio/acceptance/`, not committed), references checked in, and used for ticket 09 validation. Latest re-recorded takes: `ac03_jargon`, `ac05_identifiers` (2026-12-24 21:39–21:40), `ac04_numbers`, `ac07_names`; remaining clips unchanged.
