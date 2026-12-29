using System.Globalization;
using System.Diagnostics;
using Stt.Config;
using Stt.Formatting;
using Stt.Hardware;
using Stt.Logging;
using Stt.Models;
using Stt.Notices;

namespace Stt.Settings;

public interface IModelsDiagnosticsShell
{
    void OpenFolder(string path);

    void SetClipboardText(string text);
}

public sealed class SystemModelsDiagnosticsShell : IModelsDiagnosticsShell
{
    public void OpenFolder(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "\"" + Path.GetFullPath(path) + "\"",
            UseShellExecute = true,
        });
    }

    public void SetClipboardText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        global::System.Windows.Forms.Clipboard.SetText(text);
    }
}

public sealed record TranscriptionModelItem(
    TranscriptionModelEntry Model,
    string SizeText,
    string ExactBytesText,
    string VramText,
    string ReferenceText,
    string AccuracyText,
    bool IsEnabled,
    bool IsRecommended,
    bool CanDownload,
    bool IsInstalled,
    bool IsPartial,
    bool IsActive,
    bool IsDownloading,
    string StatusText,
    string? DisabledReason,
    string DownloadButtonText,
    bool CanActivate,
    bool CanDelete,
    string? DownloadError,
    bool CanRetryDownload)
{
    public string Id => Model.Id;

    public string DisplayName => Model.DisplayName;

    public long ExactBytes => Model.ExactBytes;

    public string Sha256Text => "SHA-256: " + Model.Sha256;

    public string RecommendedLabel => IsRecommended ? "Recommended" : string.Empty;

    public string SpeedSummaryText => "RTF " + FormatRtfRange(Model.Reference);

    public string AccuracySummaryText => Model.Accuracy.ContentWer is { } wer
        ? $"{wer.ToString("0.####", CultureInfo.InvariantCulture)} content WER"
        : ModelAccuracy.NotMeasuredText;

    public string ShortAccuracyText => AccuracySummaryText;

    public string SummaryText =>
        $"Size: {SizeText} · {VramText} · {SpeedSummaryText} · {AccuracySummaryText}";

    private static string FormatRtfRange(ReferenceMeasurements reference) =>
        string.Equals(reference.RtfMin, reference.RtfMax)
            ? reference.RtfMin.ToString("0.###", CultureInfo.InvariantCulture)
            : reference.RtfMin.ToString("0.###", CultureInfo.InvariantCulture) + "–" +
              reference.RtfMax.ToString("0.###", CultureInfo.InvariantCulture);
}

/// <summary>
/// Headless view-model and command surface for the Models and Diagnostics tabs:
/// the Hardware Report, catalog fit and recommendation, explicit provisioning,
/// installed Transcription Model management, restart action, notices, and folder shortcuts.
/// </summary>
public sealed partial class ModelsDiagnosticsPresenter : ISettingsDownloadGuard, IDisposable
{
    private const string UnknownModelMessage = "Unknown Transcription Model.";

    private readonly SettingsService _settings;
    private readonly ModelCatalog _catalog;
    private readonly HardwareReport _hardware;
    private readonly ModelProvisioningService _provisioning;
    private readonly InstalledModelStore _store;
    private readonly AppPaths _paths;
    private readonly string _appVersion;
    private readonly IModelsDiagnosticsShell _shell;
    private readonly IAppLog _log;
    private readonly object _gate = new();
    private readonly ModelRecommendation _recommendation;

    private InstalledModelsSnapshot _snapshot;
    private string? _shellError;
    private string? _downloadError;
    private string? _statusMessage;
    private string? _activationError;
    private string? _deleteError;
    private string? _restartError;
    private string? _activeDownloadModelId;
    private string? _activeDownloadDisplayName;
    private string? _lastDownloadAttemptId;
    private string? _lastDownloadFailureId;
    private string? _lastActivationAttemptId;
    private string? _lastDeleteAttemptId;
    private bool _lastDownloadWasRepairVad;
    private CancellationTokenSource? _activeCts;
    private TaskCompletionSource? _downloadCompletion;
    private bool _canRetryDownload;
    private bool _canRetryActivation;
    private bool _canRetryDelete;
    private double _downloadProgress;
    private string? _downloadStageText;
    private bool _disposed;

