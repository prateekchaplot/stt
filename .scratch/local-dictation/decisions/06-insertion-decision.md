# Choose the insertion mechanism and fallbacks

Type: grilling
Status: resolved
Blocked by: 03

## Question

Given the injection-mechanism survey, which mechanism does the spec standardize on for **Insertion** (SendInput, UIAutomation, clipboard fallback, or an ordered fallback chain), and what are the failure rules: elevated target windows, apps that reject synthetic input, IME/dead-key contexts, and how failures are surfaced to the user? Resolve in a grilling session.

## Answer

Resolved in a one-round grilling session; every recommendation accepted.

**Chain**

- Primary **Insertion** path: clipboard (CF_UNICODETEXT) + synthetic Ctrl+V — the shipped-dictation-tool standard (Whispering, Handy, OpenWhispr, Grammarly), length-independent, layout/IME-independent.
- Fallback: Unicode-mode SendInput (KEYEVENTF_UNICODE), fired only on *detectable* clipboard-write failure — persistent OpenClipboard failure after retry/backoff, or sequence-number verification of the payload write failing. Undetectable failures never trigger it.
- UIAutomation: out of v1 entirely — ValuePattern is single-line-only, TextPattern has no write API, Chromium providers fake success, and SetValue can steal focus or wedge the caller. No app-specific insertion paths either (no Word COM): per-app quirks become fresh tickets only if they bite in use.
- Typing-fallback mechanics: chunked sends (~32 INPUT structs per batch), surrogate pairs as two events with no key-up between, held modifiers released before any Ctrl+V. No length cap in v1; the safety net is the backstop.

**Elevated targets**

- The tool never runs elevated. At insert time, check the foreground process's integrity level; if elevated, skip injection — UIPI would silently drop it.
- Degradation: transcript goes to the clipboard safety net + tray notification. UIAccess rejected (Authenticode + trusted install location is heavyweight for a personal tool, still blocked on the secure desktop); always-elevated rejected too (UAC friction every launch, broken drag-and-drop with Explorer, harder autostart — ticket 14).

**Insertion Failure**

- Safety net: on any detectable Insertion Failure the transcript stays on the clipboard (restore is skipped) and a tray notification says text is on the clipboard. The user's prior clipboard content is displaced in this path — accepted.
- No auto-retry of the whole insertion: a blind retry risks double-insertion into an app that did receive the text. Recovery is manual paste or re-dictation.
- SendInput returning 0 on the paste keystroke counts as Insertion Failure → safety net; typing into the same blocked input queue would fail identically.
- Failure feedback itself (tray failed state + notification) was settled by [Design the dictation session UX](05-session-ux.md).

**Focus rules**

- Capture the foreground HWND at insertion start; re-verify immediately before injecting; abort to the safety net if it changed.
- During the typing fallback, re-check foreground every ~32 characters; abort with focus_lost on change — the notification notes partial text may have landed.
- Never call SetForegroundWindow; the tool never holds focus at insert time (hidden WinForms shell, no activation).

**Clipboard discipline**

- Best-effort save of text formats (CF_UNICODETEXT + CF_TEXT) before overwrite; payload write verified via GetClipboardSequenceNumber before pasting.
- Restore only if the clipboard still holds the payload after a short post-paste delay (content check); if the user or another app changed it, leave their content alone. OpenClipboard retry loop with backoff for contention.
- Accepted costs, documented in the spec: rich/multi-format clipboard content may be destroyed by the save/restore round trip; Win+V history and clipboard managers see every snippet; Office delayed-rendering owners remain a rare stale-paste edge.

**Known limitations (no detection; documented in the spec)**

- Undetectable app-level drops — Warp ignoring injected Ctrl+V, Win11 Notepad's WinUI3 bridge dropping typing bursts — are accepted losses; no mechanism confirms delivery.
- No hostile-environment scanning (anti-cheat, keyboard-hook software, secure desktop, locked workstation): not reliably detectable from userspace. The elevated-foreground pre-check is the only detector.
- RDP/virtual-desktop targets: out of scope — recorded on the map.
- IME/dead keys: no special handling; both mechanisms bypass layout and IME by construction (English-only).

Glossary impact: **Insertion Failure** added to `GLOSSARY.md`. Config-knob candidates cross-noted on [Define the config surface and format](07-config-surface.md).

## Comments

- From [Design the dictation session UX](05-session-ux.md) (resolved): an Insertion failure puts the tray in failed state and raises a tray notification — that part is already decided. This ticket owns the rest: what happens to the transcript on failure (clipboard safety net, discard, or retry), and the mechanism/fallback chain itself.