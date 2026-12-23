using System.Diagnostics;
using System.Text;
using Stt.Logging;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace Stt.Backend;

/// <summary>
/// Local Whisper.net Transcription Backend: lazy-load resident model and silero VAD model,
/// pinned runtime (no silent fallback), in-memory 16 kHz mono float32, no temp WAV.
/// </summary>
public sealed class LocalWhisperBackend : ITranscriptionBackend, IPreloadingTranscriptionBackend
{
    private const float SampleRate = 16000f;
    private const bool CarryInitialPrompt = true;

    private readonly LocalWhisperBackendOptions _options;
    private readonly IAppLog _log;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _transcribeGate = new(1, 1);

    private Task? _loadTask;
    private LoadedRuntime? _loaded;
    private int _disposed;

    public LocalWhisperBackend(LocalWhisperBackendOptions options, IAppLog log)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        if (options.BeamSize < 1)
            throw new ArgumentOutOfRangeException(nameof(options), "BeamSize must be >= 1.");
        if (options.VadThreshold is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(options), "VadThreshold must be in [0, 1].");
    }

    public Task PreloadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            if (_loaded is not null)
                return Task.CompletedTask;

            if (_loadTask is null || _loadTask.IsFaulted || _loadTask.IsCanceled ||
                (_loadTask.IsCompleted && _loaded is null))
            {
                _loadTask = PreloadCoreAsync(cancellationToken);
            }

            return _loadTask.WaitAsync(cancellationToken);
        }
    }

    public async Task<string> TranscribeAsync(
        ReadOnlyMemory<float> audio,
        string? vocabularyBias,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed != 0, this);

        await PreloadAsync(cancellationToken).ConfigureAwait(false);
        await _transcribeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            var runtime = GetLoaded();

            cancellationToken.ThrowIfCancellationRequested();
            var processor = GetProcessor(runtime, vocabularyBias);

            IReadOnlyList<VadSegmentData> segments;
            try
            {
                segments = await runtime.VadProcessor.DetectSpeechAsync(audio, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new TranscriptionFailedException("VAD speech detection failed", ex);
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (segments.Count == 0)
            {
                _log.Info($"backend: VAD found no speech; samples={audio.Length}");
                return string.Empty;
            }

            var trimmed = ExtractSpeech(audio.Span, segments);
            if (trimmed.Length == 0)
            {
                _log.Info($"backend: VAD trimmed audio to empty; samples={audio.Length}");
                return string.Empty;
            }

            var stopwatch = Stopwatch.StartNew();
            try
            {
                var builder = new StringBuilder();
                await foreach (var segment in processor.ProcessAsync(trimmed.AsMemory(), cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    builder.Append(segment.Text);
                }

                stopwatch.Stop();
                var transcript = builder.ToString().Trim();
                _log.Info(
                    $"backend: transcription complete; samples={audio.Length} trimmedSamples={trimmed.Length} " +
                    $"chars={transcript.Length} ms={stopwatch.ElapsedMilliseconds}");
                return transcript;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (TranscriptionBackendException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new TranscriptionFailedException("transcription engine error", ex);
            }
            finally
            {
                Array.Clear(trimmed);
            }
        }
        finally
        {
            _transcribeGate.Release();
        }
    }

    private async Task PreloadCoreAsync(CancellationToken cancellationToken)
    {
        try
        {
            var loaded = await Task.Run(() => LoadCore(cancellationToken), cancellationToken).ConfigureAwait(false);
            var disposeNow = false;
            lock (_gate)
            {
                if (_disposed != 0)
                    disposeNow = true;
                else
                    _loaded = loaded;
            }

            if (disposeNow)
                loaded.Dispose();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (TranscriptionModelLoadException ex)
        {
            _log.Error("backend: model load failed", ex);
            throw;
        }
        catch (Exception ex)
        {
            _log.Error("backend: model load failed", ex);
            throw new TranscriptionModelLoadException("model or runtime failed to initialize", ex);
        }
    }

    private LoadedRuntime LoadCore(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var stopwatch = Stopwatch.StartNew();
        var modelPath = _options.ModelPath;
        var vadPath = _options.ResolvedVadModelPath;

        ValidateReadableFile(modelPath, "model");
        ValidateReadableFile(vadPath, "VAD model");
        cancellationToken.ThrowIfCancellationRequested();

        var requestedRuntime = WhisperRuntimeMap.ToRuntimeLibrary(_options.Runtime);
        _log.Info($"backend: loading model file={modelPath} runtime={requestedRuntime} vad={vadPath}");
        RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> { requestedRuntime };

        WhisperFactory? factory = null;
        WhisperVadFactory? vadFactory = null;
        WhisperProcessor? processor = null;
        WhisperVadProcessor? vadProcessor = null;
        try
        {
            try
            {
                factory = WhisperFactory.FromPath(modelPath);
            }
            catch (Exception ex)
            {
                throw new TranscriptionModelLoadException($"could not load transcription model: {Path.GetFileName(modelPath)}", ex);
            }

            cancellationToken.ThrowIfCancellationRequested();
            VerifyLoadedRuntime(requestedRuntime);

            try
            {
                vadFactory = WhisperVadFactory.FromPath(vadPath);
                vadProcessor = vadFactory.CreateBuilder()
                    .WithThreshold((float)_options.VadThreshold)
                    .Build();
            }
            catch (Exception ex)
            {
                throw new TranscriptionModelLoadException($"could not load VAD model: {Path.GetFileName(vadPath)}", ex);
            }

            VerifyLoadedRuntime(requestedRuntime);
            processor = BuildProcessor(factory, vocabularyBias: null);
            var loadedRuntime = RuntimeOptions.LoadedLibrary ?? throw new TranscriptionModelLoadException(
                $"runtime {requestedRuntime} was not proven loaded");
            stopwatch.Stop();
            _log.Info(
                $"backend: model loaded runtime={loadedRuntime} beamSize={_options.BeamSize} " +
                $"vad.threshold={_options.VadThreshold.ToString(System.Globalization.CultureInfo.InvariantCulture)} " +
                $"ms={stopwatch.ElapsedMilliseconds}");
            return new LoadedRuntime(factory, vadFactory, processor, vadProcessor);
        }
        catch
        {
            processor?.Dispose();
            vadProcessor?.Dispose();
            vadFactory?.Dispose();
            factory?.Dispose();
            throw;
        }
    }

    private static void VerifyLoadedRuntime(RuntimeLibrary requestedRuntime)
    {
        var loaded = RuntimeOptions.LoadedLibrary;
        if (loaded != requestedRuntime)
        {
            throw new TranscriptionModelLoadException(
                $"requested runtime {requestedRuntime} but loaded {loaded?.ToString() ?? "none"}; no silent fallback");
        }
    }

    private static void ValidateReadableFile(string path, string label)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new TranscriptionModelLoadException($"{label} file not found: {path}");

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!stream.CanRead)
                throw new TranscriptionModelLoadException($"{label} file unreadable: {path}");
        }
        catch (TranscriptionModelLoadException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new TranscriptionModelLoadException($"{label} file unreadable: {path}", ex);
        }
    }

    private WhisperProcessor GetProcessor(LoadedRuntime runtime, string? vocabularyBias)
    {
        if (!string.Equals(runtime.CachedBias, vocabularyBias, StringComparison.Ordinal))
        {
            WhisperProcessor? replacement = null;
            try
            {
                replacement = BuildProcessor(runtime.Factory, vocabularyBias);
            }
            catch (Exception ex)
            {
                replacement?.Dispose();
                throw new TranscriptionFailedException("could not build transcription processor", ex);
            }

            runtime.Processor?.Dispose();
            runtime.Processor = replacement;
            runtime.CachedBias = vocabularyBias;
        }

        return runtime.Processor!;
    }

    private WhisperProcessor BuildProcessor(WhisperFactory factory, string? vocabularyBias)
    {
        var builder = factory.CreateBuilder().WithLanguage("en");
        if (_options.BeamSize == 1)
            builder = builder.WithGreedySamplingStrategy();
        else
            builder = builder.WithBeamSearchSamplingStrategy(beam => beam.WithBeamSize(_options.BeamSize));

        if (vocabularyBias is not null)
        {
            builder = builder.WithPrompt(vocabularyBias);
            builder = builder.WithCarryInitialPrompt(CarryInitialPrompt);
        }

        return builder.Build();
    }

    private LoadedRuntime GetLoaded()
    {
        lock (_gate)
        {
            return _loaded ?? throw new TranscriptionFailedException("transcription model is not loaded");
        }
    }

    private static float[] ExtractSpeech(ReadOnlySpan<float> samples, IReadOnlyList<VadSegmentData> segments)
    {
        var ranges = new List<(int Start, int End)>(segments.Count);
        foreach (var segment in segments)
        {
            var start = (int)Math.Floor(segment.Start.TotalSeconds * SampleRate);
            var end = (int)Math.Ceiling(segment.End.TotalSeconds * SampleRate);
            start = Math.Clamp(start, 0, samples.Length);
            end = Math.Clamp(end, 0, samples.Length);
            if (end > start)
                ranges.Add((start, end));
        }

        if (ranges.Count == 0)
            return Array.Empty<float>();

        ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
        var merged = new List<(int Start, int End)>(ranges.Count);
        foreach (var range in ranges)
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                var last = merged[^1];
                merged[^1] = (last.Start, Math.Max(last.End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        var total = 0;
        foreach (var (start, end) in merged)
            total += end - start;
        if (total == 0)
            return Array.Empty<float>();

        var output = new float[total];
        var offset = 0;
        foreach (var (start, end) in merged)
        {
            var length = end - start;
            samples.Slice(start, length).CopyTo(output.AsSpan(offset, length));
            offset += length;
        }

        return output;
    }

    public void Dispose()
    {
        LoadedRuntime? loaded;
        lock (_gate)
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;
            loaded = _loaded;
            _loaded = null;
        }

        loaded?.Dispose();
    }

    private sealed class LoadedRuntime : IDisposable
    {
        public LoadedRuntime(
            WhisperFactory factory,
            WhisperVadFactory vadFactory,
            WhisperProcessor processor,
            WhisperVadProcessor vadProcessor)
        {
            Factory = factory;
            VadFactory = vadFactory;
            Processor = processor;
            VadProcessor = vadProcessor;
        }

        public WhisperFactory Factory { get; }
        public WhisperVadFactory VadFactory { get; }
        public WhisperProcessor? Processor { get; set; }
        public WhisperVadProcessor VadProcessor { get; }
        public string? CachedBias { get; set; }

        public void Dispose()
        {
            Processor?.Dispose();
            Processor = null;
            VadProcessor.Dispose();
            VadFactory.Dispose();
            Factory.Dispose();
        }
    }
}
