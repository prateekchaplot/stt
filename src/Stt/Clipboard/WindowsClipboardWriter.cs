using System.Runtime.InteropServices;
using System.Text;
using Stt.Logging;

namespace Stt.Clipboard;

/// <summary>
/// Writes CF_UNICODETEXT with OpenClipboard retry/backoff and GetClipboardSequenceNumber
/// verification. No save/restore of prior clipboard contents; the transcript stays on the clipboard.
/// </summary>
public sealed class WindowsClipboardWriter : IClipboardWriter
{
    public const int DefaultMaxOpenAttempts = 5;
    public static readonly TimeSpan DefaultInitialBackoff = TimeSpan.FromMilliseconds(10);
    public static readonly TimeSpan DefaultMaxBackoff = TimeSpan.FromMilliseconds(200);

    private readonly IClipboardNative _native;
    private readonly IAppLog _log;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly int _maxOpenAttempts;
    private readonly TimeSpan _initialBackoff;
    private readonly TimeSpan _maxBackoff;

    public WindowsClipboardWriter(
        IClipboardNative native,
        IAppLog log,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        int maxOpenAttempts = DefaultMaxOpenAttempts,
        TimeSpan? initialBackoff = null,
        TimeSpan? maxBackoff = null)
    {
        _native = native ?? throw new ArgumentNullException(nameof(native));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _delay = delay ?? Task.Delay;
        if (maxOpenAttempts < 1)
            throw new ArgumentOutOfRangeException(nameof(maxOpenAttempts));
        _maxOpenAttempts = maxOpenAttempts;
        _initialBackoff = initialBackoff ?? DefaultInitialBackoff;
        _maxBackoff = maxBackoff ?? DefaultMaxBackoff;
    }

    public async Task<ClipboardWriteResult> WriteTextAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();

        var backoff = _initialBackoff;
        for (var attempt = 1; attempt <= _maxOpenAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_native.OpenClipboard(IntPtr.Zero))
            {
                var writeResult = WriteOpened(text);
                return writeResult with { Attempts = attempt };
            }

            if (attempt == _maxOpenAttempts)
            {
                _log.Info($"clipboard: OpenClipboard failed after {_maxOpenAttempts} attempts");
                return new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, attempt);
            }

            await _delay(backoff, cancellationToken);
            backoff = TimeSpan.FromMilliseconds(Math.Min(_maxBackoff.TotalMilliseconds, backoff.TotalMilliseconds * 2));
        }

        return new ClipboardWriteResult(ClipboardWriteStatus.OpenFailed, _maxOpenAttempts);
    }

    private ClipboardWriteResult WriteOpened(string text)
    {
        uint sequenceBefore;
        uint sequenceAfter;
        ClipboardWriteStatus status;
        try
        {
            sequenceBefore = _native.GetClipboardSequenceNumber();
            if (!_native.EmptyClipboard())
            {
                _log.Info("clipboard: EmptyClipboard failed");
                return new ClipboardWriteResult(ClipboardWriteStatus.WriteFailed, 1);
            }

            var payload = Encoding.Unicode.GetBytes(text + '\0');
            var hGlobal = _native.GlobalAlloc(Win32ClipboardNative.GMEM_MOVEABLE, (UIntPtr)(uint)payload.Length);
            if (hGlobal == IntPtr.Zero)
            {
                _log.Info("clipboard: GlobalAlloc failed");
                return new ClipboardWriteResult(ClipboardWriteStatus.WriteFailed, 1);
            }

            var pointer = _native.GlobalLock(hGlobal);
            if (pointer == IntPtr.Zero)
            {
                _native.GlobalFree(hGlobal);
                _log.Info("clipboard: GlobalLock failed");
                return new ClipboardWriteResult(ClipboardWriteStatus.WriteFailed, 1);
            }

            try
            {
                MarshalCopy(payload, pointer);
            }
            finally
            {
                _native.GlobalUnlock(hGlobal);
            }

            if (_native.SetClipboardData(Win32ClipboardNative.CF_UNICODETEXT, hGlobal) == IntPtr.Zero)
            {
                _native.GlobalFree(hGlobal);
                _log.Info("clipboard: SetClipboardData failed");
                return new ClipboardWriteResult(ClipboardWriteStatus.WriteFailed, 1);
            }
        }
        finally
        {
            _native.CloseClipboard();
        }

        sequenceAfter = _native.GetClipboardSequenceNumber();
        if (sequenceAfter == sequenceBefore)
        {
            _log.Info("clipboard: sequence number did not advance; payload not verified");
            status = ClipboardWriteStatus.VerificationFailed;
        }
        else
        {
            status = ClipboardWriteStatus.Success;
        }

        return new ClipboardWriteResult(status, 1);
    }

    private static void MarshalCopy(byte[] payload, IntPtr destination)
    {
        Marshal.Copy(payload, 0, destination, payload.Length);
    }
}
