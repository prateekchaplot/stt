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
public sealed class DictationController : ISessionRuntime, IDisposable, IAsyncDisposable
{
    private readonly AppConfig _config;
    private SilenceConfig _silence;
    private readonly ITranscriptionBackend _backend;
    private readonly IAudioCaptureFactory _captureFactory;
    private readonly ITranscriptDelivery _delivery;
    private readonly ISessionFeedback _feedback;
    private readonly ISoundCues _cues;
    private readonly IAppLog _log;
    private string? _vocabularyBias;
    private readonly object _gate = new();
    private readonly CancellationTokenSource _shutdownCts = new();

    private DictationSessionState _state = DictationSessionState.Idle;
    private int _sessionId;
    private bool _starting;
    private bool _stopping;
    private bool _shutDown;
    private bool _disposed;
    private CaptureSession? _captureSession;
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

    public void UpdateSilenceTimeoutSeconds(double timeoutSeconds)
    {
        if (!double.IsFinite(timeoutSeconds) || timeoutSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(timeoutSeconds), "silence.timeoutSeconds must be finite and >= 0.");

        if (timeoutSeconds == 0)
            timeoutSeconds = 0;

        lock (_gate)
            _silence = _silence with { TimeoutSeconds = timeoutSeconds };

        _log.Info($"session: silence.timeoutSeconds updated; timeoutSeconds={timeoutSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
    }

    public void UpdateVocabularyBias(string? vocabularyBias)
    {
        lock (_gate)
            _vocabularyBias = vocabularyBias;

        _log.Info($"session: vocabulary bias updated; prompt={(string.IsNullOrEmpty(vocabularyBias) ? "off" : "on")}");
    }

    private double CurrentSilenceTimeoutSeconds()
    {
        lock (_gate)
            return _silence.TimeoutSeconds;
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
            SilenceConfig silence;
            lock (_gate)
                silence = _silence;
            silenceRule = new SilenceRule(silence, capture.Format, CurrentSilenceTimeoutSeconds);
        }
        catch (Exception ex)
        {
            capture?.Dispose();
            FailImmediateStart("microphone unavailable — could not start dictation (see log)", "session: failed to create capture", ex);
            return Task.CompletedTask;
        }

        CaptureSession session;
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
            session = new CaptureSession(capture, buffer, silenceRule, _sessionId);
            session.DataHandler = bytes => OnDataReceived(session, bytes);
            session.FailedHandler = ex => HandleCaptureFailed(session, ex);
            _captureSession = session;
        }

        session.Attach();
        try
        {
            session.Capture.Start();
        }
        catch (Exception ex)
        {
            HandleStartFailure(session, ex);
            return Task.CompletedTask;
        }

        if (FinishStart(session))
            return Task.CompletedTask;

