using System.Runtime.InteropServices;
using Stt.Clipboard;

namespace Stt.Tests;

public sealed class ClipboardWriterTests
{
    private sealed class FakeClipboardNative : IClipboardNative
    {
        private readonly List<IntPtr> _allocations = new();

        public int FailOpenCount { get; set; }
        public bool FailAlloc { get; set; }
        public bool FailSet { get; set; }
        public bool FailEmpty { get; set; }
        public bool AdvanceSequence { get; set; } = true;

        public int OpenCalls { get; private set; }
        public int CloseCalls { get; private set; }
        public bool IsOpen { get; private set; }
        public bool EmptyCalled { get; private set; }
        public int SetCalls { get; private set; }
        public int FreeCalls { get; private set; }
        public uint LastFormat { get; private set; }
        public string? ClipboardText { get; private set; }
        public bool? LastEmptyFailed { get; private set; }
        public int UnlockCalls { get; private set; }
        private uint _sequence = 100;
        private int _setSucceeded;

        public bool OpenClipboard(IntPtr hWndNewOwner)
        {
            OpenCalls++;
            if (OpenCalls <= FailOpenCount)
                return false;
            IsOpen = true;
            return true;
        }

        public bool CloseClipboard()
        {
            CloseCalls++;
            IsOpen = false;
            return true;
        }

        public bool EmptyClipboard()
        {
            EmptyCalled = true;
            LastEmptyFailed = FailEmpty;
            if (FailEmpty)
                return false;
            if (AdvanceSequence)
                _sequence++;
            return true;
        }

        public IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes)
        {
            if (FailAlloc)
                return IntPtr.Zero;
            var pointer = Marshal.AllocHGlobal((int)dwBytes.ToUInt64());
            _allocations.Add(pointer);
            return pointer;
        }

        public IntPtr GlobalLock(IntPtr hMem) => hMem;

        public bool GlobalUnlock(IntPtr hMem)
        {
            UnlockCalls++;
            return true;
        }

        public IntPtr GlobalFree(IntPtr hMem)
        {
            FreeCalls++;
            Free(hMem);
            return IntPtr.Zero;
        }

        public IntPtr SetClipboardData(uint uFormat, IntPtr hMem)
        {
            SetCalls++;
            LastFormat = uFormat;
            if (FailSet)
                return IntPtr.Zero;
            ClipboardText = Marshal.PtrToStringUni(hMem);
            if (AdvanceSequence)
                _sequence++;
            Interlocked.Exchange(ref _setSucceeded, 1);
            Free(hMem);
            return hMem;
        }

        public uint GetClipboardSequenceNumber() => _sequence;

        public int SetSucceeded => _setSucceeded;

        private void Free(IntPtr pointer)
        {
            if (_allocations.Remove(pointer))
                Marshal.FreeHGlobal(pointer);
        }

