namespace Stt.Config;

public enum KeyModifier
{
    Ctrl,
    Alt,
    Shift,
    Win,
}

public sealed record HotkeyGesture(IReadOnlyList<KeyModifier> Modifiers, string Key)
{
    public static bool TryParse(string? text, out HotkeyGesture? gesture)
    {
        gesture = null;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var parts = text.Split('+');
        if (parts.Length < 2)
            return false;

        var modifiers = new SortedSet<KeyModifier>();
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var token = parts[i].Trim();
            if (!TryParseModifier(token, out var modifier) || !modifiers.Add(modifier))
                return false;
        }

        var keyToken = parts[^1].Trim();
        if (keyToken.Length == 1 && IsAsciiLetter(keyToken[0]))
        {
            gesture = new HotkeyGesture(modifiers.ToArray(), keyToken.ToUpperInvariant());
            return true;
        }

        if (keyToken.Equals("Space", StringComparison.OrdinalIgnoreCase))
        {
            gesture = new HotkeyGesture(modifiers.ToArray(), "Space");
            return true;
        }

        return false;
    }

    public static bool IsAsciiLetter(char value) =>
        value is >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    public static HotkeyGesture Parse(string text) =>
        TryParse(text, out var gesture) && gesture is not null
            ? gesture
            : throw new FormatException($"Invalid hotkey: '{text}'.");

    private static bool TryParseModifier(string token, out KeyModifier modifier)
    {
        if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("Control", StringComparison.OrdinalIgnoreCase))
        {
            modifier = KeyModifier.Ctrl;
            return true;
        }

        if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
        {
            modifier = KeyModifier.Alt;
            return true;
        }

        if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
        {
            modifier = KeyModifier.Shift;
            return true;
        }

        if (token.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("Windows", StringComparison.OrdinalIgnoreCase))
        {
            modifier = KeyModifier.Win;
            return true;
        }

        modifier = default;
        return false;
    }

    public override string ToString()
    {
        var parts = new List<string>(Modifiers.Count + 1);
        foreach (var modifier in Modifiers)
        {
            parts.Add(modifier switch
            {
                KeyModifier.Ctrl => "Ctrl",
                KeyModifier.Alt => "Alt",
                KeyModifier.Shift => "Shift",
                KeyModifier.Win => "Win",
                _ => modifier.ToString(),
            });
        }

        parts.Add(Key);
        return string.Join("+", parts);
    }
}
