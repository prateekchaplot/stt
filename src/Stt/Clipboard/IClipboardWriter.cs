namespace Stt.Clipboard;

public enum ClipboardWriteStatus
{
    Success,
    OpenFailed,
    WriteFailed,
    VerificationFailed,
}

public sealed record ClipboardWriteResult(ClipboardWriteStatus Status, int Attempts);

public interface IClipboardWriter
{
    Task<ClipboardWriteResult> WriteTextAsync(string text, CancellationToken cancellationToken = default);
}

/// <summary>
/// Thin seam over the Win32 clipboard API so retry/backoff and payload verification are testable headlessly.
/// </summary>
public interface IClipboardNative
{
    bool OpenClipboard(IntPtr hWndNewOwner);
    bool CloseClipboard();
    bool EmptyClipboard();
    IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    IntPtr GlobalLock(IntPtr hMem);
    bool GlobalUnlock(IntPtr hMem);
    IntPtr GlobalFree(IntPtr hMem);
    IntPtr SetClipboardData(uint uFormat, IntPtr hMem);
    uint GetClipboardSequenceNumber();
}
