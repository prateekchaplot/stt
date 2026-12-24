namespace Stt.Sessions;

public sealed record TranscriptDeliveryResult(
    bool Success,
    string? FailureMessage = null,
    string? FailureCode = null)
{
    public static TranscriptDeliveryResult Delivered { get; } = new(true);

    public static TranscriptDeliveryResult Failed(string message, string? failureCode = null) =>
        new(false, message, failureCode);
}

/// <summary>
/// Transcript output seam. The automatic Insertion pipeline implements this contract and
/// delivers a Batch Transcription's transcript to the Focus App at insertion time.
/// </summary>
public interface ITranscriptDelivery
{
    Task<TranscriptDeliveryResult> DeliverAsync(string transcript, CancellationToken cancellationToken);
}
