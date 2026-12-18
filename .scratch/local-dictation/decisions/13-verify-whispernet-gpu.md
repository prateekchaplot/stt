# Verify Whisper.net GPU path on the target machine

Type: task
Status: open
Blocked by: 04

## Question

AFK task — an agent drives the build and runs, like ticket 10. Verify the stack chosen in ticket 04 before the spec freezes:

1. Identify and pin the large-v3-turbo GGUF weights artifact (repo, quantization options, size, checksum) — the Systran CT2 repos are delisted, so the GGUF source must be chosen and verified.
2. Build a minimal Whisper.net harness on the CUDA 12.4 runtime provisioned per ticket 04, and run ticket 10's 8-clip suite (5–115 s English utterances, known reference text): record time-to-transcribe (RTF), peak VRAM, RAM, and rough accuracy vs the reference.
3. Compare against ticket 10's faster-whisper baseline (turbo fp16 CUDA: RTF ~0.026, 2,915 MB peak VRAM).

Fallback trigger: if RTF misses the ~0.03 class on this machine, or accuracy degrades badly vs ticket 10's numbers, ticket 04's decision reopens — fallback is the measured Python/faster-whisper path. The answer records the measured numbers and the pinned artifact; ticket 11 (default model and quantization) and the spec's performance section depend on them.

Fact pack from [Define the transcription-backend interface contract](08-backend-interface.md) ([backend-api-facts.md](../research/backend-api-facts.md)): Whisper.net's processor has no thread-safety guarantee — parallel `ProcessAsync` crashes (issue #341), reuse across calls is flaky (issue #57). Add to the harness: verify one resident processor survives multiple sequential transcriptions (the resident-backend assumption from ticket 04), and smoke-test `WithPrompt(string)` (EXPERIMENTAL) on the pinned GGUF for ticket 15.
