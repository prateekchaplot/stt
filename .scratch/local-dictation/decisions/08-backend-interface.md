# Define the transcription-backend interface contract

Type: grilling
Status: resolved
Blocked by: 04

## Question

What contract does the pluggable **Transcription Backend** expose so a local-only v1 never forces a redesign when a cloud engine arrives? Inputs (audio buffer/waveform, language hint, vocabulary bias), outputs (text; confidence or timing if cheap), sync vs async, error/timeout semantics, and anything a future cloud implementation would need that is easy to add now and painful later. Resolve in a grilling session.

## Answer

Resolved in a grilling session (2026-12-19); all ten decisions confirmed by the user. Fact-pack cross-check: [backend-api-facts.md](../research/backend-api-facts.md) — no contradictions, three reinforcements noted below.

The contract is the minimal surface a future cloud implementation can fit without redesign: **one async method plus disposal**.

```csharp
public interface ITranscriptionBackend : IDisposable
{
    // audio: one Batch Transcription's worth of samples, 16 kHz mono float32 (constant)
    // vocabularyBias: optional initial-prompt hint; null in v1 until ticket 15 resolves
    Task<string> TranscribeAsync(
        ReadOnlyMemory<float> audio,
        string? vocabularyBias,
        CancellationToken cancellationToken);
}
```

Method/type names are finalizable at implementation time; the shape is decided.

1. **Input** — raw in-memory buffer; 16 kHz mono float32 is a documented constant. No file path, no sample-rate parameter, no format negotiation; encoding (temp WAV for a cloud upload) is an implementation detail.
2. **Output** — plain `string`. No segments, timings, or confidence: nothing in v1 consumes them, and forcing cloud adapters to synthesize fields they don't have is the painful direction.
3. **Async from day one** — `Task`-based; local inference blocks for seconds and cloud jobs are poll-based. No progress reporting; the tray's transcribing state covers the whole call.
4. **Cancellation** — `CancellationToken` for shutdown/teardown only (presses during transcription are ignored per [ticket 05](05-session-ux.md), so no user-facing cancel). A cancelled transcription produces no transcript and is not a failure.
5. **Errors** — typed exceptions distinguishing **model-load failure** (missing/corrupt GGUF, CUDA init) from **transcription failure** (engine error mid-pass); the app maps both to the failed tray state + notification (ticket 05). Cancellation never flows through the exception path.
6. **No timeout, no v1 watchdog** — local RTF is measured and predictable; a watchdog would add config surface (ticket 07 frozen) for an unseen failure mode. Known risk recorded in the spec: a hung engine pins the transcribing state until the app is restarted.
7. **Vocabulary bias** — optional parameter now, unpopulated until [Decide vocabulary biasing for names and technical terms](15-vocabulary-biasing.md) decides whether biasing ships; whisper.cpp and cloud APIs alike accept bias hints, so this is the "easy now, painful later" input.
8. **No language parameter** — English-only is locked at charting and not configurable (ticket 07); each implementation hardcodes it (`WithLanguage("en")` locally; internal hint for cloud).
9. **Lifecycle** — no load/warm method; model loading hides behind the first call (lazy-load resident, ticket 04) and is never exposed to the UX (recording proceeds during cold load, ticket 05). The app serializes sessions: **one transcription in flight**, documented rather than promised thread-safe.
10. **Cloud seam** — nothing reserved in config (closing ticket 07's deferral); the interface is the seam. Config grows when a cloud backend is real; the per-key fallback pattern extends cleanly.

**Fact-pack cross-check** (no contradictions):

- Whisper.net accepts `ProcessAsync(float[])` — raw samples, exactly 16000 Hz enforced — so the buffer contract bypasses WAV encoding on the local path (reinforces 1).
- Whisper.net's processor has **no thread-safety guarantee**: parallel `ProcessAsync` crashes (issue #341) and reuse across calls is flaky (issue #57). Reinforces 9's single-in-flight rule and adds a verification item for [Verify Whisper.net GPU path on the target machine](13-verify-whispernet-gpu.md): does one resident processor survive multiple sequential transcriptions?
- Whisper.net exposes whisper.cpp's `--prompt` as `WithPrompt(string)` (EXPERIMENTAL) — local biasing is feasible today; relevant to ticket 15.
- Cloud asymmetry: OpenAI `/v1/audio/transcriptions` is synchronous multipart with a 25 MB cap (chunking is the adapter's job) and accepts `prompt`/`language`; Azure batch is async job-over-URLs (1 GB files, poll/webhook) with **no prompt parameter** — biasing is a local-only, best-effort capability; implementations that can't honor `vocabularyBias` ignore it.

Cross-note: [Decide audio retention and privacy policy](09-audio-retention.md) (resolved in parallel) is compatible — in-memory-only audio matches the buffer contract (no disk writes anywhere in the pipeline), and its "future cloud backends are explicit opt-in, off by default" constraint is satisfied by config growing when a cloud backend is real (decision 10), not by reserving keys now.