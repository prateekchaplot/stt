# Backend API facts — Whisper.net + cloud transcription APIs

Researched 2026-12-19. Facts only; sources cited per bullet. Repo is `sandrohanea/whisper.net` on GitHub (not "whispernet/WhisperNet").

## AREA 1 — Whisper.net (NuGet `Whisper.net`)

### Package, version, target frameworks
- Latest stable NuGet 1.9.1 (published 2026-06-01); prerelease 1.9.2-preview1 (2026-08-31). https://www.nuget.org/packages/Whisper.net
- Target frameworks: `net8.0;net9.0;net10.0;netstandard2.0` (plus optional MAUI/mobile TFMs on main). https://github.com/sandrohanea/whisper.net/blob/main/Whisper.net/Whisper.net.csproj
- Bindings over whisper.cpp; ggml models; MIT. https://github.com/sandrohanea/whisper.net (readme.md)

### Creation / configuration (factory + builder)
- `WhisperFactory.FromPath("ggml-base.bin")` (also `FromStream`, `FromBuffer`) → `factory.CreateBuilder()` → `WhisperProcessorBuilder` → `.Build()` → `WhisperProcessor`. https://github.com/sandrohanea/whisper.net (readme.md Usage)
- `WhisperFactoryOptions`: `UseGpu` (default true), `GpuDevice` (default 0), `ModelFamily` (Whisper | Parakeet), `UseFlashAttention`, DTW timestamp options, `DelayInitialization`. https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/WhisperFactoryOptions.cs
- Models downloadable via `WhisperGgmlDownloader.Default.GetGgmlModelAsync(GgmlType.Base)` (Hugging Face mirror). https://github.com/sandrohanea/whisper.net (readme.md)

### Transcription entry point
- `IAsyncEnumerable<SegmentData> ProcessAsync(Stream waveStream, CancellationToken)` — async streaming; also overloads `ProcessAsync(float[])` and `ProcessAsync(ReadOnlyMemory<float>)` (raw samples, bypasses WAV parsing). https://github.com/sandrohanea/whisper.net/blob/main/Whisper.net/WhisperProcessor.cs
- Sync path exists too (repo example `SimpleSync`, "without Async processing"). https://github.com/sandrohanea/whisper.net (readme.md, Runtimes section links)
- Zero-allocation variant: `ProcessWithUtf8HandlerAsync(samples, segment => ...)` with `Utf8SegmentData` (borrowed spans, valid only during callback). https://github.com/sandrohanea/whisper.net/blob/main/Whisper.net/Utf8SegmentData.cs
- Segment fields (Utf8SegmentData): `TextUtf8`, `Start`/`End` (TimeSpan), `Probability`/`MinProbability`/`MaxProbability` (only when `WithProbabilities()` set), `NoSpeechProbability`, `LanguageId`/`LanguageUtf8`, `TokenCount`, `GetToken(i)`. Classic `SegmentData` exposes `Text`, `Start`, `End`, `Language`, `NoSpeechProbability` (README Parakeet note). https://github.com/sandrohanea/whisper.net/blob/main/Whisper.net/Utf8SegmentData.cs ; https://github.com/sandrohanea/whisper.net (readme.md)

