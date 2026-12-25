using System.Globalization;
using Stt.Config;
using Stt.Logging;
using Stt.Settings;
using Stt.Vocabulary;

namespace Stt.Settings;

public static class SettingsUiMessages
{
    public const string SaveFailedFallback = "could not save config — retry";
    public const string ConfigReloaded =
        "config.json changed externally — reloaded the external value; your change was not saved";
    public const string ConfigCancelled =
        "change cancelled — config.json has a newer value for this setting";
    public const string VocabularySaveFailed = "could not save vocabulary — retry";
    public const string VocabularySizeWarning =
        "Vocabulary exceeds 1,500 characters — the engine may truncate the bias prompt.";
    public const string ResetConfirm =
        "Reset General settings to defaults (hotkey, autostart, and silence timeout)? " +
        "Vocabulary and Transcription Model settings are not changed.";
    public const string UnsavedVocabularyCloseConfirm =
        "Vocabulary changes have not been saved. Close Settings anyway?";
    public const string VocabularySaveFailedCloseConfirm =
        "Vocabulary could not be saved. Close Settings anyway?";
    public const string DownloadCloseConfirm =
        "A download is in progress. Cancel the download and close Settings?";
    public const string HotkeyRearmFailed = "could not re-arm the Toggle hotkey — restart stt";
    public const string SilenceTimeoutInvalid =
        "silence.timeoutSeconds must be between 0 and 3600 in 0.5 s steps.";
}

/// <summary>
/// Headless presenter for the Settings Window shell, General tab, and Vocabulary tab.
/// Owns validation, rollback, retry, reset, conflict prompts, setup state, and close guards;
/// WinForms controls bind thinly to this state and commands.
/// </summary>
public sealed class SettingsPresenter : IDisposable
{
    public const double MinSilenceTimeoutSeconds = 0;
    public const double MaxSilenceTimeoutSeconds = 3600;
    public const double SilenceTimeoutStep = 0.5;

    private readonly SettingsService _service;
    private readonly IAppLog _log;
    private readonly ISettingsDownloadGuard? _downloadGuard;
    private SetupState _setupState;
    private string? _lastHotkeyAttempt;
    private bool? _lastAutostartAttempt;
    private double? _lastSilenceAttempt;
    private bool _disposed;

    public SettingsPresenter(
        SettingsService service,
        SetupState setupState,
        IAppLog log,
        ISettingsDownloadGuard? downloadGuard = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _setupState = setupState ?? throw new ArgumentNullException(nameof(setupState));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _downloadGuard = downloadGuard;
        _service.Vocabulary.SaveCompleted += OnVocabularySaveCompleted;
    }

    public event Action? StateChanged;

    /// <summary>Modal Reload / Overwrite / Cancel prompt wired by the view.</summary>
    public Func<ConfigConflict, ConfigConflictDecision> ResolveConflict { get; set; } =
        _ => ConfigConflictDecision.Cancel;

    /// <summary>Confirmation prompt wired by the view (reset, unsaved close, download close).</summary>
    public Func<string, bool> Confirm { get; set; } = _ => false;

    public SetupState SetupState => _setupState;

    public string? SetupMessage => _setupState.Message;

    public bool IsSetupRequired => _setupState.IsSetupRequired;

    public bool IsHardwareUnsupported => _setupState.HardwareUnsupported;

    public string HotkeyText => _service.CurrentConfig.Hotkey.ToString();

    public bool Autostart => _service.CurrentConfig.Autostart;

    public double SilenceTimeoutSeconds => _service.CurrentConfig.Silence.TimeoutSeconds;

    public string SilenceTimeoutDisplay => FormatSilenceTimeout(SilenceTimeoutSeconds);

    public string VocabularyText => _service.Vocabulary.Current.Content;

    public int VocabularyTermCount => _service.Vocabulary.Current.TermCount;

    public int VocabularyCharacterCount => _service.Vocabulary.Current.CharacterCount;

    public bool VocabularyExceedsWarning => _service.Vocabulary.Current.ExceedsSizeWarning;

    public string? VocabularyWarning => VocabularyExceedsWarning ? SettingsUiMessages.VocabularySizeWarning : null;

    public bool HasUnwrittenVocabulary => _service.Vocabulary.HasPendingSave;

    public bool IsDownloadInProgress => _downloadGuard?.IsDownloadActive ?? false;

    public string? HotkeyError { get; private set; }

    public bool CanRetryHotkey { get; private set; }

