namespace Stt.Sessions;

/// <summary>
/// Live session settings and state exposed to the settings runtime.
/// </summary>
public interface ISessionRuntime
{
    DictationSessionState State { get; }

    void UpdateSilenceTimeoutSeconds(double timeoutSeconds);

    void UpdateVocabularyBias(string? vocabularyBias);
}