### Feature checklist (builder options)
- Language: `WithLanguage("en")` (default "en"); `WithLanguageDetection()` for auto-detect (slightly slower). https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/WhisperProcessorBuilder.cs
- Threads: `WithThreads(int)` (default = hardware threads). Beam size: `WithBeamSearchSamplingStrategy(b => b.WithBeamSize(n))` (default beam 5); `WithPatience` documented as NOT implemented in native code; `WithGreedySamplingStrategy` also available. https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/BeamSearchSamplingStrategyBuilder.cs
- Temperature: `WithTemperature(float)` (default 0.2f), plus `WithTemperatureInc` (0.2f), `WithEntropyThreshold` (2.4f), `WithLogProbThreshold` (-1.0f), `WithNoSpeechThreshold` (0.6f, experimental). https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/WhisperProcessorBuilder.cs
- **Initial prompt: YES — exposed.** `WithPrompt(string)` marked `[EXPERIMENTAL]` ("initial prompt, which will be prepended to any existing text context"); companion `WithCarryInitialPrompt(bool)` (prepend to every decode window) and `WithNoContext()` / `WithMaxLastTextTokens(int)` (default 16384) control prior-text context. This is the whisper.cpp `--prompt` equivalent. https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/WhisperProcessorBuilder.cs
- Vocabulary steering beyond prompt: `WithGrammar(gbnf, startRule: "root", penalty: 100f)` — GBNF grammar constraints on decoding (Whisper only, not Parakeet). https://github.com/sandrohanea/whisper.net (readme.md, Grammar constraints)
- GPU/device: selected by runtime NuGet package, not builder — `Whisper.net.Runtime` (CPU), `.NoAvx`, `.Cuda` (CUDA 13), `.Cuda12`, `.CoreML`, `.OpenVino`, `.Vulkan`; `Whisper.net.AllRuntimes` meta-package. Auto priority Cuda→Cuda12→Vulkan→CoreML→OpenVino→Cpu→NoAvx; override via `RuntimeOptions.RuntimeLibraryOrder` / `ForcedRuntimeLibrary`. https://github.com/sandrohanea/whisper.net (readme.md)
- OpenVINO device ("CPU"/"GPU") via `WithOpenVinoEncoder(path, device, cachePath)`. https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/WhisperProcessorBuilder.cs
- **Silero VAD: YES, but as a separate processor**, not built into transcription: `WhisperVadFactory.FromPath/FromStream` loads `ggml-silero-v6.2.0.bin` (via `WhisperGgmlDownloader.GetGgmlSileroVadModelAsync()`); `WhisperVadProcessorBuilder` offers `WithThreshold`, `WithMinSpeechDuration`, `WithMinSilenceDuration`, `WithMaxSpeechDuration`, `WithSpeechPadding`, `WithSamplesOverlap`, `WithThreads`, `WithUseGpu`, `WithGpuDevice`. Whisper-only (cannot pair with Parakeet). https://github.com/sandrohanea/whisper.net (readme.md) ; https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/WhisperVadProcessorBuilder.cs
- Other: `WithTranslate()`, `WithSingleSegment()`, `WithOffset`/`WithDuration`, `WithTokenTimestamps()` (experimental, + thresholds), `WithMaxSegmentLength`, `SplitOnWord`, `WithMaxTokensPerSegment`, `WithAudioContextSize`, `WithSuppressRegex`, `WithProbabilities()`, event handlers (`WithSegmentEventHandler`, `WithProgressHandler`, `WithEncoderBeginHandler`). https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/WhisperProcessorBuilder.cs

### Thread safety / concurrency
- No documented thread-safety guarantee found for `WhisperProcessor` (unverified either way in official docs).
- Open issue #341 (2025-02, still open): parallel `ProcessAsync` crashes with `0xC0000005` access violation in native `whisper_init_state`; also reproduced on CPU runtime in CI; maintainer could not reproduce on own GPU. https://github.com/sandrohanea/whisper.net/issues/341
- Issue #57: reusing one processor for serial `ProcessAsync` calls became flaky (missing segments); user workaround = rebuild processor via builder before each call. https://github.com/sandrohanea/whisper.net/issues/57
- PR #422 fixed a "concurrent collection access crash" in handler collections. https://github.com/sandrohanea/whisper.net/pull/422
- Practical read: treat a processor as single-use/non-concurrent; serialize or build a fresh processor per transcription (factory/model can be shared). Inference from the above; not an official statement.

### Audio input constraints (local adapter impact)
- `ProcessAsync(Stream)` requires RIFF WAV, PCM only (format tag 1 or WAVE_FORMAT_EXTENSIBLE w/ PCM subformat); float32 WAV (format 3) rejected. https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/Wave/WaveParser.cs
- Sample rate must be exactly 16000 Hz or `NotSupportedWaveException("Only 16KHz sample rate is supported.")`; bits per sample 8/16/24/32; multichannel is averaged down to mono (`GetAvgSamplesAsync`). https://raw.githubusercontent.com/sandrohanea/whisper.net/main/Whisper.net/Wave/WaveParser.cs
- `ProcessAsync(float[])` accepts raw float samples directly — a 16 kHz mono float32 buffer can bypass the WAV parser entirely. https://github.com/sandrohanea/whisper.net/blob/main/Whisper.net/WhisperProcessor.cs

## AREA 2 — Cloud batch-transcription API shapes

