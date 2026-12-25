# Static hardware-aware Transcription Model catalog with honest metrics

Distributed users have different NVIDIA GPUs, so the **Settings Window** recommends and ranks **Transcription Models** by hardware fit and shows size, speed, and accuracy. The catalog is pinned inside each app release rather than fetched remotely; adding an entry requires a new release and validation evidence. The first release ships only the validated large-v3-turbo fp16 and q8_0 entries. Hardware detection reads NVIDIA GPU, total VRAM, free disk, and runtime status; models that do not fit are disabled and the recommendation is the highest-measured-accuracy model that fits (fp16 if it fits, else q8_0). Metrics are facts or labelled reference measurements: exact bytes and SHA-256, peak VRAM/speed labelled to the reference machine and corpus, accuracy from the validation corpus, and "not measured" where no evidence exists. No per-GPU speed estimates are fabricated.

## Considered Options

- Remote catalog fetched at runtime: rejected; adds network/trust dependency and lets unvalidated entries ship.
- List unvalidated models with published/estimated numbers: rejected; misleading for this app's accuracy gates and corpus.
- Single forced model chosen from hardware: rejected; users may want to choose or manage disk/VRAM trade-offs.

## Consequences

- Adding models later is a release-plus-validation task, not a data update.
- Switching models requires a restart; multiple installed models share the `models\` directory and Silero VAD sibling.
- An optional on-device speed benchmark is deferred; hardware ranking uses fit, not guessed speed.
