# Spec: Local hands-free dictation (Windows)

A personal, Windows-only, offline-first hands-free dictation tool. A global **Toggle** starts a **Dictation Session**; on stop, English speech is transcribed by a local **Transcription Backend** in one **Batch Transcription**; the result is **Inserted** into whatever **Focus App** has keyboard focus. This spec is complete: every build-blocking decision is resolved in `.scratch/local-dictation/decisions/`.

## 1. Scope

### In scope

- Personal use on one Windows 11 machine.
- **Toggle** start/stop activation (not push-to-talk, not wake word).
- **Batch Transcription** after the session ends (no live partials).
- Pure dictation (no voice commands).
- **Insertion** into any focused local application, system-wide.
- English only, local engine, offline-first.
- Cloud **Transcription Backend** allowed only behind the interface contract; no cloud implementation ships in v1.

### Out of scope

- Voice commands and full voice control.
- Live streaming / partial transcription.
- Non-Windows platforms.
- Languages other than English.
- Distribution, installers, multi-user polish.
- Microphone device selection and switching — v1 uses the Windows default recording device.
- RDP / virtual-desktop dictation targets.
- Cloud-provider selection — v1 ships interface-only; the backend contract is the seam.

## 2. Domain vocabulary

Canonical terms live in [GLOSSARY.md](../../GLOSSARY.md): **Dictation Session**, **Toggle**, **Silence Rule**, **Batch Transcription**, **Transcription Backend**, **Insertion**, **Focus App**, **Insertion Failure**, **Written Form**, **Vocabulary**. Use those terms with their glossary meanings.

## 3. Target environment and provisioning

### 3.1 Target machine

Verified target: Windows 11 Home (build 26300), NVIDIA RTX 4060 Laptop 8 GB VRAM, Intel i7-12650H, 16 GB RAM.

### 3.2 Build and runtime stack

- C# / .NET 10 (LTS), self-contained publish.
- **Whisper.net 1.9.1** wrapping whisper.cpp; runtime packages **Whisper.net.Runtime 1.9.1** (CPU), **Whisper.net.Runtime.Cuda12.Windows 1.9.1**, and **Whisper.net.Runtime.Vulkan 1.9.1** ship so all three `backend.runtime` values have native runtimes.
- Silero inference VAD as a separate Whisper.net VAD processor and manually provisioned GGML model (see §3.5, §4.5).
- **NAudio** WASAPI capture, event-driven shared mode.
- WinForms tray shell (hidden main form, `NotifyIcon`, balloon notifications).
- `RegisterHotKey` via P/Invoke on the UI-thread message pump; `WH_KEYBOARD_LL` only as documented fallback if the combo cannot be registered.

`Whisper.net 1.9.1` has no `RuntimeOptions.ForcedRuntimeLibrary` (added after 1.9.1). Pin the requested runtime and prove it with `LoadedLibrary`:

```csharp
RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cuda12]; // requested runtime only
// after FromPath:
var loaded = RuntimeOptions.LoadedLibrary; // must equal the requested runtime
```

No silent fallback to any other shipped runtime. A runtime that fails to load is a backend failure (failed tray state + notification).

### 3.3 .NET SDK provisioning

The target machine initially had only the .NET 8 runtime. Provision the **.NET 10 SDK** (tested: 10.0.405, user-local) as part of the build environment. The runtime alone is insufficient to build.

### 3.4 CUDA 12 runtime provisioning (required)

Provision a CUDA 12 runtime directory on `PATH` containing:

- **cuBLAS 12** (tested 12.9.2)
- **cuDNN 9** (tested 9.28.1)
- **cudart 12** (tested `cudart64_12.dll`, 12.9.79)

**Critical gotcha:** the `Whisper.net.Runtime.Cuda12.Windows` NuGet package does **not** bundle `cudart64_12.dll`. Without it on `PATH`, `WhisperFactory.FromPath` hard-crashes with `GGML_ASSERT(prev != ggml_uncaught_exception) failed` (ggml.cpp:22) — no clean error message. Provision `cudart64_12.dll` alongside cuBLAS and cuDNN.

Tested runtime directory on the target machine: `C:\Users\prate\cuda12-runtime\bin`. The runtime directory is a provisioning prerequisite, not part of the app folder.

### 3.5 Model weights provisioning (manual, verified)

No app-side download in v1. The user downloads the GGUF transcription model and the separate Silero VAD GGML model, verifies their SHA-256 hashes, and places them at the configured/expected paths. **Spec amendment 2026-12-25:** Whisper.net 1.9.1 has no transcription-builder VAD option; inference VAD requires the separately provisioned Silero model documented here.

Source repo for transcription weights: **`ggerganov/whisper.cpp`** on Hugging Face (the GGUF source for Whisper.net; the delisted Systran CT2 repos are irrelevant).

| artifact | size (bytes) | SHA-256 | status |
|---|---:|---|---|
| `ggml-large-v3-turbo.bin` (fp16) | 1,624,555,275 | `1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69` | **default**, measured |
| `ggml-large-v3-turbo-q8_0.bin` (q8_0) | 874,188,075 | `317eb69c11673c9de1e1f0d459b253999804ec71ac4c23c17ecf5fbe24e259a1` | documented alternative, measured |
| `ggml-large-v3-turbo-q5_0.bin` (q5_0) | 574,041,195 | `394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2` | catalogued only, unmeasured |
| `ggml-silero-v6.2.0.bin` (Silero VAD) | 885,098 | `2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987` | **required for inference VAD**, measured |

