using Stt.Clipboard;
using Stt.Logging;
using Stt.Sessions;

namespace Stt.Insertion;

public static class InsertionFailureCodes
{
    public const string ClipboardWriteFailed = "clipboard_write_failed";
    public const string NoForegroundWindow = "no_foreground_window";
    public const string ElevatedTarget = "elevated_target";
    public const string FocusLost = "focus_lost";
    public const string SendInputFailed = "send_input_failed";
}

/// <summary>
/// Automatic Insertion into the Focus App. Primary: capture foreground at insertion start, write
/// the transcript to the clipboard (CF_UNICODETEXT, retry/backoff + sequence verification, no
/// save/restore), skip if elevated, release held modifiers, re-verify focus, send synthetic Ctrl+V.
/// Fallback: only when the clipboard write detectably fails, type Unicode-mode SendInput events in
/// chunks, reverifying focus between chunks. Detectable failures return failed with honest
/// notification text (clipboard safety net when the write succeeded; no clipboard claim when it
/// did not) and never auto-retry.
/// </summary>
public sealed class InsertionTranscriptDelivery : ITranscriptDelivery
{
    public const string ClipboardSafetyNetMessage = "insertion failed — text is on the clipboard (see log)";
    public const string ClipboardWriteFailedMessage = "could not copy transcript to clipboard (see log)";
    public const string TypingFailedMessage = "insertion failed — could not type transcript (see log)";
    public const string TypingPartialSendFailedMessage = "typing interrupted — partial text may have landed (see log)";
    public const string TypingFocusLostMessage = "focus changed while typing — partial text may have landed (see log)";

    private readonly IClipboardWriter _clipboardWriter;
    private readonly IForegroundWindowProvider _foreground;
    private readonly IFocusVerifier _focusVerifier;
    private readonly IIntegrityLevelChecker _integrityLevelChecker;
    private readonly IModifierStateProvider _modifierState;
    private readonly ISendInputWrapper _sendInput;
    private readonly IAppLog _log;

    public InsertionTranscriptDelivery(
        IClipboardWriter clipboardWriter,
        IForegroundWindowProvider foreground,
        IFocusVerifier focusVerifier,
        IIntegrityLevelChecker integrityLevelChecker,
        IModifierStateProvider modifierState,
        ISendInputWrapper sendInput,
        IAppLog log)
    {
        _clipboardWriter = clipboardWriter ?? throw new ArgumentNullException(nameof(clipboardWriter));
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
        _focusVerifier = focusVerifier ?? throw new ArgumentNullException(nameof(focusVerifier));
        _integrityLevelChecker = integrityLevelChecker ?? throw new ArgumentNullException(nameof(integrityLevelChecker));
        _modifierState = modifierState ?? throw new ArgumentNullException(nameof(modifierState));
        _sendInput = sendInput ?? throw new ArgumentNullException(nameof(sendInput));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<TranscriptDeliveryResult> DeliverAsync(
        string transcript,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transcript);
        cancellationToken.ThrowIfCancellationRequested();

        // Capture the Focus App at Insertion start; it is re-verified before injecting.
        var focusWindow = _foreground.GetForegroundWindow();

        // Clipboard is the primary mechanism. Only a detectable clipboard-write failure falls back
        // to Unicode typing; a successful write never triggers it.
        var clipboardResult = await _clipboardWriter.WriteTextAsync(transcript, cancellationToken).ConfigureAwait(false);
        if (clipboardResult.Status != ClipboardWriteStatus.Success)
        {
            _log.Info(
                $"insertion: clipboard write failed; reason={InsertionFailureCodes.ClipboardWriteFailed}; " +
                $"status={clipboardResult.Status}; attempts={clipboardResult.Attempts}; chars={transcript.Length}; " +
                $"fallback=unicode_typing");
            return TypeWithFallback(transcript, focusWindow, cancellationToken);
        }

        if (focusWindow == IntPtr.Zero)
            return FailWithClipboardSafetyNet(InsertionFailureCodes.NoForegroundWindow, transcript);

        if (_integrityLevelChecker.IsElevated(focusWindow))
            return FailWithClipboardSafetyNet(InsertionFailureCodes.ElevatedTarget, transcript);

        var heldModifiers = _modifierState.GetHeldModifiers();
        var inputs = PasteKeySequence.Build(heldModifiers);

        cancellationToken.ThrowIfCancellationRequested();

        if (!_focusVerifier.IsFocused(focusWindow))
            return FailWithClipboardSafetyNet(InsertionFailureCodes.FocusLost, transcript);

        var sent = _sendInput.Send(inputs);
        if (sent != (uint)inputs.Count)
        {
            _log.Info(
                $"insertion: failed; reason={InsertionFailureCodes.SendInputFailed}; " +
                $"sent={sent}; expected={inputs.Count}; chars={transcript.Length}");
            return TranscriptDeliveryResult.Failed(
                ClipboardSafetyNetMessage,
                InsertionFailureCodes.SendInputFailed);
        }

        _log.Info(
            $"insertion: success; mode=clipboard_paste; chars={transcript.Length}; " +
            $"modifier_releases={heldModifiers.Count}; inputs={sent}");
        return TranscriptDeliveryResult.Delivered;
    }

