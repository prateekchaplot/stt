using Stt.Audio;

namespace Stt.Audio;

public sealed class AudioCaptureUnavailableException : Exception
{
    public AudioCaptureUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public interface IAudioCapture : IDisposable
{
    PcmFormat Format { get; }

    event Action<ReadOnlyMemory<byte>>? DataAvailable;

    event Action<Exception>? CaptureFailed;

    void Start();

    void Stop();
}

public interface IAudioCaptureFactory
{
    /// <summary>
    /// Creates a capture source for the Windows default recording device in shared mode at the
    /// device mix format. Throws <see cref="AudioCaptureUnavailableException"/> if missing/disabled.
    /// </summary>
    IAudioCapture CreateDefault();
}
