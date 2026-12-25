# 01: Settings persistence layer (config merge + app-owned Vocabulary)

**What to build:** Headless-testable persistence for the **Settings Window**: per-field `config.json` read-modify-write with unknown-key/order preservation, atomic replace, and same-key external-edit conflict detection; app-owned `vocabulary.txt` load/save with updated header, comment/blank-line preservation, debounced writes, and term-count/character warning. No UI.

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [ ] `config.json` edits change only the targeted known key (`hotkey`, `autostart`, `silence.timeoutSeconds`, `model.file`); unknown keys and external edits to other keys survive; schema keys/defaults unchanged.
- [ ] Writes go to temp + atomic replace; unreadable/parse errors surface as typed failure without clobbering the file.
- [ ] Same-key external change detected against loaded snapshot; exposes Reload / Overwrite / Cancel decision seam with tests.
- [ ] `vocabulary.txt` is treated as app-owned storage: seeded header no longer mentions hand-editing/restart; full content load/save preserves comments, order, and blank lines; external edits are overwritten on next app save.
- [ ] Vocabulary save exposes term count, character count, ~1,500-char warning, prompt text via existing `VocabularyFile` rules; debounced save + flush-on-close seams covered by tests.
- [ ] `ConfigTests` / `VocabularyTests` and new tests cover merge, atomic write, conflict, header, warning, and failure paths.
