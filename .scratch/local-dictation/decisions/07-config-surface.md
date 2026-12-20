# Define the config surface and format

Type: grilling
Status: resolved
Blocked by: 04

## Question

What does the user actually configure for a personal tool — hotkeys, microphone device, model and quantization, language, cloud-backend stub settings — where does config live (file format and location), and what are the sensible defaults for the target machine? Resolve in a grilling session.

## Answer

Resolved in a three-round grilling session; all recommendations accepted.

**Format and location**

- JSON parsed with System.Text.Json, no comments — every key is documented in the spec instead. No third-party config library.
- Location: `%LOCALAPPDATA%\stt\config.json` — same family as `%LOCALAPPDATA%\stt\models\` (ticket 04), survives re-publish, no Roaming overhead on a single machine.
- First run with no file: the app writes a defaults file (a ready-to-edit template) and proceeds. The app never rewrites or reorders the file afterward.
- No schema versioning in v1; unknown keys ignored with a log line.

**Lifecycle and failure handling**

- Config is read once at startup; changes apply on restart (tray Exit + relaunch). No hot reload.
- Missing file → write defaults + continue.
- Invalid value → per-key fallback to the default, logged, plus one tray notification ("config invalid — using defaults"). A config typo never kills the app.
- Logging: rotating event log under `%LOCALAPPDATA%\stt\logs\` (~1 MB × 3 files, oldest auto-trimmed), level fixed at Info, no config key; content rules per [Decide audio retention and privacy policy](09-audio-retention.md) — events, timings, model/backend state, exceptions; never transcript text, audio, or clipboard contents. (Aligned with ticket 09, resolved after this answer.) A debug knob can join later if an investigation ticket wants it.

**Keys and defaults**

```json
{
  "hotkey": "Ctrl+Alt+D",
  "beamSize": 1,
  "silence": { "timeoutSeconds": 3, "rmsThreshold": 0.01 },
  "model":   { "file": "%LOCALAPPDATA%\\stt\\models\\<turbo-gguf>.gguf" },
  "vad":     { "threshold": 0.5 },
  "backend": { "runtime": "cuda" }
}
```

- `hotkey` — the Toggle combo (ticket 05). Grammar: `+`-separated, case-insensitive; key is A–Z or `Space`. Unparseable → per-key fallback to `Ctrl+Alt+D` + log. The fallback-combo binding logic (05) stays in code.
- `beamSize` — integer ≥ 1, default 1: measured identical to beam 5 at ~7% faster (ticket 10). An experimentation hatch only. (Settled in round 1; dropped from the round-2 schema sketch by mistake, restored here as a top-level key.)
- `silence.timeoutSeconds` — ≥ 0, default 3 (ticket 05); `0` = never auto-stop, for long read-aloud sessions.
- `silence.rmsThreshold` — > 0, default ~0.01 on normalized float samples; the live RMS silence threshold ticket 05 handed to this ticket. Exact default tuned on-machine.
- `model.file` — absolute path to the GGUF weights; `%ENVVAR%` tokens expanded at load. Default provisional until ticket 11 settles the artifact. Missing/unreadable file → failed state + notification (ticket 05).
- `vad.threshold` — silero VAD threshold ∈ [0, 1], default the library's 0.5 (ticket 04 designated VAD thresholds as config knobs); other silero params stay at library defaults.
- `backend.runtime` — `cuda` | `cpu` | `vulkan`, default `cuda` (tickets 04/10). Explicit values only; no silent auto-fallback — CPU is measured-unusable (RTF ~1.3, ticket 10), so a quiet downgrade would turn seconds into minutes. Failures surface as the failed state (ticket 05). A bad-driver day is a one-line edit, not a rebuild.

**Not configurable (explicitly rejected)**

- `language` — hardcoded `"en"`; English-only is locked scope, and a language key would imply switching that isn't coming.
- Microphone device — out of scope per the map and ticket 05 (Windows default recording device only).
- Sound cues, threads, temperature — hardcoded / automatic (tickets 04/05).
- Insertion internals — cross-noted from ticket 06 and resolved here: clipboard restore delay and typing-fallback chunk size (~32 events/batch) are code constants, not knobs; insertion mode is not user-selectable — the chain (clipboard + Ctrl+V primary, Unicode typing only on detectable clipboard-write failure) stays hardcoded per 06. Insertion failure behavior (safety net, no auto-retry) is decided, not configurable.
- Cloud-backend keys — none in v1. Ticket 08 defines the backend contract; cloud config joins with it.

**Extensibility**: tickets 09 (audio retention), 14 (autostart), and 15 (vocabulary biasing) will add keys when resolved; the format and unknown-key tolerance accommodate additions without migration.

Glossary impact: none — config is an implementation surface, not domain vocabulary.

## Comments

- From [Choose the insertion mechanism and fallbacks](06-insertion-decision.md) (resolved): config-knob candidates from the insertion decision — clipboard restore delay, typing-fallback chunk/batch size, and whether insertion mode is ever user-selectable. Weigh them here; the failure behavior itself (safety net, no auto-retry) is decided and not a knob.
- From [Pick the default model and quantization](11-default-model.md) (resolved): the provisional `model.file` is settled — default `%LOCALAPPDATA%\stt\models\ggml-large-v3-turbo.bin` (fp16); the schema sketch's `<turbo-gguf>.gguf` placeholder is `.bin` (GGUF format). No new keys; `beamSize` default 1 stands.
- From [Decide autostart / launch-on-boot behavior](14-autostart.md) (resolved): new key settled — `"autostart": true`, top-level, default true. The app ensures the Startup-folder shortcut exists at startup when true and removes it when false; toggling follows the restart-to-apply lifecycle. Schema sketch not amended (same convention as the 11 note).