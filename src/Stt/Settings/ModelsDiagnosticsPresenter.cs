using System.Globalization;
using System.Diagnostics;
using Stt.Config;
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

public sealed record CatalogModelItem(
    TranscriptionModelEntry Model,
    string Id,
    string DisplayName,
    long ExactBytes,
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
    string DownloadButtonText)
{
    public string RecommendedLabel => IsRecommended ? "Recommended" : string.Empty;
}

public sealed record InstalledModelItem(
    TranscriptionModelEntry Model,
    string Id,
    string DisplayName,
    long SizeBytes,
    string SizeText,
    InstalledModelState State,
    string StateText,
    bool IsActive,
    bool IsInstalled,
    bool IsPartial,
    bool CanActivate,
    bool CanDelete);

/// <summary>
/// Headless view-model and command surface for the Models &amp; Diagnostics tab:
/// hardware/runtime status, catalog fit and recommendation, explicit provisioning,
/// installed-model management, restart action, notices, and folder shortcuts.
/// </summary>
public sealed class ModelsDiagnosticsPresenter : ISettingsDownloadGuard, IDisposable
{
    private readonly SettingsService _settings;
    private readonly ModelCatalog _catalog;
    private readonly HardwareReport _hardware;
    private readonly ModelProvisioningService _provisioning;
    private readonly InstalledModelStore _store;
    private readonly AppPaths _paths;
    private readonly string _appVersion;
    private readonly IModelsDiagnosticsShell _shell;
    private readonly IAppLog _log;
    private readonly Func<bool> _isBackendLoaded;
    private readonly object _gate = new();
    private readonly ModelRecommendation _recommendation;