Download URLs:

- fp16: `https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin`
- q8_0: `https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q8_0.bin`
- Silero VAD: `https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v6.2.0.bin`

Default paths:

```text
%LOCALAPPDATA%\stt\models\ggml-large-v3-turbo.bin
%LOCALAPPDATA%\stt\models\ggml-silero-v6.2.0.bin
```

The Silero VAD model filename is a hardcoded sibling of the configured `model.file` (`ggml-silero-v6.2.0.bin` in the same directory); there is no config key. A missing or unreadable Silero model surfaces as a typed model-load failure (failed tray state + notification), never a silent VAD disable. The NuGet packages do not bundle either model.

Provisioning steps:

1. Download the chosen transcription file and `ggml-silero-v6.2.0.bin`.
2. Verify both with `Get-FileHash -Algorithm SHA256`.
3. Place them at `%LOCALAPPDATA%\stt\models\` (or keep the Silero file next to any custom `model.file`).

### 3.6 Publish

- `dotnet publish -r win-x64 --self-contained`, single-directory output to a fixed personal folder.
- Model and config live under `%LOCALAPPDATA%\stt\`, outside the app folder, surviving re-publish.
- Smart App Control may flag the unsigned local build; a one-time Windows setting may be needed.
- No installer, updater, or telemetry.

## 4. Architecture and behavior

### 4.1 Process, tray, and single instance

- WinForms tray app with hidden main form; the tray icon is the entire v1 UI (no overlay).
- Always visible at logon; no silent mode.
- Single-instance guard via **named mutex** (`Local\SttLocalDictation.Instance`) and flash event (`Local\SttLocalDictation.Flash`), regardless of autostart. A second launch exits immediately and flashes the running instance's tray icon (acknowledgement, not an error).
- No crash-recovery machinery in v1: no watchdog, no auto-restart. A crash leaves a log entry and a vanished icon; the user relaunches.
- The hidden main form is titled `stt`. For headless smoke testing the app runs hidden; close it gracefully by posting `WM_CLOSE` to the `stt` window (or use tray `Exit`).

### 4.2 Activation (Toggle)

- Hotkey: `Ctrl+Alt+D` primary; `Ctrl+Alt+Space` fallback. The first combo that binds wins; the tray tooltip states the active combo.
- If neither binds: tray error + exit.
- Same combo starts and ends a **Dictation Session**.
- A press during **Batch Transcription** is ignored; the busy tray icon acknowledges it. The Toggle re-arms after **Insertion** completes.
- A press while the tray is in the failed state re-arms: the next Toggle starts a fresh session.

### 4.3 Audio capture

- Capture from the **Windows default recording device** only; no picker, no switching.
- NAudio `WasapiCapture`, event-driven shared mode, at device mix format.
- Software downmix to mono and resample to **16 kHz mono float32** (the backend constant).
- Capture is independent of the backend. If the model is cold-loading, recording starts immediately and **Batch Transcription** queues until the backend is ready.
- If the default recording device is missing or disabled at session start: session fails immediately (failed state + notification); no session starts.
- Audio lives only in memory; see §7.

### 4.4 Session lifecycle and feedback

States: **idle / listening / transcribing / failed**.

1. **Toggle start** → capture begins, two rising Windows system beeps, tray **listening**. Silence timer arms.
2. **End** — next **Toggle** (manual stop) or **Silence Rule** auto-stop → capture stops, one Windows system beep. The same stop cue covers manual and **Silence Rule** stops.
3. **No speech detected** → skip **Batch Transcription** and **Insertion** entirely; no error, no empty insert; return to idle. An empty transcript likewise writes nothing and returns to idle.
4. **Speech detected** → tray **transcribing**; one **Batch Transcription** runs through the backend.
5. **Success** → **Insertion** (§4.9); after completion the Toggle re-arms. Success returns to idle.
6. **Failure** — backend load failure, transcription failure, or **Insertion Failure** → tray **failed** + tray notification. Transcript handling on **Insertion Failure** is the clipboard safety net (§4.9, §4.10).

Other session rules:

- **Focus App** is the window holding keyboard focus at the moment of **Insertion** — not the app focused at session start. No pinning at start, no abort on app switch.
- No progress UI beyond the busy tray icon and the stop beep.
- No hard session-length cap in v1.
- First-use-of-day model load latency is absorbed by capture continuing during cold load; it is not surfaced.
- No on-screen overlay.

### 4.5 Silence Rule and inference VAD

Two separate mechanisms:

- **Silence Rule (live capture):** session ends itself after **3 seconds** of detected silence, measured as RMS energy on the capture stream. Configurable via `silence.timeoutSeconds` (0 disables auto-stop for long read-aloud sessions) and `silence.rmsThreshold` (default 0.01 on normalized float samples). A session with no detected speech inserts nothing (§4.4).
- **Inference VAD:** at transcription, a separate Whisper.net Silero VAD processor trims silence before **Batch Transcription**. It requires the manually provisioned `ggml-silero-v6.2.0.bin` sibling of `model.file` (§3.5; missing/unreadable is a typed model-load failure, never a silent VAD disable). Threshold via `vad.threshold` (default 0.5), other silero parameters at library defaults. Detected speech segments are converted to sample ranges (floor start, ceil end, clamped), sorted, overlapping/adjacent ranges merged, and concatenated into one 16 kHz mono float32 buffer; zero segments produce no transcript and skip the backend call. VAD is on by default.

### 4.6 Transcription Backend contract

Minimal, future-cloud-compatible interface: **one async method plus disposal**.

```csharp
public interface ITranscriptionBackend : IDisposable
{
    // audio: one Batch Transcription's worth of samples, 16 kHz mono float32 (constant)
    // vocabularyBias: optional initial-prompt hint; null when no Vocabulary prompt
    Task<string> TranscribeAsync(
        ReadOnlyMemory<float> audio,
        string? vocabularyBias,
        CancellationToken cancellationToken);
}
```

Rules:

1. **Input:** raw in-memory buffer; 16 kHz mono float32 is a documented constant. No file path, no sample-rate parameter, no format negotiation. Encoding for a future cloud upload is an adapter detail.
2. **Output:** plain `string`. No segments, timings, or confidence.
3. **Async:** `Task`-based from day one. No progress reporting; tray transcribing state covers the call.
4. **Cancellation:** `CancellationToken` for shutdown/teardown only. Presses during transcription are ignored (no user-facing cancel). A cancelled transcription produces no transcript and is not a failure.
5. **Errors:** typed exceptions distinguish **model-load failure** (missing/corrupt GGUF, CUDA init) from **transcription failure** (engine error mid-pass). The app maps both to failed tray state + notification. Cancellation never flows through the exception path.
6. **No timeout / no watchdog:** a hung engine pins the transcribing state until the app is restarted (known limitation).
7. **Vocabulary bias:** optional parameter populated by the app from the **Vocabulary** file (see §4.8). Implementations that cannot honor it ignore it; best-effort.
8. **No language parameter:** English is hardcoded per implementation (`WithLanguage("en")` locally).
9. **Lifecycle:** no load/warm method on the contract; the local adapter owns lazy-load residency (§4.7). One transcription in flight; no thread-safety promise.
10. **Cloud seam:** nothing reserved in config for cloud. The interface is the seam; config grows when a cloud backend exists.

### 4.7 Local Whisper.net backend

- Implementation of `ITranscriptionBackend` using **Whisper.net 1.9.1** + the shipped CPU/CUDA12/Vulkan runtime packages + pinned GGUF turbo.
- Default decode: **large-v3-turbo · fp16 · greedy**. `beamSize` config: 1 = greedy; > 1 = beam search with that beam size. Default 1.
- Language hardcoded `"en"`.
- Uses `processor.ProcessAsync(audio)` directly on the 16 kHz mono float32 buffer (Whisper.net enforces 16000 Hz); no temp WAV; audio stays in memory.
- VAD on with `vad.threshold` from config, using the separate manually provisioned Silero GGML model sibling of `model.file` (§3.5, §4.5).
- **Lazy-load resident:** model loading starts lazily on the first session (**first Toggle**, not at logon) and stays resident. Recording begins immediately while the load runs; the first **Batch Transcription** waits for readiness. On load failure the session ends failed with notification. One resident processor serves sequential calls. First `FromPath` is the slow step (4.4–5.1 s fp16; 2.7 s q8_0); `Build()` is cheap. Verified: one resident processor survived 16 sequential `ProcessAsync` calls per run across 5 runs and both quantizations, zero crashes. Parallel calls are forbidden (Whisper.net issues #341/#57); one in-flight is enforced by the app.
- Runtime pinned via `RuntimeLibraryOrder = [requested]` + `LoadedLibrary` readback; `backend.runtime: "cuda"` is the shipped default (`Whisper.net.Runtime.Cuda12.Windows`). `"cpu"` (`Whisper.net.Runtime`) and `"vulkan"` (`Whisper.net.Runtime.Vulkan`) are explicit alternatives only; no silent auto-fallback. CPU is measured-unusable (RTF ≈ 1.3, ~20 s floor per utterance); failures surface as failed state.
- `vocabularyBias != null` → `WithPrompt(bias)` and `WithCarryInitialPrompt(true)` (code constant; fallback to initial-only per validation in §9.5) on the built processor. Both APIs carry Whisper.net's `[EXPERIMENTAL]` flag; `WithPrompt` was smoke-tested on the pinned GGUF without crash. `WithGrammar` is not used.

### 4.8 Vocabulary

- **Path:** `%LOCALAPPDATA%\stt\vocabulary.txt` — a spec-documented convention, **not** a config key.
- **Format:** one term per line, exactly as it should be spelled; `#` comment lines ignored; terms joined into one prompt string by a code constant (`", "` join between terms plus a trailing `.`, matching the ticket 07 validation harness). No user-facing join syntax or in-app editor in v1.
- **Seeding:** created on first run with a comment header (consistent with config write-once). Missing or empty file → no prompt, default decode, no warning, no tray notification.
- **Maintenance:** user edits by hand; restart-to-apply.
- **Wiring:** the app reads the file at startup, assembles the prompt, and passes it as `vocabularyBias`. The backend adapter never reads the file.
- **Size guidance:** target ≤ ~100 tokens (roughly 60–80 short terms). Engine cap is effectively **224 tokens** (`max_prompt_ctx = min(n_max_text_ctx, n_text_ctx/2)`, `n_text_ctx = 448`); overflow truncates silently without carry, or truncates to last 223 with a whisper.cpp warning with carry. No app-side truncation. Startup log line if the file exceeds ~1,500 chars as a rough proxy, logging size/count only and never term text.
- **Carry:** `WithCarryInitialPrompt(true)` is a code constant. Without carry, the prompt is evicted after ~223 transcript tokens (~2 decode windows ≈ first minute); with carry it re-inserts at the head of each 30 s window. Cost bounded; repetition/hallucination risk scales with prompt length.
- **Fallback trigger:** validation per §9.5 — repetition/hallucination with carry on a long clip → drop to initial-only. Prompt worsening overall vs prompt-off on jargon → drop the prompt path.
- **Scope boundary:** biasing nudges spelling and tokenization of listed terms; it is not acoustic correction. Known risks: turbo tokenizer divergence (whisper.cpp greedy-longest-match encoding; e.g. "nameservers" → "names of us"), unspoken-terms appearance, and per-term backfire (remove the line if it misbehaves). Validation A/B and fallback are in §9.5.

