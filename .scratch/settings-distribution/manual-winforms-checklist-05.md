# Manual WinForms checklist — ticket 05 (Settings Window shell, General, Vocabulary)

Run the app on a Windows 11 x64 machine (`dotnet run --project src\Stt\Stt.csproj` or built `stt.exe`).
Automated WinForms UI automation is out of scope; verify these controls by hand and record evidence under
`.scratch/settings-distribution/validation/`.

## Entry points and single instance

- [ ] Tray context menu shows `Settings…` above `Exit`; clicking it opens one modeless Settings Window.
- [ ] Double-clicking the tray icon opens the same Settings Window (or focuses it if already open).
- [ ] With Settings open, launching `stt.exe` a second time does **not** start a second process; the existing
      Settings Window is focused/brought to front, and only one process remains in Task Manager.
- [ ] With Settings closed, launching `stt.exe` a second time opens the Settings Window in the running process.
- [ ] Clicking the tray icon/menu while Settings is already open focuses the existing window, never opens a duplicate.
- [ ] Closing the Settings Window with the title-bar X leaves the app running in the tray.
- [ ] While listening or transcribing (start a Dictation Session, then try each entry point): Settings refuses to
      open and a tray notification appears; no Settings Window is created. Stop the session, then open succeeds.
- [ ] While Settings is open, the Toggle hotkey does not start a session (suspended). Changing the hotkey in
      Settings and closing re-arms the **new** hotkey; closing with an unchanged hotkey re-arms the old one.
- [ ] While Settings is open, trigger a tray/entry focus attempt and confirm the window comes to front.

## Setup-needed startup and unsupported hardware

- [ ] Remove/rename the active Transcription Model file and start the app: Settings Window auto-opens; tray icon
      remains in the normal idle state (no new tray state or error icon).
- [ ] With the active Transcription Model present but sibling Silero VAD missing (`ggml-silero-v6.2.0.bin` next to the active Transcription Model), start
      the app: Settings Window auto-opens with setup text; tray stays idle.
- [ ] On a machine with no NVIDIA GPU or missing bundled CUDA runtime DLLs: Settings auto-opens and shows hardware
      guidance; tray stays idle.
- [ ] Close Settings without setting up: app remains in tray. Press Toggle: tray state becomes failed and the
      notification says `not set up — open Settings`; no Dictation Session starts.
- [ ] Same Toggle refusal/notification for unsupported hardware.
- [ ] When setup becomes ready (Transcription Model/VAD present and supported hardware), Toggle starts a session normally
      (ticket 06 must refresh `SetupGate` after a successful first-run download).

## General tab controls

- [ ] No Save or Cancel buttons exist anywhere in the main window; tabs are exactly `General`, `Vocabulary`,
      `Models & Diagnostics`.
- [ ] Hotkey capture box: clicking it and pressing `Ctrl+Shift+K` saves/normalizes immediately to `Ctrl+Shift+K`
      and updates `config.json`; the tray tooltip reflects the new hotkey after close.
- [ ] Capture accepts one or more of Ctrl/Alt/Shift/Win + A–Z or Space. Try `Win+Space` and `Shift+Space`.
- [ ] Pressing a bare key (e.g. `K`) or unsupported key (e.g. `F1`, `Ctrl+Alt+Banana`) shows an inline error and
      leaves the previous hotkey displayed and in `config.json`; no silent fallback.
- [ ] Choose a combo already registered by another app: inline error `hotkey unavailable — choose another
      combination` (or equivalent), previous hotkey stays active and saved.
- [ ] Autostart checkbox reflects current `autostart`; toggling immediately creates/removes the Startup shortcut
      and updates `config.json`.
- [ ] Make the Startup folder read-only or otherwise fail shortcut sync: checkbox rolls back to previous state and
      inline error appears; `config.json` unchanged.
- [ ] Silence timeout spinner accepts 0–3600 in 0.5 steps; `0` shows `Off`; invalid typed values/negative/above
      3600 are rejected/reverted with inline error. Valid changes apply live to the next Silence Rule evaluation
      without restart.
- [ ] `Reset General settings` prompts for confirmation; Cancel leaves everything unchanged. Confirm resets only
      hotkey, autostart, and silence timeout to defaults. Verify Vocabulary content, Transcription Model selection
      (`model.file`), `beamSize`, `silence.rmsThreshold`, `vad.threshold`, other file-only keys, and unknown keys in
      `config.json` are untouched.
- [ ] If Reset's default hotkey probe fails, the old hotkey remains with an inline error while the other General
      fields still reset.

## Persistence failures and conflicts

- [ ] Lock/read-only `config.json` while changing hotkey/autostart/silence timeout: inline error appears with a
      `Retry` button and the control rolls back to the effective value. Unlock and click `Retry`: change saves.
- [ ] Edit `config.json` externally to change the same key (e.g. `hotkey`) while Settings is open, then change that
      key in Settings: a dialog titled `config.json changed` offers `Reload`, `Overwrite`, `Cancel` (default Cancel).
- [ ] `Reload` keeps the external value in the file and updates the control to it; the edit is not saved.
- [ ] `Overwrite` writes the Settings edit over the external value while preserving unknown keys and external edits
      to other keys.
- [ ] `Cancel` leaves the external file untouched and shows an inline message.
- [ ] Repeat the conflict prompt for `autostart` and `silence.timeoutSeconds`; all three General keys prompt.
- [ ] External edits to a different key survive the next General save (unknown-key preservation).

## Vocabulary tab controls

- [ ] Editor is multiline and shows current `vocabulary.txt` content. Add comments (`#`), blank lines, and terms
      in a specific order; after idle ~500 ms the file contains the exact comments/order/blank lines (no rewriting).
- [ ] Stats line shows term count and character count; entering >1500 characters shows the ~1,500-char warning.
- [ ] After idle save, trigger a Dictation Session and confirm the next Batch Transcription uses the updated
      Vocabulary bias without restart.
- [ ] Typing continuously does not save on every keystroke; save occurs ~500 ms after stopping.
- [ ] Make `vocabulary.txt` read-only/locked while an edit is pending: inline error `could not save vocabulary —
      retry` with `Retry` button appears; pending content is kept. Unlock and click `Retry`: saves.
- [ ] Close the window with pending unwritten changes: confirmation warning appears; Cancel keeps window open and
      pending; Yes flushes and saves before closing.
- [ ] Close while a previous save failed: warning appears; if flush fails, a second warning asks whether to close
      anyway; declining keeps window open with inline error + Retry.
- [ ] With no pending changes, closing does not prompt.

## Models & Diagnostics tab placeholder and ticket 06 seams

- [ ] Third tab is present and titled `Models & Diagnostics`; placeholder content is shown if no Models presenter is supplied.
- [ ] Ticket 06 wires `ISettingsDownloadGuard` into `SettingsPresenter`: while a download is active, closing the
      window prompts to cancel the download; Cancel keeps the window/download running; confirm cancels it, waits
      for partial-file cleanup, and closes with no background download. Tray Exit/owner close uses the same guard.
- [ ] Ticket 06 updates `SetupGate.Update`/`SettingsPresenter.UpdateSetupState` after first-run download so Toggle
      unblocks without restart (first-run before backend load).
