using Stt.Clipboard;
using Stt.Insertion;
using Stt.Sessions;

namespace Stt.Tests;

public sealed class InsertionDeliveryTests
{
    private sealed class FakeClipboardWriter : IClipboardWriter
    {
        public ClipboardWriteResult Result { get; set; } = new(ClipboardWriteStatus.Success, 1);
        public List<string> Written { get; } = new();
        public int Calls { get; private set; }

        public Task<ClipboardWriteResult> WriteTextAsync(string text, CancellationToken cancellationToken = default)
        {
            Calls++;
            Written.Add(text);
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeForegroundWindowProvider : IForegroundWindowProvider
    {
        public IntPtr Window { get; set; } = new(0x1234);
        public int Calls { get; private set; }

        public IntPtr GetForegroundWindow()
        {
            Calls++;
            return Window;
        }
    }

    private sealed class FakeFocusVerifier : IFocusVerifier
    {
        public List<IntPtr> Checked { get; } = new();
        public Func<IntPtr, bool>? OnIsFocused { get; set; }

        public bool IsFocused(IntPtr windowHandle)
        {
            Checked.Add(windowHandle);
            return OnIsFocused?.Invoke(windowHandle) ?? true;
        }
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
        public List<IReadOnlyList<SyntheticInput>> Batches { get; } = new();

        public uint Send(IReadOnlyList<SyntheticInput> inputs)
        {
            Batches.Add(inputs.ToArray());
            return ResultOverride ?? (uint)inputs.Count;
        }
    }

    private sealed class Harness
    {
        public FakeClipboardWriter Clipboard { get; } = new();
        public FakeForegroundWindowProvider Foreground { get; } = new();
        public FakeFocusVerifier FocusVerifier { get; } = new();
        public FakeIntegrityLevelChecker Integrity { get; } = new();
        public FakeModifierStateProvider Modifiers { get; } = new();
        public FakeSendInputWrapper SendInput { get; } = new();
        public RecordingLog Log { get; } = new();
        public InsertionTranscriptDelivery Delivery { get; }

        public Harness()
        {
            Delivery = new InsertionTranscriptDelivery(
                Clipboard,
                Foreground,
                FocusVerifier,
                Integrity,
                Modifiers,
                SendInput,
                Log);
        }
    }

    [Fact]
    public async Task Success_captures_focus_writes_clipboard_verifies_and_sends_ctrl_v()
    {
        var h = new Harness();
        const string secret = "  Exact transcript ^_^  ";

        var result = await h.Delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Null(result.FailureCode);
        Assert.Equal(new[] { secret }, h.Clipboard.Written);
        Assert.Equal(1, h.Clipboard.Calls);
        Assert.Equal(1, h.Foreground.Calls);
        Assert.Equal(new[] { new IntPtr(0x1234) }, h.Integrity.Checked);
        Assert.Equal(new[] { new IntPtr(0x1234) }, h.FocusVerifier.Checked);

        var batch = Assert.Single(h.SendInput.Batches);
        Assert.Equal(4, batch.Count);
        Assert.Equal(new SyntheticInput(0, 0x1D, SyntheticInputFlags.ScanCode), batch[0]);
        Assert.Equal(new SyntheticInput(0, 0x2F, SyntheticInputFlags.ScanCode), batch[1]);
        Assert.Equal(new SyntheticInput(0, 0x2F, SyntheticInputFlags.ScanCode | SyntheticInputFlags.KeyUp), batch[2]);
        Assert.Equal(new SyntheticInput(0, 0x1D, SyntheticInputFlags.ScanCode | SyntheticInputFlags.KeyUp), batch[3]);

        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
        Assert.Contains("insertion", h.Log.Lines[0], StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Held_modifiers_are_released_before_ctrl_v()
    {
        var h = new Harness();
        h.Modifiers.Held.AddRange(new[] { HeldModifier.LeftControl, HeldModifier.LeftAlt, HeldModifier.RightWindows });

        var result = await h.Delivery.DeliverAsync("text", CancellationToken.None);

        Assert.True(result.Success);
        var batch = Assert.Single(h.SendInput.Batches);
        Assert.Equal(7, batch.Count);
        Assert.Equal(new SyntheticInput(0xA2, 0, SyntheticInputFlags.KeyUp), batch[0]);
        Assert.Equal(new SyntheticInput(0xA4, 0, SyntheticInputFlags.KeyUp), batch[1]);
        Assert.Equal(
            new SyntheticInput(0x5C, 0, SyntheticInputFlags.KeyUp | SyntheticInputFlags.ExtendedKey),
            batch[2]);
        Assert.Equal(new SyntheticInput(0, 0x1D, SyntheticInputFlags.ScanCode), batch[3]);
        Assert.Equal(new SyntheticInput(0, 0x2F, SyntheticInputFlags.ScanCode), batch[4]);
        Assert.Equal(new SyntheticInput(0, 0x2F, SyntheticInputFlags.ScanCode | SyntheticInputFlags.KeyUp), batch[5]);
        Assert.Equal(new SyntheticInput(0, 0x1D, SyntheticInputFlags.ScanCode | SyntheticInputFlags.KeyUp), batch[6]);
    }

    [Fact]
    public async Task Focus_change_before_injection_fails_to_clipboard_safety_net_without_paste_or_retry()
    {
        var h = new Harness();
        h.FocusVerifier.OnIsFocused = _ => false;
        const string secret = "SECRET_FOCUS_LOST";

        var result = await h.Delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("focus_lost", result.FailureCode);
        Assert.Contains("clipboard", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, result.FailureMessage!);
        Assert.Equal(new[] { secret }, h.Clipboard.Written);
        Assert.Single(h.FocusVerifier.Checked);
        Assert.Empty(h.SendInput.Batches);
        Assert.Single(h.Log.Lines, line => line.Contains("focus_lost", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Elevated_foreground_skips_injection_and_leaves_transcript_on_clipboard()
    {
        var h = new Harness();
        var focus = new IntPtr(0x7777);
        h.Foreground.Window = focus;
        h.Integrity.Elevated.Add(focus);
        const string secret = "SECRET_ELEVATED";

        var result = await h.Delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("elevated_target", result.FailureCode);
        Assert.Contains("clipboard", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new[] { secret }, h.Clipboard.Written);
        Assert.Equal(new[] { focus }, h.Integrity.Checked);
        Assert.Empty(h.FocusVerifier.Checked);
        Assert.Empty(h.SendInput.Batches);
        Assert.Single(h.Log.Lines, line => line.Contains("elevated_target", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Send_input_zero_returns_failure_without_retry_and_keeps_clipboard()
    {
        var h = new Harness();
        h.SendInput.ResultOverride = 0;
        const string secret = "SECRET_SEND_FAILED";

        var result = await h.Delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("send_input_failed", result.FailureCode);
        Assert.Contains("clipboard", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new[] { secret }, h.Clipboard.Written);
        Assert.Single(h.SendInput.Batches); // no auto-retry
        Assert.Equal(4, h.SendInput.Batches[0].Count);
        Assert.Single(h.Log.Lines, line => line.Contains("send_input_failed", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Send_input_partial_count_is_treated_as_failure_without_retry()
    {
        var h = new Harness();
        h.SendInput.ResultOverride = 2;

        var result = await h.Delivery.DeliverAsync("text", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("send_input_failed", result.FailureCode);
        Assert.Single(h.SendInput.Batches);
    }

    [Theory]
    [InlineData(ClipboardWriteStatus.OpenFailed)]
    [InlineData(ClipboardWriteStatus.WriteFailed)]
    [InlineData(ClipboardWriteStatus.VerificationFailed)]
    public async Task Clipboard_write_failure_fails_without_pasting_or_retrying(ClipboardWriteStatus status)
    {
        var h = new Harness { };
        h.Clipboard.Result = new ClipboardWriteResult(status, 3);
        const string secret = "SECRET_CLIPBOARD_FAILED";

        var result = await h.Delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("clipboard_write_failed", result.FailureCode);
        Assert.Contains("clipboard", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, result.FailureMessage!);
        Assert.Equal(1, h.Clipboard.Calls);
        Assert.Empty(h.SendInput.Batches);
        Assert.Contains(h.Log.Lines, line =>
            line.Contains("clipboard_write_failed", StringComparison.Ordinal) &&
            line.Contains(status.ToString(), StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task No_foreground_window_fails_to_clipboard_safety_net()
    {
        var h = new Harness();
        h.Foreground.Window = IntPtr.Zero;

        var result = await h.Delivery.DeliverAsync("text", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("no_foreground_window", result.FailureCode);
        Assert.Contains("clipboard", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new[] { "text" }, h.Clipboard.Written);
        Assert.Empty(h.SendInput.Batches);
    }

    [Fact]
    public async Task Pre_cancelled_token_throws_and_touches_no_insertion_state()
    {
        var h = new Harness();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => h.Delivery.DeliverAsync("text", cts.Token));

        Assert.Equal(0, h.Foreground.Calls);
        Assert.Equal(0, h.Clipboard.Calls);
        Assert.Empty(h.SendInput.Batches);
    }

    [Fact]
    public void Source_never_references_SetForegroundWindow()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "Stt")))
            directory = directory.Parent;
        Assert.NotNull(directory);

        var sourceRoot = Path.Combine(directory!.FullName, "src", "Stt");
        foreach (var file in Directory.GetFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
        {
            var content = File.ReadAllText(file);
            Assert.DoesNotContain("SetForegroundWindow", content, StringComparison.Ordinal);
        }
    }
}
