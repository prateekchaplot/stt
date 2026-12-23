namespace Stt.Insertion;

/// <summary>
/// Builds the Unicode-mode SendInput sequence for the typing fallback: one press/release pair per
/// UTF-16 code unit, surrogate pairs with two consecutive key-down events and no key-up between
/// them, grouped into batches of at most <see cref="MaxInputsPerBatch"/> INPUT structs without
/// splitting a character or surrogate pair across batches.
/// </summary>
public static class UnicodeTypingSequence
{
    public const int MaxInputsPerBatch = 32;

    public static IReadOnlyList<SyntheticInput[]> BuildBatches(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var batches = new List<SyntheticInput[]>();
        var current = new List<SyntheticInput>(MaxInputsPerBatch);

        void AddGroup(SyntheticInput[] group)
        {
            if (current.Count > 0 && current.Count + group.Length > MaxInputsPerBatch)
            {
                batches.Add(current.ToArray());
                current.Clear();
            }

            current.AddRange(group);
            if (current.Count == MaxInputsPerBatch)
            {
                batches.Add(current.ToArray());
                current.Clear();
            }
        }

        for (var i = 0; i < text.Length; i++)
        {
            var high = text[i];
            if (char.IsHighSurrogate(high) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                var low = text[++i];
                AddGroup(new[]
                {
                    UnicodeKeyDown(high),
                    UnicodeKeyDown(low),
                    UnicodeKeyUp(low),
                    UnicodeKeyUp(high),
                });
            }
            else
            {
                AddGroup(new[] { UnicodeKeyDown(high), UnicodeKeyUp(high) });
            }
        }

        if (current.Count > 0)
            batches.Add(current.ToArray());

        return batches;
    }

    private static SyntheticInput UnicodeKeyDown(char codeUnit) =>
        new(0, codeUnit, SyntheticInputFlags.Unicode);

    private static SyntheticInput UnicodeKeyUp(char codeUnit) =>
        new(0, codeUnit, SyntheticInputFlags.Unicode | SyntheticInputFlags.KeyUp);
}
