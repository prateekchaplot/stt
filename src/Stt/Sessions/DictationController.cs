using System.Diagnostics;
using Stt.Audio;
using Stt.Backend;
using Stt.Config;
using Stt.Logging;

namespace Stt.Sessions;

/// <summary>
/// Dictation Session lifecycle: idle / listening / transcribing / failed. Audio capture is
/// independent of the backend; model preload starts on the first Toggle while capture continues.
/// </summary>
public sealed class DictationController : IDisposable, IAsyncDisposable
{
    private readonly AppConfig _config;
    private readonly SilenceConfig _silence;
    private readonly ITranscriptionBackend _backend;
    private readonly IAudioCaptureFactory _captureFactory;
    private readonly ITranscriptDelivery _delivery;
    private readonly ISessionFeedback _feedback;
    private readonly ISoundCues _cues;
    private readonly IAppLog _log;
    private readonly string? _vocabularyBias;
    private readonly object _gate = new();
    private readonly CancellationTokenSource _shutdownCts = new();

    private DictationSessionState _state = DictationSessionState.Idle;
    private int _sessionId;
    private bool _starting;
    private bool _stopping;
    private bool _shutDown;
    private bool _disposed;
    private IAudioCapture? _capture;
    private AudioCaptureBuffer? _buffer;
    private SilenceRule? _silenceRule;
    private Action<ReadOnlyMemory<byte>>? _dataHandler;
    private Action<Exception>? _failedHandler;
    private Task _activeTranscription = Task.CompletedTask;