    private TranscriptDeliveryResult TypeWithFallback(
        string transcript,
        IntPtr focusWindow,
        CancellationToken cancellationToken)
    {
        if (focusWindow == IntPtr.Zero)
        {
            _log.Info(
                $"insertion: failed; reason={InsertionFailureCodes.NoForegroundWindow}; mode=unicode_typing; " +
                $"trigger={InsertionFailureCodes.ClipboardWriteFailed}; chars={transcript.Length}");
            return TranscriptDeliveryResult.Failed(TypingFailedMessage, InsertionFailureCodes.NoForegroundWindow);
        }

        if (_integrityLevelChecker.IsElevated(focusWindow))
        {
            _log.Info(
                $"insertion: failed; reason={InsertionFailureCodes.ElevatedTarget}; mode=unicode_typing; " +
                $"trigger={InsertionFailureCodes.ClipboardWriteFailed}; chars={transcript.Length}");
            return TranscriptDeliveryResult.Failed(TypingFailedMessage, InsertionFailureCodes.ElevatedTarget);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!_focusVerifier.IsFocused(focusWindow))
            return FailTypingFocusLost(transcript, stage: "before_typing", inputsSent: 0, chunksSent: 0);

        var batches = UnicodeTypingSequence.BuildBatches(transcript);
        uint totalInputs = 0;

        var heldModifiers = _modifierState.GetHeldModifiers();
        var modifierReleases = PasteKeySequence.BuildModifierReleases(heldModifiers);
        if (modifierReleases.Count > 0)
        {
            var released = _sendInput.Send(modifierReleases);
            if (released != (uint)modifierReleases.Count)
            {
                _log.Info(
                    $"insertion: failed; reason={InsertionFailureCodes.SendInputFailed}; mode=unicode_typing; " +
                    $"trigger={InsertionFailureCodes.ClipboardWriteFailed}; stage=modifier_release; " +
                    $"sent={released}; expected={modifierReleases.Count}; chars={transcript.Length}");
                return TranscriptDeliveryResult.Failed(
                    TypingFailedMessage,
                    InsertionFailureCodes.SendInputFailed);
            }
        }

        var chunksSent = 0;
        var recheckBeforeFirstChunk = modifierReleases.Count > 0;
        foreach (var batch in batches)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ((chunksSent > 0 || recheckBeforeFirstChunk) && !_focusVerifier.IsFocused(focusWindow))
            {
                return FailTypingFocusLost(
                    transcript,
                    stage: chunksSent == 0 ? "before_typing" : "between_chunks",
                    inputsSent: totalInputs,
                    chunksSent: chunksSent);
            }

            var sent = _sendInput.Send(batch);
            if (sent != (uint)batch.Length)
            {
                _log.Info(
                    $"insertion: failed; reason={InsertionFailureCodes.SendInputFailed}; mode=unicode_typing; " +
                    $"trigger={InsertionFailureCodes.ClipboardWriteFailed}; sent={sent}; expected={batch.Length}; " +
                    $"inputs_sent={totalInputs}; chunks_sent={chunksSent}; chars={transcript.Length}");
                return TranscriptDeliveryResult.Failed(
                    totalInputs > 0 || sent > 0 ? TypingPartialSendFailedMessage : TypingFailedMessage,
                    InsertionFailureCodes.SendInputFailed);
            }

            totalInputs += sent;
            chunksSent++;
        }

        _log.Info(
            $"insertion: success; mode=unicode_typing; trigger={InsertionFailureCodes.ClipboardWriteFailed}; " +
            $"chars={transcript.Length}; chunks={chunksSent}; inputs={totalInputs}; " +
            $"modifier_releases={modifierReleases.Count}");
        return TranscriptDeliveryResult.Delivered;
    }

    private TranscriptDeliveryResult FailTypingFocusLost(
        string transcript,
        string stage,
        uint inputsSent,
        int chunksSent)
    {
        _log.Info(
            $"insertion: failed; reason={InsertionFailureCodes.FocusLost}; mode=unicode_typing; " +
            $"trigger={InsertionFailureCodes.ClipboardWriteFailed}; stage={stage}; " +
            $"inputs_sent={inputsSent}; chunks_sent={chunksSent}; chars={transcript.Length}");
        return TranscriptDeliveryResult.Failed(TypingFocusLostMessage, InsertionFailureCodes.FocusLost);
    }

    private TranscriptDeliveryResult FailWithClipboardSafetyNet(string failureCode, string transcript)
    {
        _log.Info($"insertion: failed; reason={failureCode}; chars={transcript.Length}");
        return TranscriptDeliveryResult.Failed(ClipboardSafetyNetMessage, failureCode);
    }
}
