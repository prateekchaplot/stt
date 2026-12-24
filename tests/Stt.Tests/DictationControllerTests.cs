using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Stt.Audio;
using Stt.Backend;
using Stt.Config;
using Stt.Sessions;

namespace Stt.Tests;

public sealed class DictationControllerTests
{
    private sealed class FakeFeedback : ISessionFeedback
    {
        private readonly object _gate = new();
        private readonly List<DictationSessionState> _states = new();
        private readonly List<(string Title, string Message, SessionNotificationSeverity Severity)> _notifications = new();

        public IReadOnlyList<DictationSessionState> States
        {
            get { lock (_gate) return _states.ToArray(); }
        }

        public IReadOnlyList<(string Title, string Message, SessionNotificationSeverity Severity)> Notifications
        {
            get { lock (_gate) return _notifications.ToArray(); }
        }

        public void SetState(DictationSessionState state)
        {
            lock (_gate) _states.Add(state);
        }

        public void ShowNotification(string title, string message, SessionNotificationSeverity severity)
        {
            lock (_gate) _notifications.Add((title, message, severity));
        }

        public async Task WaitForStateAsync(DictationSessionState state, int timeoutMs = 5000)
        {
            var deadline = Environment.TickCount64 + timeoutMs;
            while (Environment.TickCount64 < deadline)
            {
                lock (_gate)
                {
                    if (_states.Count > 0 && _states[^1] == state)
                        return;
                }

                await Task.Delay(10);
            }

            throw new TimeoutException($"Timed out waiting for state {state}. States: {string.Join(", ", States)}");
        }

        public async Task WaitForNotificationCountAsync(int count, int timeoutMs = 5000)
        {
            var deadline = Environment.TickCount64 + timeoutMs;
            while (Environment.TickCount64 < deadline)
            {
                lock (_gate)
                {
                    if (_notifications.Count >= count)
                        return;
                }

                await Task.Delay(10);
            }

            throw new TimeoutException($"Timed out waiting for {count} notification(s). Got {Notifications.Count}.");
        }
    }

    private sealed class FakeSoundCues : ISoundCues
    {
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }

