# Decide autostart / launch-on-boot behavior

Type: grilling
Status: resolved

## Question

Should the tool launch on boot, and by what mechanism — Task Scheduler logon task, Startup folder shortcut, or registry Run key — given the stack from ticket 04 (WinForms tray app, self-contained single-directory publish, lazy-load resident model)? If it autostarts, revisit the model-load strategy: eager-load at boot (instant first Toggle, ~2 GB VRAM held all day) vs the decided lazy-load-on-first-Toggle. Also: tray presence at logon, and recovery when autostart misbehaves. Resolve in a grilling session.

## Answer

Resolved in a two-round grilling session; all recommendations accepted.

**Autostart**

- The tool launches at user logon: the Toggle hotkey is dead until the app runs, and this is a daily-driver personal tool.
- Mechanism: **Startup folder shortcut** (`shell:startup`) pointing at the published exe — runs at logon non-elevated (consistent with 06's never-elevated rule), visible and disableable via Task Manager's Startup apps tab, trivial for the app to create or delete. Rejected: registry Run key (identical semantics, less human-discoverable, no advantage); Task Scheduler logon task (delayed start / restart-on-failure are robustness the personal tool doesn't need; `schtasks`/COM friction, opaque task XML).

**Model residency, revisited**

- **Lazy-load stands** (04): autostart changes availability, not load economics. Lazy-load's only cost is the ~5.3 s load on the first session of the day, already absorbed by 05 (recording starts during load, transcription queues, no surfaced latency). Eager-load-at-boot — or a delayed prefetch, same waste profile — trades that invisible 5.3 s for ~3 GB of VRAM held all day whether or not the user dictates (2,994 MB peak measured, tickets 13/10; 16 GB machine). Ticket 04's hand-off is closed: no eager-load variant.

**Presence and identity**

- Tray icon always visible at logon; no silent mode. The icon is the entire v1 UI (05: no overlay) — state, failure notifications, hotkey tooltip, Exit. A silent start would hide failure feedback (e.g. hotkey-bind failure → 05's tray error + exit).
- **Single instance** via named mutex, enforced regardless of autostart: a second launch exits immediately with a brief tray flash on the running instance (acknowledgement, not an error). Without the guard, a double launch would fail the primary hotkey, silently bind 05's fallback combo, and double-load the model.

**Config surface**

- New key: `"autostart": true` — top-level, default true, at `%LOCALAPPDATA%\stt\config.json`; 07's extensibility note anticipated it, format and restart-to-apply lifecycle unchanged. The app self-manages the Startup-folder entry at startup: ensures it exists when true, removes it when false. Self-heals a deleted shortcut on next launch; toggling = edit + restart. Stale-shortcut edge (app folder moved) resolves on the next manual relaunch, which rewrites the entry — rare given 04's fixed publish folder.

**Recovery**

- No additional recovery machinery in v1: no watchdog, no auto-restart (crash-loop risk, over-engineering for personal use). A crash means a 09 log entry and a vanished icon; the user relaunches (Start-menu search finds the exe). Hotkey-bind failure is already 05's fallback chain; stale shortcuts are covered by self-heal + fixed folder. Recorded as a known limitation in the spec, not solved.

Glossary impact: none — autostart is an implementation surface, not domain vocabulary (same call as 07).
