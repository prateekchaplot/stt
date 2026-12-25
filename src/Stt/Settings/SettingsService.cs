using Stt.Autostart;
using Stt.Config;
using Stt.Hotkeys;
using Stt.Logging;
using Stt.Sessions;
using Stt.Vocabulary;

namespace Stt.Settings;

/// <summary>Identifies the Transcription Model and runtime the Transcription Backend actually loaded.</summary>
public sealed record LoadedBackendState(string ModelPath, BackendRuntime Runtime);

/// <summary>
/// Connects settings persistence to the running app: hotkey probe/swap/rollback, autostart sync
/// with rollback, live silence/Vocabulary updates, restart-required tracking, and Settings open
/// guard with hotkey suspend/re-arm. UI-agnostic seam for the Settings Window.
/// </summary>
public sealed class SettingsService : IDisposable
{
    private readonly SettingsConfigStore _configStore;
    private readonly ISessionRuntime _session;
    private readonly ToggleHotkeyManager _hotkeys;
    private readonly IAutostartSync _autostart;
    private readonly string _exePath;
    private readonly VocabularyAutoSaver _vocabulary;
    private readonly IAppRestartCoordinator _restart;
    private readonly IAppLog _log;
    private readonly Func<LoadedBackendState?>? _loadedBackend;
    private readonly string _baselineModelPath;
    private readonly BackendRuntime _baselineRuntime;
    private readonly object _gate = new();
    private AppConfig _config;
    private bool _settingsOpen;
    private bool _restartRequired;
    private bool _disposed;

    public SettingsService(
        SettingsConfigStore configStore,
        AppConfig initialConfig,
        ISessionRuntime session,
        ToggleHotkeyManager hotkeys,
        IAutostartSync autostart,
        string exePath,
        VocabularyAutoSaver vocabulary,
        IAppRestartCoordinator restart,
        IAppLog log,
        Func<LoadedBackendState?>? loadedBackend = null)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _config = initialConfig ?? throw new ArgumentNullException(nameof(initialConfig));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _hotkeys = hotkeys ?? throw new ArgumentNullException(nameof(hotkeys));
        _autostart = autostart ?? throw new ArgumentNullException(nameof(autostart));
        _exePath = exePath ?? throw new ArgumentNullException(nameof(exePath));
        _vocabulary = vocabulary ?? throw new ArgumentNullException(nameof(vocabulary));
        _restart = restart ?? throw new ArgumentNullException(nameof(restart));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _loadedBackend = loadedBackend;

        _baselineModelPath = initialConfig.ResolveModelPath();
        _baselineRuntime = initialConfig.Backend.Runtime;
        _restartRequired = ComputeRestartRequired(initialConfig);

