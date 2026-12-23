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
        public Queue<uint>? Results { get; set; }
        public List<IReadOnlyList<SyntheticInput>> Batches { get; } = new();

        public uint Send(IReadOnlyList<SyntheticInput> inputs)
        {
            Batches.Add(inputs.ToArray());
            if (Results is { Count: > 0 })
                return Results.Dequeue();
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
    public async Task Clipboard_write_failure_falls_back_to_unicode_typing(ClipboardWriteStatus status)
    {
        var h = new Harness();
        h.Clipboard.Result = new ClipboardWriteResult(status, 5);
        const string secret = "Hi!";

        var result = await h.Delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Null(result.FailureCode);
        Assert.Equal(1, h.Clipboard.Calls);
        Assert.Equal(new[] { secret }, h.Clipboard.Written);

        var batch = Assert.Single(h.SendInput.Batches);
        Assert.Equal(
            new[]
            {
                new SyntheticInput(0, (ushort)'H', SyntheticInputFlags.Unicode),
                new SyntheticInput(0, (ushort)'H', SyntheticInputFlags.Unicode | SyntheticInputFlags.KeyUp),
                new SyntheticInput(0, (ushort)'i', SyntheticInputFlags.Unicode),
                new SyntheticInput(0, (ushort)'i', SyntheticInputFlags.Unicode | SyntheticInputFlags.KeyUp),
                new SyntheticInput(0, (ushort)'!', SyntheticInputFlags.Unicode),
                new SyntheticInput(0, (ushort)'!', SyntheticInputFlags.Unicode | SyntheticInputFlags.KeyUp),
            },
            batch);
        Assert.Contains(h.Log.Lines, line =>
            line.Contains("clipboard_write_failed", StringComparison.Ordinal) &&
            line.Contains(status.ToString(), StringComparison.Ordinal));
        Assert.Contains(h.Log.Lines, line => line.Contains("unicode_typing", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Typing_fallback_sends_unicode_inputs_in_chunks_of_about_32_without_length_cap()
    {
        var h = new Harness();
        h.Clipboard.Result = new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5);
        var text = new string('a', 16) + new string('b', 17) + new string('c', 100);
        Assert.Equal(133, text.Length);

        var result = await h.Delivery.DeliverAsync(text, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(9, h.SendInput.Batches.Count);
        Assert.All(h.SendInput.Batches, batch => Assert.InRange(batch.Count, 1, 32));
        Assert.All(h.SendInput.Batches.Take(8), batch => Assert.Equal(32, batch.Count));
        Assert.Equal(10, h.SendInput.Batches[^1].Count);
        Assert.Equal(266, h.SendInput.Batches.Sum(batch => batch.Count));

        var typedText = new string(h.SendInput.Batches
            .SelectMany(batch => batch)
            .Where(input => !input.IsKeyUp)
            .Select(input => (char)input.ScanCode)
            .ToArray());
        Assert.Equal(text, typedText);
        Assert.DoesNotContain(h.SendInput.Batches.SelectMany(batch => batch), input =>
            input.Flags.HasFlag(SyntheticInputFlags.ScanCode));
    }

    [Fact]
    public async Task Surrogate_pair_is_two_consecutive_key_downs_with_no_key_up_between_and_is_not_split_across_chunks()
    {
        var h = new Harness();
        h.Clipboard.Result = new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5);
        const string emoji = "\U0001F600";
        var text = new string('x', 15) + emoji + "yz";

        var result = await h.Delivery.DeliverAsync(text, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(2, h.SendInput.Batches.Count);
        Assert.Equal(30, h.SendInput.Batches[0].Count);
        Assert.Equal(8, h.SendInput.Batches[1].Count);

        var emojiBatch = h.SendInput.Batches[1];
        var high = emoji[0];
        var low = emoji[1];
        Assert.Equal(new SyntheticInput(0, high, SyntheticInputFlags.Unicode), emojiBatch[0]);
        Assert.Equal(new SyntheticInput(0, low, SyntheticInputFlags.Unicode), emojiBatch[1]);
        Assert.False(emojiBatch[0].IsKeyUp);
        Assert.False(emojiBatch[1].IsKeyUp);
        Assert.Equal(4, emojiBatch.Count(input => input.ScanCode == high || input.ScanCode == low));
        Assert.Equal(2, emojiBatch.Count(input => input.IsKeyUp && (input.ScanCode == high || input.ScanCode == low)));

        var typedText = new string(h.SendInput.Batches
            .SelectMany(batch => batch)
            .Where(input => !input.IsKeyUp)
            .Select(input => (char)input.ScanCode)
            .ToArray());
        Assert.Equal(text, typedText);
    }

    [Fact]
    public async Task Held_modifiers_are_released_before_typing_fallback()
    {
        var h = new Harness();
        h.Clipboard.Result = new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5);
        h.Modifiers.Held.AddRange(new[] { HeldModifier.LeftControl, HeldModifier.RightWindows });

        var result = await h.Delivery.DeliverAsync("ab", CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(2, h.SendInput.Batches.Count);
        Assert.Equal(
            new[]
            {
                new SyntheticInput(0xA2, 0, SyntheticInputFlags.KeyUp),
                new SyntheticInput(0x5C, 0, SyntheticInputFlags.KeyUp | SyntheticInputFlags.ExtendedKey),
            },
            h.SendInput.Batches[0]);
        Assert.Equal(
            new[]
            {
                new SyntheticInput(0, (ushort)'a', SyntheticInputFlags.Unicode),
                new SyntheticInput(0, (ushort)'a', SyntheticInputFlags.Unicode | SyntheticInputFlags.KeyUp),
                new SyntheticInput(0, (ushort)'b', SyntheticInputFlags.Unicode),
                new SyntheticInput(0, (ushort)'b', SyntheticInputFlags.Unicode | SyntheticInputFlags.KeyUp),
            },
            h.SendInput.Batches[1]);
    }

    [Fact]
    public async Task Typing_fallback_rechecks_focus_and_aborts_mid_typing_with_partial_text_warning()
    {
        var h = new Harness();
        h.Clipboard.Result = new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5);
        var focus = new IntPtr(0x1234);
        var checks = 0;
        h.FocusVerifier.OnIsFocused = handle =>
        {
            Assert.Equal(focus, handle);
            checks++;
            return checks == 1;
        };
        const string secret = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

        var result = await h.Delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("focus_lost", result.FailureCode);
        Assert.Contains("partial", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, result.FailureMessage!);
        Assert.Equal(2, h.FocusVerifier.Checked.Count);
        Assert.Single(h.SendInput.Batches); // first chunk only; no retry
        Assert.Equal(32, h.SendInput.Batches[0].Count);
        Assert.Contains(h.Log.Lines, line => line.Contains("focus_lost", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Typing_fallback_verifies_focus_before_typing_and_sends_nothing_when_focus_changed()
    {
        var h = new Harness();
        h.Clipboard.Result = new ClipboardWriteResult(ClipboardWriteStatus.VerificationFailed, 1);
        h.FocusVerifier.OnIsFocused = _ => false;

        var result = await h.Delivery.DeliverAsync("text", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("focus_lost", result.FailureCode);
        Assert.Contains("partial", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new[] { new IntPtr(0x1234) }, h.FocusVerifier.Checked);
        Assert.Empty(h.SendInput.Batches);
        Assert.DoesNotContain("clipboard", result.FailureMessage!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Typing_fallback_fails_without_claiming_clipboard_when_no_foreground_window()
    {
        var h = new Harness();
        h.Foreground.Window = IntPtr.Zero;
        h.Clipboard.Result = new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5);
        const string secret = "SECRET_NO_FOREGROUND";

        var result = await h.Delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("no_foreground_window", result.FailureCode);
        Assert.DoesNotContain("clipboard", result.FailureMessage!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, result.FailureMessage!);
        Assert.Empty(h.SendInput.Batches);
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Typing_fallback_skips_injection_for_elevated_target_without_claiming_clipboard()
    {
        var h = new Harness();
        var focus = new IntPtr(0x7777);
        h.Foreground.Window = focus;
        h.Integrity.Elevated.Add(focus);
        h.Clipboard.Result = new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5);

        var result = await h.Delivery.DeliverAsync("SECRET_ELEVATED_TYPING", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("elevated_target", result.FailureCode);
        Assert.DoesNotContain("clipboard", result.FailureMessage!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new[] { focus }, h.Integrity.Checked);
        Assert.Empty(h.FocusVerifier.Checked);
        Assert.Empty(h.SendInput.Batches);
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains("SECRET_ELEVATED_TYPING", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Typing_fallback_send_failure_stops_chunks_without_retry_or_clipboard_claim()
    {
        var h = new Harness();
        h.Clipboard.Result = new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5);
        h.SendInput.Results = new Queue<uint>(new uint[] { 32, 0 });
        var secret = new string('x', 60);

        var result = await h.Delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("send_input_failed", result.FailureCode);
        Assert.Contains("partial", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("clipboard", result.FailureMessage!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, result.FailureMessage!);
        Assert.Equal(2, h.SendInput.Batches.Count); // 2 chunks attempted; failed chunk not retried, 3rd not sent
        Assert.Contains(h.Log.Lines, line => line.Contains("send_input_failed", StringComparison.Ordinal));
        Assert.DoesNotContain(h.Log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Typing_fallback_modifier_release_send_failure_aborts_before_typing()
    {
        var h = new Harness();
        h.Clipboard.Result = new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, 5);
        h.Modifiers.Held.Add(HeldModifier.LeftAlt);
        h.SendInput.ResultOverride = 0;

        var result = await h.Delivery.DeliverAsync("text", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("send_input_failed", result.FailureCode);
        Assert.Single(h.SendInput.Batches);
        Assert.Equal(new SyntheticInput(0xA4, 0, SyntheticInputFlags.KeyUp), h.SendInput.Batches[0][0]);
        Assert.Single(h.SendInput.Batches[0]);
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
