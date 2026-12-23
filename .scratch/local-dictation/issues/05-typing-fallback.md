# 05: Unicode typing fallback for detectable clipboard-write failures

**What to build:** When clipboard writing is detectably impossible, Insertion falls back to Unicode typing into the Focus App. The fallback fires only on detectable clipboard-write failure and preserves the Insertion Failure safety net on focus loss or send failure.

**Blocked by:** 04 — Automatic Insertion into Focus App via clipboard and Ctrl+V

**Status:** ready-for-agent

- [ ] Typing fallback fires only when OpenClipboard still fails after retry/backoff or payload sequence-number verification fails. It never fires on a successful clipboard write or on undetectable Ctrl+V drops.
- [ ] Fallback sends Unicode-mode SendInput events in chunks of about 32 INPUT structs; surrogate pairs are sent as two events with no key-up between; held modifiers are released before any Ctrl+V.
- [ ] Foreground is captured and re-verified before typing and rechecked about every 32 characters/inputs. A focus change aborts with `focus_lost` and a notification notes that partial text may have landed.
- [ ] SendInput failure, including returning 0 on the paste keystroke, becomes an Insertion Failure: transcript remains on the clipboard when a write succeeded, failed tray state plus notification, no auto-retry.
- [ ] There is no length cap in v1; the clipboard safety net remains the backstop. UIAutomation and app-specific insertion paths are not added.
- [ ] A forced clipboard-contention test triggers the typing fallback and lands text in the Focus App; a simulated focus loss aborts with the partial-text warning.