    public ModelsDiagnosticsPresenter(
        SettingsService settings,
        ModelCatalog catalog,
        HardwareReport hardware,
        ModelProvisioningService provisioning,
        InstalledModelStore store,
        AppPaths paths,
        string appVersion,
        IModelsDiagnosticsShell shell,
        IAppLog log)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _hardware = hardware ?? throw new ArgumentNullException(nameof(hardware));
        _provisioning = provisioning ?? throw new ArgumentNullException(nameof(provisioning));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _appVersion = appVersion ?? throw new ArgumentNullException(nameof(appVersion));
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _recommendation = ModelCatalogRanker.Rank(_catalog, _hardware);
        _snapshot = _store.Scan();
        _settings.RestartRequiredChanged += OnRestartRequiredChanged;
    }

    public event Action? StateChanged;

    public event Action? DownloadProgressChanged;

    public event Action<SetupState>? SetupStateChanged;

    /// <summary>Marshals background download completion/activation prompts onto the UI thread.</summary>
    public Func<Func<Task>, Task>? UiThreadInvoke { get; set; }

    public Func<string, bool> Confirm { get; set; } = _ => false;

    public Func<ConfigConflict, ConfigConflictDecision> ResolveConflict { get; set; } =
        _ => ConfigConflictDecision.Cancel;

    public string AppVersionText => _appVersion;

    public bool IsHardwareSupported => _hardware.IsSupported;

    public string GpuNameText => _hardware.NvidiaGpuName ?? "No NVIDIA GPU detected";

    public string VramText => _hardware.TotalVramMb is { } vram
        ? vram.ToString("N0", CultureInfo.InvariantCulture) + " MB total VRAM"
        : "VRAM unavailable";

    public string FreeDiskText => ByteSizeFormatter.FormatBytes(_hardware.FreeDiskBytes) + " free disk";

    public string RuntimeStatusText => _hardware.RuntimeStatusText;

    public string? GuidanceText => string.IsNullOrWhiteSpace(_hardware.Guidance)
        ? _recommendation.Guidance
        : _hardware.Guidance;

    public bool HasGuidance => !string.IsNullOrWhiteSpace(GuidanceText);

    public string NoticesText => ThirdPartyNotices.RenderText();

    public string? ShellError
    {
        get { lock (_gate) return _shellError; }
    }

    public string ActiveModelText
    {
        get
        {
            var snapshot = Snapshot;
            var active = snapshot.Models.FirstOrDefault(model => model.IsActive);
            if (active is not null)
                return active.Model.DisplayName;
            var configured = _settings.CurrentConfig.ResolveModelPath();
            return string.IsNullOrWhiteSpace(configured) ? "No active Transcription Model" : configured;
        }
    }

    public string? ReferenceMachineText
    {
        get
        {
            var sharedMachine = SharedReferenceMachine;
            return sharedMachine is null
                ? null
                : "Reference Machine: " + sharedMachine;
        }
    }

    private string? SharedReferenceMachine
    {
        get
        {
            string? shared = null;
            foreach (var entry in _catalog.Entries)
            {
                var machine = entry.Reference.Machine;
                if (shared is null)
                    shared = machine;
                else if (!string.Equals(shared, machine, StringComparison.Ordinal))
                    return null;
            }

            return string.IsNullOrWhiteSpace(shared) ? null : shared;
        }
    }

    public IReadOnlyList<TranscriptionModelItem> TranscriptionModels
    {
        get
        {
            var snapshot = Snapshot;
            var sharedMachine = SharedReferenceMachine;
            var isDownloadActive = IsDownloadActive;
            var activeDownloadModelId = ActiveDownloadModelId;
            string? failedDownloadModelId;
            string? downloadErrorText;
            bool canRetryFailedDownload;
            lock (_gate)
            {
                failedDownloadModelId = _lastDownloadFailureId;
                downloadErrorText = _downloadError;
                canRetryFailedDownload =
                    _canRetryDownload && _activeCts is null && _lastDownloadFailureId is not null;
            }

            var items = new List<TranscriptionModelItem>();
            foreach (var fit in _recommendation.Models)
            {
                var entry = fit.Model;
                var installed = snapshot.ForModel(entry.Id);
                var isInstalled = installed.State == InstalledModelState.Installed;
                var isPartial = installed.State == InstalledModelState.Partial;
                var isRuntimeLoaded = IsRuntimeLoadedModel(installed);
                var status = installed.State switch
                {
                    InstalledModelState.Installed when installed.IsActive => "Active",
                    InstalledModelState.Installed => "Installed",
                    InstalledModelState.Partial => "Partially downloaded",
                    _ => "Not installed",
                };
                var isDownloading = string.Equals(activeDownloadModelId, entry.Id, StringComparison.Ordinal);
                var isDownloadFailed = !isDownloading &&
                                       downloadErrorText is not null &&
                                       string.Equals(failedDownloadModelId, entry.Id, StringComparison.Ordinal);
                var canDownload = fit.IsEnabled && !isInstalled && !isDownloadActive && !isDownloadFailed;
                var includeMachine = sharedMachine is null ||
                                     !string.Equals(entry.Reference.Machine, sharedMachine, StringComparison.Ordinal);
                items.Add(new TranscriptionModelItem(
                    Model: entry,
                    SizeText: ByteSizeFormatter.FormatBytes(entry.ExactBytes),
                    ExactBytesText: ByteSizeFormatter.FormatExactBytes(entry.ExactBytes),
                    VramText: FormatVram(entry),
                    ReferenceText: FormatReference(entry, includeMachine),
                    AccuracyText: entry.Accuracy.DisplayText,
                    IsEnabled: fit.IsEnabled,
                    IsRecommended: fit.IsRecommended,
                    CanDownload: canDownload,
                    IsInstalled: isInstalled,
                    IsPartial: isPartial,
                    IsActive: installed.IsActive,
                    IsDownloading: isDownloading,
                    StatusText: isDownloading ? "Downloading" : status,
                    DisabledReason: fit.DisabledReason,
                    DownloadButtonText: isDownloading
                        ? "Downloading..."
                        : isPartial ? "Retry download" : "Download",
                    CanActivate: isInstalled &&
                                 !installed.IsActive &&
                                 !isDownloadActive &&
                                 fit.IsEnabled,
                    CanDelete: !installed.IsActive &&
                               !isRuntimeLoaded &&
                               (isInstalled || isPartial) &&
                               !isDownloadActive,
                    DownloadError: isDownloadFailed ? downloadErrorText : null,
                    CanRetryDownload: isDownloadFailed && canRetryFailedDownload));
            }

            return items;
        }
    }

    public string SileroVadStatusText
    {
        get
        {
            var vad = Snapshot.Vad;
            return vad.IsInstalled
                ? "Silero VAD: installed (" + ByteSizeFormatter.FormatExactBytes(vad.SizeBytes) + ")"
                : vad.State == InstalledModelState.Partial
                    ? "Silero VAD: partial download (" + ByteSizeFormatter.FormatExactBytes(vad.SizeBytes) + ")"
                    : "Silero VAD: missing";
        }
    }

    public bool IsSileroVadInstalled => Snapshot.Vad.IsInstalled;

    public bool CanRepairVad
    {
        get
        {
            var snapshot = Snapshot;
            return !snapshot.Vad.IsInstalled &&
                   _hardware.IsSupported &&
                   snapshot.Models.Any(model => model.IsInstalled && IsModelFitEnabled(model.Model.Id));
        }
    }

    public string? VadRepairMessage
    {
        get
        {
            var snapshot = Snapshot;
            if (snapshot.Vad.IsInstalled)
                return null;
            if (snapshot.Models.Any(model => model.IsInstalled && IsModelFitEnabled(model.Model.Id)))
                return "Silero VAD is missing while a Transcription Model is installed. Use Repair Silero VAD to download and verify it.";
            if (snapshot.Models.Any(model => model.IsInstalled))
                return "Silero VAD repair requires supported hardware and a fitting installed Transcription Model.";
            return "Silero VAD is downloaded and verified automatically with the first Transcription Model.";
        }
    }

    public bool IsDownloadActive
    {
        get
        {
            lock (_gate)
                return _activeCts is not null;
        }
    }

    public bool IsVerifying
    {
        get
        {
            lock (_gate)
                return _activeCts is not null &&
                       _downloadStageText is not null &&
                       _downloadStageText.StartsWith("Verifying", StringComparison.Ordinal);
        }
    }

    public double DownloadProgress
    {
        get
        {
            lock (_gate)
                return _downloadProgress;
        }
    }

    public string? ActiveDownloadModelId
    {
        get
        {
            lock (_gate)
                return _activeDownloadModelId;
        }
    }

    public string? ActiveDownloadDisplayName
    {
        get
        {
            lock (_gate)
                return _activeDownloadDisplayName;
        }
    }

    public string DownloadProgressText
    {
        get
        {
            lock (_gate)
                return _downloadStageText ?? string.Empty;
        }
    }

    public string? DownloadError
    {
        get
        {
            lock (_gate)
                return _downloadError;
        }
    }

    public bool CanRetryDownload
    {
        get
        {
            lock (_gate)
                return _canRetryDownload && _activeCts is null && _lastDownloadFailureId is not null;
        }
    }

    public string? StatusMessage
    {
        get
        {
            lock (_gate)
                return _statusMessage;
        }
    }

    public bool RestartRequired => _settings.RestartRequired;

    public string? RestartRequiredMessage => RestartRequired
        ? "Restart stt to use the new Transcription Model."
        : null;

    public string? ActivationError
    {
        get
        {
            lock (_gate)
                return _activationError;
        }
    }

    public bool CanRetryActivation
    {
        get
        {
            lock (_gate)
                return _canRetryActivation && _lastActivationAttemptId is not null;
        }
    }

    public string? RestartError
    {
        get
        {
            lock (_gate)
                return _restartError;
        }
    }

    public string? DeleteError
    {
        get
        {
            lock (_gate)
                return _deleteError;
        }
    }

    public bool CanRetryDelete
    {
        get
        {
            lock (_gate)
                return _canRetryDelete && _lastDeleteAttemptId is not null;
        }
    }

    public bool CanRestart => !IsDownloadActive && _settings.CanRestart;

    public ModelActivationResult ActivateModel(string modelId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_catalog.TryGet(modelId, out var entry) || entry is null)
            return UnknownModelActivation(modelId);

        var targetPath = Path.GetFullPath(entry.LocalPath(_paths.ModelsDirectory));
        var fit = _recommendation.Models.FirstOrDefault(item => item.Model.Id == entry.Id);
        if (fit is null || !fit.IsEnabled)
        {
            var message = fit?.DisabledReason ?? "This Transcription Model cannot run on the detected hardware.";
            lock (_gate)
            {
                _activationError = message;
                _canRetryActivation = false;
                _lastActivationAttemptId = null;
            }

            _log.Error($"models: activation rejected for non-fitting model={entry.FileName}: {message}");
            RaiseStateChanged();
            return new ModelActivationResult(
                ModelActivationStatus.Disabled,
                entry,
                targetPath,
                RestartRequired: false,
                Message: message);
        }

        if (IsDownloadActive)
        {
            var busy = new ModelActivationResult(
                ModelActivationStatus.ConfigWriteFailed,
                entry,
                targetPath,
                RestartRequired: false,
                Message: "Wait for the active download to finish before switching Transcription Models.");
            lock (_gate)
            {
                _activationError = busy.Message;
                _canRetryActivation = false;
                _lastActivationAttemptId = null;
            }

            RaiseStateChanged();
            return busy;
        }

        var result = _store.ActivateModel(entry, ResolveConflict);

        lock (_gate)
        {
            if (result.Status == ModelActivationStatus.Activated)
            {
                _activationError = null;
                _canRetryActivation = false;
                _lastActivationAttemptId = null;
                _statusMessage = result.RestartRequired
                    ? $"{entry.DisplayName} is now the active Transcription Model. Restart stt to use it."
                    : $"{entry.DisplayName} is now the active Transcription Model.";
            }
            else if (result.Status == ModelActivationStatus.AlreadyActive)
            {
                _activationError = null;
                _canRetryActivation = false;
                _lastActivationAttemptId = null;
                _statusMessage = $"{entry.DisplayName} is already the active Transcription Model.";
            }
            else
            {
                _activationError = result.Message ?? DefaultActivationError(result.Status);
                _canRetryActivation = result.Status == ModelActivationStatus.ConfigWriteFailed;
                _lastActivationAttemptId = _canRetryActivation ? modelId : null;
            }
        }

        RefreshSnapshotOnly();
        if (result.Succeeded)
            RaiseSetupStateChanged(EvaluateSetupState());
        RaiseStateChanged();
        return result;
    }

    public ModelActivationResult? RetryActivation()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string? modelId;
        lock (_gate)
        {
            if (!_canRetryActivation || _lastActivationAttemptId is null)
                return null;
            modelId = _lastActivationAttemptId;
        }

        return ActivateModel(modelId);
    }

    private ModelActivationResult UnknownModelActivation(string modelId)
    {
        var fallback = FallbackModel();
        lock (_gate)
        {
            _activationError = UnknownModelMessage;
            _canRetryActivation = false;
            _lastActivationAttemptId = null;
        }

        _log.Error($"models: activate rejected for unknown id '{modelId}'");
        RaiseStateChanged();
        return new ModelActivationResult(
            ModelActivationStatus.NotInstalled,
            fallback,
            string.Empty,
            RestartRequired: false,
            Message: UnknownModelMessage);
    }

    private TranscriptionModelEntry FallbackModel() =>
        _catalog.Entries.Count > 0 ? _catalog.Entries[0] : ModelCatalog.Fp16Entry;

    private static string DefaultActivationError(ModelActivationStatus status) => status switch
    {
        ModelActivationStatus.NotInstalled => "The Transcription Model is not installed. Download it first.",
        ModelActivationStatus.Disabled => "This Transcription Model cannot run on the detected hardware.",
        ModelActivationStatus.ConfigConflict => "model.file changed externally; choose Reload, Overwrite, or Cancel.",
        ModelActivationStatus.ConfigCancelled => SettingsUiMessages.ConfigCancelled,
        ModelActivationStatus.ConfigReloaded => SettingsUiMessages.ConfigReloaded,
        ModelActivationStatus.ConfigWriteFailed => SettingsUiMessages.SaveFailedFallback,
        _ => "Could not switch the active Transcription Model.",
    };

    public ModelDeleteResult DeleteModel(string modelId) => DeleteModelInternal(modelId, skipConfirmation: false);

    public ModelDeleteResult? RetryDelete()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string? modelId;
        lock (_gate)
        {
            if (!_canRetryDelete || _lastDeleteAttemptId is null)
                return null;
            modelId = _lastDeleteAttemptId;
        }

        return DeleteModelInternal(modelId, skipConfirmation: true);
    }

    private ModelDeleteResult DeleteModelInternal(string modelId, bool skipConfirmation)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_catalog.TryGet(modelId, out var entry) || entry is null)
        {
            var fallback = FallbackModel();
            lock (_gate)
            {
                _deleteError = UnknownModelMessage;
                _canRetryDelete = false;
                _lastDeleteAttemptId = null;
            }

            _log.Error($"models: delete rejected for unknown id '{modelId}'");
            RaiseStateChanged();
            return new ModelDeleteResult(ModelDeleteStatus.NotInstalled, fallback, string.Empty, Message: UnknownModelMessage);
        }

        if (IsDownloadActive)
        {
            const string busyMessage = "Wait for the active download to finish before deleting Transcription Models.";
            lock (_gate)
            {
                _deleteError = busyMessage;
                _canRetryDelete = false;
                _lastDeleteAttemptId = null;
            }

            RaiseStateChanged();
            return new ModelDeleteResult(
                ModelDeleteStatus.FileError,
                entry,
                Path.GetFullPath(entry.LocalPath(_paths.ModelsDirectory)),
                Message: busyMessage);
        }

        var snapshot = Snapshot;
        var info = snapshot.Models.FirstOrDefault(model => model.Model.Id == entry.Id);
        if (info is not null && (info.IsActive || IsRuntimeLoadedModel(info)))
        {
            var protectedResult = _store.DeleteModel(entry, confirmed: true);
            lock (_gate)
            {
                _deleteError = protectedResult.Message ?? "The active Transcription Model cannot be deleted.";
                _canRetryDelete = false;
                _lastDeleteAttemptId = null;
            }

            RaiseStateChanged();
            return protectedResult;
        }

        if (info is null || info.State == InstalledModelState.Missing)
        {
            var missingResult = _store.DeleteModel(entry, confirmed: true);
            lock (_gate)
            {
                _deleteError = missingResult.Message ?? $"{entry.DisplayName} is not installed.";
                _canRetryDelete = false;
                _lastDeleteAttemptId = null;
            }

            RaiseStateChanged();
            return missingResult;
        }

        var sizeText = ByteSizeFormatter.FormatExactBytes(info.SizeBytes);
        if (!skipConfirmation && !Confirm(
                $"Delete {entry.DisplayName} ({sizeText})? " +
                "Only this Transcription Model file is removed; the shared Silero VAD is kept."))
        {
            var declined = _store.DeleteModel(entry, confirmed: false);
            lock (_gate)
            {
                _deleteError = null;
                _statusMessage = "Deletion cancelled.";
                _canRetryDelete = false;
                _lastDeleteAttemptId = null;
            }

            RaiseStateChanged();
            return declined;
        }

        var result = _store.DeleteModel(entry, confirmed: true);
        lock (_gate)
        {
            if (result.IsDeleted)
            {
                _deleteError = null;
                _statusMessage = $"{entry.DisplayName} deleted. Shared Silero VAD was kept.";
                _canRetryDelete = false;
                _lastDeleteAttemptId = null;
            }
            else
            {
                _deleteError = result.Message ?? $"Could not delete {entry.DisplayName}.";
                _canRetryDelete = result.Status == ModelDeleteStatus.FileError;
                _lastDeleteAttemptId = _canRetryDelete ? modelId : null;
            }
        }

        RefreshSnapshotOnly();
        if (result.IsDeleted)
            RaiseSetupStateChanged(EvaluateSetupState());
        RaiseStateChanged();
        return result;
    }

    public RestartResult RestartApp()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsDownloadActive)
        {
            const string message = "Wait for the current download to finish before restarting stt.";
            lock (_gate)
                _restartError = message;
            RaiseStateChanged();
            return new RestartResult(RestartStatus.Failed, message);
        }

        try
        {
            var result = _settings.Restart();
            lock (_gate)
            {
                if (result.Requested)
                {
                    _restartError = null;
                    _statusMessage = "Restarting stt...";
                }
                else
                {
                    _restartError = result.Message ?? SettingsMessages.ActiveSessionMessage;
                }
            }

            RaiseStateChanged();
            return result;
        }
        catch (Exception ex)
        {
            _log.Error("models: restart action failed", ex);
            var message = "Could not restart stt: " + ex.Message + ". Close and reopen stt manually.";
            lock (_gate)
                _restartError = message;
            RaiseStateChanged();
            return new RestartResult(RestartStatus.Failed, message);
        }
    }


    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _onReport;

        public InlineProgress(Action<T> onReport) => _onReport = onReport;

        public void Report(T value) => _onReport(value);
    }

    public bool CopyGuidance()
    {
        var guidance = GuidanceText;
        if (string.IsNullOrWhiteSpace(guidance))
            return false;

        try
        {
            _shell.SetClipboardText(guidance);
            SetShellError(null);
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("settings: failed to copy hardware guidance", ex);
            SetShellError("Could not copy guidance: " + ex.Message);
            return false;
        }
    }

    public void OpenDataFolder() => OpenFolderSafe(_paths.DataDirectory, "data");

    public void OpenLogsFolder() => OpenFolderSafe(_paths.LogsDirectory, "logs");

    private void OpenFolderSafe(string path, string label)
    {
        try
        {
            _shell.OpenFolder(path);
            SetShellError(null);
        }
        catch (Exception ex)
        {
            _log.Error($"settings: failed to open {label} folder", ex);
            SetShellError($"Could not open the {label} folder: {ex.Message}");
        }
    }

    private void SetShellError(string? message)
    {
        lock (_gate)
            _shellError = message;
        RaiseStateChanged();
    }

    private InstalledModelsSnapshot Snapshot
    {
        get
        {
            lock (_gate)
                return _snapshot;
        }
    }

    public void Refresh()
    {
        RefreshSnapshotOnly();
        RaiseStateChanged();
    }

    private static string FormatVram(TranscriptionModelEntry entry) =>
        $"{entry.PeakVramMb.ToString("N0", CultureInfo.InvariantCulture)} MB peak VRAM";

    private static string FormatReference(TranscriptionModelEntry entry, bool includeMachine)
    {
        var r = entry.Reference;
        var second = string.Equals(r.RtfMin, r.RtfMax)
            ? r.RtfMin.ToString("0.###", CultureInfo.InvariantCulture)
            : r.RtfMin.ToString("0.###", CultureInfo.InvariantCulture) + "–" +
              r.RtfMax.ToString("0.###", CultureInfo.InvariantCulture);
        var load = string.Equals(r.LoadSecondsMin, r.LoadSecondsMax)
            ? r.LoadSecondsMin.ToString("0.#", CultureInfo.InvariantCulture) + " s"
            : r.LoadSecondsMin.ToString("0.#", CultureInfo.InvariantCulture) + "–" +
              r.LoadSecondsMax.ToString("0.#", CultureInfo.InvariantCulture) + " s";
        var parts = new List<string>();
        if (includeMachine)
            parts.Add($"Reference Machine: {r.Machine}");
        parts.Add($"corpus: {r.Corpus}");
        parts.Add($"RTF {second} (speed)");
        parts.Add($"load {load}");
        if (r.Clip120SecondsMin is { } c120Min && r.Clip120SecondsMax is { } c120Max)
        {
            parts.Add(string.Equals(c120Min, c120Max)
                ? $"120 s clip {c120Min.ToString("0.#", CultureInfo.InvariantCulture)} s"
                : $"120 s clip {c120Min.ToString("0.#", CultureInfo.InvariantCulture)}–{c120Max.ToString("0.#", CultureInfo.InvariantCulture)} s");
        }

        if (r.Clip5Seconds is { } clip5)
            parts.Add($"5 s clip {clip5.ToString("0.##", CultureInfo.InvariantCulture)} s");

        return string.Join("; ", parts);
    }

    private void OnRestartRequiredChanged(bool restartRequired) => RaiseStateChanged();

    private void RaiseStateChanged() => StateChanged?.Invoke();

    private void RaiseSetupStateChanged(SetupState state) => SetupStateChanged?.Invoke(state);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _settings.RestartRequiredChanged -= OnRestartRequiredChanged;
        CancelDownload();
    }
}
