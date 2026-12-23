namespace Stt.Insertion;

/// <summary>
/// Builds the synthetic input sequence for clipboard paste: key-up events for any held
/// modifiers, then scan-code based Ctrl down, V down, V up, Ctrl up.
/// </summary>
public static class PasteKeySequence
{
    public const ushort ControlScanCode = 0x1D;
    public const ushort VScanCode = 0x2F;

    public static IReadOnlyList<SyntheticInput> Build(IReadOnlyList<HeldModifier> heldModifiers)
    {
        ArgumentNullException.ThrowIfNull(heldModifiers);

        var inputs = new List<SyntheticInput>(heldModifiers.Count + 4);
        inputs.AddRange(BuildModifierReleases(heldModifiers));

        inputs.Add(new SyntheticInput(0, ControlScanCode, SyntheticInputFlags.ScanCode));
        inputs.Add(new SyntheticInput(0, VScanCode, SyntheticInputFlags.ScanCode));
        inputs.Add(new SyntheticInput(0, VScanCode, SyntheticInputFlags.ScanCode | SyntheticInputFlags.KeyUp));
        inputs.Add(new SyntheticInput(0, ControlScanCode, SyntheticInputFlags.ScanCode | SyntheticInputFlags.KeyUp));
        return inputs;
    }

    public static IReadOnlyList<SyntheticInput> BuildModifierReleases(IReadOnlyList<HeldModifier> heldModifiers)
    {
        ArgumentNullException.ThrowIfNull(heldModifiers);

        var inputs = new List<SyntheticInput>(heldModifiers.Count);
        foreach (var modifier in heldModifiers)
        {
            var flags = SyntheticInputFlags.KeyUp;
            if (IsExtended(modifier))
                flags |= SyntheticInputFlags.ExtendedKey;
            inputs.Add(new SyntheticInput(VirtualKey(modifier), 0, flags));
        }

        return inputs;
    }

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
