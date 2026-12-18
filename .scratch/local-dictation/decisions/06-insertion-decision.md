# Choose the insertion mechanism and fallbacks

Type: grilling
Status: open
Blocked by: 03

## Question

Given the injection-mechanism survey, which mechanism does the spec standardize on for **Insertion** (SendInput, UIAutomation, clipboard fallback, or an ordered fallback chain), and what are the failure rules: elevated target windows, apps that reject synthetic input, IME/dead-key contexts, and how failures are surfaced to the user? Resolve in a grilling session.

## Comments

- From [Design the dictation session UX](05-session-ux.md) (resolved): an Insertion failure puts the tray in failed state and raises a tray notification — that part is already decided. This ticket owns the rest: what happens to the transcript on failure (clipboard safety net, discard, or retry), and the mechanism/fallback chain itself.