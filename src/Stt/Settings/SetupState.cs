using Stt.Backend;
using Stt.Config;
using Stt.Hardware;

namespace Stt.Settings;

/// <summary>
/// Startup readiness: active Transcription Model file, sibling Silero VAD file, and supported
/// NVIDIA/CUDA hardware. No new tray state; startup auto-opens settings and Toggle is refused.
/// </summary>
public sealed record SetupState(
    bool ModelMissing,
    bool VadMissing,
    bool HardwareUnsupported,
    string? HardwareGuidance = null)
{
    public static SetupState Ready { get; } = new(false, false, false);

    public bool IsSetupRequired => ModelMissing || VadMissing;

    public bool IsBlocked => IsSetupRequired || HardwareUnsupported;

    public bool IsReady => !IsBlocked;

    public string? Message
    {
        get
        {
            if (HardwareUnsupported)
                return HardwareGuidance ?? HardwareDetector.NoNvidiaGpuGuidance;

            if (ModelMissing && VadMissing)
                return "Transcription Model and Silero VAD are not set up. Open Models & Diagnostics to download them.";
            if (ModelMissing)
                return "Transcription Model is not set up. Open Models & Diagnostics to download one.";
            if (VadMissing)
                return "Silero VAD is not set up. Open Models & Diagnostics to download a Transcription Model.";
            return null;
        }
    }
}

public static class SetupStateEvaluator
{
    /// <summary>
    /// Evaluates setup state. When <paramref name="sileroVadPath"/> is omitted, Silero VAD is
    /// expected as a sibling of the active model file per the v1 locator convention.
    /// </summary>
    public static SetupState Evaluate(AppConfig config, string? sileroVadPath, HardwareReport? hardware)
    {
        ArgumentNullException.ThrowIfNull(config);

        var modelPath = config.ResolveModelPath();
        var vadPath = string.IsNullOrWhiteSpace(sileroVadPath)
            ? VadModelLocator.ForModelFile(modelPath)
            : sileroVadPath;
        var modelMissing = !File.Exists(modelPath);
        var vadMissing = !File.Exists(vadPath);
        var hardwareUnsupported = hardware is not null && hardware.IsUnsupported;
        return new SetupState(
            modelMissing,
            vadMissing,
            hardwareUnsupported,
            hardwareUnsupported ? hardware!.Guidance : null);
    }
}

/// <summary>
/// Toggle gate derived from startup setup state. Program checks this before a Dictation
/// Session starts; blocked Toggles set the failed tray state and show the not-set-up notice.
/// </summary>
public sealed class SetupGate
{
    public const string NotSetUpMessage = "not set up — open Settings";

    private readonly object _gate = new();
    private SetupState _state;

    public SetupGate(SetupState initialState)
    {
        _state = initialState ?? throw new ArgumentNullException(nameof(initialState));
    }

    public SetupState State
    {
        get
        {
            lock (_gate)
                return _state;
        }
    }

    public bool IsBlocked => State.IsBlocked;

    public bool ShouldBlockToggle => IsBlocked;

    public string ToggleRefusalMessage => NotSetUpMessage;

    public void Update(SetupState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        lock (_gate)
            _state = state;
    }
}

/// <summary>
/// Headless Toggle guard: when setup is incomplete or hardware is unsupported, Toggle sets the
/// failed tray state and shows "not set up — open Settings" without starting a session.
/// </summary>
public sealed class SetupToggleGate
{
    private readonly SetupGate _gate;

    public SetupToggleGate(SetupGate gate)
    {
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
    }

    public bool TryBlock(Stt.Sessions.ISessionFeedback feedback)
    {
        ArgumentNullException.ThrowIfNull(feedback);
        if (!_gate.ShouldBlockToggle)
            return false;

        feedback.SetState(Stt.Sessions.DictationSessionState.Failed);
        feedback.ShowNotification(
            "stt",
            _gate.ToggleRefusalMessage,
            Stt.Sessions.SessionNotificationSeverity.Warning);
        return true;
    }
}