    public string? AutostartError { get; private set; }

    public bool CanRetryAutostart { get; private set; }

    public string? SilenceTimeoutError { get; private set; }

    public bool CanRetrySilenceTimeout { get; private set; }

    public string? VocabularyError { get; private set; }

    public bool CanRetryVocabulary { get; private set; }

    public void UpdateSetupState(SetupState state)
    {
        _setupState = state ?? throw new ArgumentNullException(nameof(state));
        RaiseChanged();
    }

    public static string FormatSilenceTimeout(double seconds)
    {
        if (seconds == 0)
            return "Off";
        return seconds.ToString("0.#", CultureInfo.InvariantCulture) + " s";
    }

    public static bool IsValidSilenceTimeout(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < MinSilenceTimeoutSeconds || seconds > MaxSilenceTimeoutSeconds)
            return false;
        var steps = seconds / SilenceTimeoutStep;
        return Math.Abs(steps - Math.Round(steps)) < 1e-9;
    }

    public HotkeyChangeResult SetHotkey(string? hotkey)
    {
        _lastHotkeyAttempt = hotkey;
        var result = _service.SetHotkey(hotkey ?? string.Empty, ResolveConflict);
        if (result.Status == SettingsApplyStatus.Applied)
        {
            HotkeyError = null;
            CanRetryHotkey = false;
            _lastHotkeyAttempt = null;
        }
        else
        {
            var failure = DescribeFailure(result.Status, result.Message);
            HotkeyError = failure.Message;
            CanRetryHotkey = failure.CanRetry && _lastHotkeyAttempt is not null;
        }

        RaiseChanged();
        return result;
    }

    public HotkeyChangeResult? RetryHotkey()
    {
        if (!CanRetryHotkey || _lastHotkeyAttempt is null)
            return null;
        return SetHotkey(_lastHotkeyAttempt);
    }

    public AutostartChangeResult SetAutostart(bool enabled)
    {
        _lastAutostartAttempt = enabled;
        var result = _service.SetAutostart(enabled, ResolveConflict);
        if (result.Status == SettingsApplyStatus.Applied)
        {
            AutostartError = null;
            CanRetryAutostart = false;
            _lastAutostartAttempt = null;
        }
        else
        {
            var failure = DescribeFailure(result.Status, result.Message);
            AutostartError = failure.Message;
            CanRetryAutostart = failure.CanRetry && _lastAutostartAttempt is not null;
        }

        RaiseChanged();
        return result;
    }

    public AutostartChangeResult? RetryAutostart()
    {
        if (!CanRetryAutostart || _lastAutostartAttempt is null)
            return null;
        return SetAutostart(_lastAutostartAttempt.Value);
    }

    public SilenceChangeResult SetSilenceTimeoutSeconds(double seconds)
    {
        if (!IsValidSilenceTimeout(seconds))
        {
            SilenceTimeoutError = SettingsUiMessages.SilenceTimeoutInvalid;
            CanRetrySilenceTimeout = false;
            RaiseChanged();
            return new SilenceChangeResult(
                SettingsApplyStatus.InvalidValue,
                SilenceTimeoutSeconds,
                Message: SettingsUiMessages.SilenceTimeoutInvalid);
        }

        if (seconds == 0)
            seconds = 0;

        _lastSilenceAttempt = seconds;
        var result = _service.SetSilenceTimeoutSeconds(seconds, ResolveConflict);
        if (result.Status == SettingsApplyStatus.Applied)
        {
            SilenceTimeoutError = null;
            CanRetrySilenceTimeout = false;
            _lastSilenceAttempt = null;
        }
        else
        {
            var failure = DescribeFailure(result.Status, result.Message);
            SilenceTimeoutError = failure.Message;
            CanRetrySilenceTimeout = failure.CanRetry && _lastSilenceAttempt is not null;
        }

        RaiseChanged();
        return result;
    }

    public SilenceChangeResult? RetrySilenceTimeout()
    {
        if (!CanRetrySilenceTimeout || _lastSilenceAttempt is null)
            return null;
        return SetSilenceTimeoutSeconds(_lastSilenceAttempt.Value);
    }

    public bool ResetGeneral()
    {
        if (!Confirm(SettingsUiMessages.ResetConfirm))
            return false;

        var allApplied = true;

        var hotkey = SetHotkey(AppConfig.DefaultHotkey);
        if (!hotkey.Succeeded)
            allApplied = false;

        var autostart = SetAutostart(AppConfig.DefaultAutostart);
        if (!autostart.Succeeded)
            allApplied = false;

        var silence = SetSilenceTimeoutSeconds(AppConfig.DefaultSilenceTimeoutSeconds);
        if (!silence.Succeeded)
            allApplied = false;

        _log.Info($"settings: general reset requested; allApplied={allApplied}");
        return allApplied;
    }

    public void UpdateVocabularyText(string? text)
    {
        text ??= string.Empty;
        if (string.Equals(text, _service.Vocabulary.Current.Content, StringComparison.Ordinal))
            return;

        _service.UpdateVocabulary(text);
        RaiseChanged();
    }

    public VocabularySaveResult? RetryVocabulary()
    {
        var result = _service.FlushVocabulary();
        if (result is not null)
            ApplyVocabularyResult(result);
        else
        {
            VocabularyError = null;
            CanRetryVocabulary = false;
            RaiseChanged();
        }

        return result;
    }

    /// <summary>
    /// Called by the view's FormClosing. Confirms/cancels active downloads, warns and flushes
    /// unwritten Vocabulary, and warns when a write failed. False keeps the window open.
    /// </summary>
    public bool TryClose()
    {
        if (IsDownloadInProgress)
        {
            if (!Confirm(SettingsUiMessages.DownloadCloseConfirm))
                return false;
            _downloadGuard?.CancelDownload();
        }

        if (_service.Vocabulary.HasPendingSave)
        {
            if (!Confirm(SettingsUiMessages.UnsavedVocabularyCloseConfirm))
                return false;

            var flush = _service.FlushVocabulary();
            if (flush is not null)
            {
                ApplyVocabularyResult(flush);
                if (!flush.Saved && !Confirm(SettingsUiMessages.VocabularySaveFailedCloseConfirm))
                    return false;
            }
        }

        return true;
    }

    private void OnVocabularySaveCompleted(VocabularySaveResult result)
    {
        ApplyVocabularyResult(result);
    }

    private void ApplyVocabularyResult(VocabularySaveResult result)
    {
        if (result.Saved)
        {
            VocabularyError = null;
            CanRetryVocabulary = false;
        }
        else
        {
            VocabularyError = SettingsUiMessages.VocabularySaveFailed;
            CanRetryVocabulary = true;
        }

        RaiseChanged();
    }

    private static (string Message, bool CanRetry) DescribeFailure(
        SettingsApplyStatus status,
        string? serviceMessage)
    {
        return status switch
        {
            SettingsApplyStatus.ConfigReloaded => (SettingsUiMessages.ConfigReloaded, false),
            SettingsApplyStatus.ConfigCancelled or SettingsApplyStatus.ConfigConflict =>
                (SettingsUiMessages.ConfigCancelled, false),
            SettingsApplyStatus.ConfigWriteFailed or SettingsApplyStatus.ConfigReadFailed or
                SettingsApplyStatus.ConfigParseFailed =>
                (string.IsNullOrWhiteSpace(serviceMessage) ? SettingsUiMessages.SaveFailedFallback : serviceMessage!, true),
            SettingsApplyStatus.RegistrationFailed =>
                (string.IsNullOrWhiteSpace(serviceMessage) ? SettingsMessages.HotkeyUnavailableMessage : serviceMessage!, false),
            SettingsApplyStatus.InvalidValue =>
                (string.IsNullOrWhiteSpace(serviceMessage) ? "invalid value" : serviceMessage!, false),
            SettingsApplyStatus.ShortcutSyncFailed =>
                (string.IsNullOrWhiteSpace(serviceMessage) ? SettingsMessages.AutostartSyncFailedMessage : serviceMessage!, false),
            _ => (string.IsNullOrWhiteSpace(serviceMessage) ? SettingsUiMessages.SaveFailedFallback : serviceMessage!, false),
        };
    }

    private void RaiseChanged() => StateChanged?.Invoke();

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _service.Vocabulary.SaveCompleted -= OnVocabularySaveCompleted;
    }
}

internal static class ConfigConflictFieldNames
{
    public static string DisplayName(ConfigField field) => field switch
    {
        ConfigField.Hotkey => "hotkey",
        ConfigField.Autostart => "autostart",
        ConfigField.SilenceTimeoutSeconds => "silence.timeoutSeconds",
        ConfigField.ModelFile => "model.file",
        _ => field.ToString(),
    };
}
