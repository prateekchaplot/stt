using System.Runtime.InteropServices;
using Stt.Config;

namespace Stt.Hotkeys;

public static class HotkeyWin32
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_WIN = 0x0008;
    public const uint MOD_NOREPEAT = 0x4000;

    public static uint ToModifiers(HotkeyGesture gesture)
    {
        uint modifiers = 0;
        foreach (var modifier in gesture.Modifiers)
        {
            modifiers |= modifier switch
            {
                KeyModifier.Alt => MOD_ALT,
                KeyModifier.Ctrl => MOD_CONTROL,
                KeyModifier.Shift => MOD_SHIFT,
                KeyModifier.Win => MOD_WIN,
                _ => 0u,
            };
        }

        return modifiers | MOD_NOREPEAT;
    }

    public static uint ToVirtualKey(HotkeyGesture gesture)
    {
        if (gesture.Key.Equals("Space", StringComparison.OrdinalIgnoreCase))
            return 0x20;

        if (gesture.Key.Length == 1 && HotkeyGesture.IsAsciiLetter(gesture.Key[0]))
            return char.ToUpperInvariant(gesture.Key[0]);

        throw new FormatException($"Unsupported hotkey key: '{gesture.Key}'.");
    }
}

/// <summary>
/// Registers the Toggle hotkey with RegisterHotKey on the UI-thread message pump and observes
/// WM_HOTKEY via an application message filter. Construct and dispose on the UI thread.
/// </summary>
public sealed class Win32HotkeyRegistrar : IHotkeyRegistrar, IMessageFilter
{
    public const int HotkeyId = 0x5354; // 'ST'
    private const int ProbeHotkeyId = 0x5355; // 'SU'
    private const int WM_HOTKEY = 0x0312;

    private readonly IntPtr _windowHandle;
    private bool _registered;
    private bool _disposed;

    public event Action? HotkeyPressed;

    public Win32HotkeyRegistrar(IntPtr windowHandle)
    {
        if (windowHandle == IntPtr.Zero)
            throw new ArgumentException("A valid window handle is required for RegisterHotKey.", nameof(windowHandle));
        _windowHandle = windowHandle;
        Application.AddMessageFilter(this);
    }

    public bool TryRegister(HotkeyGesture gesture, out int errorCode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_registered)
        {
            UnregisterHotKey(_windowHandle, HotkeyId);
            _registered = false;
        }

        var modifiers = HotkeyWin32.ToModifiers(gesture);
        var virtualKey = HotkeyWin32.ToVirtualKey(gesture);
        if (RegisterHotKey(_windowHandle, HotkeyId, modifiers, virtualKey))
        {
            _registered = true;
            errorCode = 0;
            return true;
        }

        errorCode = Marshal.GetLastWin32Error();
        return false;
    }

    public bool TryProbe(HotkeyGesture gesture, out int errorCode)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var modifiers = HotkeyWin32.ToModifiers(gesture);
        var virtualKey = HotkeyWin32.ToVirtualKey(gesture);
        if (!RegisterHotKey(_windowHandle, ProbeHotkeyId, modifiers, virtualKey))
        {
            errorCode = Marshal.GetLastWin32Error();
            return false;
        }

        UnregisterHotKey(_windowHandle, ProbeHotkeyId);
        errorCode = 0;
        return true;
    }

    public void Unregister()
    {
        if (_disposed)
            return;
        if (_registered)
        {
            UnregisterHotKey(_windowHandle, HotkeyId);
            _registered = false;
        }
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt64() == HotkeyId)
        {
            HotkeyPressed?.Invoke();
            return true;
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Application.RemoveMessageFilter(this);
        if (_registered)
        {
            UnregisterHotKey(_windowHandle, HotkeyId);
            _registered = false;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
