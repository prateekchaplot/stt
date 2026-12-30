namespace Stt.Backend;

/// <summary>
/// Minimal Transcription Backend contract: one async method plus disposal.
/// Audio is 16 kHz mono float32 in memory. Cancellation is for shutdown/teardown only.
/// </summary>
public interface ITranscriptionBackend : IDisposable
{
    Task<string> TranscribeAsync(
        ReadOnlyMemory<float> audio,
        string? vocabularyBias,
        CancellationToken cancellationToken);
}

/// <summary>
/// Optional capability for backends that can start loading model/runtime work before the
/// first TranscribeAsync call (local lazy-load resident). Backends without this stay lazy
/// behind TranscribeAsync.
/// </summary>
public interface IPreloadingTranscriptionBackend
{
    Task PreloadAsync(CancellationToken cancellationToken);
}

public abstract class TranscriptionBackendException : Exception
{
    protected TranscriptionBackendException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>Missing/unreadable model or VAD model, corrupt GGML, or runtime init failure.</summary>
public sealed class TranscriptionModelLoadException : TranscriptionBackendException
{
    public TranscriptionModelLoadException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>Transcription Backend error mid-pass after a successful model load.</summary>
public sealed class TranscriptionFailedException : TranscriptionBackendException
{
    public TranscriptionFailedException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
