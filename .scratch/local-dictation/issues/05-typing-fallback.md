# 05: Unicode typing fallback for detectable clipboard-write failures

**What to build:** When clipboard writing is detectably impossible, Insertion falls back to Unicode typing into the Focus App. The fallback fires only on detectable clipboard-write failure and preserves the Insertion Failure safety net on focus loss or send failure.

**Blocked by:** 04 — Automatic Insertion into Focus App via clipboard and Ctrl+V

**Status:** closed

- [x] Typing fallback fires only on detectable clipboard-write failure: OpenClipboard still fails after retry/backoff, clipboard write fails, or payload sequence-number verification fails. It never fires on a successful clipboard write or on undetectable Ctrl+V drops.
- [x] Fallback sends Unicode-mode SendInput events in chunks of at most 32 INPUT structs; surrogate pairs are sent as two consecutive key-downs with no key-up between; held modifiers are released before typing or any Ctrl+V.
- [x] Foreground is captured and re-verified before typing and rechecked between chunks (about every 32 characters/inputs). A focus change aborts with `focus_lost` and a notification notes that partial text may have landed.
- [x] SendInput failure, including returning 0 on the paste keystroke, becomes an Insertion Failure: transcript remains on the clipboard when a write succeeded, failed tray state plus notification, no auto-retry. When the clipboard write itself failed, failure notifications do not claim text is on the clipboard.
- [x] There is no length cap in v1; the clipboard safety net remains the backstop. UIAutomation and app-specific insertion paths are not added.
- [x] A forced clipboard-contention test triggers the typing fallback and lands text in the Focus App; a simulated focus loss aborts with the partial-text warning.
