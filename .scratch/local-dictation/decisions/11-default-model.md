# Pick the default model and quantization

Type: grilling
Status: resolved
Blocked by: 10, 13

## Question

Given the measured latency, VRAM, and accuracy data, which model and quantization ships as the default for this machine, and what config knobs let the user trade speed against accuracy later? Resolve in a grilling session.

## Answer

Resolved in a one-round grilling session; all five recommendations accepted.

**Default model and quantization**

- **large-v3-turbo · fp16 · greedy decode** is the shipped default on the target machine. large-v3 is measured out (~3× slower, repetition-looped on 2 of 8 clips — ticket 10); turbo clears the latency target with margin on the shipped engine (RTF 0.032–0.034; 120 s clip → 3.8–4.2 s; 5 s clip → ~0.45 s — ticket 13). No fast/slow tiers: smaller models are unmeasured on this engine, and there is no latency problem to solve.
- **fp16 over q8_0**: both fit 8 GB VRAM with wide headroom (the ~1 GB compositor baseline is inside the measured peaks). fp16 holds the best measured accuracy (jargon WER 0.089 vs 0.119, beating the faster-whisper baseline), and its costs are either non-binding (2,994 MB peak VRAM) or already hidden by ticket 05's cold-load UX (4.4–5.1 s load, once per run; recording starts during load). q8_0 (2,312 MB, 2.7 s load, same speed) is the documented alternative for VRAM/load-time pressure — the measured difference is one coin-flip token, not systematic degradation. q5_0 (574 MB) stays catalogued but unmeasured, not shipped.

**Decode default**

- **Greedy (beam 1)**: measured ≥ beam 5 on this engine — ~30% faster overall, better jargon WER (0.089 vs 0.129); beam 5's RTF 0.048 would trip ticket 13's fallback trigger if defaulted. `beamSize` (ticket 07) stays as an experimentation hatch, documented measured-inferior on this engine.

**Config knobs — none added**

- The GGUF file *is* the quantization: trading speed against accuracy is a `model.file` path swap. No quantization enum, no auto-selection — consistent with ticket 07's explicit-values-only, no-silent-fallback stance. Existing `model.file` + `beamSize` are the complete surface.
- `model.file` default finalized (fulfills ticket 07's provisional note): `%LOCALAPPDATA%\stt\models\ggml-large-v3-turbo.bin`.

**Provisioning (spec section)**

- Manual, spec-documented — no app-side download in v1 (offline-first posture; distribution polish is out of scope per the map).
- Steps: download from the pinned repo → verify sha256 (`Get-FileHash`) → place at the default path. URLs verified 2026-12-20 (HTTP 200; Content-Length matches the pinned sizes):
  - fp16 (default): `https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo.bin` — 1,624,555,275 bytes — sha256 `1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69`
  - q8_0 (alternative): `https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q8_0.bin` — 874,188,075 bytes — sha256 `317eb69c11673c9de1e1f0d459b253999804ec71ac4c23c17ecf5fbe24e259a1`

**Downstream consequences**

- Spec: the performance section, provisioning section, and config docs assemble from this answer; the alternatives table (fp16 default / q8_0 alt, sizes + sha256s) is spec content.
- Ticket 07's `<turbo-gguf>.gguf` sketch placeholder is settled as `ggml-large-v3-turbo.bin` (shipped files are `.bin`, GGUF format); cross-noted in 07.
- No new tickets surfaced; no fog graduated (map's **Not yet specified** stays empty); no glossary impact — model/quantization is an implementation surface, not domain vocabulary.