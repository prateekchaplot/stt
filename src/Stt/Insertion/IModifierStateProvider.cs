using System.Runtime.InteropServices;

namespace Stt.Insertion;

public enum HeldModifier
{
    LeftShift,
    RightShift,
    LeftControl,
    RightControl,
    LeftAlt,
    RightAlt,
    LeftWindows,
    RightWindows,
}

/// <summary>
/// Reports which physical modifier keys are down at Insertion time so they can be released
/// before synthetic Ctrl+V (for example a modifier still held from the Toggle hotkey).
/// </summary>
public interface IModifierStateProvider
{
    IReadOnlyList<HeldModifier> GetHeldModifiers();
}

public static class HeldModifierMap
{
    public static readonly IReadOnlyList<(HeldModifier Modifier, int VirtualKey)> All =
    [
        (HeldModifier.LeftShift, 0xA0),
        (HeldModifier.RightShift, 0xA1),
        (HeldModifier.LeftControl, 0xA2),
        (HeldModifier.RightControl, 0xA3),
        (HeldModifier.LeftAlt, 0xA4),
        (HeldModifier.RightAlt, 0xA5),
        (HeldModifier.LeftWindows, 0x5B),
        (HeldModifier.RightWindows, 0x5C),
    ];

    public static ushort VirtualKey(HeldModifier modifier) => modifier switch
    {
        HeldModifier.LeftShift => 0xA0,
        HeldModifier.RightShift => 0xA1,
        HeldModifier.LeftControl => 0xA2,
        HeldModifier.RightControl => 0xA3,
        HeldModifier.LeftAlt => 0xA4,
        HeldModifier.RightAlt => 0xA5,
        HeldModifier.LeftWindows => 0x5B,
        HeldModifier.RightWindows => 0x5C,
        _ => throw new ArgumentOutOfRangeException(nameof(modifier)),
    };

    public static bool IsExtended(HeldModifier modifier) =>
        modifier is HeldModifier.RightControl or HeldModifier.RightAlt or HeldModifier.RightWindows;
}

public sealed class Win32ModifierStateProvider : IModifierStateProvider
{
    public IReadOnlyList<HeldModifier> GetHeldModifiers()
    {
        List<HeldModifier>? held = null;
        foreach (var (modifier, virtualKey) in HeldModifierMap.All)
        {
            if ((NativeGetAsyncKeyState(virtualKey) & 0x8000) != 0)
                (held ??= new List<HeldModifier>()).Add(modifier);
        }

        return held ?? (IReadOnlyList<HeldModifier>)Array.Empty<HeldModifier>();
    }

    [DllImport("user32.dll", EntryPoint = "GetAsyncKeyState")]
    private static extern short NativeGetAsyncKeyState(int vKey);
}
