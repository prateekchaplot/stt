using System.Buffers.Binary;
using Stt.Audio;
using Stt.Backend;
using Stt.Clipboard;
using Stt.Config;
using Stt.Insertion;
using Stt.Sessions;

namespace Stt.Tests;

public sealed class AutomaticInsertionSessionTests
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
    }

    private sealed class FakeSoundCues : ISoundCues
    {
        public void PlayStart()
        {
        }

        public void PlayStop()
        {
        }
    }

    private sealed class FakeAudioCapture : IAudioCapture
    {
        public PcmFormat Format { get; } = new(16000, 1, 32, isFloat: true);
        public bool Started { get; private set; }
        public event Action<ReadOnlyMemory<byte>>? DataAvailable;
        public event Action<Exception>? CaptureFailed;

        public void Start() => Started = true;

        public void Stop() => Started = false;

        public void EmitMono16k(params float[] samples)
        {
            var bytes = new byte[samples.Length * sizeof(float)];
            for (var i = 0; i < samples.Length; i++)
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * sizeof(float)), samples[i]);
            if (Started)
                DataAvailable?.Invoke(bytes);
            _ = CaptureFailed;
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeCaptureFactory : IAudioCaptureFactory
    {
        public List<FakeAudioCapture> Captures { get; } = new();
        public int CreateCount => Captures.Count;

        public IAudioCapture CreateDefault()
        {
            var capture = new FakeAudioCapture();
            Captures.Add(capture);
            return capture;
        }
    }

    private sealed class FakeBackend : ITranscriptionBackend
    {
        public Func<CancellationToken, Task<string>>? OnTranscribeAsync { get; set; }
        public int TranscribeCalls { get; private set; }

        public Task<string> TranscribeAsync(
            ReadOnlyMemory<float> audio,
            string? vocabularyBias,
            CancellationToken cancellationToken)
        {
            TranscribeCalls++;
            return OnTranscribeAsync?.Invoke(cancellationToken) ?? Task.FromResult("transcript");
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeClipboardWriter : IClipboardWriter
    {
        public Func<string, CancellationToken, Task<ClipboardWriteResult>>? OnWrite { get; set; }
        public List<string> Written { get; } = new();
        public int Calls { get; private set; }

        public Task<ClipboardWriteResult> WriteTextAsync(string text, CancellationToken cancellationToken = default)
        {
            Calls++;
            Written.Add(text);
            return OnWrite?.Invoke(text, cancellationToken) ??
                   Task.FromResult(new ClipboardWriteResult(ClipboardWriteStatus.Success, 1));
        }
    }

    private sealed class FakeForegroundWindowProvider : IForegroundWindowProvider
    {
        public IntPtr Window { get; set; } = new(0x1001);

        public IntPtr GetForegroundWindow() => Window;
    }

    private sealed class FakeIntegrityLevelChecker : IIntegrityLevelChecker
    {
        public HashSet<IntPtr> Elevated { get; } = new();
        public List<IntPtr> Checked { get; } = new();

        public bool IsElevated(IntPtr windowHandle)
        {
            Checked.Add(windowHandle);
            return Elevated.Contains(windowHandle);
        }
    }

    private sealed class FakeModifierStateProvider : IModifierStateProvider
    {
        public List<HeldModifier> Held { get; } = new();

        public IReadOnlyList<HeldModifier> GetHeldModifiers() => Held;
    }

    private sealed class FakeSendInputWrapper : ISendInputWrapper
    {
        public uint? ResultOverride { get; set; }
        public Action<IReadOnlyList<SyntheticInput>>? OnSend { get; set; }
        public List<IReadOnlyList<SyntheticInput>> Batches { get; } = new();

        public uint Send(IReadOnlyList<SyntheticInput> inputs)
        {
            Batches.Add(inputs.ToArray());
            OnSend?.Invoke(inputs);
            return ResultOverride ?? (uint)inputs.Count;
        }
    }

    private sealed class Harness : IDisposable
    {
        public FakeFeedback Feedback { get; } = new();
        public FakeCaptureFactory CaptureFactory { get; } = new();
        public FakeBackend Backend { get; } = new();
        public FakeClipboardWriter Clipboard { get; } = new();
        public FakeForegroundWindowProvider Foreground { get; } = new();
        public FakeIntegrityLevelChecker Integrity { get; } = new();
        public FakeModifierStateProvider Modifiers { get; } = new();
        public FakeSendInputWrapper SendInput { get; } = new();
        public RecordingLog Log { get; } = new();
        public DictationController Controller { get; }

        public Harness()
        {
            var delivery = new InsertionTranscriptDelivery(
                Clipboard,
                Foreground,
                new ForegroundFocusVerifier(Foreground),
                Integrity,
                Modifiers,
                SendInput,
                Log);
            Controller = new DictationController(
                AppConfig.Defaults,
                Backend,
                CaptureFactory,
                delivery,
                Feedback,
                new FakeSoundCues(),
                Log);
        }

        public void Dispose() => Controller.Dispose();
    }

    [Fact]
    public async Task Switching_apps_during_session_inserts_into_focus_at_insertion_time()
    {
        using var h = new Harness();
        const string secret = "SWITCHED_APP_SECRET_TRANSCRIPT";
        var appA = new IntPtr(0x1001);
        var appB = new IntPtr(0x2002);
        h.Foreground.Window = appA;
        h.Backend.OnTranscribeAsync = async _ =>
        {
            h.Foreground.Window = appB; // user switches apps during Batch Transcription
            await Task.Yield();
            return secret;
        };

        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);
        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(new[] { secret }, h.Clipboard.Written);
        Assert.Equal(new[] { appB }, h.Integrity.Checked);
        var batch = Assert.Single(h.SendInput.Batches);
        Assert.Equal(4, batch.Count);
        Assert.Equal(
            new[]
            {
                DictationSessionState.Listening,
                DictationSessionState.Transcribing,
                DictationSessionState.Idle,
            },
            h.Feedback.States);
        Assert.Empty(h.Feedback.Notifications);
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Insertion_failure_sets_failed_tray_notification_clipboard_and_no_retry_then_toggle_rearms()
    {
        using var h = new Harness();
        const string secret = "FAILED_INSERTION_SECRET";
        h.Backend.OnTranscribeAsync = _ => Task.FromResult(secret);
        h.SendInput.ResultOverride = 0;

        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);
        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        Assert.Equal(new[] { secret }, h.Clipboard.Written);
        Assert.Single(h.SendInput.Batches); // no auto-retry
        Assert.Equal(
            new[]
            {
                DictationSessionState.Listening,
                DictationSessionState.Transcribing,
                DictationSessionState.Failed,
            },
            h.Feedback.States);
        var notification = Assert.Single(h.Feedback.Notifications);
        Assert.Contains("clipboard", notification.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, notification.Message, StringComparison.Ordinal);
        Assert.Contains(h.Log.Lines, line => line.Contains("send_input_failed", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));

        await h.Controller.ToggleAsync(); // re-arm only
        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(1, h.CaptureFactory.CreateCount);

        await h.Controller.ToggleAsync(); // fresh session
        Assert.Equal(DictationSessionState.Listening, h.Controller.State);
        Assert.Equal(2, h.CaptureFactory.CreateCount);
    }

    [Fact]
    public async Task Focus_change_during_insertion_fails_with_clipboard_notification_and_no_paste()
    {
        using var h = new Harness();
        const string secret = "FOCUS_CHANGED_SECRET";
        var appA = new IntPtr(0x1001);
        h.Foreground.Window = appA;
        h.Backend.OnTranscribeAsync = _ => Task.FromResult(secret);
        h.Clipboard.OnWrite = (_, _) =>
        {
            h.Foreground.Window = new IntPtr(0x3003); // focus changes while clipboard write is in flight
            return Task.FromResult(new ClipboardWriteResult(ClipboardWriteStatus.Success, 1));
        };

        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);
        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        Assert.Equal(new[] { secret }, h.Clipboard.Written);
        Assert.Empty(h.SendInput.Batches);
        var notification = Assert.Single(h.Feedback.Notifications);
        Assert.Contains("clipboard", notification.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(h.Log.Lines, line => line.Contains("focus_lost", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Forced_clipboard_contention_triggers_typing_fallback_and_types_into_focus_app()
    {
        using var h = new Harness();
        const string secret = "CONTENTION_SECRET_é_\U0001F600_text_long_enough_for_two_chunks";
        var focus = new IntPtr(0x1001);
        h.Foreground.Window = focus;
        h.Backend.OnTranscribeAsync = _ => Task.FromResult(secret);
        h.Clipboard.OnWrite = (_, _) =>
            Task.FromResult(new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5));

        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);
        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Equal(new[] { secret }, h.Clipboard.Written);
        Assert.Equal(1, h.Clipboard.Calls);
        Assert.Empty(h.Feedback.Notifications);
        Assert.NotEmpty(h.SendInput.Batches);
        Assert.DoesNotContain(h.SendInput.Batches.SelectMany(batch => batch), input =>
            input.Flags.HasFlag(SyntheticInputFlags.ScanCode));

        var typed = new string(h.SendInput.Batches
            .SelectMany(batch => batch)
            .Where(input => !input.IsKeyUp)
            .Select(input => (char)input.ScanCode)
            .ToArray());
        Assert.Equal(secret, typed);
        Assert.Contains(h.Log.Lines, line => line.Contains("clipboard_write_failed", StringComparison.Ordinal));
        Assert.Contains(h.Log.Lines, line => line.Contains("unicode_typing", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Simulated_focus_loss_during_typing_fallback_aborts_with_partial_text_warning()
    {
        using var h = new Harness();
        const string secret = "FOCUS_LOSS_TYPING_SECRET_LONGER_THAN_ONE_CHUNK";
        var focus = new IntPtr(0x1001);
        h.Foreground.Window = focus;
        h.Backend.OnTranscribeAsync = _ => Task.FromResult(secret);
        h.Clipboard.OnWrite = (_, _) =>
            Task.FromResult(new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5));
        h.SendInput.OnSend = _ =>
        {
            if (h.SendInput.Batches.Count == 1)
                h.Foreground.Window = new IntPtr(0x9999); // focus changes after the first typed chunk
        };

        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);
        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        Assert.Single(h.SendInput.Batches); // aborted after first chunk, no retry
        Assert.Equal(32, h.SendInput.Batches[0].Count);
        var notification = Assert.Single(h.Feedback.Notifications);
        Assert.Contains("partial", notification.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("on the clipboard", notification.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, notification.Message, StringComparison.Ordinal);
        Assert.Contains(h.Log.Lines, line => line.Contains("focus_lost", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Typing_fallback_send_failure_sets_failed_without_claiming_text_on_clipboard()
    {
        using var h = new Harness();
        const string secret = "TYPING_SEND_FAILED_SECRET";
        h.Backend.OnTranscribeAsync = _ => Task.FromResult(secret);
        h.Clipboard.OnWrite = (_, _) =>
            Task.FromResult(new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5));
        h.SendInput.ResultOverride = 0;

        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);
        await h.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Failed, h.Controller.State);
        var notification = Assert.Single(h.Feedback.Notifications);
        Assert.DoesNotContain("on the clipboard", notification.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("clipboard", notification.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, notification.Message, StringComparison.Ordinal);
        Assert.Single(h.SendInput.Batches);
        Assert.Contains(h.Log.Lines, line => line.Contains("send_input_failed", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Toggle_during_insertion_is_ignored_and_rearms_after_insertion_completes()
    {
        using var h = new Harness();
        var writeStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseWrite = new TaskCompletionSource<ClipboardWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Clipboard.OnWrite = (_, _) =>
        {
            writeStarted.TrySetResult();
            return releaseWrite.Task;
        };

        await h.Controller.ToggleAsync();
        h.CaptureFactory.Captures[0].EmitMono16k(0.2f);
        var stopTask = h.Controller.ToggleAsync();
        await h.Feedback.WaitForStateAsync(DictationSessionState.Transcribing);
        await writeStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await h.Controller.ToggleAsync(); // ignored: insertion still in progress, busy tray state

        Assert.Equal(DictationSessionState.Transcribing, h.Controller.State);
        Assert.Equal(1, h.CaptureFactory.CreateCount);
        Assert.Equal(
            new[] { DictationSessionState.Listening, DictationSessionState.Transcribing },
            h.Feedback.States);

        releaseWrite.SetResult(new ClipboardWriteResult(ClipboardWriteStatus.Success, 1));
        await stopTask;

        Assert.Equal(DictationSessionState.Idle, h.Controller.State);
        Assert.Single(h.SendInput.Batches);
        Assert.DoesNotContain(DictationSessionState.Failed, h.Feedback.States);

        await h.Controller.ToggleAsync(); // re-armed after Insertion completes
        Assert.Equal(DictationSessionState.Listening, h.Controller.State);
        Assert.Equal(2, h.CaptureFactory.CreateCount);
    }
}