### 4.9 Insertion pipeline

**Primary mechanism:** clipboard (`CF_UNICODETEXT`) + synthetic Ctrl+V. Length-independent, layout/IME-independent, the shipped-dictation-tool standard.

**Fallback mechanism:** Unicode-mode SendInput (`KEYEVENTF_UNICODE`), fired **only** on *detectable clipboard-write failure* — persistent `OpenClipboard` failure after retry/backoff, clipboard write failure, or sequence-number verification of the payload write failing. Undetectable failures never trigger it.

**Out of v1:** UIAutomation entirely (no write API for TextPattern, single-line-only ValuePattern, fake Chromium success, focus stealing/wedging) and app-specific paths (no Word COM, no per-app insertion rules).

**Elevated targets:**

- The tool **never runs elevated**.
- At insert time, check the foreground process's integrity level; if elevated, skip injection (UIPI would silently drop it).
- Degradation: transcript goes to clipboard safety net + tray notification. UIAccess and always-elevated are rejected.

**Focus rules:**

- Capture foreground HWND at insertion start; re-verify immediately before injecting; abort to safety net if it changed.
- Never call `SetForegroundWindow`; the tool never holds focus at insert time.
- During typing fallback, re-check foreground every ~32 characters/inputs; abort with `focus_lost`, and the notification notes partial text may have landed.
- Typing-fallback mechanics: chunks of at most ~32 `INPUT` structs per batch, surrogate pairs as two consecutive key-downs with no key-up between, held modifiers released before typing or any Ctrl+V. Foreground HWND re-verified before typing and between chunks; focus change aborts with `focus_lost` and the notification notes partial text may have landed. No length cap in v1; safety net is the backstop.

