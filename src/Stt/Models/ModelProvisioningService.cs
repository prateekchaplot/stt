using System.Buffers;
using System.Security.Cryptography;
using Stt.Logging;

namespace Stt.Models;

public enum ModelProvisioningStatus
{
    Installed,
    AlreadyInstalled,
    Cancelled,
    Failed,
}

public enum ModelProvisioningErrorKind
{
    InsufficientDisk,
    HashMismatch,
    SizeMismatch,
    NetworkError,
    FileError,
    Disposed,
    Busy,
    Rejected,
}

public enum ModelProvisioningArtifact
{
    TranscriptionModel,
    SileroVad,
}

public enum ModelProvisioningStage
{
    Downloading,
    Verifying,
}

public sealed record ModelDownloadProgress(
    ModelProvisioningArtifact Artifact,
    string FileName,
    ModelProvisioningStage Stage,
    long BytesReceived,
    long TotalBytes)
{
    public double Fraction => TotalBytes <= 0
        ? 0
        : Math.Clamp((double)BytesReceived / TotalBytes, 0, 1);
}

public sealed record ModelProvisioningError(
    ModelProvisioningErrorKind Kind,
    string Message,
    Exception? Exception = null);

public sealed record ModelProvisioningResult(
    ModelProvisioningStatus Status,
    string ModelsDirectory,
    string? ModelPath = null,
    string? VadPath = null,
    ModelProvisioningError? Error = null)
{
    public bool Succeeded => Status is ModelProvisioningStatus.Installed or ModelProvisioningStatus.AlreadyInstalled;

    public bool IsCancelled => Status == ModelProvisioningStatus.Cancelled;
}

public sealed record ModelProvisioningOptions
{
    /// <summary>Attempts per artifact for transient network open/read failures. Hash mismatch never retries.</summary>
    public int MaxNetworkAttempts { get; init; } = 1;
}

/// <summary>Injectable HTTP seam for pinned provisioning downloads (no test makes a real network call).</summary>
public interface IModelDownloadSource
{
    Task<Stream> OpenReadAsync(Uri url, CancellationToken cancellationToken);
}

/// <summary>Injectable free-disk seam for the preflight check.</summary>
public interface IModelDiskSpaceProbe
{
    long GetFreeBytes(string directory);
}

/// <summary>
/// Explicit-request downloader/verifier for pinned Transcription Models and Silero VAD.
/// Streams to a deterministic .part file in the models directory, verifies SHA-256, and only
/// then moves the verified file to its final name. No background work starts on construction;
/// closing the service cancels any active download and waits for partial cleanup.
/// </summary>
public sealed class ModelProvisioningService : IDisposable, IAsyncDisposable
{
    private const int BufferSize = 80 * 1024;

    private readonly AppPaths _paths;
    private readonly IModelDownloadSource _source;
    private readonly IModelDiskSpaceProbe _diskSpace;
    private readonly IAppLog _log;
    private readonly ModelProvisioningOptions _options;
    private readonly ModelArtifact _vadArtifact;
    private readonly object _gate = new();

    private CancellationTokenSource? _activeCts;
    private Task<ModelProvisioningResult>? _activeTask;
    private bool _disposed;

    public ModelProvisioningService(
        AppPaths paths,
        IModelDownloadSource downloadSource,
        IModelDiskSpaceProbe diskSpace,
        IAppLog log,
        ModelProvisioningOptions? options = null)
        : this(paths, downloadSource, diskSpace, log, options, SileroVadArtifact.Artifact)
    {
    }