        StartPreload(session.SessionId);
        return Task.CompletedTask;
    }

    private void OnDataReceived(CaptureSession session, ReadOnlyMemory<byte> bytes)
    {
        var triggerAutoStop = false;
        lock (_gate)
        {
            if (ReferenceEquals(_captureSession, session) && !_stopping)
            {
                session.Buffer.Append(bytes.Span);
                if (session.SilenceRule.Process(bytes.Span))
                {
                    _stopping = true;
                    triggerAutoStop = true;
                    _log.Info($"session: silence rule auto-stop; sessionId={session.SessionId}");
                }
            }
        }

        // Never stop/dispose the capture synchronously on its own callback thread:
        // WasapiCapture raises DataAvailable from its capture thread and Dispose waits
        // for that thread to exit, which deadlocks if called from inside the callback.
        if (triggerAutoStop)
            _ = Task.Run(() => RunAutoStopAsync(session.SessionId));
    }

    private void HandleStartFailure(CaptureSession session, Exception ex)
    {
        session.Unsubscribe();
        bool transitioned = false;
        lock (_gate)
        {
            _starting = false;
            if (!_disposed && !_shutDown && _sessionId == session.SessionId &&
                ReferenceEquals(_captureSession, session) && _state == DictationSessionState.Idle)
            {
                _state = DictationSessionState.Failed;
                _captureSession = null;
                _feedback.SetState(DictationSessionState.Failed);
                _feedback.ShowNotification(
                    "stt",
                    "microphone unavailable — could not start dictation (see log)",
                    SessionNotificationSeverity.Warning);
                transitioned = true;
            }
        }

        session.Buffer.Discard();
        session.Capture.Dispose();
        if (transitioned)
            _log.Error("session: capture failed to start", ex);
    }

    /// <summary>Returns true when disposal raced the start and the session was torn down.</summary>
    private bool FinishStart(CaptureSession session)
    {
        var disposedDuringStart = false;
        lock (_gate)
        {
            if (_disposed || _shutDown || _state != DictationSessionState.Idle || !ReferenceEquals(_captureSession, session))
            {
                _starting = false;
                if (ReferenceEquals(_captureSession, session))
                    _captureSession = null;
                disposedDuringStart = true;
            }
            else
            {
                _starting = false;
                _state = DictationSessionState.Listening;
                _feedback.SetState(DictationSessionState.Listening);
                _cues.PlayStart();
                _log.Info(
                    $"session: listening; sessionId={session.SessionId} " +
                    $"format={session.Capture.Format.SampleRate}Hz/{session.Capture.Format.Channels}ch");
            }
        }

        if (!disposedDuringStart)
            return false;

        session.Unsubscribe();
        session.StopSwallowing();
        session.Buffer.Discard();
        session.Capture.Dispose();
        return true;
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
        CaptureSession? session;
        int sessionId;
        lock (_gate)
        {
            if (_state != DictationSessionState.Listening || _captureSession is null)
            {
                _stopping = false;
                return Task.CompletedTask;
            }

            session = _captureSession;
            sessionId = _sessionId;
        }

        try
        {
            session.Capture.Stop();
        }
        catch (Exception ex)
        {
            _log.Error("session: capture stop failed", ex);
        }

        session.Unsubscribe();

        bool aborted = false;
        bool speechDetected = false;
        lock (_gate)
        {
            if (ReferenceEquals(_captureSession, session))
                _captureSession = null;

            _stopping = false;
            if (_disposed || _shutDown || _state != DictationSessionState.Listening || _sessionId != sessionId)
            {
                aborted = true;
            }
            else
            {
                session.SilenceRule.Finish();
                speechDetected = session.SilenceRule.SpeechDetected;
                ApplyStoppedStateLocked(sessionId, session, speechDetected);
            }
        }

        session.Capture.Dispose();

        if (aborted || !speechDetected)
        {
            session.Buffer.Discard();
            return Task.CompletedTask;
        }

        var audio = session.Buffer.Take16kMono();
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

    private void ApplyStoppedStateLocked(int sessionId, CaptureSession session, bool speechDetected)
    {
        _cues.PlayStop();
        if (speechDetected)
        {
            _state = DictationSessionState.Transcribing;
            _feedback.SetState(DictationSessionState.Transcribing);
            _log.Info($"session: capture stopped; samples={session.Buffer.BufferedSampleCount}; sessionId={sessionId}");
            return;
        }

        _state = DictationSessionState.Idle;
        _feedback.SetState(DictationSessionState.Idle);
        _log.Info(
            $"session: capture stopped; no speech detected; returning to idle; " +
            $"samples={session.Buffer.BufferedSampleCount}; sessionId={sessionId}");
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
        CaptureSession? captureSession = null;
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
                captureSession = _captureSession;
                _captureSession = null;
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

        CleanupSession(captureSession);
        _log.Error("session: model load failed", ex);
    }

    private void HandleCaptureFailed(CaptureSession session, Exception ex)
    {
        CaptureSession? toDispose = null;
        bool transitioned = false;
        lock (_gate)
        {
            if (_disposed || _shutDown)
                return;
            if (_state != DictationSessionState.Listening || _sessionId != session.SessionId ||
                !ReferenceEquals(_captureSession, session))
            {
                return;
            }

            _state = DictationSessionState.Failed;
            toDispose = session;
            _captureSession = null;
            _feedback.SetState(DictationSessionState.Failed);
            _feedback.ShowNotification(
                "stt",
                "microphone capture failed — see log",
                SessionNotificationSeverity.Warning);
            transitioned = true;
        }

        if (!transitioned)
            return;

        session.Buffer.Discard();
        _log.Error("session: capture failed", ex);

        if (toDispose is not null)
        {
            var failed = toDispose;
            // Dispose off the capture callback thread; WasapiCapture.Dispose waits for its
            // capture thread and would deadlock if called from CaptureFailed/RecordingStopped.
            _ = Task.Run(() =>
            {
                failed.Unsubscribe();
                failed.StopSwallowing();
                failed.Capture.Dispose();
            });
        }
    }

    private async Task RunTranscriptionAsync(int sessionId, float[] audio, CancellationToken shutdownToken)
    {
        try
        {
            var stopwatch = Stopwatch.StartNew();
            string transcript;
            string? vocabularyBias;
            lock (_gate)
                vocabularyBias = _vocabularyBias;
            try
            {
                transcript = await _backend.TranscribeAsync(audio.AsMemory(), vocabularyBias, shutdownToken).ConfigureAwait(false);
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
        CaptureSession? session;
        Task active;
        lock (_gate)
        {
            _shutDown = true;
            _starting = false;
            _stopping = false;
            session = _captureSession;
            _captureSession = null;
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

        CleanupSession(session);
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

        CaptureSession? session;
        lock (_gate)
        {
            session = _captureSession;
            _captureSession = null;
            _state = DictationSessionState.Idle;
        }

        CleanupSession(session);
        _shutdownCts.Dispose();
    }

    private void CleanupSession(CaptureSession? session)
    {
        if (session is null)
            return;
        session.Unsubscribe();
        session.StopSwallowing();
        session.Capture.Dispose();
        session.Buffer.Discard();
    }

    private sealed class CaptureSession
    {
        public CaptureSession(IAudioCapture capture, AudioCaptureBuffer buffer, SilenceRule silenceRule, int sessionId)
        {
            Capture = capture;
            Buffer = buffer;
            SilenceRule = silenceRule;
            SessionId = sessionId;
        }

        public IAudioCapture Capture { get; }
        public AudioCaptureBuffer Buffer { get; }
        public SilenceRule SilenceRule { get; }
        public int SessionId { get; }
        public Action<ReadOnlyMemory<byte>>? DataHandler { get; set; }
        public Action<Exception>? FailedHandler { get; set; }

        public void Attach()
        {
            if (DataHandler is not null)
                Capture.DataAvailable += DataHandler;
            if (FailedHandler is not null)
                Capture.CaptureFailed += FailedHandler;
        }

        public void Unsubscribe()
        {
            if (DataHandler is not null)
                Capture.DataAvailable -= DataHandler;
            if (FailedHandler is not null)
                Capture.CaptureFailed -= FailedHandler;
        }

        public void StopSwallowing()
        {
            try
            {
                Capture.Stop();
            }
            catch
            {
            }
        }
    }
}