    public DictationController(
        AppConfig config,
        ITranscriptionBackend backend,
        IAudioCaptureFactory captureFactory,
        ITranscriptDelivery delivery,
        ISessionFeedback feedback,
        ISoundCues cues,
        IAppLog log,
        string? vocabularyBias = null)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        _silence = _config.Silence ?? throw new ArgumentException("silence config is required", nameof(config));
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _captureFactory = captureFactory ?? throw new ArgumentNullException(nameof(captureFactory));
        _delivery = delivery ?? throw new ArgumentNullException(nameof(delivery));
        _feedback = feedback ?? throw new ArgumentNullException(nameof(feedback));
        _cues = cues ?? throw new ArgumentNullException(nameof(cues));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _vocabularyBias = vocabularyBias;
    }

    public DictationSessionState State
    {
        get
        {
            lock (_gate)
                return _state;
        }
    }

    public Task ToggleAsync()
    {
        bool start;
        lock (_gate)
        {
            if (_disposed || _shutDown)
                return Task.CompletedTask;

            switch (_state)
            {
                case DictationSessionState.Idle:
                    if (_starting || _stopping)
                        return Task.CompletedTask;
                    _starting = true;
                    start = true;
                    break;
                case DictationSessionState.Listening:
                    if (_starting || _stopping)
                        return Task.CompletedTask;
                    _stopping = true;
                    start = false;
                    break;
                case DictationSessionState.Transcribing:
                    _log.Info("session: toggle ignored during transcription");
                    return Task.CompletedTask;
                case DictationSessionState.Failed:
                    _state = DictationSessionState.Idle;
                    _feedback.SetState(DictationSessionState.Idle);
                    _log.Info("session: failed state re-armed to idle");
                    return Task.CompletedTask;
                default:
                    return Task.CompletedTask;
            }
        }

        return start ? StartSession() : StopAndTranscribeAsync();
    }

    private Task StartSession()
    {
        IAudioCapture? capture = null;
        AudioCaptureBuffer? buffer = null;
        SilenceRule? silenceRule = null;
        try
        {
            capture = _captureFactory.CreateDefault();
            buffer = new AudioCaptureBuffer(capture.Format);
            silenceRule = new SilenceRule(_silence, capture.Format);
        }
        catch (Exception ex)
        {
            capture?.Dispose();
            FailImmediateStart("microphone unavailable — could not start dictation (see log)", "session: failed to create capture", ex);
            return Task.CompletedTask;
        }

        int sessionId;
        Action<ReadOnlyMemory<byte>> dataHandler;
        Action<Exception> failedHandler;
        lock (_gate)
        {
            if (_disposed || _shutDown)
            {
                _starting = false;
                capture.Dispose();
                buffer.Discard();
                return Task.CompletedTask;
            }

            _sessionId++;
            sessionId = _sessionId;
            _capture = capture;
            _buffer = buffer;
            _silenceRule = silenceRule;
            dataHandler = bytes =>
            {
                var triggerAutoStop = false;
                lock (_gate)
                {
                    if (ReferenceEquals(_capture, capture) && ReferenceEquals(_buffer, buffer) && !_stopping)
                    {
                        buffer.Append(bytes.Span);
                        if (_silenceRule is not null && _silenceRule.Process(bytes.Span))
                        {
                            _stopping = true;
                            triggerAutoStop = true;
                            _log.Info($"session: silence rule auto-stop; sessionId={sessionId}");
                        }
                    }
                }

                // Never stop/dispose the capture synchronously on its own callback thread:
                // WasapiCapture raises DataAvailable from its capture thread and Dispose waits
                // for that thread to exit, which deadlocks if called from inside the callback.
                if (triggerAutoStop)
                    _ = Task.Run(() => RunAutoStopAsync(sessionId));
            };
            failedHandler = ex => HandleCaptureFailed(capture, sessionId, ex);
            _dataHandler = dataHandler;
            _failedHandler = failedHandler;
        }

        capture.DataAvailable += dataHandler;
        capture.CaptureFailed += failedHandler;

        try
        {
            capture.Start();
        }
        catch (Exception ex)
        {
            capture.DataAvailable -= dataHandler;
            capture.CaptureFailed -= failedHandler;
            bool transitioned = false;
            lock (_gate)
            {
                _starting = false;
                if (!_disposed && !_shutDown && _sessionId == sessionId &&
                    ReferenceEquals(_capture, capture) && _state == DictationSessionState.Idle)
                {
                    _state = DictationSessionState.Failed;
                    _capture = null;
                    _buffer = null;
                    _silenceRule = null;
                    _dataHandler = null;
                    _failedHandler = null;
                    _feedback.SetState(DictationSessionState.Failed);
                    _feedback.ShowNotification(
                        "stt",
                        "microphone unavailable — could not start dictation (see log)",
                        SessionNotificationSeverity.Warning);
                    transitioned = true;
                }
            }

            buffer.Discard();
            capture.Dispose();
            if (transitioned)
                _log.Error("session: capture failed to start", ex);
            return Task.CompletedTask;
        }

        var disposedDuringStart = false;
        lock (_gate)
        {
            if (_disposed || _shutDown || _state != DictationSessionState.Idle || !ReferenceEquals(_capture, capture))
            {
                _starting = false;
                if (ReferenceEquals(_capture, capture))
                {
                    _capture = null;
                    _buffer = null;
                    _silenceRule = null;
                    _dataHandler = null;
                    _failedHandler = null;
                }

                disposedDuringStart = true;
            }
            else
            {
                _starting = false;
                _state = DictationSessionState.Listening;
                _feedback.SetState(DictationSessionState.Listening);
                _cues.PlayStart();
                _log.Info($"session: listening; sessionId={sessionId} format={capture.Format.SampleRate}Hz/{capture.Format.Channels}ch");
            }
        }

        if (disposedDuringStart)
        {
            capture.DataAvailable -= dataHandler;
            capture.CaptureFailed -= failedHandler;
            try
            {
                capture.Stop();
            }
            catch
            {
            }

            buffer.Discard();
            capture.Dispose();
            return Task.CompletedTask;
        }

        StartPreload(sessionId);
        return Task.CompletedTask;
    }

    private void FailImmediateStart(string userMessage, string logEvent, Exception ex)
    {
        bool transitioned = false;
        lock (_gate)
        {
            _starting = false;
            if (!_disposed && !_shutDown)
            {
                _sessionId++;
                _state = DictationSessionState.Failed;
                _feedback.SetState(DictationSessionState.Failed);
                _feedback.ShowNotification("stt", userMessage, SessionNotificationSeverity.Warning);
                transitioned = true;
            }
        }

        if (transitioned)
            _log.Error(logEvent, ex);
    }

    private async Task RunAutoStopAsync(int sessionId)
    {
        try
        {
            await StopAndTranscribeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Error($"session: silence rule auto-stop failed; sessionId={sessionId}", ex);
        }
    }

    private Task StopAndTranscribeAsync()
    {
        IAudioCapture? capture;
        AudioCaptureBuffer? buffer;
        SilenceRule? silenceRule;
        Action<ReadOnlyMemory<byte>>? dataHandler;
        Action<Exception>? failedHandler;
        int sessionId;
        lock (_gate)
        {
            if (_state != DictationSessionState.Listening || _capture is null || _buffer is null)
            {
                _stopping = false;
                return Task.CompletedTask;
            }

            capture = _capture;
            buffer = _buffer;
            silenceRule = _silenceRule;
            dataHandler = _dataHandler;
            failedHandler = _failedHandler;
            sessionId = _sessionId;
        }

        try
        {
            capture.Stop();
        }
        catch (Exception ex)
        {
            _log.Error("session: capture stop failed", ex);
        }

        if (dataHandler is not null)
            capture.DataAvailable -= dataHandler;
        if (failedHandler is not null)
            capture.CaptureFailed -= failedHandler;

        bool aborted = false;
        bool speechDetected = false;
        lock (_gate)
        {
            if (ReferenceEquals(_capture, capture))
            {
                _capture = null;
                _buffer = null;
                _silenceRule = null;
                _dataHandler = null;
                _failedHandler = null;
            }

            _stopping = false;
            if (_disposed || _shutDown || _state != DictationSessionState.Listening || _sessionId != sessionId)
            {
                aborted = true;
            }
            else
            {
                silenceRule?.Finish();
                speechDetected = silenceRule?.SpeechDetected ?? false;
                if (speechDetected)
                {
                    _state = DictationSessionState.Transcribing;
                    _feedback.SetState(DictationSessionState.Transcribing);
                    _cues.PlayStop();
                    _log.Info($"session: capture stopped; samples={buffer.BufferedSampleCount}; sessionId={sessionId}");
                }
                else
                {
                    _state = DictationSessionState.Idle;
                    _feedback.SetState(DictationSessionState.Idle);
                    _cues.PlayStop();
                    _log.Info(
                        $"session: capture stopped; no speech detected; returning to idle; " +
                        $"samples={buffer.BufferedSampleCount}; sessionId={sessionId}");
                }
            }
        }

        capture.Dispose();

        if (aborted)
        {
            buffer.Discard();
            return Task.CompletedTask;
        }

        if (!speechDetected)
        {
            buffer.Discard();
            return Task.CompletedTask;
        }

        var audio = buffer.Take16kMono();
        if (audio.Length == 0)
        {
            _log.Info("session: no captured audio; returning to idle");
            TransitionToIdle(sessionId, DictationSessionState.Transcribing);
            return Task.CompletedTask;
        }

        var shutdownToken = _shutdownCts.Token;
        var task = RunTranscriptionAsync(sessionId, audio, shutdownToken);
        lock (_gate)
            _activeTranscription = task;
        return task;
    }

    private void StartPreload(int sessionId)
    {
        if (_backend is not IPreloadingTranscriptionBackend preloader)
            return;

        Task preloadTask;
        try
        {
            preloadTask = preloader.PreloadAsync(_shutdownCts.Token);
        }
        catch (Exception ex)
        {
            HandlePreloadFailure(sessionId, ex);
            return;
        }

        if (preloadTask.IsCompleted)
        {
            if (preloadTask.IsCanceled)
                return;
            if (preloadTask.IsFaulted)
                HandlePreloadFailure(sessionId, preloadTask.Exception?.GetBaseException() ?? new InvalidOperationException("preload failed"));
            return;
        }

        _ = ObservePreloadAsync(sessionId, preloadTask);
    }

    private async Task ObservePreloadAsync(int sessionId, Task preloadTask)
    {
        try
        {
            await preloadTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            HandlePreloadFailure(sessionId, ex);
        }
    }

    private void HandlePreloadFailure(int sessionId, Exception ex)
    {
        IAudioCapture? capture = null;
        AudioCaptureBuffer? buffer = null;
        Action<ReadOnlyMemory<byte>>? dataHandler = null;
        Action<Exception>? failedHandler = null;
        bool transitioned = false;
        lock (_gate)
        {
            if (_disposed || _shutDown)
                return;
            if (_sessionId != sessionId ||
                (_state != DictationSessionState.Listening && _state != DictationSessionState.Transcribing))
            {
                return;
            }

            var wasListening = _state == DictationSessionState.Listening;
            _state = DictationSessionState.Failed;
            if (wasListening)
            {
                capture = _capture;
                buffer = _buffer;
                dataHandler = _dataHandler;
                failedHandler = _failedHandler;
                _capture = null;
                _buffer = null;
                _silenceRule = null;
                _dataHandler = null;
                _failedHandler = null;
            }

            _feedback.SetState(DictationSessionState.Failed);
            _feedback.ShowNotification(
                "stt",
                "could not load transcription model — see log",
                SessionNotificationSeverity.Warning);
            transitioned = true;
        }

        if (!transitioned)
            return;

        if (capture is not null)
        {
            if (dataHandler is not null)
                capture.DataAvailable -= dataHandler;
            if (failedHandler is not null)
                capture.CaptureFailed -= failedHandler;
            try
            {
                capture.Stop();
            }
            catch
            {
            }

            capture.Dispose();
        }

        buffer?.Discard();
        _log.Error("session: model load failed", ex);
    }

    private void HandleCaptureFailed(IAudioCapture capture, int sessionId, Exception ex)
    {
        IAudioCapture? toDispose = null;
        AudioCaptureBuffer? toDiscard = null;
        bool transitioned = false;
        lock (_gate)
        {
            if (_disposed || _shutDown)
                return;
            if (_state != DictationSessionState.Listening || _sessionId != sessionId || !ReferenceEquals(_capture, capture))
                return;

            _state = DictationSessionState.Failed;
            toDispose = capture;
            toDiscard = _buffer;
            _capture = null;
            _buffer = null;
            _silenceRule = null;
            _dataHandler = null;
            _failedHandler = null;
            _feedback.SetState(DictationSessionState.Failed);
            _feedback.ShowNotification(
                "stt",
                "microphone capture failed — see log",
                SessionNotificationSeverity.Warning);
            transitioned = true;
        }

        if (!transitioned)
            return;

        toDiscard?.Discard();
        _log.Error("session: capture failed", ex);

        if (toDispose is not null)
        {
            var failedCapture = toDispose;
            // Dispose off the capture callback thread; WasapiCapture.Dispose waits for its
            // capture thread and would deadlock if called from CaptureFailed/RecordingStopped.
            _ = Task.Run(() =>
            {
                try
                {
                    failedCapture.Stop();
                }
                catch
                {
                }

                failedCapture.Dispose();
            });
        }
    }

    private async Task RunTranscriptionAsync(int sessionId, float[] audio, CancellationToken shutdownToken)
    {
        try
        {
            var stopwatch = Stopwatch.StartNew();
            string transcript;
            try
            {
                transcript = await _backend.TranscribeAsync(audio.AsMemory(), _vocabularyBias, shutdownToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
            {
                _log.Info("session: transcription cancelled");
                TransitionToIdle(sessionId, DictationSessionState.Transcribing);
                return;
            }
            catch (Exception ex)
            {
                HandleSessionFailure(
                    sessionId,
                    DictationSessionState.Transcribing,
                    ex is TranscriptionModelLoadException
                        ? "could not load transcription model — see log"
                        : "transcription failed — see log",
                    ex is TranscriptionModelLoadException ? "session: model load failed" : "session: transcription failed",
                    ex);
                return;
            }

            stopwatch.Stop();
            if (string.IsNullOrWhiteSpace(transcript))
            {
                _log.Info($"session: empty transcript; ms={stopwatch.ElapsedMilliseconds}; returning to idle");
                TransitionToIdle(sessionId, DictationSessionState.Transcribing);
                return;
            }

            _log.Info($"session: transcription complete; chars={transcript.Length}; ms={stopwatch.ElapsedMilliseconds}");

            TranscriptDeliveryResult delivery;
            try
            {
                delivery = await _delivery.DeliverAsync(transcript, shutdownToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
            {
                _log.Info("session: insertion cancelled");
                TransitionToIdle(sessionId, DictationSessionState.Transcribing);
                return;
            }
            catch (Exception ex)
            {
                HandleSessionFailure(
                    sessionId,
                    DictationSessionState.Transcribing,
                    "insertion failed — see log",
                    "session: insertion failed",
                    ex);
                return;
            }

            if (delivery.Success)
            {
                _log.Info("session: insertion complete; returning to idle");
                TransitionToIdle(sessionId, DictationSessionState.Transcribing);
            }
            else
            {
                HandleSessionFailure(
                    sessionId,
                    DictationSessionState.Transcribing,
                    delivery.FailureMessage ?? "insertion failed — see log",
                    "session: insertion failed",
                    null);
            }
        }
        finally
        {
            Array.Clear(audio);
        }
    }

    private void HandleSessionFailure(
        int sessionId,
        DictationSessionState expectedState,
        string userMessage,
        string logEvent,
        Exception? ex)
    {
        bool transitioned = false;
        lock (_gate)
        {
            if (_disposed || _shutDown)
                return;
            if (_state != expectedState || _sessionId != sessionId)
                return;

            _state = DictationSessionState.Failed;
            _feedback.SetState(DictationSessionState.Failed);
            _feedback.ShowNotification("stt", userMessage, SessionNotificationSeverity.Warning);
            transitioned = true;
        }

        if (!transitioned)
            return;

        _log.Error(logEvent, ex);
    }

    private void TransitionToIdle(int sessionId, DictationSessionState expectedState)
    {
        lock (_gate)
        {
            if (_state != expectedState || _sessionId != sessionId)
                return;
            _state = DictationSessionState.Idle;
            if (!_disposed)
                _feedback.SetState(DictationSessionState.Idle);
        }
    }

    public async Task ShutdownAsync()
    {
        IAudioCapture? capture;
        AudioCaptureBuffer? buffer;
        Action<ReadOnlyMemory<byte>>? dataHandler;
        Action<Exception>? failedHandler;
        Task active;
        lock (_gate)
        {
            _shutDown = true;
            _starting = false;
            _stopping = false;
            capture = _capture;
            buffer = _buffer;
            dataHandler = _dataHandler;
            failedHandler = _failedHandler;
            _capture = null;
            _buffer = null;
            _silenceRule = null;
            _dataHandler = null;
            _failedHandler = null;
            active = _activeTranscription;
            if (_state != DictationSessionState.Idle)
            {
                _state = DictationSessionState.Idle;
                if (!_disposed)
                    _feedback.SetState(DictationSessionState.Idle);
            }
        }

        try
        {
            _shutdownCts.Cancel();
        }
        catch
        {
        }

        if (capture is not null)
        {
            if (dataHandler is not null)
                capture.DataAvailable -= dataHandler;
            if (failedHandler is not null)
                capture.CaptureFailed -= failedHandler;
            try
            {
                capture.Stop();
            }
            catch
            {
            }

            capture.Dispose();
        }

        buffer?.Discard();
        try
        {
            await active.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _log.Error("session: shutdown observed transcription failure", ex);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_disposed)
        {
            await ShutdownAsync().ConfigureAwait(false);
            _disposed = true;
            _shutdownCts.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _shutDown = true;
        try
        {
            _shutdownCts.Cancel();
        }
        catch
        {
        }

        IAudioCapture? capture;
        AudioCaptureBuffer? buffer;
        Action<ReadOnlyMemory<byte>>? dataHandler;
        Action<Exception>? failedHandler;
        lock (_gate)
        {
            capture = _capture;
            buffer = _buffer;
            dataHandler = _dataHandler;
            failedHandler = _failedHandler;
            _capture = null;
            _buffer = null;
            _silenceRule = null;
            _dataHandler = null;
            _failedHandler = null;
            _state = DictationSessionState.Idle;
        }

        if (capture is not null)
        {
            if (dataHandler is not null)
                capture.DataAvailable -= dataHandler;
            if (failedHandler is not null)
                capture.CaptureFailed -= failedHandler;
            try
            {
                capture.Stop();
            }
            catch
            {
            }

            capture.Dispose();
        }

        buffer?.Discard();
        _shutdownCts.Dispose();
    }
}
