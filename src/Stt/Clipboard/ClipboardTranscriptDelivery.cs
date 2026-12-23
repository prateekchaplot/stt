using Stt.Clipboard;
using Stt.Logging;

namespace Stt.Clipboard;

/// <summary>
/// Ticket 02 delivery: write the transcript to the clipboard only. Automatic Focus App
/// insertion lands in ticket 04 behind the ITranscriptDelivery seam.
/// </summary>
public sealed class ClipboardTranscriptDelivery : Stt.Sessions.ITranscriptDelivery
{
    private readonly IClipboardWriter _writer;
    private readonly IAppLog _log;

    public ClipboardTranscriptDelivery(IClipboardWriter writer, IAppLog log)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Stt.Sessions.TranscriptDeliveryResult> DeliverAsync(
        string transcript,
        CancellationToken cancellationToken)
    {
        var result = await _writer.WriteTextAsync(transcript, cancellationToken).ConfigureAwait(false);
        if (result.Status == ClipboardWriteStatus.Success)
        {
            _log.Info($"clipboard: transcript written and verified; chars={transcript.Length}");
            return Stt.Sessions.TranscriptDeliveryResult.Delivered;
        }

        return Stt.Sessions.TranscriptDeliveryResult.Failed(
            "could not copy transcript to clipboard (see log)");
    }
}
