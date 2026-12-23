using Stt.Clipboard;
using Stt.Sessions;

namespace Stt.Tests;

public sealed class ClipboardDeliveryTests
{
    private sealed class FakeClipboardWriter : IClipboardWriter
    {
        public ClipboardWriteResult Result { get; set; } = new(ClipboardWriteStatus.Success, 1);
        public List<string> Written { get; } = new();
        public int Calls { get; private set; }

        public Task<ClipboardWriteResult> WriteTextAsync(string text, CancellationToken cancellationToken = default)
        {
            Calls++;
            Written.Add(text);
            return Task.FromResult(Result);
        }
    }

    [Fact]
    public async Task Success_result_copies_transcript_verbatim_and_reports_delivered()
    {
        var writer = new FakeClipboardWriter();
        var log = new RecordingLog();
        var delivery = new ClipboardTranscriptDelivery(writer, log);
        const string secret = "  Exact transcript ^_^  ";

        var result = await delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(new[] { secret }, writer.Written);
        Assert.DoesNotContain(log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(ClipboardWriteStatus.OpenFailed)]
    [InlineData(ClipboardWriteStatus.WriteFailed)]
    [InlineData(ClipboardWriteStatus.VerificationFailed)]
    public async Task Clipboard_write_failure_reports_failure_without_transcript(ClipboardWriteStatus status)
    {
        var writer = new FakeClipboardWriter { Result = new(status, 3) };
        var log = new RecordingLog();
        var delivery = new ClipboardTranscriptDelivery(writer, log);
        const string secret = "SECRET_FAILED_TRANSCRIPT";

        var result = await delivery.DeliverAsync(secret, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("clipboard", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secret, result.FailureMessage!);
        Assert.DoesNotContain(log.Lines, line => line.Contains(secret, StringComparison.Ordinal));
    }
}