**Insertion Failure:**

- On any detectable **Insertion Failure** (`focus_lost`, `elevated_target`, `no_foreground_window`, `send_input_failed`), including `SendInput` returning 0 on the paste keystroke, the transcript stays on the clipboard (there is no save/restore; §4.10), tray failed state + notification says text is on the clipboard. If the clipboard write itself failed (typing fallback), failure notifications do not claim text is on the clipboard. Prior clipboard content is displaced — accepted.
- No auto-retry of the whole insertion: a blind retry risks double-insertion. Recovery is manual paste or re-dictation.
- Undetectable app-level drops (e.g. Warp ignoring injected Ctrl+V; Win11 Notepad WinUI3 bridge dropping typing bursts) are accepted losses; no mechanism confirms delivery.
- No hostile-environment scanning (anti-cheat, keyboard-hook software, secure desktop, locked workstation); the elevated-foreground pre-check is the only detector.
- IME/dead keys: no special handling; both mechanisms bypass layout and IME by construction (English-only).
- RDP/virtual-desktop targets: out of scope.

### 4.10 Clipboard policy

- Write transcript as `CF_UNICODETEXT`, verify payload via `GetClipboardSequenceNumber` before pasting; `OpenClipboard` retry loop with backoff for contention.
- **No save/restore of prior clipboard contents.** The transcript remains on the clipboard after successful **Insertion** and after **Insertion Failure** — no clear, no restore, no save/restore round trip (races and re-paste convenience; single-user machine).
- Accepted consequences: prior clipboard content is displaced; `Win+V` history and clipboard managers see every snippet; Office delayed-rendering owners remain a rare stale-paste edge.
- Windows clipboard history and cross-device clipboard sync are user-level Windows features, not engineered around.

### 4.11 Configuration

**Format/location:** JSON, `System.Text.Json`, no comments, no third-party config library, at `%LOCALAPPDATA%\stt\config.json`.

