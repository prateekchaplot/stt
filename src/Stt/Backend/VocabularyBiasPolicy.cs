namespace Stt.Backend;

/// <summary>
/// Spec §4.7/§4.8: Vocabulary bias applies WithPrompt plus the carry constant when present;
/// absent bias leaves default decode. No app-side truncation.
/// </summary>
public static class VocabularyBiasPolicy
{
    public const bool CarryInitialPrompt = true;

    public static T Apply<T>(
        T builder,
        string? vocabularyBias,
        Func<T, string, T> withPrompt,
        Func<T, bool, T> withCarryInitialPrompt)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(withPrompt);
        ArgumentNullException.ThrowIfNull(withCarryInitialPrompt);

        if (vocabularyBias is null)
            return builder;

        builder = withPrompt(builder, vocabularyBias);
        return withCarryInitialPrompt(builder, CarryInitialPrompt);
    }
}