    internal ModelProvisioningService(
        AppPaths paths,
        IModelDownloadSource downloadSource,
        IModelDiskSpaceProbe diskSpace,
        IAppLog log,
        ModelProvisioningOptions? options,
        ModelArtifact vadArtifact)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _source = downloadSource ?? throw new ArgumentNullException(nameof(downloadSource));
        _diskSpace = diskSpace ?? throw new ArgumentNullException(nameof(diskSpace));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _options = options ?? new ModelProvisioningOptions();
        _vadArtifact = vadArtifact ?? throw new ArgumentNullException(nameof(vadArtifact));
    }

    public string ModelsDirectory => _paths.ModelsDirectory;

    public static ModelProvisioningService CreateDefault(
        AppPaths paths,
        IAppLog log,
        ModelProvisioningOptions? options = null) =>
        new(paths, new HttpModelDownloadSource(), new SystemModelDiskSpaceProbe(), log, options);

    public Task<ModelProvisioningResult> ProvisionAsync(
        TranscriptionModelEntry entry,
        IProgress<ModelDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        lock (_gate)
        {
            if (_disposed)
            {
                return Task.FromResult(Failure(
                    _paths.ModelsDirectory,
                    ModelProvisioningErrorKind.Disposed,
                    "The Transcription Model provisioning service is closed."));
            }

            if (_activeTask is { IsCompleted: false })
            {
                return Task.FromResult(Failure(
                    _paths.ModelsDirectory,
                    ModelProvisioningErrorKind.Busy,
                    "A Transcription Model download is already in progress."));
            }

            var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _activeCts = cts;
            var task = ProvisionCoreAsync(entry, progress, cts);
            _activeTask = task;
            return task;
        }
    }

    public async Task CloseAsync()
    {
        CancellationTokenSource? cts;
        Task<ModelProvisioningResult>? task;
        lock (_gate)
        {
            _disposed = true;
            cts = _activeCts;
            task = _activeTask;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        if (task is not null)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch
            {
                // Closing is best-effort cleanup; the download result carries its own outcome.
            }
        }
    }

    public void Dispose()
    {
        try
        {
            CloseAsync().GetAwaiter().GetResult();
        }
        catch
        {
            // Dispose stays idempotent and never throws for cancellation/cleanup races.
        }
    }

    public async ValueTask DisposeAsync()
    {
        await CloseAsync().ConfigureAwait(false);
    }

    private async Task<ModelProvisioningResult> ProvisionCoreAsync(
        TranscriptionModelEntry entry,
        IProgress<ModelDownloadProgress>? progress,
        CancellationTokenSource cts)
    {
        var ct = cts.Token;
        var modelsDirectory = _paths.ModelsDirectory;
        var modelArtifact = ModelArtifact.FromEntry(entry);
        var modelPath = Path.GetFullPath(modelArtifact.LocalPath(modelsDirectory));
        var vadPath = Path.GetFullPath(_vadArtifact.LocalPath(modelsDirectory));

        try
        {
            if (ct.IsCancellationRequested)
            {
                _log.Info($"models: download cancelled before start artifact={modelArtifact.FileName}");
                return Cancelled(modelsDirectory, modelPath, vadPath);
            }

            var modelValid = await IsValidArtifactAsync(modelPath, modelArtifact, ct).ConfigureAwait(false);
            var vadValid = await IsValidArtifactAsync(vadPath, _vadArtifact, ct).ConfigureAwait(false);

            if (modelValid && vadValid)
            {
                _log.Info(
                    $"models: already installed artifact={modelArtifact.FileName} vad={_vadArtifact.FileName}");
                return new ModelProvisioningResult(
                    ModelProvisioningStatus.AlreadyInstalled,
                    modelsDirectory,
                    modelPath,
                    vadPath);
            }

            var requiredBytes =
                (modelValid ? 0 : modelArtifact.ExactBytes) +
                (vadValid ? 0 : _vadArtifact.ExactBytes);

            if (requiredBytes > 0)
            {
                long freeBytes;
                try
                {
                    freeBytes = _diskSpace.GetFreeBytes(modelsDirectory);
                }
                catch (Exception ex)
                {
                    _log.Error("models: failed to determine free disk space", ex);
                    return Failure(
                        modelsDirectory,
                        ModelProvisioningErrorKind.FileError,
                        "Could not determine free disk space for the Transcription Models directory.",
                        ex,
                        modelPath,
                        vadPath);
                }

                if (freeBytes < requiredBytes)
                {
                    var message =
                        $"Insufficient disk space for {modelArtifact.FileName}: " +
                        $"need {requiredBytes} bytes free, {freeBytes} available.";
                    _log.Error("models: insufficient disk space: " + message);
                    return Failure(
                        modelsDirectory,
                        ModelProvisioningErrorKind.InsufficientDisk,
                        message,
                        modelPath: modelPath,
                        vadPath: vadPath);
                }
            }

            try
            {
                Directory.CreateDirectory(modelsDirectory);
            }
            catch (Exception ex)
            {
                _log.Error("models: failed to create models directory", ex);
                return Failure(
                    modelsDirectory,
                    ModelProvisioningErrorKind.FileError,
                    "Could not create the Transcription Models directory.",
                    ex,
                    modelPath,
                    vadPath);
            }

            if (!modelValid)
            {
                var failed = await DownloadArtifactAsync(
                    modelArtifact,
                    ModelProvisioningArtifact.TranscriptionModel,
                    modelPath,
                    progress,
                    ct).ConfigureAwait(false);
                if (failed is not null)
                    return failed;
            }

            if (!vadValid)
            {
                var failed = await DownloadArtifactAsync(
                    _vadArtifact,
                    ModelProvisioningArtifact.SileroVad,
                    vadPath,
                    progress,
                    ct).ConfigureAwait(false);
                if (failed is not null)
                    return failed;
            }

            _log.Info(
                $"models: provisioning complete model={modelArtifact.FileName} vad={_vadArtifact.FileName}");
            return new ModelProvisioningResult(
                ModelProvisioningStatus.Installed,
                modelsDirectory,
                modelPath,
                vadPath);
        }
        catch (OperationCanceledException)
        {
            _log.Info($"models: download cancelled artifact={modelArtifact.FileName}");
            return Cancelled(modelsDirectory, modelPath, vadPath);
        }
        catch (Exception ex)
        {
            _log.Error("models: provisioning failed", ex);
            return Failure(
                modelsDirectory,
                ModelProvisioningErrorKind.FileError,
                "Transcription Model provisioning failed.",
                ex,
                modelPath,
                vadPath);
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_activeCts, cts))
                    _activeCts = null;
            }

            cts.Dispose();
        }
    }

    private async Task<ModelProvisioningResult?> DownloadArtifactAsync(
        ModelArtifact artifact,
        ModelProvisioningArtifact kind,
        string finalPath,
        IProgress<ModelDownloadProgress>? progress,
        CancellationToken ct)
    {
        var modelsDirectory = _paths.ModelsDirectory;
        var partPath = finalPath + ".part";
        var maxAttempts = Math.Max(1, _options.MaxNetworkAttempts);

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (ct.IsCancellationRequested)
            {
                DeletePartialSafe(partPath);
                return Cancelled(modelsDirectory, Path.GetFullPath(finalPath));
            }

            try
            {
                try
                {
                    if (File.Exists(partPath))
                        File.Delete(partPath);
                }
                catch (Exception ex)
                {
                    _log.Error($"models: failed to remove stale partial artifact={artifact.FileName}", ex);
                    return Failure(
                        modelsDirectory,
                        ModelProvisioningErrorKind.FileError,
                        $"Could not remove partial download for {artifact.FileName}.",
                        ex);
                }

                progress?.Report(new ModelDownloadProgress(
                    kind,
                    artifact.FileName,
                    ModelProvisioningStage.Downloading,
                    BytesReceived: 0,
                    TotalBytes: artifact.ExactBytes));
                var lastReportedPercent = 0;

                Stream input;
                try
                {
                    input = await _source.OpenReadAsync(artifact.DownloadUrl, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    DeletePartialSafe(partPath);
                    _log.Info($"models: download cancelled artifact={artifact.FileName}");
                    return Cancelled(modelsDirectory, Path.GetFullPath(finalPath));
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && attempt < maxAttempts)
                {
                    DeletePartialSafe(partPath);
                    _log.Error(
                        $"models: download attempt {attempt}/{maxAttempts} failed artifact={artifact.FileName}",
                        ex);
                    continue;
                }
                catch (Exception ex)
                {
                    DeletePartialSafe(partPath);
                    _log.Error($"models: download failed artifact={artifact.FileName}", ex);
                    return Failure(
                        modelsDirectory,
                        ModelProvisioningErrorKind.NetworkError,
                        $"Download failed for {artifact.FileName}: {ex.Message}",
                        ex);
                }

                long totalBytes = 0;
                var tooLarge = false;
                Exception? readFailure = null;
                string actualHash;

                using (input)
                {
                    using (var output = new FileStream(
                               partPath,
                               FileMode.Create,
                               FileAccess.Write,
                               FileShare.None,
                               BufferSize,
                               FileOptions.Asynchronous))
                    {
                        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
                        try
                        {
                            while (true)
                            {
                                ct.ThrowIfCancellationRequested();
                                int read;
                                try
                                {
                                    read = await input.ReadAsync(
                                        buffer.AsMemory(0, BufferSize),
                                        ct).ConfigureAwait(false);
                                }
                                catch (OperationCanceledException)
                                {
                                    throw;
                                }
                                catch (Exception ex)
                                {
                                    readFailure = ex;
                                    break;
                                }

                                if (read == 0)
                                    break;

                                totalBytes += read;
                                if (totalBytes > artifact.ExactBytes)
                                {
                                    tooLarge = true;
                                    break;
                                }

                                await output.WriteAsync(
                                    buffer.AsMemory(0, read),
                                    ct).ConfigureAwait(false);
                                hasher.AppendData(buffer, 0, read);
                                var percent = (int)(totalBytes * 100L / artifact.ExactBytes);
                                if (percent > lastReportedPercent)
                                {
                                    lastReportedPercent = percent;
                                    progress?.Report(new ModelDownloadProgress(
                                        kind,
                                        artifact.FileName,
                                        ModelProvisioningStage.Downloading,
                                        totalBytes,
                                        artifact.ExactBytes));
                                }
                            }

                            if (readFailure is null && !tooLarge)
                                await output.FlushAsync(ct).ConfigureAwait(false);

                            actualHash = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
                        }
                        finally
                        {
                            ArrayPool<byte>.Shared.Return(buffer);
                        }
                    }
                }

                ct.ThrowIfCancellationRequested();

                if (readFailure is not null)
                {
                    DeletePartialSafe(partPath);
                    _log.Error($"models: download read failed artifact={artifact.FileName}", readFailure);
                    if (!ct.IsCancellationRequested && attempt < maxAttempts)
                        continue;

                    return Failure(
                        modelsDirectory,
                        ModelProvisioningErrorKind.NetworkError,
                        $"Download failed for {artifact.FileName}: {readFailure.Message}",
                        readFailure);
                }

                if (tooLarge || totalBytes != artifact.ExactBytes)
                {
                    DeletePartialSafe(partPath);
                    var message =
                        $"Downloaded size mismatch for {artifact.FileName}: " +
                        $"expected {artifact.ExactBytes} bytes, got {totalBytes} bytes.";
                    _log.Error("models: " + message);
                    return Failure(
                        modelsDirectory,
                        ModelProvisioningErrorKind.SizeMismatch,
                        message);
                }

                progress?.Report(new ModelDownloadProgress(
                    kind,
                    artifact.FileName,
                    ModelProvisioningStage.Verifying,
                    totalBytes,
                    artifact.ExactBytes));

                if (!string.Equals(actualHash, artifact.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    DeletePartialSafe(partPath);
                    var message = $"SHA-256 hash mismatch for {artifact.FileName}; partial download removed.";
                    _log.Error("models: hash mismatch artifact=" + artifact.FileName);
                    return Failure(
                        modelsDirectory,
                        ModelProvisioningErrorKind.HashMismatch,
                        message);
                }

                try
                {
                    File.Move(partPath, finalPath, overwrite: true);
                }
                catch (Exception ex)
                {
                    DeletePartialSafe(partPath);
                    _log.Error($"models: failed to finalize artifact={artifact.FileName}", ex);
                    return Failure(
                        modelsDirectory,
                        ModelProvisioningErrorKind.FileError,
                        $"Could not finalize {artifact.FileName}.",
                        ex);
                }

                _log.Info($"models: installed artifact={artifact.FileName} bytes={artifact.ExactBytes}");
                return null;
            }
            catch (OperationCanceledException)
            {
                DeletePartialSafe(partPath);
                _log.Info($"models: download cancelled artifact={artifact.FileName}");
                return Cancelled(modelsDirectory, Path.GetFullPath(finalPath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DeletePartialSafe(partPath);
                _log.Error($"models: file error downloading artifact={artifact.FileName}", ex);
                return Failure(
                    modelsDirectory,
                    ModelProvisioningErrorKind.FileError,
                    $"File error while downloading {artifact.FileName}.",
                    ex);
            }
            catch (Exception ex)
            {
                DeletePartialSafe(partPath);
                _log.Error($"models: unexpected error downloading artifact={artifact.FileName}", ex);
                return Failure(
                    modelsDirectory,
                    ModelProvisioningErrorKind.NetworkError,
                    $"Download failed for {artifact.FileName}: {ex.Message}",
                    ex);
            }
        }

        return Failure(
            modelsDirectory,
            ModelProvisioningErrorKind.NetworkError,
            $"Download failed for {artifact.FileName}.");
    }

    private async Task<bool> IsValidArtifactAsync(
        string path,
        ModelArtifact artifact,
        CancellationToken ct)
    {
        try
        {
            if (!File.Exists(path))
                return false;

            var info = new FileInfo(path);
            if (info.Length != artifact.ExactBytes)
                return false;

            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                BufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
            try
            {
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var read = await stream.ReadAsync(buffer.AsMemory(0, BufferSize), ct).ConfigureAwait(false);
                    if (read == 0)
                        break;
                    hasher.AppendData(buffer, 0, read);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            var actualHash = Convert.ToHexString(hasher.GetHashAndReset());
            return string.Equals(actualHash, artifact.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error($"models: failed to verify existing artifact={artifact.FileName}", ex);
            return false;
        }
    }

    private void DeletePartialSafe(string partPath)
    {
        try
        {
            if (File.Exists(partPath))
                File.Delete(partPath);
        }
        catch (Exception ex)
        {
            _log.Error($"models: failed to remove partial {Path.GetFileName(partPath)}", ex);
        }
    }

    private static ModelProvisioningResult Cancelled(
        string modelsDirectory,
        string? modelPath = null,
        string? vadPath = null) =>
        new(ModelProvisioningStatus.Cancelled, modelsDirectory, modelPath, vadPath);

    private static ModelProvisioningResult Failure(
        string modelsDirectory,
        ModelProvisioningErrorKind kind,
        string message,
        Exception? exception = null,
        string? modelPath = null,
        string? vadPath = null) =>
        new(
            ModelProvisioningStatus.Failed,
            modelsDirectory,
            modelPath,
            vadPath,
            new ModelProvisioningError(kind, message, exception));
}