**First run:** missing file → app writes a defaults template and proceeds; never rewrites or reorders it afterward. No schema versioning in v1. Unknown keys ignored with a log line.

**Lifecycle:** read once at startup; changes apply on restart (tray Exit + relaunch). No hot reload.

**Invalid values:** per-key fallback to default, logged, plus one tray notification ("config invalid — using defaults"). A typo never kills the app. Missing/unreadable model file → backend failure (failed state + notification).

**Schema and defaults:**

```json
{
  "hotkey": "Ctrl+Alt+D",
  "beamSize": 1,
  "silence": { "timeoutSeconds": 3, "rmsThreshold": 0.01 },
  "model":   { "file": "%LOCALAPPDATA%\\stt\\models\\ggml-large-v3-turbo.bin" },
  "vad":     { "threshold": 0.5 },
  "backend": { "runtime": "cuda" },
  "autostart": true
}
```

| key | type / range | default | notes |
|---|---|---|---|
| `hotkey` | string | `Ctrl+Alt+D` | `+`-separated, case-insensitive; key A–Z or Space. Unparseable → fallback + log. Fallback combo `Ctrl+Alt+Space` binding logic stays in code. |
| `beamSize` | integer ≥ 1 | `1` | 1 = greedy; experimentation hatch only. Measured beam 5 is slower and worse on this engine. |
| `silence.timeoutSeconds` | number ≥ 0 | `3` | `0` = no auto-stop. |
| `silence.rmsThreshold` | number > 0 | `0.01` | Live capture RMS silence threshold on normalized float samples. |
| `model.file` | absolute path | `%LOCALAPPDATA%\stt\models\ggml-large-v3-turbo.bin` | `%ENVVAR%` tokens expanded at load. Missing/unreadable → failed state + notification. |
| `vad.threshold` | number in [0, 1] | `0.5` | Silero VAD threshold. Other silero params fixed at defaults. |
| `backend.runtime` | `"cuda"` \| `"cpu"` \| `"vulkan"` | `"cuda"` | Explicit only; all three runtime packages ship; no silent fallback. CPU measured-unusable. |
| `autostart` | boolean | `true` | Startup-folder shortcut managed by the app (§4.13). Restart-to-apply. |

**Not configurable:**

- `language` — hardcoded `"en"`.
- Microphone device — Windows default only.
- Sound cues, threads, temperature — fixed/automatic.
- Insertion internals — clipboard/typing constants, chunk size (~32), failure behavior, mode selection all hardcoded.
- Logging level — fixed at Info.
- No cloud-backend keys in v1.
- No Vocabulary key — file path is a convention.

### 4.12 Logging

