namespace Stt.Sessions;

public sealed record TranscriptDeliveryResult(bool Success, string? FailureMessage = null)
{
    public static TranscriptDeliveryResult Delivered { get; } = new(true);

    public static TranscriptDeliveryResult Failed(string message) => new(false, message);
}

/// <summary>
/// Transcript output seam. Ticket 02 ships clipboard-only delivery; later tickets can swap in
/// automatic insertion/focus/typing fallback behind the same session contract.
/// </summary>
public interface ITranscriptDelivery
{
    Task<TranscriptDeliveryResult> DeliverAsync(string transcript, CancellationToken cancellationToken);
}
