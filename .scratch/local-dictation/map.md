# Map: Local hands-free dictation (Windows)

Labels: wayfinder:map

## Destination

A written, validated spec for a personal, Windows-only, offline-first hands-free dictation tool: a global **Toggle** starts and ends a **Dictation Session**; on stop, English speech is transcribed by a local **Transcription Backend** in one **Batch Transcription**; the result is **Inserted** into whatever **Focus App** has keyboard focus. The map is done when every build-blocking decision is resolved and recorded in its ticket, and the spec (`.scratch/local-dictation/spec.md`) assembles from the resolved tickets with no open questions.

## Notes

- Domain: desktop dictation tooling. Single context; vocabulary lives in `/GLOSSARY.md`.
- Target machine (fact, verified): Windows 11 Home (build 26300), NVIDIA RTX 4060 Laptop 8 GB VRAM, Intel i7-12650H, 16 GB RAM.
- Locked scoping decisions from charting: personal use only; Windows only; English only; **Toggle** start/stop activation (not push-to-talk, not wake word); **Batch Transcription** after stop (no live partials); pure dictation (no voice commands); **Insertion** into any focused app (system-wide); local engine preferred, cloud allowed but interface-only for v1.
- Skills: grilling tickets → invoke `grilling` + `domain-modeling`; research tickets → invoke `research`; task tickets → agent drives AFK where possible, else a precise HITL checklist.
- Plan-don't-do: this map produces decisions, not deliverables. The spec is the hand-off, written once the frontier is clear.
- Tracker is local markdown: findings assets live under `research/` and are linked from tickets (no throwaway branches — this repo has no remote).
- One ticket per session; research tickets are the exception (parallel subagents).

## Decisions so far

<!-- one line per closed ticket: [title](decisions/NN-slug.md): one-line gist -->