        public void PlayStart() => StartCount++;
        public void PlayStop() => StopCount++;
    }

    private sealed class FakeAudioCapture : IAudioCapture
    {
        private readonly Exception? _startException;

        public FakeAudioCapture(PcmFormat format, Exception? startException, List<string> order, string name)
        {
            Format = format;
            _startException = startException;
            Order = order;
            Name = name;
        }

        public PcmFormat Format { get; }
        public List<string> Order { get; }
        public string Name { get; }
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }
        public bool Started { get; private set; }
        public bool Disposed { get; private set; }
        public bool RejectDisposeOnCallbackThread { get; set; }
        private int _callbackThreadId;
        public event Action<ReadOnlyMemory<byte>>? DataAvailable;
        public event Action<Exception>? CaptureFailed;

        public void Start()
        {
            StartCount++;
            Order.Add($"{Name}.start");
            if (_startException is not null)
                throw _startException;
            Started = true;
        }

        public void Stop()
        {
            StopCount++;
            Order.Add($"{Name}.stop");
            Started = false;
        }

        public void EmitBytes(ReadOnlyMemory<byte> bytes)
        {
            if (!Started)
                throw new InvalidOperationException("Capture is not started.");
            var previous = _callbackThreadId;
            _callbackThreadId = Environment.CurrentManagedThreadId;
            try
            {
                DataAvailable?.Invoke(bytes);
            }
            finally
            {
                _callbackThreadId = previous;
            }
        }

        public void EmitMono16k(params float[] samples)
        {
            var bytes = new byte[samples.Length * sizeof(float)];
            for (var i = 0; i < samples.Length; i++)
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * sizeof(float)), samples[i]);
            EmitBytes(bytes);
        }

        public void EmitMono16kConstant(int sampleCount, float value)
        {
            var samples = new float[sampleCount];
            Array.Fill(samples, value);
            EmitMono16k(samples);
        }

        public void EmitMono16kSine(int sampleCount, double amplitude, double frequency)
        {
            var samples = new float[sampleCount];
            for (var i = 0; i < sampleCount; i++)
                samples[i] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * i / 16000.0));
            EmitMono16k(samples);
        }

        public void Fail(Exception exception)
        {
            var previous = _callbackThreadId;
            _callbackThreadId = Environment.CurrentManagedThreadId;
            try
            {
                CaptureFailed?.Invoke(exception);
            }
            finally
            {
                _callbackThreadId = previous;
            }
        }

        public void Dispose()
        {
            if (RejectDisposeOnCallbackThread && _callbackThreadId == Environment.CurrentManagedThreadId)
                throw new InvalidOperationException("disposing capture from its callback thread would deadlock");
            Disposed = true;
            Order.Add($"{Name}.dispose");
        }
    }

    private sealed class FakeCaptureFactory : IAudioCaptureFactory
    {
        public FakeCaptureFactory(List<string> order)
        {
            Order = order;
        }

        public PcmFormat Format { get; set; } = new(16000, 1, 32, isFloat: true);
        public Exception? CreateException { get; set; }
        public Exception? StartException { get; set; }
        public List<string> Order { get; }
        public List<FakeAudioCapture> Captures { get; } = new();
        public int CreateCount { get; private set; }

        public IAudioCapture CreateDefault()
        {
            CreateCount++;
            Order.Add("factory.create");
            if (CreateException is not null)
                throw CreateException;
            var capture = new FakeAudioCapture(Format, StartException, Order, $"capture{Captures.Count + 1}");
            Captures.Add(capture);
            return capture;
        }
    }

    private sealed class FakeBackend : ITranscriptionBackend, IPreloadingTranscriptionBackend
    {
        private readonly List<string> _order;

        public FakeBackend(List<string> order)
        {
            _order = order;
        }

        public int PreloadCalls { get; private set; }
        public int TranscribeCalls { get; private set; }
        public bool Disposed { get; private set; }
        public float[]? LastAudioSnapshot { get; private set; }
        public ReadOnlyMemory<float> LastAudioMemory { get; private set; }
        public string? LastVocabularyBias { get; private set; }
        public Func<CancellationToken, Task>? OnPreloadAsync { get; set; }
        public Func<ReadOnlyMemory<float>, string?, CancellationToken, Task<string>>? OnTranscribeAsync { get; set; }

        public Task PreloadAsync(CancellationToken cancellationToken)
        {
            PreloadCalls++;
            _order.Add("backend.preload");
            return OnPreloadAsync?.Invoke(cancellationToken) ?? Task.CompletedTask;
        }

        public Task<string> TranscribeAsync(ReadOnlyMemory<float> audio, string? vocabularyBias, CancellationToken cancellationToken)
        {
            TranscribeCalls++;
            _order.Add("backend.transcribe");
            LastAudioMemory = audio;
            LastAudioSnapshot = audio.ToArray();
            LastVocabularyBias = vocabularyBias;
            return OnTranscribeAsync?.Invoke(audio, vocabularyBias, cancellationToken) ?? Task.FromResult("hello world");
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class FakeDelivery : ITranscriptDelivery
    {
        public List<string> Delivered { get; } = new();
        public int Calls { get; private set; }
        public Func<string, CancellationToken, Task<TranscriptDeliveryResult>>? OnDeliver { get; set; }

        public Task<TranscriptDeliveryResult> DeliverAsync(string transcript, CancellationToken cancellationToken)
        {
            Calls++;
            Delivered.Add(transcript);
            return OnDeliver?.Invoke(transcript, cancellationToken)
                   ?? Task.FromResult(TranscriptDeliveryResult.Delivered);
        }
    }

    private sealed class Harness : IDisposable
    {
        public Harness(AppConfig? config = null, string? vocabularyBias = null)
        {
            Config = config ?? AppConfig.Defaults;
            Order = new List<string>();
            Feedback = new FakeFeedback();
            Cues = new FakeSoundCues();
            CaptureFactory = new FakeCaptureFactory(Order);
            Backend = new FakeBackend(Order);
            Delivery = new FakeDelivery();
            Log = new RecordingLog();
            Controller = new DictationController(Config, Backend, CaptureFactory, Delivery, Feedback, Cues, Log, vocabularyBias);
        }

        public AppConfig Config { get; }
        public List<string> Order { get; }
        public FakeFeedback Feedback { get; }
        public FakeSoundCues Cues { get; }
        public FakeCaptureFactory CaptureFactory { get; }
        public FakeBackend Backend { get; }
        public FakeDelivery Delivery { get; }
        public RecordingLog Log { get; }
        public DictationController Controller { get; }

        public void Dispose() => Controller.Dispose();
    }

    [Fact]
    public async Task Start_toggle_starts_capture_cues_listening_and_preloads()
    {
        using var h = new Harness();

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Listening, h.Controller.State);
        Assert.Equal(1, h.CaptureFactory.CreateCount);
        var capture = Assert.Single(h.CaptureFactory.Captures);
        Assert.Equal(1, capture.StartCount);
        Assert.True(capture.Started);
        Assert.Equal(1, h.Cues.StartCount);
        Assert.Equal(0, h.Cues.StopCount);
        Assert.Equal(new[] { DictationSessionState.Listening }, h.Feedback.States);
        Assert.Equal(1, h.Backend.PreloadCalls);
        Assert.Empty(h.Feedback.Notifications);
        Assert.Contains("capture1.start", h.Order);
        Assert.True(h.Order.IndexOf("capture1.start") < h.Order.IndexOf("backend.preload"));
        Assert.True(h.Log.Contains("listening"));
    }

    [Fact]
    public async Task Stop_toggle_transcribes_captured_audio_delivers_verbatim_and_returns_idle()
    {
        using var h = new Harness();
        const string transcript = "  Hello, World!  ";
        h.Backend.OnTranscribeAsync = (_, _, _) => Task.FromResult(transcript);
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.25f, -0.5f, 0.125f);

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.Cues.StartCount);
        Assert.Equal(1, h.Cues.StopCount);
        Assert.Equal(1, h.CaptureFactory.Captures[0].StopCount);
        Assert.Equal(1, h.Backend.TranscribeCalls);
        Assert.Equal(new[] { 0.25f, -0.5f, 0.125f }, h.Backend.LastAudioSnapshot);
        Assert.Null(h.Backend.LastVocabularyBias);
        var delivered = Assert.Single(h.Delivery.Delivered);
        Assert.Equal(transcript, delivered);
        Assert.Equal(
            new[] { DictationSessionState.Listening, DictationSessionState.Transcribing, DictationSessionState.Idle },
            h.Feedback.States);
        Assert.Empty(h.Feedback.Notifications);
    }

    [Fact]
    public async Task Startup_vocabulary_prompt_is_passed_verbatim_to_backend()
    {
        const string bias = "Kubernetes, gRPC, Let's Encrypt.";
        using var h = new Harness(vocabularyBias: bias);
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.25f);

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(bias, h.Backend.LastVocabularyBias);
    }

    [Fact]
    public async Task Loaded_vocabulary_bias_applies_for_session_and_file_edits_require_restart()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        File.WriteAllText(path, "# header\nKubernetes\n");
        var log = new RecordingLog();
        var startupBias = Stt.Vocabulary.VocabularyFile.LoadOrSeed(path, log).Text;
        Assert.Equal("Kubernetes.", startupBias);

        File.WriteAllText(path, "# header\nKubernetes\ngRPC\n");

        using var h = new Harness(vocabularyBias: startupBias);
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.25f);
        await h.Controller.ToggleAsync();
        Assert.Equal("Kubernetes.", h.Backend.LastVocabularyBias);

        var restartedBias = Stt.Vocabulary.VocabularyFile.LoadOrSeed(path, log).Text;
        Assert.Equal("Kubernetes, gRPC.", restartedBias);
    }

    [Fact]
    public async Task Toggle_during_transcribing_is_ignored_and_rearms_after_completion()
    {
        using var h = new Harness();
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Backend.OnTranscribeAsync = (_, _, _) => gate.Task;
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.1f);

        var stopTask = h.Controller.ToggleAsync();
        await h.Feedback.WaitForStateAsync(DictationSessionState.Transcribing);

        await h.Controller.ToggleAsync(); // ignored while busy

        Assert.Equal(DictationSessionState.Transcribing, h.Controller.State);
        Assert.Equal(1, h.Backend.TranscribeCalls);
        Assert.Equal(1, h.CaptureFactory.CreateCount);
        Assert.Equal(1, h.Cues.StopCount);
        Assert.Equal(1, h.Cues.StartCount);

        gate.SetResult("done");
        await stopTask;
        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(new[] { "done" }, h.Delivery.Delivered);

        await h.Controller.ToggleAsync(); // re-armed
        Assert.Equal(DictationSessionState.Listening, h.Controller.State);
        Assert.Equal(2, h.CaptureFactory.CreateCount);
        Assert.Equal(2, h.Cues.StartCount);
    }

    [Fact]
    public async Task Toggle_while_failed_rearms_to_idle_then_next_toggle_starts_fresh_session()
    {
        using var h = new Harness();
        var attempt = 0;
        h.Backend.OnTranscribeAsync = (_, _, _) =>
        {
            attempt++;
            if (attempt == 1)
                throw new TranscriptionFailedException("engine error");
            return Task.FromResult("second try");
        };

        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.1f);
        await h.Controller.ToggleAsync();
        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        Assert.Single(h.Feedback.Notifications);

        await h.Controller.ToggleAsync(); // re-arm only

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.CaptureFactory.CreateCount);
        Assert.Empty(h.Delivery.Delivered);

        await h.Controller.ToggleAsync(); // fresh session
        Assert.Equal(DictationSessionState.Listening, h.Controller.State);
        Assert.Equal(2, h.CaptureFactory.CreateCount);

        h.CaptureFactory.Captures[1].EmitMono16k(0.2f);
        await h.Controller.ToggleAsync();
        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(new[] { "second try" }, h.Delivery.Delivered);
    }

    [Fact]
    public async Task Missing_default_device_fails_immediately_without_session_or_preload()
    {
        using var h = new Harness();
        h.CaptureFactory.CreateException = new AudioCaptureUnavailableException("no default recording device");

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        Assert.Equal(new[] { DictationSessionState.Failed }, h.Feedback.States);
        Assert.Single(h.Feedback.Notifications);
        Assert.Contains("microphone", h.Feedback.Notifications[0].Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, h.Cues.StartCount);
        Assert.Equal(0, h.Cues.StopCount);
        Assert.Equal(0, h.Backend.PreloadCalls);
        Assert.Equal(0, h.Backend.TranscribeCalls);
        Assert.Empty(h.Delivery.Delivered);
        Assert.True(h.Log.Contains("ERROR"));

        await h.Controller.ToggleAsync(); // re-arm
        Assert.Equal(DictationSessionState.Idle, h.Controller.State);

        h.CaptureFactory.CreateException = null;
        await h.Controller.ToggleAsync();
        Assert.Equal(DictationSessionState.Listening, h.Controller.State);
        Assert.Equal(1, h.Cues.StartCount);
        Assert.Equal(1, h.Backend.PreloadCalls);
        Assert.Equal(2, h.CaptureFactory.CreateCount);
    }

    [Fact]
    public async Task Capture_start_failure_fails_immediately_without_beep_or_preload()
    {
        using var h = new Harness();
        h.CaptureFactory.StartException = new AudioCaptureUnavailableException("device disabled");

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        var capture = Assert.Single(h.CaptureFactory.Captures);
        Assert.True(capture.Disposed);
        Assert.Equal(0, h.Cues.StartCount);
        Assert.Equal(0, h.Backend.PreloadCalls);
        Assert.Single(h.Feedback.Notifications);
    }

    [Fact]
    public async Task Audio_capture_failure_while_listening_fails_session_and_discards_audio()
    {
        using var h = new Harness();
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];
        capture.EmitMono16k(0.2f);

        capture.Fail(new IOException("device lost"));

        await h.Feedback.WaitForStateAsync(DictationSessionState.Failed);
        var disposedDeadline = Environment.TickCount64 + 2000;
        while (!capture.Disposed && Environment.TickCount64 < disposedDeadline)
            await Task.Delay(10);
        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        Assert.Single(h.Feedback.Notifications);
        Assert.Equal(0, h.Backend.TranscribeCalls);
        Assert.Empty(h.Delivery.Delivered);
        Assert.True(capture.Disposed);
        Assert.Equal(
            new[] { DictationSessionState.Listening, DictationSessionState.Failed },
            h.Feedback.States);
    }

    [Fact]
    public async Task Audio_capture_failure_disposes_capture_off_the_capture_callback_thread()
    {
        using var h = new Harness();
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];
        capture.RejectDisposeOnCallbackThread = true;

        capture.Fail(new IOException("device lost"));

        await h.Feedback.WaitForStateAsync(DictationSessionState.Failed, timeoutMs: 2000);
        var deadline = Environment.TickCount64 + 2000;
        while (!capture.Disposed && Environment.TickCount64 < deadline)
            await Task.Delay(10);

        Assert.True(capture.Disposed);
        Assert.Single(h.Feedback.Notifications);
    }

    [Fact]
    public async Task First_toggle_starts_preload_while_capture_continues_and_transcription_waits_for_readiness()
    {
        using var h = new Harness();
        var preloadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Backend.OnPreloadAsync = _ => preloadGate.Task;
        h.Backend.OnTranscribeAsync = async (_, _, _) =>
        {
            await preloadGate.Task;
            return "ready transcript";
        };

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Listening, h.Controller.State);
        Assert.Equal(1, h.Backend.PreloadCalls);
        Assert.False(preloadGate.Task.IsCompleted);
        // Capture remains live while the model loads.
        h.CaptureFactory.Captures[0].EmitMono16k(0.4f);

        var stopTask = h.Controller.ToggleAsync();
        Assert.Equal(DictationSessionState.Transcribing, h.Controller.State);
        Assert.False(stopTask.IsCompleted);

        preloadGate.SetResult();
        await stopTask;
        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(new[] { 0.4f }, h.Backend.LastAudioSnapshot);
        Assert.Equal(new[] { "ready transcript" }, h.Delivery.Delivered);
    }

    [Fact]
    public async Task Preload_failure_while_listening_fails_session_stops_capture_and_notifies_once()
    {
        using var h = new Harness();
        var preloadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Backend.OnPreloadAsync = _ => preloadGate.Task;
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];
        capture.EmitMono16k(0.3f);

        preloadGate.SetException(new TranscriptionModelLoadException("model file not found"));

        await h.Feedback.WaitForStateAsync(DictationSessionState.Failed);
        await h.Feedback.WaitForNotificationCountAsync(1);
        Assert.Equal(1, capture.StopCount);
        Assert.True(capture.Disposed);
        Assert.Equal(0, h.Backend.TranscribeCalls);
        Assert.Empty(h.Delivery.Delivered);
        Assert.Single(h.Feedback.Notifications);
        Assert.Contains("model", h.Feedback.Notifications[0].Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, h.Cues.StopCount);
    }

    [Fact]
    public async Task Preload_failure_during_transcribing_fails_once_without_duplicate_notification()
    {
        using var h = new Harness();
        var preloadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Backend.OnPreloadAsync = _ => preloadGate.Task;
        h.Backend.OnTranscribeAsync = async (_, _, _) =>
        {
            await preloadGate.Task;
            return "unreachable";
        };
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.3f);
        var stopTask = h.Controller.ToggleAsync();
        await h.Feedback.WaitForStateAsync(DictationSessionState.Transcribing);

        preloadGate.SetException(new TranscriptionModelLoadException("runtime failed"));

        await stopTask;
        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        Assert.Single(h.Feedback.Notifications);
        Assert.Empty(h.Delivery.Delivered);
    }

    [Fact]
    public async Task Transcription_failure_mid_pass_shows_failed_state_notification_and_clears_audio()
    {
        using var h = new Harness();
        h.Backend.OnTranscribeAsync = (_, _, _) => throw new TranscriptionFailedException("engine error");
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.1f, 0.2f);

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        Assert.Single(h.Feedback.Notifications);
        Assert.Contains("transcription failed", h.Feedback.Notifications[0].Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(h.Delivery.Delivered);
        AssertAudioMemoryCleared(h.Backend.LastAudioMemory);
    }

    [Fact]
    public async Task Success_clears_audio_memory_after_transcription()
    {
        using var h = new Harness();
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.5f, -0.25f);

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(new[] { 0.5f, -0.25f }, h.Backend.LastAudioSnapshot);
        AssertAudioMemoryCleared(h.Backend.LastAudioMemory);
    }

    [Fact]
    public async Task Empty_and_whitespace_transcripts_write_nothing_and_return_to_idle()
    {
        foreach (var emptyText in new[] { "", "   \r\n\t " })
        {
            using var h = new Harness();
            h.Backend.OnTranscribeAsync = (_, _, _) => Task.FromResult(emptyText);
            await h.Controller.ToggleAsync();
            h.CaptureFactory.Captures[0].EmitMono16k(0.1f);

            await h.Controller.ToggleAsync();

            Assert.Equal(DictationSessionState.Idle, h.Controller.State);
            Assert.Equal(0, h.Delivery.Calls);
            Assert.Empty(h.Feedback.Notifications);
            Assert.Equal(
                new[] { DictationSessionState.Listening, DictationSessionState.Transcribing, DictationSessionState.Idle },
                h.Feedback.States);
        }
    }

    [Fact]
    public async Task No_captured_audio_stops_with_cue_returns_idle_without_transcribing()
    {
        using var h = new Harness();
        await h.Controller.ToggleAsync();

        await h.Controller.ToggleAsync();

        Assert.Equal(1, h.Cues.StopCount);
        Assert.Equal(0, h.Backend.TranscribeCalls);
        Assert.Equal(0, h.Delivery.Calls);
        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(
            new[] { DictationSessionState.Listening, DictationSessionState.Idle },
            h.Feedback.States);
        Assert.Empty(h.Feedback.Notifications);
    }

    [Fact]
    public async Task Silence_rule_auto_stops_quiet_speech_after_trailing_silence_and_transcribes()
    {
        using var h = new Harness();
        const string transcript = "AUTO_STOP_SECRET_TRANSCRIPT";
        h.Backend.OnTranscribeAsync = (_, _, _) => Task.FromResult(transcript);
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];

        capture.EmitMono16kSine(1600, 0.02, 1000); // 0.1 s quiet speech, RMS ~0.014 > 0.01
        capture.EmitMono16kConstant(16000 * 3, 0f); // 3 s trailing silence crosses default timeout

        await h.Feedback.WaitForStateAsync(DictationSessionState.Idle);

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.Cues.StartCount);
        Assert.Equal(1, h.Cues.StopCount);
        Assert.Equal(1, capture.StopCount);
        Assert.True(capture.Disposed);
        Assert.Equal(1, h.Backend.TranscribeCalls);
        Assert.NotNull(h.Backend.LastAudioSnapshot);
        Assert.Equal(1600 + 16000 * 3, h.Backend.LastAudioSnapshot!.Length);
        Assert.Equal(new[] { transcript }, h.Delivery.Delivered);
        Assert.Equal(
            new[] { DictationSessionState.Listening, DictationSessionState.Transcribing, DictationSessionState.Idle },
            h.Feedback.States);
        Assert.Empty(h.Feedback.Notifications);
        Assert.True(h.Order.IndexOf("capture1.stop") < h.Order.IndexOf("backend.transcribe"));
        Assert.True(h.Log.Contains("auto-stop"));
        AssertNoLineContains(h.Log, transcript);
    }

    [Fact]
    public async Task Silence_rule_auto_stop_disposes_capture_off_the_capture_callback_thread()
    {
        // A real WASAPI capture raises DataAvailable on its capture thread and its Dispose waits
        // for that thread to exit; calling Dispose synchronously inside the callback deadlocks.
        using var h = new Harness();
        h.Backend.OnTranscribeAsync = (_, _, _) => Task.FromResult("auto stop done");
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];
        capture.RejectDisposeOnCallbackThread = true;

        capture.EmitMono16kSine(1600, 0.02, 1000);
        capture.EmitMono16kConstant(16000 * 3, 0f);

        await h.Feedback.WaitForStateAsync(DictationSessionState.Idle, timeoutMs: 2000);

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.True(capture.Disposed);
        Assert.Equal(new[] { "auto stop done" }, h.Delivery.Delivered);
    }

    [Fact]
    public async Task Silence_rule_auto_stop_with_no_speech_skips_transcription_delivery_and_notifications()
    {
        using var h = new Harness();
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];

        capture.EmitMono16kConstant(16000 * 3, 0f);

        await h.Feedback.WaitForStateAsync(DictationSessionState.Idle);

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.Cues.StartCount);
        Assert.Equal(1, h.Cues.StopCount);
        Assert.Equal(1, capture.StopCount);
        Assert.True(capture.Disposed);
        Assert.Equal(0, h.Backend.TranscribeCalls);
        Assert.Equal(0, h.Delivery.Calls);
        Assert.Empty(h.Feedback.Notifications);
        Assert.Equal(
            new[] { DictationSessionState.Listening, DictationSessionState.Idle },
            h.Feedback.States);
        Assert.True(h.Log.Contains("no speech"));
    }

    [Fact]
    public async Task Manual_stop_with_only_silence_skips_transcription_and_insertion()
    {
        using var h = new Harness();
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];
        capture.EmitMono16kConstant(16000, 0f); // 1 s silence: below auto-stop timeout

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.Cues.StopCount);
        Assert.Equal(1, capture.StopCount);
        Assert.True(capture.Disposed);
        Assert.Equal(0, h.Backend.TranscribeCalls);
        Assert.Equal(0, h.Delivery.Calls);
        Assert.Empty(h.Feedback.Notifications);
        Assert.Equal(
            new[] { DictationSessionState.Listening, DictationSessionState.Idle },
            h.Feedback.States);
    }

    [Fact]
    public async Task Timeout_zero_disables_auto_stop_but_manual_toggle_stop_still_transcribes()
    {
        var config = AppConfig.Defaults with { Silence = new SilenceConfig { TimeoutSeconds = 0 } };
        using var h = new Harness(config);
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];

        capture.EmitMono16kConstant(8000, 0.5f); // speech
        capture.EmitMono16kConstant(16000 * 5, 0f); // long silence: must not auto-stop

        Assert.Equal(DictationSessionState.Listening, h.Controller.State);
        Assert.Equal(0, h.Cues.StopCount);
        Assert.Equal(0, capture.StopCount);
        Assert.Equal(0, h.Backend.TranscribeCalls);

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.Cues.StopCount);
        Assert.Equal(1, capture.StopCount);
        Assert.Equal(1, h.Backend.TranscribeCalls);
        Assert.Equal(new[] { "hello world" }, h.Delivery.Delivered);
        Assert.Equal(
            new[] { DictationSessionState.Listening, DictationSessionState.Transcribing, DictationSessionState.Idle },
            h.Feedback.States);
        Assert.Empty(h.Feedback.Notifications);
    }

    [Fact]
    public async Task Silence_settings_are_read_from_config_for_timeout_and_rms_threshold()
    {
        var config = AppConfig.Defaults with
        {
            Silence = new SilenceConfig { TimeoutSeconds = 0.5, RmsThreshold = 0.05 },
        };
        using var h = new Harness(config);
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];

        // RMS ~0.021: above default 0.01 but below configured 0.05 -> treated as silence.
        capture.EmitMono16kSine(8000, 0.03, 1000);

        await h.Feedback.WaitForStateAsync(DictationSessionState.Idle);

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.Cues.StopCount);
        Assert.Equal(1, capture.StopCount);
        Assert.Equal(0, h.Backend.TranscribeCalls);
        Assert.Equal(0, h.Delivery.Calls);
        Assert.Empty(h.Feedback.Notifications);
        Assert.Equal(
            new[] { DictationSessionState.Listening, DictationSessionState.Idle },
            h.Feedback.States);
    }

    [Fact]
    public async Task Silence_rule_resets_between_sessions()
    {
        using var h = new Harness();
        await h.Controller.ToggleAsync();
        var first = h.CaptureFactory.Captures[0];
        first.EmitMono16k(0.5f);
        await h.Controller.ToggleAsync();
        Assert.Equal(1, h.Backend.TranscribeCalls);
        Assert.Equal(1, h.Delivery.Calls);

        await h.Controller.ToggleAsync();
        var second = h.CaptureFactory.Captures[1];
        second.EmitMono16kConstant(16000 * 3, 0f);

        await h.Feedback.WaitForStateAsync(DictationSessionState.Idle);

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.Backend.TranscribeCalls);
        Assert.Equal(1, h.Delivery.Calls);
        Assert.Equal(2, h.Cues.StopCount);
        Assert.Equal(1, second.StopCount);
        Assert.Empty(h.Feedback.Notifications);
        Assert.Equal(
            new[]
            {
                DictationSessionState.Listening, DictationSessionState.Transcribing, DictationSessionState.Idle,
                DictationSessionState.Listening, DictationSessionState.Idle,
            },
            h.Feedback.States);
    }

    [Fact]
    public async Task Silence_rule_auto_stop_works_with_resampled_stereo_capture_format()
    {
        var config = AppConfig.Defaults with
        {
            Silence = new SilenceConfig { TimeoutSeconds = 0.2, RmsThreshold = 0.01 },
        };
        using var h = new Harness(config);
        h.CaptureFactory.Format = new PcmFormat(48000, 2, 32, isFloat: true);
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];

        static byte[] Stereo(float[] mono)
        {
            var bytes = new byte[mono.Length * 2 * sizeof(float)];
            for (var i = 0; i < mono.Length; i++)
            {
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan((i * 2) * sizeof(float)), mono[i]);
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan((i * 2 + 1) * sizeof(float)), mono[i]);
            }

            return bytes;
        }

        void FeedChunked(byte[] bytes)
        {
            const int chunk = 4001;
            for (var offset = 0; offset < bytes.Length; offset += chunk)
                capture.EmitBytes(bytes.AsSpan(offset, Math.Min(chunk, bytes.Length - offset)).ToArray());
        }

        var speech = new float[2400]; // 0.05 s at 48 kHz, quiet sine above threshold
        for (var i = 0; i < speech.Length; i++)
            speech[i] = (float)(0.02 * Math.Sin(2 * Math.PI * 1000 * i / 48000.0));
        FeedChunked(Stereo(speech));
        var silence = new float[9600]; // 0.2 s trailing silence at 48 kHz
        FeedChunked(Stereo(silence));

        await h.Feedback.WaitForStateAsync(DictationSessionState.Idle);

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.Cues.StopCount);
        Assert.Equal(1, capture.StopCount);
        Assert.Equal(1, h.Backend.TranscribeCalls);
        Assert.NotNull(h.Backend.LastAudioSnapshot);
        Assert.InRange(h.Backend.LastAudioSnapshot!.Length, 3900, 4100); // ~0.25 s resampled to 16 kHz
        Assert.Equal(new[] { "hello world" }, h.Delivery.Delivered);
        Assert.Empty(h.Feedback.Notifications);
    }

    [Fact]
    public async Task Cancellation_on_teardown_after_silence_rule_auto_stop_is_not_failure()
    {
        using var h = new Harness();
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Backend.OnTranscribeAsync = async (_, _, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return await gate.Task;
        };
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];
        capture.EmitMono16kConstant(8000, 0.5f);
        capture.EmitMono16kConstant(16000 * 3, 0f);

        await h.Feedback.WaitForStateAsync(DictationSessionState.Transcribing);
        var deadline = Environment.TickCount64 + 2000;
        while (h.Backend.TranscribeCalls == 0 && Environment.TickCount64 < deadline)
            await Task.Delay(5);
        await Task.Delay(15); // let the active transcription task be registered

        await h.Controller.ShutdownAsync();

        Assert.NotEqual(DictationSessionState.Failed, h.Controller.State);
        Assert.DoesNotContain(DictationSessionState.Failed, h.Feedback.States);
        Assert.Empty(h.Feedback.Notifications);
        Assert.Equal(0, h.Delivery.Calls);
        AssertAudioMemoryCleared(h.Backend.LastAudioMemory);
    }

    [Fact]
    public async Task Delivery_failure_shows_failed_state_notification_and_logs_never_leak_transcript()
    {
        using var h = new Harness();
        const string secret = "CONFIDENTIAL_TRANSCRIPT_98765";
        h.Backend.OnTranscribeAsync = (_, _, _) => Task.FromResult(secret);
        h.Delivery.OnDeliver = (_, _) =>
            Task.FromResult(TranscriptDeliveryResult.Failed("could not copy transcript to clipboard (see log)"));
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        Assert.Contains("clipboard", Assert.Single(h.Feedback.Notifications).Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(h.Feedback.Notifications, n => n.Message.Contains(secret, StringComparison.Ordinal));
        AssertNoLineContains(h.Log, secret);
        AssertAudioMemoryCleared(h.Backend.LastAudioMemory);
    }

    [Fact]
    public async Task Success_logs_never_contain_transcript_text()
    {
        using var h = new Harness();
        const string secret = "SECRET_SUCCESS_TRANSCRIPT_123";
        h.Backend.OnTranscribeAsync = (_, _, _) => Task.FromResult(secret);
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);

        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(new[] { secret }, h.Delivery.Delivered);
        AssertNoLineContains(h.Log, secret);
    }

    [Fact]
    public async Task Cancellation_on_teardown_while_transcribing_produces_no_transcript_and_is_not_failure()
    {
        using var h = new Harness();
        h.Backend.OnTranscribeAsync = async (_, _, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return "never";
        };
        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);
        var stopTask = h.Controller.ToggleAsync();
        await h.Feedback.WaitForStateAsync(DictationSessionState.Transcribing);

        await h.Controller.ShutdownAsync();
        await stopTask;

        Assert.NotEqual(DictationSessionState.Failed, h.Controller.State);
        Assert.DoesNotContain(DictationSessionState.Failed, h.Feedback.States);
        Assert.Empty(h.Feedback.Notifications);
        Assert.Equal(0, h.Delivery.Calls);
        AssertAudioMemoryCleared(h.Backend.LastAudioMemory);
    }

    [Fact]
    public async Task Cancellation_on_teardown_while_listening_discards_audio_without_failure()
    {
        using var h = new Harness();
        await h.Controller.ToggleAsync();
        var capture = h.CaptureFactory.Captures[0];
        capture.EmitMono16k(0.2f);

        await h.Controller.ShutdownAsync();

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.NotEqual(DictationSessionState.Failed, h.Controller.State);
        Assert.Empty(h.Feedback.Notifications);
        Assert.Equal(1, capture.StopCount);
        Assert.True(capture.Disposed);
        Assert.Equal(0, h.Backend.TranscribeCalls);
        Assert.Equal(0, h.Delivery.Calls);
    }

    private static void AssertAudioMemoryCleared(ReadOnlyMemory<float> memory)
    {
        Assert.True(MemoryMarshal.TryGetArray(memory, out var segment));
        Assert.NotNull(segment.Array);
        for (var i = segment.Offset; i < segment.Offset + segment.Count; i++)
            Assert.Equal(0f, segment.Array![i]);
    }

    private static void AssertNoLineContains(RecordingLog log, string secret)
    {
        Assert.DoesNotContain(log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }
}
