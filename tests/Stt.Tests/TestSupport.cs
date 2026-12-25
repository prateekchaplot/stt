using System.Buffers.Binary;
using System.Collections.Concurrent;
using Stt.Audio;
using Stt.Backend;
using Stt.Clipboard;
using Stt.Insertion;
using Stt.Sessions;

namespace Stt.Tests;

public sealed class TempDirectory : IDisposable
{
    public string Path { get; }

    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "stt-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

public sealed class RecordingLog : Stt.Logging.IAppLog
{
    private readonly ConcurrentQueue<string> _lines = new();

    public IReadOnlyList<string> Lines => _lines.ToArray();

    public void Info(string message) => _lines.Enqueue("INFO " + message);

    public void Error(string message, Exception? exception = null) =>
        _lines.Enqueue("ERROR " + message + (exception is null ? "" : " | " + exception.GetType().Name + ": " + exception.Message));

    public bool Contains(string fragment) =>
        Lines.Any(line => line.Contains(fragment, StringComparison.OrdinalIgnoreCase));
}

public sealed class FakeFeedback : ISessionFeedback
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

public sealed class FakeSoundCues : ISoundCues
{
    public int StartCount { get; private set; }
    public int StopCount { get; private set; }

    public void PlayStart() => StartCount++;
    public void PlayStop() => StopCount++;
}

public sealed class FakeAudioCapture : IAudioCapture
{
    private readonly Exception? _startException;

    public FakeAudioCapture(PcmFormat? format = null, Exception? startException = null, List<string>? order = null, string name = "capture")
    {
        Format = format ?? new PcmFormat(16000, 1, 32, isFloat: true);
        _startException = startException;
        Order = order ?? new List<string>();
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

public sealed class FakeCaptureFactory : IAudioCaptureFactory
{
    public FakeCaptureFactory(List<string>? order = null)
    {
        Order = order ?? new List<string>();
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

public sealed class FakeBackend : ITranscriptionBackend, IPreloadingTranscriptionBackend
{
    private readonly List<string> _order;

    public FakeBackend(List<string>? order = null)
    {
        _order = order ?? new List<string>();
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

public sealed class FakeDelivery : ITranscriptDelivery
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

public sealed class FakeClipboardWriter : IClipboardWriter
{
    public ClipboardWriteResult Result { get; set; } = new(ClipboardWriteStatus.Success, 1);
    public Func<string, CancellationToken, Task<ClipboardWriteResult>>? OnWrite { get; set; }
    public List<string> Written { get; } = new();
    public int Calls { get; private set; }

    public Task<ClipboardWriteResult> WriteTextAsync(string text, CancellationToken cancellationToken = default)
    {
        Calls++;
        Written.Add(text);
        if (OnWrite is not null)
            return OnWrite(text, cancellationToken);
        return Task.FromResult(Result);
    }
}

public sealed class FakeForegroundWindowProvider : IForegroundWindowProvider
{
    public IntPtr Window { get; set; } = new(0x1234);
    public int Calls { get; private set; }

    public IntPtr GetForegroundWindow()
    {
        Calls++;
        return Window;
    }
}

public sealed class FakeFocusVerifier : IFocusVerifier
{
    public List<IntPtr> Checked { get; } = new();
    public Func<IntPtr, bool>? OnIsFocused { get; set; }

    public bool IsFocused(IntPtr windowHandle)
    {
        Checked.Add(windowHandle);
        return OnIsFocused?.Invoke(windowHandle) ?? true;
    }
}

public sealed class FakeIntegrityLevelChecker : IIntegrityLevelChecker
{
    public HashSet<IntPtr> Elevated { get; } = new();
    public List<IntPtr> Checked { get; } = new();

    public bool IsElevated(IntPtr windowHandle)
    {
        Checked.Add(windowHandle);
        return Elevated.Contains(windowHandle);
    }
}

public sealed class FakeModifierStateProvider : IModifierStateProvider
{
    public List<HeldModifier> Held { get; } = new();

    public IReadOnlyList<HeldModifier> GetHeldModifiers() => Held;
}

public sealed class FakeSendInputWrapper : ISendInputWrapper
{
    public uint? ResultOverride { get; set; }
    public Queue<uint>? Results { get; set; }
    public Action<IReadOnlyList<SyntheticInput>>? OnSend { get; set; }
    public List<IReadOnlyList<SyntheticInput>> Batches { get; } = new();

    public uint Send(IReadOnlyList<SyntheticInput> inputs)
    {
        Batches.Add(inputs.ToArray());
        OnSend?.Invoke(inputs);
        if (Results is { Count: > 0 })
            return Results.Dequeue();
        return ResultOverride ?? (uint)inputs.Count;
    }
}