- [Survey local STT engines and stacks for Windows](decisions/01-stt-engine-survey.md): whisper.cpp is the most-maintained core but inference-only; faster-whisper has the best batching but a stale release and Windows DLL hassle; Whisper.net is the lowest-friction single-exe C# path; Vosk is fallback-only; sherpa-onnx is the streaming wildcard; all permissively licensed.
- [Survey model sizes, quantization, and latency data](decisions/02-model-latency-survey.md): every Whisper size fits 8 GB VRAM sequentially; large-v3-turbo is the strongest default candidate (~2.3–2.6× faster than large-v3, ~0.3–0.5 WER points worse); GPU int8 is a memory play, not a speed play; published wall-clock numbers come from other GPUs, so on-machine measurement is the source of truth.
- [Survey Windows text-injection mechanisms](decisions/03-text-injection-survey.md): no single mechanism wins; UIPI structurally blocks elevated windows; Unicode SendInput is layout-independent but delivery is not confirmed; clipboard+paste is the shipped-tool standard but race-prone; UIAutomation is not universal (TextPattern has no write API); evidence supports a layered pipeline with honest degradation.
- [Measure candidate models on the target machine](decisions/10-model-measurement.md): measured on this machine — turbo fp16 CUDA runs RTF ~0.026 (120 s utterance in ~3 s warm, 2,915 MB peak VRAM); beam 1 equals beam 5 (identical WER, ~7% faster); int8_float16 cuts to 2,142 MB with byte-identical transcripts; large-v3 is ~3× slower and repetition-looped on 2 of 8 clips; CPU fallback unusable (RTF ~1.3); recommended default turbo + fp16 + CUDA + beam 1 + VAD on; Systran turbo repo delisted from HF → vendor community CT2 weights.
- [Decide the implementation stack](decisions/04-stack-decision.md): C# / .NET 10 + Whisper.net (whisper.cpp core, GGUF turbo, built-in silero VAD), NAudio capture → 16 kHz mono float32, RegisterHotKey, WinForms tray shell, self-contained single-dir publish, model at %LOCALAPPDATA%\stt\models\, lazy-load resident backend; CUDA 12.4 provisioned system-wide; conditional on ticket 13's GPU verification, Python/faster-whisper as fallback.
- [Design the dictation session UX](decisions/05-session-ux.md): `Ctrl+Alt+D` toggle (fallback `Ctrl+Alt+Space`), system-sound cues + tray states (idle/listening/transcribing/failed) with notifications on failure, 3 s Silence Rule auto-stop (no-speech sessions insert nothing), presses during transcription ignored, Insertion targets the Focus App at insertion time, recording starts even during cold backend load, default mic only, no session-length cap; transcript handling on Insertion failure deferred to ticket 06.
- [Choose the insertion mechanism and fallbacks](decisions/06-insertion-decision.md): clipboard (CF_UNICODETEXT) + synthetic Ctrl+V primary, Unicode-typing fallback only on detectable clipboard-write failure; UIAutomation and app-specific paths out; tool never elevated — elevated foreground detected at insert and degraded to a clipboard safety net; any Insertion Failure keeps the transcript on the clipboard (no auto-retry); focus re-verified before inject and every ~32 chars while typing; RDP ruled out of scope.
- [Decide audio retention and privacy policy](decisions/09-audio-retention.md): audio is in-memory only, never written to disk (retention window zero, including failure paths); transcript stays on the clipboard after successful Insertion (no clear/restore — races and convenience); rotating event log at `%LOCALAPPDATA%\stt\logs\` (~1 MB × 3) that never contains transcript text, audio, or clipboard contents; tray states + OS mic indicator suffice for mic-in-use; spec gains a privacy-boundaries section — nothing leaves the machine, cloud backends are explicit opt-in, off by default (constrains ticket 08).
- [Define the config surface and format](decisions/07-config-surface.md): JSON at `%LOCALAPPDATA%\stt\config.json`, read once at startup (restart to apply), written once on first run; keys — `hotkey`, `beamSize` (1), `silence.timeoutSeconds` (3, 0 = off) + `silence.rmsThreshold`, `model.file` (provisional until 11), `vad.threshold` (0.5), `backend.runtime` (cuda, explicit, no auto-fallback); invalid values fall back per-key with one tray notification; insertion internals are code constants with no mode selector (per 06); language/mic/sound cues not configurable; no cloud keys until ticket 08.
- [Define the transcription-backend interface contract](decisions/08-backend-interface.md): one async method — in-memory 16 kHz mono float32 audio + optional vocabulary-bias hint + cancellation token → plain string; typed exceptions split model-load vs transcription failure; no timeout/watchdog (known risk), no language parameter (English hardcoded per implementation), lazy-load resident single in-flight implementation; nothing reserved in config for cloud — the interface is the seam.
- [Decide number and date formatting policy](decisions/12-number-date-formatting.md): transcripts ship in written-form normalization verbatim — engine output, no transformation, no config keys (ticket 07 unamended); no spoken-form mode (not reliably achievable — documented as known limitation); English conventions, no localization in v1; ticket 16 reference texts must be written-form.

## Not yet specified

## Out of scope

- Voice commands and full voice control — pure dictation chosen at charting.
- Live streaming / partial transcription — batch-after-stop chosen at charting.
- Non-Windows platforms — Windows-only chosen at charting.
- Non-English languages — English-only chosen at charting.
- Distribution, installers, multi-user polish — personal use chosen at charting.
- Microphone device selection and switching — v1 captures from the Windows default recording device; ruled out by [Design the dictation session UX](decisions/05-session-ux.md). Returns only as a fresh effort if the destination is redrawn.
- RDP / virtual-desktop dictation targets — v1 is a laptop-local tool; remote-session compatibility isn't in the workflow, and the typing fallback stays for local paste-hostile apps. Ruled out by [Choose the insertion mechanism and fallbacks](decisions/06-insertion-decision.md). Returns only as a fresh effort if the destination is redrawn.
- Cloud-provider selection behind the backend interface — v1 ships interface-only (local engine); the contract settled in [Define the transcription-backend interface contract](decisions/08-backend-interface.md) is the seam that makes a cloud engine possible later without redesign, and provider choice doesn't block the v1 spec. Returns only as a fresh effort if cloud is ever wanted.