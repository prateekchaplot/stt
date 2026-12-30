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
        "Vocabulary exceeds 1,500 characters — the Transcription Backend may truncate the bias prompt.";
    public const string ResetConfirm =
        "Reset General settings to defaults (hotkey, autostart, and silence rule delay)? " +
        "Vocabulary and Transcription Model settings are not changed.";
    public const string UnsavedVocabularyCloseConfirm =
        "Vocabulary changes have not been saved. Close Settings anyway?";
    public const string VocabularySaveFailedCloseConfirm =
        "Vocabulary could not be saved. Close Settings anyway?";
    public const string DownloadCloseConfirm =
        "A Transcription Model download is in progress. Cancel the download and close Settings?";
    public const string HotkeyRearmFailed = "could not re-arm the Toggle hotkey — restart Murmur";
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
    private readonly FieldAttempt<string> _hotkeyAttempt = new();
    private readonly FieldAttempt<bool> _autostartAttempt = new();
    private readonly FieldAttempt<double> _silenceAttempt = new();
    private SetupState _setupState;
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

    public string? HotkeyError => _hotkeyAttempt.Error;

    public bool CanRetryHotkey => _hotkeyAttempt.CanRetry;

    public string? AutostartError => _autostartAttempt.Error;

    public bool CanRetryAutostart => _autostartAttempt.CanRetry;

    public string? SilenceTimeoutError => _silenceAttempt.Error;

    public bool CanRetrySilenceTimeout => _silenceAttempt.CanRetry;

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
        var attempt = hotkey ?? string.Empty;
        var result = _service.SetHotkey(attempt, ResolveConflict);
        _hotkeyAttempt.Apply(attempt, result.Status, result.Message);
        RaiseChanged();
        return result;
    }

    public HotkeyChangeResult? RetryHotkey()
    {
        if (!CanRetryHotkey)
            return null;
        return SetHotkey(_hotkeyAttempt.Value);
    }

    public AutostartChangeResult SetAutostart(bool enabled)
    {
        var result = _service.SetAutostart(enabled, ResolveConflict);
        _autostartAttempt.Apply(enabled, result.Status, result.Message);
        RaiseChanged();
        return result;
    }

    public AutostartChangeResult? RetryAutostart()
    {
        if (!CanRetryAutostart)
            return null;
        return SetAutostart(_autostartAttempt.Value);
    }

    public SilenceChangeResult SetSilenceTimeoutSeconds(double seconds)
    {
        if (!IsValidSilenceTimeout(seconds))
        {
            _silenceAttempt.Fail(SettingsUiMessages.SilenceTimeoutInvalid);
            RaiseChanged();
            return new SilenceChangeResult(
                SettingsApplyStatus.InvalidValue,
                SilenceTimeoutSeconds,
                Message: SettingsUiMessages.SilenceTimeoutInvalid);
        }

        var result = _service.SetSilenceTimeoutSeconds(seconds, ResolveConflict);
        _silenceAttempt.Apply(seconds, result.Status, result.Message);
        RaiseChanged();
        return result;
    }

    public SilenceChangeResult? RetrySilenceTimeout()
    {
        if (!CanRetrySilenceTimeout)
            return null;
        return SetSilenceTimeoutSeconds(_silenceAttempt.Value);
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
    /// Called by the view's FormClosing. Confirms/cancels active downloads and waits for their
    /// cleanup, warns and flushes unwritten Vocabulary, and warns when a write failed. False
    /// keeps the window open.
    /// </summary>
    public async Task<bool> TryCloseAsync()
    {
        if (IsDownloadInProgress)
        {
            if (!Confirm(SettingsUiMessages.DownloadCloseConfirm))
                return false;
            if (_downloadGuard is not null)
            {
                _downloadGuard.CancelDownload();
                await _downloadGuard.WaitForDownloadToStopAsync();
            }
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

    /// <summary>Synchronous compatibility wrapper for non-UI callers.</summary>
    public bool TryClose() => TryCloseAsync().GetAwaiter().GetResult();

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

    private sealed class FieldAttempt<T>
    {
        private T _value = default!;
        private bool _hasAttempt;

        public string? Error { get; private set; }

        public bool CanRetry { get; private set; }

        public T Value => _value;

        public void Apply(T value, SettingsApplyStatus status, string? serviceMessage)
        {
            if (status == SettingsApplyStatus.Applied)
            {
                _value = default!;
                _hasAttempt = false;
                Error = null;
                CanRetry = false;
                return;
            }

            _value = value;
            _hasAttempt = true;
            var failure = DescribeFailure(status, serviceMessage);
            Error = failure.Message;
            CanRetry = failure.CanRetry;
        }

        public void Fail(string message)
        {
            Error = message;
            CanRetry = _hasAttempt;
        }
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