    private InstalledModelsSnapshot _snapshot;
    private string? _shellError;
    private string? _downloadError;
    private string? _statusMessage;
    private string? _activationError;
    private string? _deleteError;
    private string? _restartError;
    private bool _restartRequired;
    private string? _activeDownloadModelId;
    private string? _activeDownloadDisplayName;
    private string? _lastDownloadAttemptId;
    private string? _lastDownloadFailureId;
    private bool _lastDownloadWasRepairVad;
    private CancellationTokenSource? _activeCts;
    private bool _canRetryDownload;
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
        IAppLog log,
        Func<bool>? isBackendLoaded = null)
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
        _isBackendLoaded = isBackendLoaded ?? (() => false);
        _recommendation = ModelCatalogRanker.Rank(_catalog, _hardware);
        _snapshot = _store.Scan();
    }

    public event Action? StateChanged;

    public event Action<SetupState>? SetupStateChanged;

    public Func<string, bool> Confirm { get; set; } = _ => false;

    public Func<ConfigConflict, ConfigConflictDecision> ResolveConflict { get; set; } =
        _ => ConfigConflictDecision.Cancel;

    public string AppVersionText => _appVersion;

    public bool IsHardwareSupported => _hardware.IsSupported;

    public string GpuNameText => _hardware.NvidiaGpuName ?? "No NVIDIA GPU detected";

    public string VramText => _hardware.TotalVramMb is { } vram
        ? vram.ToString("N0", CultureInfo.InvariantCulture) + " MB total VRAM"
        : "VRAM unavailable";

    public string FreeDiskText => FormatBytes(_hardware.FreeDiskBytes) + " free disk";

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

    public IReadOnlyList<CatalogModelItem> CatalogItems
    {
        get
        {
            var snapshot = Snapshot;
            var items = new List<CatalogModelItem>();
            foreach (var fit in _recommendation.Models)
            {
                var entry = fit.Model;
                var installed = snapshot.ForModel(entry.Id);
                var isInstalled = installed.State == InstalledModelState.Installed;
                var isPartial = installed.State == InstalledModelState.Partial;
                var status = installed.State switch
                {
                    InstalledModelState.Installed when installed.IsActive => "Active",
                    InstalledModelState.Installed => "Installed",
                    InstalledModelState.Partial => "Partially downloaded",
                    _ => "Not installed",
                };
                var isDownloading = string.Equals(ActiveDownloadModelId, entry.Id, StringComparison.Ordinal);
                var canDownload = fit.IsEnabled && !isInstalled && !IsDownloadActive;
                items.Add(new CatalogModelItem(
                    Model: entry,
                    Id: entry.Id,
                    DisplayName: entry.DisplayName,
                    ExactBytes: entry.ExactBytes,
                    SizeText: FormatBytes(entry.ExactBytes),
                    ExactBytesText: FormatExactBytes(entry.ExactBytes),
                    VramText: FormatVram(entry),
                    ReferenceText: FormatReference(entry),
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
                        : isPartial ? "Retry download" : "Download"));
            }

            return items;
        }
    }

    public IReadOnlyList<InstalledModelItem> InstalledModels
    {
        get
        {
            var snapshot = Snapshot;
            return snapshot.Models.Select(model => new InstalledModelItem(
                Model: model.Model,
                Id: model.Model.Id,
                DisplayName: model.Model.DisplayName,
                SizeBytes: model.SizeBytes,
                SizeText: FormatExactBytes(model.SizeBytes),
                State: model.State,
                StateText: model.State switch
                {
                    InstalledModelState.Installed when model.IsActive => "Active",
                    InstalledModelState.Installed => "Installed",
                    InstalledModelState.Partial => "Partial",
                    _ => "Missing",
                },
                IsActive: model.IsActive,
                IsInstalled: model.IsInstalled,
                IsPartial: model.IsPartial,
                CanActivate: model.IsInstalled && !model.IsActive && !IsDownloadActive,
                CanDelete: !model.IsActive &&
                           (model.IsInstalled || model.IsPartial) &&
                           !IsDownloadActive)).ToArray();
        }
    }

    public string SileroVadStatusText
    {
        get
        {
            var vad = Snapshot.Vad;
            return vad.IsInstalled
                ? "Silero VAD: installed (" + FormatExactBytes(vad.SizeBytes) + ")"
                : vad.State == InstalledModelState.Partial
                    ? "Silero VAD: partial download (" + FormatExactBytes(vad.SizeBytes) + ")"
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
                   snapshot.Models.Any(model => model.IsInstalled);
        }
    }

    public string? VadRepairMessage
    {
        get
        {
            var snapshot = Snapshot;
            if (snapshot.Vad.IsInstalled)
                return null;
            if (snapshot.Models.Any(model => model.IsInstalled))
                return "Silero VAD is missing while a Transcription Model is installed. Use Repair Silero VAD to download and verify it.";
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

    public bool IsDownloading => IsDownloadActive;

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

    public bool RestartRequired
    {
        get
        {
            lock (_gate)
                return _restartRequired;
        }
    }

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

    public bool CanRestart => !IsDownloadActive && _settings.CanRestart;

    public ModelActivationResult ActivateModel(string modelId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_catalog.TryGet(modelId, out var entry) || entry is null)
            return UnknownModelActivation(modelId);

        if (IsDownloadActive)
        {
            var busy = new ModelActivationResult(
                ModelActivationStatus.ConfigWriteFailed,
                entry,
                Path.GetFullPath(entry.LocalPath(_paths.ModelsDirectory)),
                RestartRequired: false,
                Message: "Wait for the active download to finish before switching Transcription Models.");
            lock (_gate)
                _activationError = busy.Message;
            RaiseStateChanged();
            return busy;
        }

        var backendLoaded = _isBackendLoaded();
        var result = _store.ActivateModel(entry, backendLoaded, ResolveConflict);

        lock (_gate)
        {
            if (result.Status == ModelActivationStatus.Activated)
            {
                if (result.RestartRequired)
                    _restartRequired = true;
                _activationError = null;
                _statusMessage = result.RestartRequired
                    ? $"{entry.DisplayName} is now the active Transcription Model. Restart stt to use it."
                    : $"{entry.DisplayName} is now the active Transcription Model.";
            }
            else if (result.Status == ModelActivationStatus.AlreadyActive)
            {
                _activationError = null;
                _statusMessage = $"{entry.DisplayName} is already the active Transcription Model.";
            }
            else
            {
                _activationError = result.Message ?? DefaultActivationError(result.Status);
            }
        }

        RefreshSnapshotOnly();
        if (result.Succeeded)
            RaiseSetupStateChanged(EvaluateSetupState());
        RaiseStateChanged();
        return result;
    }

    private ModelActivationResult UnknownModelActivation(string modelId)
    {
        var fallback = _catalog.Entries.Count > 0 ? _catalog.Entries[0] : ModelCatalog.Fp16Entry;
        const string message = "Unknown Transcription Model.";
        lock (_gate)
            _activationError = message;
        _log.Error($"models: activate rejected for unknown id '{modelId}'");
        RaiseStateChanged();
        return new ModelActivationResult(
            ModelActivationStatus.NotInstalled,
            fallback,
            string.Empty,
            RestartRequired: false,
            Message: message);
    }

    private static string DefaultActivationError(ModelActivationStatus status) => status switch
    {
        ModelActivationStatus.NotInstalled => "The Transcription Model is not installed. Download it first.",
        ModelActivationStatus.ConfigConflict => "model.file changed externally; choose Reload, Overwrite, or Cancel.",
        ModelActivationStatus.ConfigCancelled => SettingsUiMessages.ConfigCancelled,
        ModelActivationStatus.ConfigReloaded => SettingsUiMessages.ConfigReloaded,
        ModelActivationStatus.ConfigWriteFailed => SettingsUiMessages.SaveFailedFallback,
        _ => "Could not switch the active Transcription Model.",
    };

    public ModelDeleteResult DeleteModel(string modelId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_catalog.TryGet(modelId, out var entry) || entry is null)
        {
            var fallback = _catalog.Entries.Count > 0 ? _catalog.Entries[0] : ModelCatalog.Fp16Entry;
            const string message = "Unknown Transcription Model.";
            lock (_gate)
                _deleteError = message;
            RaiseStateChanged();
            return new ModelDeleteResult(ModelDeleteStatus.NotInstalled, fallback, string.Empty, Message: message);
        }

        if (IsDownloadActive)
        {
            const string busyMessage = "Wait for the active download to finish before deleting Transcription Models.";
            lock (_gate)
                _deleteError = busyMessage;
            RaiseStateChanged();
            return new ModelDeleteResult(
                ModelDeleteStatus.FileError,
                entry,
                Path.GetFullPath(entry.LocalPath(_paths.ModelsDirectory)),
                Message: busyMessage);
        }

        var snapshot = Snapshot;
        var info = snapshot.Models.FirstOrDefault(model => model.Model.Id == entry.Id);
        if (info is not null && info.IsActive)
        {
            var protectedResult = _store.DeleteModel(entry, confirmed: true);
            lock (_gate)
                _deleteError = protectedResult.Message ?? "The active Transcription Model cannot be deleted.";
            RaiseStateChanged();
            return protectedResult;
        }

        if (info is null || info.State == InstalledModelState.Missing)
        {
            var missingResult = _store.DeleteModel(entry, confirmed: true);
            lock (_gate)
                _deleteError = missingResult.Message ?? $"{entry.DisplayName} is not installed.";
            RaiseStateChanged();
            return missingResult;
        }

        var sizeText = FormatExactBytes(info.SizeBytes);
        if (!Confirm(
                $"Delete {entry.DisplayName} ({sizeText})? " +
                "Only this Transcription Model file is removed; the shared Silero VAD is kept."))
        {
            var declined = _store.DeleteModel(entry, confirmed: false);
            lock (_gate)
            {
                _deleteError = null;
                _statusMessage = "Deletion cancelled.";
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
            }
            else
            {
                _deleteError = result.Message ?? $"Could not delete {entry.DisplayName}.";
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

    public void CancelDownload()
    {
        CancellationTokenSource? cts;
        lock (_gate)
            cts = _activeCts;
        if (cts is null)
            return;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public Task<ModelProvisioningResult> DownloadAsync(string modelId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_catalog.TryGet(modelId, out var entry) || entry is null)
            return Task.FromResult(RejectDownload($"Unknown Transcription Model '{modelId}'."));

        var fit = _recommendation.Models.FirstOrDefault(item => item.Model.Id == entry.Id);
        if (fit is null || !fit.IsEnabled)
            return Task.FromResult(RejectDownload(
                fit?.DisabledReason ?? "This Transcription Model cannot run on the detected hardware."));

        return RunDownloadAsync(entry, autoActivateOnFirstRun: true, repairVad: false);
    }

    public async Task<ModelProvisioningResult?> RetryDownloadAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string? modelId;
        lock (_gate)
        {
            if (!_canRetryDownload || _activeCts is not null)
                return null;
            modelId = _lastDownloadFailureId ?? _lastDownloadAttemptId;
        }

        if (!_catalog.TryGet(modelId ?? string.Empty, out var entry) || entry is null)
            return null;

        var fit = _recommendation.Models.FirstOrDefault(item => item.Model.Id == entry.Id);
        if (fit is null || !fit.IsEnabled)
        {
            RejectDownload(fit?.DisabledReason ?? "This Transcription Model cannot run on the detected hardware.");
            return null;
        }

        var wasRepairVad = _lastDownloadWasRepairVad;
        return await RunDownloadAsync(entry, autoActivateOnFirstRun: !wasRepairVad, repairVad: wasRepairVad);
    }

    public Task<ModelProvisioningResult> RepairVadAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        InstalledModelInfo? installed;
        lock (_gate)
            installed = _snapshot.Models.FirstOrDefault(model => model.IsInstalled);
        if (installed is null)
        {
            var failure = RejectDownload("No installed Transcription Model is available to repair Silero VAD.");
            return Task.FromResult(failure);
        }

        return RunDownloadAsync(installed.Model, autoActivateOnFirstRun: false, repairVad: true);
    }

    private async Task<ModelProvisioningResult> RunDownloadAsync(
        TranscriptionModelEntry entry,
        bool autoActivateOnFirstRun,
        bool repairVad)
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            if (_activeCts is not null)
            {
                _downloadError = "A model download is already in progress.";
                _canRetryDownload = false;
                _lastDownloadFailureId = null;
                cts = null!;
            }
            else
            {
                cts = new CancellationTokenSource();
                _activeCts = cts;
                _activeDownloadModelId = entry.Id;
                _activeDownloadDisplayName = entry.DisplayName;
                _downloadProgress = 0;
                _downloadStageText = "Starting download — " + entry.FileName;
                _downloadError = null;
                _canRetryDownload = false;
                _statusMessage = null;
                _lastDownloadAttemptId = entry.Id;
                _lastDownloadFailureId = null;
                _lastDownloadWasRepairVad = repairVad;
            }
        }

        if (cts is null)
        {
            RaiseStateChanged();
            return Failure(
                ModelProvisioningErrorKind.Busy,
                "A model download is already in progress.");
        }

        RaiseStateChanged();

        var progress = new InlineProgress<ModelDownloadProgress>(value => OnDownloadProgress(entry, value));
        ModelProvisioningResult result;
        try
        {
            result = await _provisioning.ProvisionAsync(entry, progress, cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Error("models: download threw unexpectedly", ex);
            result = Failure(
                ModelProvisioningErrorKind.FileError,
                "Model provisioning failed: " + ex.Message);
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_activeCts, cts))
                {
                    _activeCts = null;
                    _activeDownloadModelId = null;
                    _activeDownloadDisplayName = null;
                }
            }

            cts.Dispose();
        }

        try
        {
            await ApplyDownloadResultAsync(entry, result, autoActivateOnFirstRun, repairVad).ConfigureAwait(false);
        }
        finally
        {
            RaiseStateChanged();
        }

        return result;
    }

    private void OnDownloadProgress(TranscriptionModelEntry entry, ModelDownloadProgress progress)
    {
        if (_disposed)
            return;
        lock (_gate)
        {
            if (_activeCts is null || _activeDownloadModelId != entry.Id)
                return;
            _downloadProgress = progress.Fraction;
            if (progress.Stage == ModelProvisioningStage.Verifying)
            {
                _downloadStageText = $"Verifying {progress.FileName} (SHA-256)...";
            }
            else
            {
                var percent = (int)Math.Round(progress.Fraction * 100);
                _downloadStageText =
                    $"Downloading {progress.FileName} — {percent}% " +
                    $"({FormatBytes(progress.BytesReceived)} / {FormatBytes(progress.TotalBytes)})";
            }
        }

        RaiseStateChanged();
    }

    private async Task ApplyDownloadResultAsync(
        TranscriptionModelEntry entry,
        ModelProvisioningResult result,
        bool autoActivateOnFirstRun,
        bool repairVad)
    {
        var snapshot = _store.Scan();
        lock (_gate)
        {
            _snapshot = snapshot;
            switch (result.Status)
            {
                case ModelProvisioningStatus.Installed:
                case ModelProvisioningStatus.AlreadyInstalled:
                    _downloadError = null;
                    _canRetryDownload = false;
                    _lastDownloadFailureId = null;
                    _downloadProgress = 1;
                    _downloadStageText = string.Empty;
                    _statusMessage = repairVad
                        ? "Silero VAD installed and verified."
                        : $"{entry.DisplayName} installed and verified. Silero VAD is ready.";
                    break;
                case ModelProvisioningStatus.Cancelled:
                    _downloadError = "Download cancelled.";
                    _canRetryDownload = true;
                    _lastDownloadFailureId = entry.Id;
                    _downloadStageText = string.Empty;
                    break;
                default:
                    _downloadError = result.Error?.Message ?? "Download failed.";
                    _canRetryDownload = true;
                    _lastDownloadFailureId = entry.Id;
                    _downloadStageText = string.Empty;
                    break;
            }
        }

        if (!result.Succeeded)
            return;

        if (autoActivateOnFirstRun && !_isBackendLoaded())
        {
            var current = snapshot.ForModel(entry.Id);
            if (!current.IsActive)
            {
                var activation = _store.ActivateModel(entry, backendLoaded: false, ResolveConflict);
                if (activation.Status == ModelActivationStatus.Activated)
                {
                    lock (_gate)
                        _statusMessage = $"{entry.DisplayName} installed and set as the active Transcription Model.";
                }
                else if (!activation.Succeeded && activation.Status != ModelActivationStatus.AlreadyActive)
                {
                    lock (_gate)
                        _activationError = activation.Message ?? "Could not activate the downloaded Transcription Model.";
                }

                RefreshSnapshotOnly();
            }
        }

        if (result.Succeeded)
            RaiseSetupStateChanged(EvaluateSetupState());
    }

    private void RefreshSnapshotOnly()
    {
        var snapshot = _store.Scan();
        lock (_gate)
            _snapshot = snapshot;
    }

    private SetupState EvaluateSetupState()
    {
        try
        {
            var config = ConfigLoader.LoadOrCreate(_paths.ConfigPath, _log).Config;
            return SetupStateEvaluator.Evaluate(config, _store.SileroVadPath, _hardware);
        }
        catch (Exception ex)
        {
            _log.Error("models: failed to evaluate setup state after provisioning", ex);
            return SetupStateEvaluator.Evaluate(_settings.CurrentConfig, _store.SileroVadPath, _hardware);
        }
    }

    private ModelProvisioningResult RejectDownload(string message)
    {
        lock (_gate)
        {
            _downloadError = message;
            _canRetryDownload = false;
            _lastDownloadFailureId = null;
            _lastDownloadAttemptId = null;
            _downloadStageText = string.Empty;
        }

        _log.Error("models: download rejected: " + message);
        RaiseStateChanged();
        return Failure(ModelProvisioningErrorKind.Rejected, message);
    }

    private static ModelProvisioningResult Failure(ModelProvisioningErrorKind kind, string message) =>
        new(
            ModelProvisioningStatus.Failed,
            string.Empty,
            Error: new ModelProvisioningError(kind, message));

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
        $"{entry.PeakVramMb.ToString("N0", CultureInfo.InvariantCulture)} MB peak VRAM (reference machine: {entry.Reference.Machine})";

    private static string FormatReference(TranscriptionModelEntry entry)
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
        var parts = new List<string>
        {
            $"Reference: {r.Machine}",
            $"corpus: {r.Corpus}",
            $"RTF {second} (speed)",
            $"load {load}",
        };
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

    public static string FormatExactBytes(long bytes) =>
        bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes";

    public static string FormatBytes(long bytes)
    {
        if (bytes >= 1_000_000_000L)
            return (bytes / 1_000_000_000.0).ToString("0.##", CultureInfo.InvariantCulture) + " GB";
        if (bytes >= 1_000_000L)
            return (bytes / 1_000_000.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
        if (bytes >= 1_000L)
            return (bytes / 1_000.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
        return bytes.ToString(CultureInfo.InvariantCulture) + " bytes";
    }

    private void RaiseStateChanged() => StateChanged?.Invoke();

    private void RaiseSetupStateChanged(SetupState state) => SetupStateChanged?.Invoke(state);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        CancelDownload();
    }
}
