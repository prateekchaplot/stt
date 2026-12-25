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

    public bool IsLoaded
    {
        get
        {
            lock (_gate)
                return _loaded is not null;
        }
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

            var trimmed = VadSpeechTrimmer.ExtractSpeech(audio.Span, segments);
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
        WhisperRuntimePin.Pin(requestedRuntime);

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
            WhisperRuntimePin.EnsureLoaded(requestedRuntime, RuntimeOptions.LoadedLibrary);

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

            WhisperRuntimePin.EnsureLoaded(requestedRuntime, RuntimeOptions.LoadedLibrary);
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

        builder = VocabularyBiasPolicy.Apply(
            builder,
            vocabularyBias,
            static (b, prompt) => b.WithPrompt(prompt),
            static (b, carry) => b.WithCarryInitialPrompt(carry));

        return builder.Build();
    }

    private LoadedRuntime GetLoaded()
    {
        lock (_gate)
        {
            return _loaded ?? throw new TranscriptionFailedException("transcription model is not loaded");
        }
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
