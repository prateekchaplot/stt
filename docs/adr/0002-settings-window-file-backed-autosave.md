# File-backed auto-save Settings Window with app-owned Vocabulary

v1 had no UI beyond the tray, read config once at startup, and required hand-editing `vocabulary.txt`. For distributed users we add an in-process WinForms **Settings Window** (General / Vocabulary / Models & Diagnostics) that edits the existing files rather than introducing a second store. `config.json` and `vocabulary.txt` remain canonical and hand-editable `config.json` stays supported via per-field read-modify-write with conflict prompts. Changes auto-save: safe keys (`hotkey`, `autostart`, `silence.timeoutSeconds`, **Vocabulary**) apply live; model/backend changes need a restart. **Vocabulary** is edited only through the Settings Window in supported usage; its file stays internal app-owned storage with the hand-edit/restart header removed. Explicit Save/Cancel was dropped in favor of immediate persistence plus a General-tab Reset action.

## Considered Options

- Separate settings store (registry/database): rejected; splits truth from `config.json` and breaks existing hand-editability.
- Explicit Save/Cancel and restart-to-apply for everything: rejected; too much friction for checkbox, spinner, and Vocabulary edits, and conflicts with wanting reset instead of cancel.
- Truly forbid manual editing of `vocabulary.txt`: impossible for the same Windows user without over-engineering; "app-only" means supported editing path, with external edits unsupported and overwritten.

## Consequences

- Config writes need atomic replace, unknown-key preservation, and same-key conflict handling so external edits to other keys are not clobbered.
- `DictationController` must accept updated silence settings and **Vocabulary** bias without restart; backend already rebuilds its processor when bias changes.
- Vocabulary file header and docs no longer invite hand-editing or restart-to-apply.