- Rotating event log under `%LOCALAPPDATA%\stt\logs\`, ~1 MB × 3 files, oldest auto-trimmed.
- Level fixed at Info; no config key.
- Records events, timings, model/backend state, exceptions, invalid/unknown config keys, Vocabulary-size startup proxy.
- **Never** transcript text, audio, clipboard contents, or Vocabulary term text. Undiagnosable errors are reproduced manually, not logged.
- Debug knob may join later only if an investigation ticket asks.

### 4.13 Autostart

- Default **on** via `autostart: true`.
- Mechanism: **Startup folder shortcut** (`shell:startup`), `stt.lnk`, pointing at the published exe. Runs at logon non-elevated; visible/disableable in Task Manager Startup apps.
- App self-manages at startup: ensure shortcut exists when `autostart` is true; remove when false. Self-heals a deleted shortcut on next launch. Stale shortcut after moving the app folder resolves on next manual relaunch.
- Lazy-load stands: no eager load at logon (avoids holding ~3 GB VRAM all day). The cold-load cost is absorbed by §4.4.
- Tray icon always visible at logon.
- No additional recovery machinery (no watchdog, no auto-restart).

## 5. Failure handling summary

| condition | behavior |
|---|---|
| Default recording device missing/disabled at start | Session fails immediately; failed state + notification; no session starts. |
| Neither hotkey combo binds | Tray error + exit. |
| Config invalid value | Per-key default fallback, log, one tray notification; app continues. |
| Missing/unreadable model or CUDA init/runtime failure | Backend failure → session failed state + notification. |
| Transcription error mid-pass | Failed state + notification. |
| Cancellation (shutdown/teardown) | No transcript, not a failure. |
| No speech detected in session | Skip transcription and insertion; return to idle; no error. |
| Insertion Failure (detectable) | Transcript stays on clipboard, tray failed state + notification; no auto-retry. |
| Second app launch | Exits immediately; running instance flashes tray icon. |
| Hung engine | No watchdog/timeout; tray stays transcribing until app restart (known limitation). |

## 6. Output formatting policy

- Transcript is the **Written Form** output exactly as the **Transcription Backend** produced it: numbers, dates, times, currency in standardized written conventions ("March 3, 2025", "$12,456.75", "447-2913").
- **No transformation** between **Batch Transcription** and **Insertion**; no post-processing pass.
- **No spoken-form mode** and no formatting config keys. Whisper collapses distinct spoken forms into written form; spoken wording cannot be recovered; whisper.cpp exposes no flag to disable normalization.
- English written conventions only; no localization in v1; engine output accepted as produced regardless of Windows regional settings.
- **Known limitation:** spoken-form preservation is not supported.

## 7. Privacy boundaries

- **Audio:** in-memory only, never written to disk in the product. Captured audio lives in the memory buffer until **Batch Transcription** consumes it, then is zeroed/discarded. Same on every failure path (transcription failure, **Insertion Failure**): no audio persisted, not even for retry. Retention window: **zero**.
- **Transcripts:** not stored by the app and never written to logs. On success the transcript remains on the Windows clipboard and is pasted into the **Focus App**; on **Insertion Failure** it remains on the clipboard for manual paste.
- **Network:** v1 app makes no network calls. The only network access in provisioning is the one-time manual model download. Any future cloud **Transcription Backend** is an explicit opt-in exception, off by default; no cloud keys or code ship in v1.
- **Logs:** events/timings/model state/exceptions only; never transcript text, audio, clipboard contents, or Vocabulary term text.
- **Mic-in-use indicator:** tray states (listening means mic is on), system sounds, plus the independent Windows system mic indicator.
- **Clipboard scope:** Windows clipboard history and cross-device sync are OS/user-level features; the app does not attempt to hide or scrub them.
- **Validation corpus:** self-recorded test audio and references live under `.scratch/local-dictation/validation/` (local-only, no remote); they are test assets outside the product and do not change the product's zero-retention rule.

## 8. Performance and measured baseline

Measured on the target machine with Whisper.net 1.9.1, pinned fp16 GGUF turbo, CUDA12, 16 kHz mono float32, 8 TTS clips (388 s audio), one resident processor, plain `ProcessAsync` (inference VAD not enabled in this measurement):

| config | RTF | 120 s clip | 5 s clip | peak VRAM | model load | jargon WER |
|---|---:|---:|---:|---:|---:|---:|
| **wn fp16, greedy (default)** | **0.032–0.034** | **3.8–4.2 s** | **~0.45 s** | **2,994 MB** | **4.4–5.1 s** | **0.089** |
| wn fp16, beam 5 | 0.048 | 5.5 s | 0.56 s | 3,044 MB | 4.4 s | 0.129 |
| wn q8_0, greedy (alternative) | 0.032 | 3.8 s | 0.45 s | 2,312 MB | 2.7 s | 0.119 |
| faster-whisper baseline fp16 greedy (reference only) | 0.025 | 3.2 s | 0.28 s | 2,915 MB | 5.2 s | 0.129 |

- Greedy is faster and equal or better in accuracy than beam 5 on this engine; beam 5 would miss the ~0.03 RTF class.
- q8_0 swaps to lower VRAM (2,312 MB) and faster load, at one coin-flip jargon token difference; it is a file swap via `model.file`, not a new config key.
- large-v3 was measured out: ~3× slower, repetition-looped on 2 of 8 clips. Not shipped.
- CPU fallback is not viable for interactive use: RTF ≈ 1.3, ~20 s floor per utterance.
- GPU telemetry: util 41–51%, SM clock 2,077–2,173 MHz, ≤70 °C, 39–44 W of 105 W cap; GPU is not saturated; per-call overhead is orchestration.
- CPU threads and thread count are not useful knobs (8 vs 16 threads: RTF 0.049 vs 0.048 at beam 5).
- Peak VRAM includes ~0.9–1.0 GB Windows compositor baseline; 8 GB is comfortable.
- No repetition loops in any Whisper.net turbo config (0 of 16 transcriptions per run across 5 runs).
- Cold ≈ warm within noise per clip (beyond model load).
- TTS caveat: synthesized speech is cleaner than real microphone speech; published WER is a lower bound. Latency/VRAM transfer directly.

## 9. Accuracy validation

Validation is a two-tier, repeatable acceptance gate. It lives in `.scratch/local-dictation/validation/` (scripts, references, self-recorded audio, report). Re-run whenever model, decode settings, VAD, or **Vocabulary** changes.

### 9.1 Corpus

- **Regression tier:** the existing 8 TTS clips from `stt-measure` (5–115 s), reused unchanged except for the corrected Written Form numbers reference.
- **Acceptance tier:** ~10 **self-recorded real-mic clips** on the target machine, 5–120 s, covering:
  - command;
  - prose;
  - names / technical jargon;
  - numbers, dates, currency;
  - embedded identifiers/acronyms ("code-switching" = technical tokens inside English, not other languages);
  - long-form ≥ 120 s with a **Vocabulary** term near the end;
  - no-speech and trailing-silence clips.
- Record the self-recorded clips before final validation. TTS alone cannot accept real-mic accuracy.

### 9.2 Reference-text discipline

- References are the **intended utterance in Written Form** (per §6): written-form numbers, dates, times, currency; no spoken-form spellings. Replace `numbers_30`'s spoken-form reference; its expected WER becomes ~0.
- Quantitative clips are **clean scripted speech** so references are deterministic.
- **Content WER** uses the existing normalization (`wer.py`: lowercase, strip punctuation) for comparability with the baseline.
- Separate **strict checks**: exact case/spelling of **Vocabulary** terms; Written Form tokens for numbers, dates, and currency. Strict failures are not hidden by content normalization.
- **Ratified strict-gate semantics (amendment 2026-12-25; matches the scorer used for the checked-in report):** date strict tokens compare the standardized date value and accept an ordinal day suffix (`April 15` ≡ `April 15th`, `December 31, 2026` ≡ `December 31st, 2026`); digits embedded in a larger alphanumeric/hyphenated identifier segment (`CVE-2026-1234`, `A12-B34`, `prod-us-east-1b`, `2.14.7-rc1`, `ENABLE_ASYNC_V2`) are excluded from standalone numeric strict tokens because identifier errors are measured by content WER; time (`2:15` vs `2.15`), currency symbols (`£` vs `€`), percentage/decimal units, and standalone phone-like numbers (`447-2913`) remain strict. This ratifies the post-hoc scoring corrections transparently; genuine strict failures remain reported.
- Unscripted natural speech is spot-checked by ear only, not WER-scored.

### 9.3 Pass criteria

**Hard failures (any occurrence fails the run, regardless of WER):**

- any repetition loop;
- any hallucinated/unspoken phrase;
- any dropped sentence.

Every transcript receives one **ear pass** by the user. WER alone cannot detect fluent hallucination.

**Acceptance tier numeric gates:**

- aggregate content WER **≤ 10%**;
- no single clip **> 20%** content WER;
- **all** number/date/currency values correct on the strict Written Form check;
- **Vocabulary**-listed terms exact in **≥ 90%** of occurrences;
- **zero** unspoken Vocabulary terms appearing.

**Regression tier gate:** no clip may regress **> 0.02 absolute WER** versus the Whisper.net fp16 greedy baseline in §8 (VAD-off baseline rows from ticket verification).

### 9.4 Baseline interaction

- Validation runs use the **shipped configuration exactly**: Whisper.net 1.9.1, pinned fp16 GGUF turbo, CUDA, greedy decode, **VAD on**.
- The measured baseline in §8 is the **regression baseline only**, not the human-speech acceptance ceiling.
- The verification harness measured VAD **off**; validation measures VAD **on**. Report the VAD-on-vs-off delta explicitly; never fold it silently into the baseline.

### 9.5 Vocabulary prompt/carry A/B and fallback

Three arms on the `jargon_60` clip **and** a ≥ 120 s long clip with the target term near the end:

1. prompt off;
2. prompt on / carry off (initial-only);
3. prompt on / carry on.

Pass requires:

- no repetition loops or hallucination in any arm;
- carry retains target-term spelling at the end of the long clip where initial-only loses it;
- prompt-on improves or at least matches prompt-off exact-term spelling on the jargon clip.

Fallback triggers:

- carry causes a repetition loop or unspoken content on a long clip → **drop to initial-only**;
- a specific term made worse by the prompt → remove that term from the test Vocabulary and record as a known limitation;
- prompt-on worse than prompt-off overall on the jargon clip → **drop the prompt path** rather than ship a harmful nudge.

### 9.6 Harness and report

- Repeatable script plus checked-in report under `.scratch/local-dictation/validation/`: metrics, transcripts, ear-review checklist, model SHA-256, environment, config used, pass/fail per gate.
- Reuse and extend `research/whispernet-harness/` and `wer.py`; add strict term/number checks and the three-arm prompt/carry runner. The validation harness shares the product VAD segment trimmer (`VadSpeechTrimmer.cs`, linked into the harness project) so silence trimming behavior matches the shipped backend; content-WER normalization remains a standalone copy of `wer.py` asserted equivalent by tests; see `validation/README.md`.
- TTS clips are regenerated by script; self-recorded WAVs live in `.scratch/local-dictation/validation/audio/` (local-only, no remote); references and recording script are checked in.
- The report is the validation evidence this section points at; side effects and failures are recorded, not hidden.

Validation is complete when both tiers pass all gates and the report is checked in.

## 10. Known limitations

- **Written Form only** — spoken-form numbers/dates/currency cannot be preserved; no mode or config.
- **English only**; no localization.
- **Batch only** — no live partials or progress.
- **Default microphone only**; no device selection/switching.
- **No backend timeout/watchdog** — a hung engine pins transcribing until restart.
- **No crash recovery/auto-restart** — crash requires manual relaunch.
- **Elevated Focus Apps** cannot be injected; clipboard safety net + notice only. Tool never runs elevated.
- **Undetectable insertion drops** — some apps reject synthetic paste/typing; no delivery confirmation.
- **No hostile-environment handling** — anti-cheat, hooks, secure desktop, locked workstation are not detected.
- **RDP/virtual desktops** not supported.
- **Clipboard effects** — prior clipboard overwritten, transcript left behind, clipboard managers/`Win+V` see it, rare Office stale-paste edge.
- **Vocabulary biasing is a spelling/tokenization nudge only** — acoustic mishearings persist; turbo tokenizer can backfire on individual terms; unspoken terms can appear; `WithPrompt`/`WithCarryInitialPrompt` are marked experimental.
- **TTS validation lower bound** — real-mic accuracy is expected to be worse; acceptance tier uses real recordings.
- **Unsigned local build** may need Smart App Control exception.
- **Manual Transcription Model provisioning** — v1 behavior; superseded for the distributed build by guided in-app provisioning in [`.scratch/settings-distribution/spec.md`](../settings-distribution/spec.md) (bundled CUDA runtime + pinned HTTPS downloads and SHA-256 verification). No auto-update.
- **No distribution polish** — private early-release unsigned portable zip is now specified in [`.scratch/settings-distribution/spec.md`](../settings-distribution/spec.md); public per-user installer, code signing, and in-app updater remain deferred.

## 11. Decision traceability

| decision | file |
|---|---|
| Survey local STT engines and stacks for Windows | [decisions/01-stt-engine-survey.md](decisions/01-stt-engine-survey.md) |
| Survey model sizes, quantization, and latency data | [decisions/02-model-latency-survey.md](decisions/02-model-latency-survey.md) |
| Survey Windows text-injection mechanisms | [decisions/03-text-injection-survey.md](decisions/03-text-injection-survey.md) |
| Decide the implementation stack | [decisions/04-stack-decision.md](decisions/04-stack-decision.md) |
| Design the dictation session UX | [decisions/05-session-ux.md](decisions/05-session-ux.md) |
| Choose the insertion mechanism and fallbacks | [decisions/06-insertion-decision.md](decisions/06-insertion-decision.md) |
| Define the config surface and format | [decisions/07-config-surface.md](decisions/07-config-surface.md) |
| Define the transcription-backend interface contract | [decisions/08-backend-interface.md](decisions/08-backend-interface.md) |
| Decide audio retention and privacy policy | [decisions/09-audio-retention.md](decisions/09-audio-retention.md) |
| Measure candidate models on the target machine | [decisions/10-model-measurement.md](decisions/10-model-measurement.md) |
| Pick the default model and quantization | [decisions/11-default-model.md](decisions/11-default-model.md) |
| Decide number and date formatting policy | [decisions/12-number-date-formatting.md](decisions/12-number-date-formatting.md) |
| Verify Whisper.net GPU path on the target machine | [decisions/13-verify-whispernet-gpu.md](decisions/13-verify-whispernet-gpu.md) |
| Decide autostart / launch-on-boot behavior | [decisions/14-autostart.md](decisions/14-autostart.md) |
| Decide vocabulary biasing for names and technical terms | [decisions/15-vocabulary-biasing.md](decisions/15-vocabulary-biasing.md) |
| Define the accuracy validation approach | [decisions/16-accuracy-validation.md](decisions/16-accuracy-validation.md) |

## 12. Amendments

- **2026-12-25 — Silero VAD provisioning prerequisite.** §3.2, §3.5, §4.5, §4.7 amended: inference VAD is a separate Whisper.net Silero processor requiring the manually provisioned `ggml-silero-v6.2.0.bin` sibling of `model.file`; missing/unreadable is a typed model-load failure. The model is not bundled and the app performs no download.
- **2026-12-25 — CPU and Vulkan runtimes shipped.** §3.2, §4.7, §4.11 amended: `Whisper.net.Runtime` (CPU) and `Whisper.net.Runtime.Vulkan` 1.9.1 join `Whisper.net.Runtime.Cuda12.Windows` 1.9.1, so every `backend.runtime` value is explicit and pinned with no silent fallback.
- **2026-12-25 — Strict-gate semantics ratified.** §9.2 amended to document ordinal-date acceptance and identifier-digit exclusion in strict Written Form tokens; content WER still measures identifier errors, and genuine strict failures remain reported.
- **2026-12-25 — Validation harness VAD behavior aligned.** §9.6 amended: harness reuses the product VAD segment trimmer (sort/merge/clamp/splice); content-WER normalization remains a standalone copy asserted equivalent to `wer.py`.
- **2026-12-25 — README behavior notes folded into spec/tickets.** README trimmed to a short run/test note; behavior and implementation nuances moved/linked to §4.1, §4.4, §4.8, §4.9, §4.12, §4.13, §7 and tickets 05/06.
- **2026-12-25 — Settings Window and distribution effort.** New feature spec in [`.scratch/settings-distribution/spec.md`](../settings-distribution/spec.md) and ADRs [0001](../../docs/adr/0001-distribution-bundled-cuda-in-app-provisioning.md), [0002](../../docs/adr/0002-settings-window-file-backed-autosave.md), [0003](../../docs/adr/0003-hardware-aware-transcription-model-catalog.md). Supersedes: §1 distribution out-of-scope (private early distribution in scope; public installer/signing deferred), §3.5 manual-only provisioning (guided in-app model/VAD download + bundled CUDA runtime), §4.1 tray-only UI / flash-only second launch (**Settings Window** entry points), §4.8 hand-edited Vocabulary/restart-only/no editor (app-owned file, in-app editor, live apply), §4.11 write-once/restart-only config (auto-save with per-field merge and live apply for safe keys), §4.13 restart-to-apply autostart toggle, §10 manual provisioning limitation for distributed build, and the model-selection parts of §4.11/§8/§10 (hardware-aware **Transcription Model** catalog). v1 remains the baseline for unchanged behavior.
