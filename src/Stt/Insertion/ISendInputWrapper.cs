using System.Runtime.InteropServices;

namespace Stt.Insertion;

/// <summary>
/// Thin seam over Win32 SendInput so synthetic keyboard events and send failures are testable headlessly.
/// </summary>
public interface ISendInputWrapper
{
    /// <summary>Returns the number of events inserted (0 or partial count is a detectable failure).</summary>
    uint Send(IReadOnlyList<SyntheticInput> inputs);
}

public sealed class Win32SendInputWrapper : ISendInputWrapper
{
    private const uint INPUT_KEYBOARD = 1;

    public uint Send(IReadOnlyList<SyntheticInput> inputs)
    {
        if (inputs.Count == 0)
            return 0;

        var native = new INPUT[inputs.Count];
        for (var i = 0; i < inputs.Count; i++)
        {
            var input = inputs[i];
            native[i] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = input.VirtualKey,
                        wScan = input.ScanCode,
                        dwFlags = (uint)input.Flags,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero,
                    },
                },
            };
        }

        return NativeSendInput((uint)native.Length, native, Marshal.SizeOf<INPUT>());
    }

    [DllImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)]
    private static extern uint NativeSendInput(uint cInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MOUSEINPUT mi;

        [FieldOffset(0)]
        public KEYBDINPUT ki;

        [FieldOffset(0)]
        public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }
}
