# Distribution pivot with bundled CUDA runtime and in-app model provisioning

v1 assumed one machine with hand-provisioned models and a system-wide CUDA runtime. To distribute the app (private early release first, public later) without turning setup into a manual download-and-hash exercise, we bundle the version-matched CUDA/cuDNN runtime DLLs with the app and let guided setup download and SHA-256-verify **Transcription Models** and Silero VAD from pinned URLs. Dictation stays offline; network is used only for provisioning. NVIDIA runtime redistribution is permitted under the CUDA Toolkit EULA and cuDNN SLA for the listed runtime DLLs, so the package must carry the required license texts and `THIRD-PARTY-NOTICES` alongside MIT notices for the models, Whisper.net, whisper.cpp, and .NET. The private release is an unsigned portable zip with manual updates; a per-user installer and code signing are required before public release.

## Considered Options

- Keep manual model and CUDA provisioning: rejected because a 1.6 GB model, separate Silero VAD, SHA-256 checks, and a CUDA runtime on `PATH` block non-technical users.
- Download NVIDIA DLLs during setup like models: rejected as the default; bundling a tested, version-matched set avoids driver/DLL mismatch and keeps provisioning to one download flow.
- Bundle the model in the package: rejected; the installer grows by >1.6 GB and prevents model choice/updates without repackaging the whole app.

## Consequences

- The portable package grows by the NVIDIA runtime DLLs and license texts; users still need a compatible NVIDIA driver.
- Public distribution remains blocked on installer, signing, and an update decision.
- Only NVIDIA GPU + CUDA machines are supported; CPU was measured unusable, and Vulkan remains an explicit file-only option.
