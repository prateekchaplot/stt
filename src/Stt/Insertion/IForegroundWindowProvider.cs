using System.Runtime.InteropServices;

namespace Stt.Insertion;

/// <summary>
/// Supplies the foreground window HWND captured as the Focus App at Insertion start.
/// Implementations only read focus; they never activate or steal foreground focus.
/// </summary>
public interface IForegroundWindowProvider
{
    IntPtr GetForegroundWindow();
}

public sealed class Win32ForegroundWindowProvider : IForegroundWindowProvider
{
    public IntPtr GetForegroundWindow() => NativeGetForegroundWindow();

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    private static extern IntPtr NativeGetForegroundWindow();
}
