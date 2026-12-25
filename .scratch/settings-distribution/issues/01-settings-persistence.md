# 01: Settings persistence layer (config merge + app-owned Vocabulary)

**What to build:** Headless-testable persistence for the **Settings Window**: per-field `config.json` read-modify-write with unknown-key/order preservation, atomic replace, and same-key external-edit conflict detection; app-owned `vocabulary.txt` load/save with updated header, comment/blank-line preservation, debounced writes, and term-count/character warning. No UI.

**Blocked by:** None (can start immediately)

**Status:** closed

- [x] `config.json` edits change only the targeted known key (`hotkey`, `autostart`, `silence.timeoutSeconds`, `model.file`); unknown keys and external edits to other keys survive; schema keys/defaults unchanged.
- [x] Writes go to temp + atomic replace; unreadable/parse errors surface as typed failure without clobbering the file.
- [x] Same-key external change detected against loaded snapshot; exposes Reload / Overwrite / Cancel decision seam with tests.
- [x] `vocabulary.txt` is treated as app-owned storage: seeded header no longer mentions hand-editing/restart; full content load/save preserves comments, order, and blank lines; external edits are overwritten on next app save.
- [x] Vocabulary save exposes term count, character count, ~1,500-char warning, prompt text via existing `VocabularyFile` rules; debounced save + flush-on-close seams covered by tests.
- [x] `ConfigTests` / `VocabularyTests` and new tests cover merge, atomic write, conflict, header, warning, and failure paths.

## Comments

- Closed. Implemented in `d19171c` (merged `ad65359`); headless coverage in `SettingsConfigStoreTests`, `VocabularyStoreTests`, `VocabularyAutoSaverTests`. Full suite green at integration tip `c2d39f7` (383 passed, 0 failed).
