# Manual WinForms checklist — ticket 06 (Models & Diagnostics tab)

Run the app on a Windows 11 x64 machine (`dotnet run --project src\Stt\Stt.csproj` or built `stt.exe`).
Automated WinForms UI automation is out of scope; verify these controls by hand and record evidence under
`.scratch/settings-distribution/validation/`.

Use a fresh profile or move `%LOCALAPPDATA%\stt\models\` aside to exercise setup flows. Never install a
system-wide CUDA runtime or driver from the app during these checks.

## Hardware, runtime, and diagnostics

- [ ] Open `Settings…` -> `Models & Diagnostics` tab. It shows detected NVIDIA GPU name, total VRAM (MB),
      free disk space, CUDA 12 runtime status, `stt` app version, and the active Transcription Model.
- [ ] Supported machine: runtime line says CUDA 12 runtime available; no guidance box or Copy guidance
      button is shown.
- [ ] Machine with no NVIDIA GPU: hardware line says `No NVIDIA GPU detected`; guidance text is shown in a
      read-only selectable box with a `Copy guidance` button; clicking it copies the exact guidance text.
- [ ] Missing bundled CUDA/cuDNN DLLs: runtime line lists the missing file names; guidance explains that the
      app folder package is incomplete and only the NVIDIA driver is required; no auto-install action exists.
- [ ] Catalog cards are disabled with an inline reason on unsupported hardware (no download button enabled).
- [ ] `Open data folder` opens `%LOCALAPPDATA%\stt\`; `Open logs folder` opens `%LOCALAPPDATA%\stt\logs\`.
- [ ] `THIRD-PARTY-NOTICES` viewer shows every component/license/source from `ThirdPartyNotices.RenderText()`
      (OpenAI/whisper.cpp weights, Silero VAD, Whisper.net, whisper.cpp, .NET runtime, NVIDIA CUDA EULA,
      NVIDIA cuDNN SLA).
- [ ] If explorer or clipboard is unavailable, an inline shell error appears instead of crashing.

## Catalog and recommendation

- [ ] Catalog lists exactly `large-v3-turbo fp16` and `large-v3-turbo q8_0`.
- [ ] Each card shows exact bytes and human-readable size, peak VRAM labelled to the RTX 4060 Laptop
      reference machine, reference speed/load/clip numbers labelled to the reference machine/corpus,
      and accuracy (`0.0412 content WER (...)` for fp16, `not measured` for q8_0).
- [ ] On a fitting GPU/disk, fp16 is marked `Recommended` and q8_0 is enabled but not recommended.
- [ ] With 2,500 MB VRAM (or a GPU between q8_0 and fp16 VRAM requirements), fp16 is disabled with a VRAM
      reason and q8_0 is recommended; with insufficient free disk, both are disabled with disk reasons.
- [ ] No network request is made just by opening the tab or switching to it.

## Download, progress, cancel, retry, and close guard

- [ ] No download starts automatically on open; all files under `models\` are unchanged until `Download`
      is clicked.
- [ ] Click `Download` on fp16: progress bar and `Downloading <file> ... %` text appear, then a verifying
      message; the model and shared Silero VAD (`ggml-silero-v6.2.0.bin`) are installed into `models\`.
- [ ] During download, `Cancel download` (and the card `Cancel` button) cancels; no `.part` remains; an
      inline `Download cancelled.` message and `Retry` button are shown.
- [ ] During download, click the window X: confirmation `A download is in progress. Cancel the download
      and close Settings?` appears; Cancel keeps window and download running; Yes cancels the download and
      closes; no background download continues and no `.part` remains.
- [ ] Make a download fail with network unavailable: inline `Download failed ...` message + `Retry`;
      existing installed models/VAD remain untouched; restoring network and clicking `Retry` installs.
- [ ] Corrupt a download so SHA-256 mismatches (or serve a wrong-sized file): inline hash/size error,
      partial removed, `Retry` works after fixing the source.
- [ ] Fill/limit the disk so preflight fails: inline insufficient-disk error before any network call;
      `Retry` remains available for the same model.
- [ ] While a download is active, other model `Download`/`Use`/`Delete` buttons are disabled and the
      `Restart stt` button is disabled.

## Silero VAD repair and first-run setup

- [ ] Fresh profile: download the first model (before any Dictation Session has loaded the backend):
      model + Silero VAD download/verify; the downloaded model becomes active; `model.file` is saved;
      no restart-required banner appears; closing Settings and pressing Toggle starts dictation without
      restart (setup gate refreshed).
- [ ] Delete/rename only `ggml-silero-v6.2.0.bin` while a model file remains, reopen Settings: installed
      list shows the model, Silero VAD line says missing, repair message appears, `Repair Silero VAD`
      button is visible; clicking it downloads/verifies only Silero VAD and clears the repair message.

## Installed models, switching, deletion, and restart

- [ ] Installed list shows each catalog model with state and exact byte size (`Active`, `Installed`,
      `Partial`, or omitted when missing and inactive); Silero VAD line shows installed/missing size.
- [ ] Download a second model while the backend has already been loaded by a Dictation Session: it is
      installed inactive; `Use` becomes enabled. Clicking `Use` writes `model.file` in `config.json`,
      immediately shows the restart-required banner and `Restart stt` button, and logs activation.
- [ ] External same-key edit to `model.file` while Settings is open and then `Use`: Reload / Overwrite /
      Cancel prompt appears; Cancel/Reload leave the external file intact and show inline error.
- [ ] `Delete` on an inactive model prompts for confirmation; Cancel leaves file and shared VAD untouched;
      Confirm deletes only that GGUF and keeps Silero VAD and the active model.
- [ ] Active model row has `Delete (active)` disabled; invoking the command path directly never deletes it.
- [ ] `Restart stt` is enabled while idle and no download is active; clicking it asks the service restart
      coordinator to relaunch the app. It is disabled during a Dictation Session and during a download.
- [ ] If the restart coordinator is unavailable/throws, an inline error appears; the app stays open and
      does not crash.
