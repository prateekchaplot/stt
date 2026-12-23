# 01: Tray shell, config, logging, autostart, and published skeleton

**What to build:** A self-contained Windows tray app with hidden main form, config bootstrap, rotating logs, single-instance behavior, and Startup-folder autostart. The app has no Dictation Session yet; it provides the shell every later ticket builds on.

**Blocked by:** None (can start immediately)

**Status:** ready-for-agent

- [x] Self-contained win-x64 app publishes as a single directory to a fixed personal folder and launches hidden with a tray icon and Exit menu.
- [x] First run writes the default config template once at `%LOCALAPPDATA%\stt\config.json` and never rewrites or reorders it; later runs read it once at startup.
- [x] Unknown config keys are ignored with a log line; invalid values fall back per key to defaults, are logged, and produce one tray notification ("config invalid — using defaults") without killing the app.
- [x] Rotating Info log lives under `%LOCALAPPDATA%\stt\logs\` at ~1 MB × 3 files and records lifecycle, errors, and config issues; it never contains transcript text, audio, or clipboard contents.
- [x] Named-mutex single-instance guard: a second launch exits immediately and flashes the running instance's tray icon as acknowledgement, not an error.
- [x] Autostart defaults on via a Startup-folder shortcut pointing at the published exe; `autostart: false` removes it; a deleted shortcut self-heals on next launch; a stale target refreshes on next manual relaunch.
- [x] Config, model, vocabulary, and logs live outside the app folder and survive a re-publish.
