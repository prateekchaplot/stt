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
/// Transcript output seam. Ticket 04 replaces clipboard-only delivery with automatic insertion
/// into the Focus App; later tickets can swap in typing fallback behind the same session contract.
/// </summary>
public interface ITranscriptDelivery
{
    Task<TranscriptDeliveryResult> DeliverAsync(string transcript, CancellationToken cancellationToken);
}
