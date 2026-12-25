using Stt.Autostart;
using Stt.Config;
using Stt.Vocabulary;

namespace Stt.Settings;

public enum SettingsOpenStatus
{
    Opened,
    RefusedActiveSession,
}

public sealed record SettingsOpenResult(SettingsOpenStatus Status, string? Message = null)
{
    public bool Opened => Status == SettingsOpenStatus.Opened;
}

public enum SettingsApplyStatus
{
    Applied,
    InvalidValue,
    RegistrationFailed,
    ShortcutSyncFailed,
    ConfigConflict,
    ConfigCancelled,
    ConfigReloaded,
    ConfigReadFailed,
    ConfigParseFailed,
    ConfigWriteFailed,
    RefusedActiveSession,
}

public sealed record HotkeyChangeResult(
    SettingsApplyStatus Status,
    HotkeyGesture? ActiveHotkey,
    HotkeyGesture? RequestedHotkey,
    int HotkeyErrorCode = 0,
    ConfigWriteResult? ConfigResult = null,
    string? Message = null)
{
    public bool Succeeded => Status == SettingsApplyStatus.Applied;
}

public sealed record AutostartChangeResult(
    SettingsApplyStatus Status,
    bool EffectiveAutostart,
    AutostartSyncResult? SyncResult = null,
    ConfigWriteResult? ConfigResult = null,
    string? Message = null)
{
    public bool Succeeded => Status == SettingsApplyStatus.Applied;
}

public sealed record SilenceChangeResult(
    SettingsApplyStatus Status,
    double EffectiveTimeoutSeconds,
    ConfigWriteResult? ConfigResult = null,
    string? Message = null)
{
    public bool Succeeded => Status == SettingsApplyStatus.Applied;
}

public sealed record ModelFileChangeResult(
    SettingsApplyStatus Status,
    bool RestartRequired,
    ConfigWriteResult? ConfigResult = null,
    string? Message = null)
{
    public bool Succeeded => Status == SettingsApplyStatus.Applied;
}

public sealed record VocabularyUpdateResult(VocabularyContent Content, bool AppliedLive);

public sealed record SettingsCloseResult(
    bool HotkeyRearmed,
    int HotkeyErrorCode = 0,
    VocabularySaveResult? VocabularySave = null);

public enum RestartStatus
{
    Requested,
    RefusedActiveSession,
    Failed,
}

public sealed record RestartResult(RestartStatus Status, string? Message = null)
{
    public bool Requested => Status == RestartStatus.Requested;
}

public interface IAppRestartCoordinator
{
    void RequestShutdown();
}

public sealed class CallbackRestartCoordinator : IAppRestartCoordinator
{
    private readonly Action _requestShutdown;

    public CallbackRestartCoordinator(Action requestShutdown)
    {
        _requestShutdown = requestShutdown ?? throw new ArgumentNullException(nameof(requestShutdown));
    }

    public void RequestShutdown() => _requestShutdown();
}

public static class SettingsMessages
{
    public const string ActiveSessionMessage = "unavailable while dictating — stop dictation first";
    public const string HotkeyUnavailableMessage = "hotkey unavailable — choose another combination";
    public const string AutostartSyncFailedMessage = "could not update the startup shortcut";
    public const string SaveFailedMessage = "could not save config — retry";
}