### OpenAI `POST /v1/audio/transcriptions`
- Synchronous request/response, `multipart/form-data`; file up to **25 MB**; formats: flac, mp3, mp4, mpeg, mpga, m4a, ogg, wav, webm. Larger recordings: compress or chunk ≤25 MB. https://platform.openai.com/docs/guides/speech-to-text
- Current model `gpt-transcribe`; legacy `whisper-1`, `gpt-4o-transcribe`, `gpt-4o-mini-transcribe`, `gpt-4o-transcribe-diarize` shut down 2027-02-26. https://platform.openai.com/docs/api-reference/audio/createTranscription
- Biasing/style params exist: `prompt` (text to guide style/continue previous segment; must match audio language; unsupported for diarize), `keywords[]` (gpt-transcribe), `language` (ISO-639-1) / `languages[]` (gpt-transcribe), `temperature`, `include[]=logprobs`. https://platform.openai.com/docs/api-reference/audio/createTranscription
- `response_format`: json, text, srt, verbose_json, vtt, diarized_json (support varies by model); `timestamp_granularities=word|segment` only with verbose_json (whisper-1); `chunking_strategy=auto` or server-VAD config; `stream=true` → SSE transcript events. No job-based async mode on this endpoint. https://platform.openai.com/docs/api-reference/audio/createTranscription
- Response: `{text, languages[], logprobs[], usage}`; verbose_json adds `segments[]` (start, end, avg_logprob, no_speech_prob, compression_ratio, temperature, tokens) and `words[]`. https://platform.openai.com/docs/api-reference/audio/createTranscription
- Upload is a file object (not just filename); format metadata/extension expected. No raw-buffer endpoint. Sample-rate/encoding requirements not documented (unverified). https://platform.openai.com/docs/api-reference/audio/createTranscription
- Separate real-time transcription product exists for live mic/stream audio (not the file endpoint). https://platform.openai.com/docs/guides/speech-to-text

### Azure AI Speech batch transcription (job-based async)
- Submit: `POST https://{resource}.cognitiveservices.azure.com/speechtotext/transcriptions:submit?api-version=2024-11-15` (legacy v3.2). Required body: `contentUrls` or `contentContainerUrl`, `locale` (immutable per job), `displayName`, `properties.timeToLiveHours` (6 h–31 days). https://learn.microsoft.com/en-us/azure/ai-services/speech-service/batch-transcription-create
- Audio is referenced by URL only (public URI, or Blob via SAS / trusted-service identity) — no in-memory/raw-buffer upload in the job request. https://learn.microsoft.com/en-us/azure/ai-services/speech-service/batch-transcription-audio-data
- Results: poll `Transcriptions - Get`; output JSON written to a storage container (Microsoft-managed or customer `destinationContainerUrl`); optional webhooks via `Web hooks - Create` (events transcription.created/processing/succeeded/failed/deleted; plain-text validationToken handshake). Completion "several minutes to hours"; jobs process one-by-one in a queue. https://learn.microsoft.com/en-us/azure/ai-services/speech-service/batch-transcription-create ; https://learn.microsoft.com/en-us/azure/ai-services/speech-service/speech-services-quotas-and-limits
- Limits (Standard S0): max file size **1 GB**; ≤1,000 files per request; ≤10,000 blobs per container; ≤240 min per file with diarization; 600 req/min shared with fast transcription. https://learn.microsoft.com/en-us/azure/ai-services/speech-service/speech-services-quotas-and-limits
- Faster sync alternative: "fast transcription API" — create page recommends it for files <2 h and <300 MB; quotas page lists its limits as <5 h / <500 MB. https://learn.microsoft.com/en-us/azure/ai-services/speech-service/batch-transcription-create ; https://learn.microsoft.com/en-us/azure/ai-services/speech-service/speech-services-quotas-and-limits
- Input formats: WAV, MP3, OPUS/OGG, FLAC, WMA, AAC, ALAW/MULAW-in-WAV, AMR, WebM, SPEEX; lossless WAV (PCM)/FLAC recommended (GStreamer-backed, may accept more). https://learn.microsoft.com/en-us/azure/ai-services/speech-service/batch-transcription-audio-data
- No prompt/initial-prompt parameter in the documented request configuration; vocabulary adaptation is via custom speech models (`model` property) or OpenAI Whisper models through batch (`displayFormWordLevelTimestampsEnabled`; display-only). Language identification (`candidateLocales`, 2–10) only with base models. https://learn.microsoft.com/en-us/azure/ai-services/speech-service/batch-transcription-create
- Positioning: Azure Speech batch for files >25 MB up to 1 GB; Azure OpenAI Whisper (sync REST) for ≤25 MB. https://learn.microsoft.com/en-us/azure/ai-services/speech-service/transcribe-overview

### Buffer-vs-file and re-encoding pressure (facts, not decisions)
- Whisper.net local: needs 16 kHz mono PCM (WAV integer 8/16/24/32-bit, or raw float[] via `ProcessAsync(float[])`); float32 WAV headers rejected by the stream parser. (Sources above: WaveParser.cs, WhisperProcessor.cs)
- OpenAI: file upload only (any supported container ≤25 MB); no documented sample-rate requirement; long recordings must be compressed/chunked. (Sources above: API reference, speech-to-text guide)
- Azure batch: URL-referenced files only; a local client would have to stage audio in storage first; WAV/FLAC accepted. Fast-transcription input method (upload vs URL): unverified. (Sources above: batch-transcription-audio-data, batch-transcription-create)
