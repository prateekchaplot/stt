using System.Globalization;
using System.Diagnostics;
using Stt.Config;
using Stt.Formatting;
using Stt.Hardware;
using Stt.Logging;
using Stt.Models;
using Stt.Notices;

namespace Stt.Settings;

/// <summary>Provisioning, progress, and download-result activation for <see cref="ModelsDiagnosticsPresenter"/>.</summary>
public sealed partial class ModelsDiagnosticsPresenter
{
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
            installed = _snapshot.Models.FirstOrDefault(model => model.IsInstalled && IsModelFitEnabled(model.Model.Id));
        if (installed is null)
        {
            var message = _hardware.IsSupported
                ? "No installed fitting Transcription Model is available to repair Silero VAD."
                : "Silero VAD repair requires supported hardware.";
            var failure = RejectDownload(message);
            return Task.FromResult(failure);
        }

        return RunDownloadAsync(installed.Model, autoActivateOnFirstRun: false, repairVad: true);
    }

    public async Task WaitForDownloadToStopAsync()
    {
        Task wait;
        lock (_gate)
            wait = _downloadCompletion?.Task ?? Task.CompletedTask;
        CancelDownload();
        try
        {
            await wait.ConfigureAwait(false);
        }
        catch
        {
            // Closing is best-effort; the download result carries its own outcome.
        }
    }

    private async Task<ModelProvisioningResult> RunDownloadAsync(
        TranscriptionModelEntry entry,
        bool autoActivateOnFirstRun,
        bool repairVad)
    {
        CancellationTokenSource? cts = null;
        TaskCompletionSource? completion = null;
        lock (_gate)
        {
            if (_activeCts is null)
            {
                cts = new CancellationTokenSource();
                completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _activeCts = cts;
                _downloadCompletion = completion;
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
            const string busyMessage = "A Transcription Model download is already in progress.";
            _log.Error("models: download rejected: " + busyMessage);
            return Failure(ModelProvisioningErrorKind.Busy, busyMessage);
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
                "Transcription Model provisioning failed: " + ex.Message);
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
            await ApplyDownloadResultOnUiThreadAsync(entry, result, autoActivateOnFirstRun, repairVad)
                .ConfigureAwait(false);
        }
        finally
        {
            RaiseStateChanged();
            lock (_gate)
            {
                if (ReferenceEquals(_downloadCompletion, completion))
                    _downloadCompletion = null;
            }

            completion!.TrySetResult();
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
                    $"({ByteSizeFormatter.FormatBytes(progress.BytesReceived)} / " +
                    $"{ByteSizeFormatter.FormatBytes(progress.TotalBytes)})";
            }
        }

        DownloadProgressChanged?.Invoke();
    }

    private Task ApplyDownloadResultOnUiThreadAsync(
        TranscriptionModelEntry entry,
        ModelProvisioningResult result,
        bool autoActivateOnFirstRun,
        bool repairVad)
    {
        var work = new Func<Task>(() => ApplyDownloadResultAsync(entry, result, autoActivateOnFirstRun, repairVad));
        return UiThreadInvoke is { } invoke ? invoke(work) : work();
    }

    private Task ApplyDownloadResultAsync(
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
            return Task.CompletedTask;

        if (autoActivateOnFirstRun && !_settings.IsBackendLoaded && !HasUsableActiveModel())
        {
            var current = snapshot.ForModel(entry.Id);
            if (!current.IsActive)
            {
                var activation = _store.ActivateModel(entry, ResolveConflict);
                if (activation.Status == ModelActivationStatus.Activated)
                {
                    lock (_gate)
                    {
                        _statusMessage = $"{entry.DisplayName} installed and set as the active Transcription Model.";
                        _activationError = null;
                    }
                }
                else if (!activation.Succeeded && activation.Status != ModelActivationStatus.AlreadyActive)
                {
                    lock (_gate)
                        _activationError = activation.Message ?? "Could not activate the downloaded Transcription Model.";
                }

                RefreshSnapshotOnly();
            }
        }

        RaiseSetupStateChanged(EvaluateSetupState());
        return Task.CompletedTask;
    }

    private bool HasUsableActiveModel()
    {
        var activePath = _settings.CurrentConfig.ResolveModelPath();
        if (string.IsNullOrWhiteSpace(activePath))
            return false;

        try
        {
            return File.Exists(activePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private bool IsModelFitEnabled(string modelId) =>
        _recommendation.Models.Any(fit => fit.Model.Id == modelId && fit.IsEnabled);

    private bool IsRuntimeLoadedModel(InstalledModelInfo model)
    {
        var loaded = _settings.LoadedModelPath;
        if (string.IsNullOrWhiteSpace(loaded))
            return false;

        return string.Equals(NormalizePath(loaded), model.FilePath, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizePath(string path)
    {
        var expanded = PathExpansion.Expand(path);
        try
        {
            return Path.GetFullPath(expanded);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return expanded;
        }
    }

    private void RefreshSnapshotOnly()
    {
        var snapshot = _store.Scan();
        lock (_gate)
            _snapshot = snapshot;
    }

    private SetupState EvaluateSetupState() =>
        SetupStateEvaluator.Evaluate(_settings.CurrentConfig, null, _hardware);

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
}
