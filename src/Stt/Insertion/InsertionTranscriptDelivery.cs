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
/// Automatic Insertion into the Focus App: capture foreground at insertion start, write the
/// transcript to the clipboard (CF_UNICODETEXT, retry/backoff + sequence verification, no
/// save/restore), skip if the target is elevated, release held modifiers, re-verify focus
/// immediately before injecting, then send synthetic Ctrl+V. Any detectable Insertion Failure
/// leaves the transcript on the clipboard and returns a failure; no auto-retry.
/// </summary>
public sealed class InsertionTranscriptDelivery : ITranscriptDelivery
{
    public const string ClipboardSafetyNetMessage = "insertion failed — text is on the clipboard (see log)";
    public const string ClipboardWriteFailedMessage = "could not copy transcript to clipboard (see log)";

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

        // Clipboard is the primary mechanism. Ticket 05 typing fallback can hook only in this
        // detectable clipboard-write failure branch; no fallback is implemented in ticket 04.
        var clipboardResult = await _clipboardWriter.WriteTextAsync(transcript, cancellationToken).ConfigureAwait(false);
        if (clipboardResult.Status != ClipboardWriteStatus.Success)
        {
            _log.Info(
                $"insertion: failed; reason={InsertionFailureCodes.ClipboardWriteFailed}; " +
                $"status={clipboardResult.Status}; attempts={clipboardResult.Attempts}; chars={transcript.Length}");
            return TranscriptDeliveryResult.Failed(
                ClipboardWriteFailedMessage,
                InsertionFailureCodes.ClipboardWriteFailed);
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

    private TranscriptDeliveryResult FailWithClipboardSafetyNet(string failureCode, string transcript)
    {
        _log.Info($"insertion: failed; reason={failureCode}; chars={transcript.Length}");
        return TranscriptDeliveryResult.Failed(ClipboardSafetyNetMessage, failureCode);
    }
}