        _session.UpdateSilenceTimeoutSeconds(initialConfig.Silence.TimeoutSeconds);
        _session.UpdateVocabularyBias(_vocabulary.Current.Prompt);
        _vocabulary.SaveCompleted += OnVocabularySaveCompleted;
    }

    public AppConfig CurrentConfig
    {
        get
        {
            lock (_gate)
                return _config;
        }
    }

    public bool RestartRequired
    {
        get
        {
            lock (_gate)
                return _restartRequired;
        }
    }

    public bool IsBackendLoaded => _loadedBackend?.Invoke() is not null;

    public string? LoadedModelPath => _loadedBackend?.Invoke()?.ModelPath;

    public bool IsSettingsOpen
    {
        get
        {
            lock (_gate)
                return _settingsOpen;
        }
    }

    public bool IsSessionActive =>
        _session.State is DictationSessionState.Listening or DictationSessionState.Transcribing;

    public bool CanOpenSettings => !IsSessionActive;

    public bool CanRestart => !IsSessionActive;

    public VocabularyAutoSaver Vocabulary => _vocabulary;

    public event Action<HotkeyGesture>? ActiveHotkeyChanged;

    public event Action<bool>? RestartRequiredChanged;

    public SettingsOpenResult TryOpenSettings()
    {
        lock (_gate)
        {
            if (IsSessionActive)
            {
                _log.Info("settings: open refused; session active");
                return new SettingsOpenResult(SettingsOpenStatus.RefusedActiveSession, SettingsMessages.ActiveSessionMessage);
            }

            if (_settingsOpen)
                return new SettingsOpenResult(SettingsOpenStatus.Opened);

            _settingsOpen = true;
            _hotkeys.Suspend();
            _log.Info("settings: opened; hotkey suspended");
            return new SettingsOpenResult(SettingsOpenStatus.Opened);
        }
    }

    public SettingsCloseResult CloseSettings()
    {
        lock (_gate)
        {
            if (!_settingsOpen)
                return new SettingsCloseResult(true);

            _settingsOpen = false;
            var rearm = _hotkeys.Rearm();
            if (!rearm.Succeeded)
                _log.Error($"settings: failed to re-arm hotkey after close; win32Error={rearm.ErrorCode}");
            var save = _vocabulary.Flush();
            _log.Info($"settings: closed; hotkeyRearmed={rearm.Succeeded}");
            return new SettingsCloseResult(rearm.Succeeded, rearm.ErrorCode, save);
        }
    }

    public HotkeyChangeResult SetHotkey(
        string hotkey,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null)
    {
        if (!HotkeyGesture.TryParse(hotkey, out var gesture) || gesture is null)
            return new HotkeyChangeResult(
                SettingsApplyStatus.InvalidValue,
                _hotkeys.ActiveGesture,
                null,
                Message: $"Invalid hotkey: '{hotkey}'.");

        lock (_gate)
        {
            if (IsSessionActive)
                return new HotkeyChangeResult(
                    SettingsApplyStatus.RefusedActiveSession,
                    _hotkeys.ActiveGesture,
                    gesture,
                    Message: SettingsMessages.ActiveSessionMessage);

            var previousActive = _hotkeys.ActiveGesture;
            var swap = _hotkeys.TryChange(gesture, out var errorCode);
            if (!swap.Succeeded)
                return new HotkeyChangeResult(
                    SettingsApplyStatus.RegistrationFailed,
                    swap.ActiveGesture ?? previousActive,
                    gesture,
                    errorCode,
                    Message: SettingsMessages.HotkeyUnavailableMessage);

            var write = _configStore.SetHotkey(gesture.ToString(), resolveConflict);
            if (!write.Saved)
            {
                if (write.Status == ConfigWriteStatus.Reloaded && write.Config is not null)
                {
                    ApplyConfigLocked(write.Config);
                    var external = write.Config.Hotkey;
                    var restored = _hotkeys.Restore(external);
                    var activeAfterReload = _hotkeys.ActiveGesture ?? external;
                    if (!restored.Succeeded)
                    {
                        _log.Error(
                            $"settings: failed to apply reloaded hotkey {external}; win32Error={restored.ErrorCode}");
                    }

                    if (!SameGesture(previousActive, activeAfterReload))
                        ActiveHotkeyChanged?.Invoke(activeAfterReload);
                    return new HotkeyChangeResult(
                        MapStatus(write.Status),
                        activeAfterReload,
                        gesture,
                        ConfigResult: write,
                        Message: write.Message ?? SettingsMessages.SaveFailedMessage);
                }

                _hotkeys.Restore(previousActive);
                return new HotkeyChangeResult(
                    MapStatus(write.Status),
                    _hotkeys.ActiveGesture ?? previousActive,
                    gesture,
                    ConfigResult: write,
                    Message: write.Message ?? SettingsMessages.SaveFailedMessage);
            }

            ApplyConfigLocked(write.Config!);
            var active = _hotkeys.ActiveGesture ?? gesture;
            _log.Info($"settings: hotkey changed; active={active}");
            ActiveHotkeyChanged?.Invoke(active);
            return new HotkeyChangeResult(SettingsApplyStatus.Applied, active, gesture, ConfigResult: write);
        }
    }

    public AutostartChangeResult SetAutostart(
        bool enabled,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null)
    {
        lock (_gate)
        {
            var previous = _config.Autostart;
            var sync = _autostart.Sync(enabled, _exePath);
            if (sync.Action == AutostartAction.Failed)
            {
                _log.Error("settings: autostart shortcut sync failed; keeping previous value", sync.Error);
                return new AutostartChangeResult(
                    SettingsApplyStatus.ShortcutSyncFailed,
                    previous,
                    sync,
                    Message: SettingsMessages.AutostartSyncFailedMessage);
            }

            var write = _configStore.SetAutostart(enabled, resolveConflict);
            if (!write.Saved)
            {
                if (write.Status == ConfigWriteStatus.Reloaded && write.Config is not null)
                {
                    ApplyConfigLocked(write.Config);
                    var external = write.Config.Autostart;
                    var effectiveSync = sync;
                    if (external != enabled)
                    {
                        effectiveSync = _autostart.Sync(external, _exePath);
                        if (effectiveSync.Action == AutostartAction.Failed)
                            _log.Error("settings: autostart shortcut sync to reloaded config failed", effectiveSync.Error);
                    }

                    return new AutostartChangeResult(
                        MapStatus(write.Status),
                        external,
                        effectiveSync,
                        write,
                        write.Message ?? SettingsMessages.SaveFailedMessage);
                }

                var rollback = _autostart.Sync(previous, _exePath);
                if (rollback.Action == AutostartAction.Failed)
                    _log.Error("settings: autostart shortcut rollback failed", rollback.Error);
                return new AutostartChangeResult(
                    MapStatus(write.Status),
                    _config.Autostart,
                    sync,
                    write,
                    write.Message ?? SettingsMessages.SaveFailedMessage);
            }

            ApplyConfigLocked(write.Config!);
            _log.Info($"settings: autostart updated; enabled={write.Config!.Autostart}");
            return new AutostartChangeResult(
                SettingsApplyStatus.Applied,
                write.Config.Autostart,
                sync,
                write);
        }
    }

    public SilenceChangeResult SetSilenceTimeoutSeconds(
        double timeoutSeconds,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null)
    {
        if (!double.IsFinite(timeoutSeconds) || timeoutSeconds < 0)
            return new SilenceChangeResult(
                SettingsApplyStatus.InvalidValue,
                _config.Silence.TimeoutSeconds,
                Message: "silence.timeoutSeconds must be a finite value >= 0.");

        lock (_gate)
        {
            var write = _configStore.SetSilenceTimeoutSeconds(timeoutSeconds, resolveConflict);
            if (!write.Saved)
            {
                if (write.Status == ConfigWriteStatus.Reloaded && write.Config is not null)
                {
                    ApplyConfigLocked(write.Config);
                    _session.UpdateSilenceTimeoutSeconds(write.Config.Silence.TimeoutSeconds);
                }

                return new SilenceChangeResult(
                    MapStatus(write.Status),
                    _config.Silence.TimeoutSeconds,
                    write,
                    write.Message ?? SettingsMessages.SaveFailedMessage);
            }

            ApplyConfigLocked(write.Config!);
            var effective = write.Config!.Silence.TimeoutSeconds;
            _session.UpdateSilenceTimeoutSeconds(effective);
            _log.Info($"settings: silence.timeoutSeconds updated; timeoutSeconds={effective.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            return new SilenceChangeResult(SettingsApplyStatus.Applied, effective, write);
        }
    }

    public VocabularyUpdateResult UpdateVocabulary(string content)
    {
        var analyzed = _vocabulary.Update(content);
        _session.UpdateVocabularyBias(analyzed.Prompt);
        _log.Info($"settings: vocabulary updated; terms={analyzed.TermCount} prompt={(analyzed.Prompt is null ? "off" : "on")}");
        return new VocabularyUpdateResult(analyzed, true);
    }

    public VocabularySaveResult? FlushVocabulary() => _vocabulary.Flush();

    public ModelFileChangeResult SetModelFile(
        string modelFile,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null)
    {
        lock (_gate)
        {
            var write = _configStore.SetModelFile(modelFile, resolveConflict);
            if (!write.Saved)
            {
                if (write.Status == ConfigWriteStatus.Reloaded && write.Config is not null)
                    ApplyConfigLocked(write.Config);
                return new ModelFileChangeResult(
                    MapStatus(write.Status),
                    _restartRequired,
                    write,
                    write.Message ?? SettingsMessages.SaveFailedMessage);
            }

            ApplyConfigLocked(write.Config!);
            _log.Info($"settings: model.file updated; restartRequired={_restartRequired}");
            return new ModelFileChangeResult(SettingsApplyStatus.Applied, _restartRequired, write);
        }
    }

    public RestartResult Restart()
    {
        lock (_gate)
        {
            if (IsSessionActive)
            {
                _log.Info("settings: restart refused; session active");
                return new RestartResult(RestartStatus.RefusedActiveSession, SettingsMessages.ActiveSessionMessage);
            }

            _log.Info("settings: restart requested");
        }

        _restart.RequestShutdown();
        return new RestartResult(RestartStatus.Requested);
    }

    private void OnVocabularySaveCompleted(VocabularySaveResult result)
    {
        if (!result.Saved)
            return;
        _session.UpdateVocabularyBias(result.Content.Prompt);
        _log.Info("settings: vocabulary save applied live");
    }

    private void ApplyConfigLocked(AppConfig config)
    {
        _config = config;
        var restartRequired = ComputeRestartRequired(config);
        if (restartRequired == _restartRequired)
            return;

        _restartRequired = restartRequired;
        RestartRequiredChanged?.Invoke(restartRequired);
    }

    private bool ComputeRestartRequired(AppConfig config)
    {
        if (_loadedBackend is not null)
        {
            var loaded = _loadedBackend();
            if (loaded is null)
                return false;

            return !PathsEqual(config.ResolveModelPath(), loaded.ModelPath) ||
                   config.Backend.Runtime != loaded.Runtime;
        }

        return !PathsEqual(config.ResolveModelPath(), _baselineModelPath) ||
               config.Backend.Runtime != _baselineRuntime;
    }

    private static bool PathsEqual(string? left, string? right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool SameGesture(HotkeyGesture? left, HotkeyGesture? right) =>
        left is not null && right is not null &&
        string.Equals(left.ToString(), right.ToString(), StringComparison.OrdinalIgnoreCase);

    private static SettingsApplyStatus MapStatus(ConfigWriteStatus status) => status switch
    {
        ConfigWriteStatus.Saved => SettingsApplyStatus.Applied,
        ConfigWriteStatus.InvalidValue => SettingsApplyStatus.InvalidValue,
        ConfigWriteStatus.Conflict => SettingsApplyStatus.ConfigConflict,
        ConfigWriteStatus.Cancelled => SettingsApplyStatus.ConfigCancelled,
        ConfigWriteStatus.Reloaded => SettingsApplyStatus.ConfigReloaded,
        ConfigWriteStatus.ReadFailed => SettingsApplyStatus.ConfigReadFailed,
        ConfigWriteStatus.ParseFailed => SettingsApplyStatus.ConfigParseFailed,
        ConfigWriteStatus.WriteFailed => SettingsApplyStatus.ConfigWriteFailed,
        _ => SettingsApplyStatus.ConfigWriteFailed,
    };

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _vocabulary.SaveCompleted -= OnVocabularySaveCompleted;
        _vocabulary.Dispose();
    }
}