        ~FakeClipboardNative()
        {
            foreach (var pointer in _allocations)
                Marshal.FreeHGlobal(pointer);
        }
    }

    private static (WindowsClipboardWriter Writer, FakeClipboardNative Native, RecordingLog Log, List<TimeSpan> Delays) Create()
    {
        var native = new FakeClipboardNative();
        var log = new RecordingLog();
        var delays = new List<TimeSpan>();
        var writer = new WindowsClipboardWriter(
            native,
            log,
            (delay, _) =>
            {
                delays.Add(delay);
                return Task.CompletedTask;
            });
        return (writer, native, log, delays);
    }

    [Fact]
    public async Task Writes_exact_unicode_text_as_cf_unicodetext_without_save_or_restore()
    {
        var (writer, native, _, _) = Create();
        const string text = "Hello, world! é \U0001F600\r\nsecond line";

        var result = await writer.WriteTextAsync(text, CancellationToken.None);

        Assert.Equal(ClipboardWriteStatus.Success, result.Status);
        Assert.Equal(1, result.Attempts);
        Assert.Equal(13u, native.LastFormat); // CF_UNICODETEXT
        Assert.Equal(text, native.ClipboardText);
        Assert.True(native.EmptyCalled);
        Assert.Equal(1, native.CloseCalls);
        Assert.False(native.IsOpen);
        Assert.Equal(1, native.UnlockCalls);
        Assert.Equal(0, native.FreeCalls); // ownership transferred to the clipboard
    }

    [Fact]
    public async Task Open_clipboard_retries_with_growing_backoff_and_succeeds()
    {
        var (writer, native, _, delays) = Create();
        native.FailOpenCount = 2;

        var result = await writer.WriteTextAsync("text", CancellationToken.None);

        Assert.Equal(ClipboardWriteStatus.Success, result.Status);
        Assert.Equal(3, result.Attempts);
        Assert.Equal(3, native.OpenCalls);
        Assert.Equal(2, delays.Count);
        Assert.All(delays, d => Assert.True(d > TimeSpan.Zero));
        for (var i = 1; i < delays.Count; i++)
            Assert.True(delays[i] > delays[i - 1], $"Expected growing backoff: {delays[i - 1]} -> {delays[i]}");
        Assert.Equal(1, native.CloseCalls);
    }

    [Fact]
    public async Task Open_clipboard_exhaustion_returns_open_failed_without_writing()
    {
        var (writer, native, log, delays) = Create();
        native.FailOpenCount = 100;
        var secret = "SECRET_CLIPBOARD_TEXT";

        var result = await writer.WriteTextAsync(secret, CancellationToken.None);

        Assert.Equal(ClipboardWriteStatus.OpenFailed, result.Status);
        Assert.True(result.Attempts > 1);
        Assert.Equal(result.Attempts, native.OpenCalls);
        Assert.Equal(result.Attempts - 1, delays.Count);
        Assert.Equal(0, native.SetCalls);
        Assert.Equal(0, native.CloseCalls);
        Assert.Null(native.ClipboardText);
        Assert.DoesNotContain(log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Set_clipboard_data_failure_frees_memory_and_returns_write_failed()
    {
        var (writer, native, _, _) = Create();
        native.FailSet = true;

        var result = await writer.WriteTextAsync("payload", CancellationToken.None);

        Assert.Equal(ClipboardWriteStatus.WriteFailed, result.Status);
        Assert.Equal(1, result.Attempts);
        Assert.Equal(1, native.SetCalls);
        Assert.Equal(1, native.FreeCalls);
        Assert.Equal(1, native.CloseCalls);
        Assert.False(native.IsOpen);
        Assert.Null(native.ClipboardText);
    }

    [Fact]
    public async Task Global_alloc_failure_returns_write_failed_and_closes_clipboard()
    {
        var (writer, native, _, _) = Create();
        native.FailAlloc = true;

        var result = await writer.WriteTextAsync("payload", CancellationToken.None);

        Assert.Equal(ClipboardWriteStatus.WriteFailed, result.Status);
        Assert.Equal(0, native.SetCalls);
        Assert.Equal(1, native.CloseCalls);
        Assert.False(native.IsOpen);
    }

    [Fact]
    public async Task Empty_clipboard_failure_returns_write_failed_and_closes_clipboard()
    {
        var (writer, native, _, _) = Create();
        native.FailEmpty = true;

        var result = await writer.WriteTextAsync("payload", CancellationToken.None);

        Assert.Equal(ClipboardWriteStatus.WriteFailed, result.Status);
        Assert.Equal(0, native.SetCalls);
        Assert.Equal(1, native.CloseCalls);
        Assert.False(native.IsOpen);
    }

    [Fact]
    public async Task Unchanged_sequence_number_returns_verification_failed()
    {
        var (writer, native, log, _) = Create();
        native.AdvanceSequence = false;
        var secret = "SECRET_UNVERIFIED_TEXT";

        var result = await writer.WriteTextAsync(secret, CancellationToken.None);

        Assert.Equal(ClipboardWriteStatus.VerificationFailed, result.Status);
        Assert.Equal(1, result.Attempts);
        Assert.Equal(1, native.CloseCalls);
        Assert.False(native.IsOpen);
        Assert.DoesNotContain(log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pre_cancelled_token_throws_and_touches_no_clipboard_state()
    {
        var (writer, native, _, _) = Create();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => writer.WriteTextAsync("x", cts.Token));

        Assert.Equal(0, native.OpenCalls);
        Assert.Equal(0, native.SetCalls);
    }

    [Fact]
    public async Task Success_log_does_not_contain_transcript_text()
    {
        var (writer, _, log, _) = Create();
        const string secret = "TOP_SECRET_TRANSCRIPT_42";

        var result = await writer.WriteTextAsync(secret, CancellationToken.None);

        Assert.Equal(ClipboardWriteStatus.Success, result.Status);
        Assert.DoesNotContain(log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }
}
