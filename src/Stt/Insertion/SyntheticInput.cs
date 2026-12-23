namespace Stt.Insertion;

[Flags]
public enum SyntheticInputFlags : uint
{
    None = 0,
    ExtendedKey = 0x0001,
    KeyUp = 0x0002,
    Unicode = 0x0004,
    ScanCode = 0x0008,
}

/// <summary>
/// One synthetic keyboard event for the insertion SendInput wrapper. Scan-code mode sets
/// <see cref="Flags"/> to <see cref="SyntheticInputFlags.ScanCode"/>; modifier releases use
/// virtual-key mode.
/// </summary>
public readonly record struct SyntheticInput(ushort VirtualKey, ushort ScanCode, SyntheticInputFlags Flags)
{
    public bool IsKeyUp => (Flags & SyntheticInputFlags.KeyUp) != 0;
}
