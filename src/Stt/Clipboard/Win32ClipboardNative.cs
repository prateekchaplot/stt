using System.Runtime.InteropServices;

namespace Stt.Clipboard;

public sealed class Win32ClipboardNative : IClipboardNative
{
    public const uint CF_UNICODETEXT = 13;
    public const uint GMEM_MOVEABLE = 0x0002;

    public bool OpenClipboard(IntPtr hWndNewOwner) => NativeOpenClipboard(hWndNewOwner);

    public bool CloseClipboard() => NativeCloseClipboard();

    public bool EmptyClipboard() => NativeEmptyClipboard();

    public IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes) => NativeGlobalAlloc(uFlags, dwBytes);

    public IntPtr GlobalLock(IntPtr hMem) => NativeGlobalLock(hMem);

    public bool GlobalUnlock(IntPtr hMem) => NativeGlobalUnlock(hMem);

    public IntPtr GlobalFree(IntPtr hMem) => NativeGlobalFree(hMem);

    public IntPtr SetClipboardData(uint uFormat, IntPtr hMem) => NativeSetClipboardData(uFormat, hMem);

    public uint GetClipboardSequenceNumber() => NativeGetClipboardSequenceNumber();

    [DllImport("user32.dll", EntryPoint = "OpenClipboard", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool NativeOpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", EntryPoint = "CloseClipboard", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool NativeCloseClipboard();

    [DllImport("user32.dll", EntryPoint = "EmptyClipboard", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool NativeEmptyClipboard();

    [DllImport("kernel32.dll", EntryPoint = "GlobalAlloc", SetLastError = true)]
    private static extern IntPtr NativeGlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll", EntryPoint = "GlobalLock", SetLastError = true)]
    private static extern IntPtr NativeGlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", EntryPoint = "GlobalUnlock", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool NativeGlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", EntryPoint = "GlobalFree", SetLastError = true)]
    private static extern IntPtr NativeGlobalFree(IntPtr hMem);

    [DllImport("user32.dll", EntryPoint = "SetClipboardData", SetLastError = true)]
    private static extern IntPtr NativeSetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("user32.dll", EntryPoint = "GetClipboardSequenceNumber", SetLastError = true)]
    private static extern uint NativeGetClipboardSequenceNumber();
}
