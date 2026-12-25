using Stt.Config;
using Stt.Logging;

namespace Stt.Models;

public enum InstalledModelState
{
    Missing,
    Installed,
    Partial,
}

public sealed record InstalledModelInfo(
    TranscriptionModelEntry Model,
    InstalledModelState State,
    bool IsActive,
    long SizeBytes,
    string FilePath)
{
    public bool IsInstalled => State == InstalledModelState.Installed;

    public bool IsPartial => State == InstalledModelState.Partial;

    public bool IsInactive => !IsActive;
}

public sealed record SileroVadInfo(
    InstalledModelState State,
    long SizeBytes,
    string FilePath)
{
    public bool IsInstalled => State == InstalledModelState.Installed;
}

public sealed record InstalledModelsSnapshot(
    string ModelsDirectory,
    IReadOnlyList<InstalledModelInfo> Models,
    SileroVadInfo Vad)
{
    public InstalledModelInfo ForModel(string id) =>
        Models.First(model => string.Equals(model.Model.Id, id, StringComparison.Ordinal));
}

public enum ModelDeleteStatus
{
    Deleted,
    ConfirmationRequired,
    ActiveModelProtected,
    NotInstalled,
    FileError,
}

public sealed record ModelDeleteResult(
    ModelDeleteStatus Status,
    TranscriptionModelEntry Model,
    string FilePath,
    long RemovedBytes = 0,
    Exception? Error = null,
    string? Message = null)
{
    public bool IsDeleted => Status == ModelDeleteStatus.Deleted;
}

public enum ModelActivationStatus
{
    Activated,
    AlreadyActive,
    NotInstalled,
    ConfigConflict,
    ConfigCancelled,
    ConfigReloaded,
    ConfigWriteFailed,
}

public sealed record ModelActivationResult(
    ModelActivationStatus Status,
    TranscriptionModelEntry Model,
    string TargetModelPath,
    bool RestartRequired,
    ConfigWriteResult? ConfigResult = null,
    string? Message = null)
{
    public bool Succeeded => Status is ModelActivationStatus.Activated or ModelActivationStatus.AlreadyActive;
}

/// <summary>
/// Installed Transcription Model manager for the models directory: scans catalog entries and
/// the shared Silero VAD sibling, protects the active model from deletion, requires explicit
/// confirmation for inactive deletion, and switches the active model through the per-field
/// Settings config store while reporting restart-required state.
/// </summary>
public sealed class InstalledModelStore
{
    private readonly AppPaths _paths;
    private readonly ModelCatalog _catalog;
    private readonly SettingsConfigStore _configStore;
    private readonly IAppLog _log;
    private readonly ModelArtifact _vadArtifact;

    public InstalledModelStore(
        AppPaths paths,
        ModelCatalog catalog,
        SettingsConfigStore configStore,
        IAppLog log)
        : this(paths, catalog, configStore, log, SileroVadArtifact.Artifact)
    {
    }

    internal InstalledModelStore(
        AppPaths paths,
        ModelCatalog catalog,
        SettingsConfigStore configStore,
        IAppLog log,
        ModelArtifact vadArtifact)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _vadArtifact = vadArtifact ?? throw new ArgumentNullException(nameof(vadArtifact));
    }

    public string ModelsDirectory => _paths.ModelsDirectory;

    public string SileroVadPath => Path.GetFullPath(_vadArtifact.LocalPath(ModelsDirectory));

    public InstalledModelsSnapshot Scan()
    {
        var activePath = ReadActiveModelPath();
        var modelsDirectory = _paths.ModelsDirectory;
        var models = new InstalledModelInfo[_catalog.Entries.Count];

        for (var i = 0; i < _catalog.Entries.Count; i++)
        {
            var entry = _catalog.Entries[i];
            var finalPath = NormalizePath(entry.LocalPath(modelsDirectory));
            var state = ReadState(finalPath, entry.ExactBytes, out var sizeBytes);
            var isActive = activePath is not null &&
                           string.Equals(activePath, finalPath, StringComparison.OrdinalIgnoreCase);
            models[i] = new InstalledModelInfo(entry, state, isActive, sizeBytes, finalPath);
        }

        var vadPath = NormalizePath(_vadArtifact.LocalPath(modelsDirectory));
        var vadState = ReadState(vadPath, _vadArtifact.ExactBytes, out var vadSizeBytes);
        var vad = new SileroVadInfo(vadState, vadSizeBytes, vadPath);

        return new InstalledModelsSnapshot(
            modelsDirectory,
            Array.AsReadOnly(models),
            vad);
    }

    public ModelDeleteResult DeleteModel(TranscriptionModelEntry entry, bool confirmed)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var finalPath = NormalizePath(entry.LocalPath(ModelsDirectory));
        var partPath = finalPath + ".part";
        var activePath = ReadActiveModelPath();
        if (activePath is not null &&
            string.Equals(activePath, finalPath, StringComparison.OrdinalIgnoreCase))
        {
            const string message = "The active Transcription Model cannot be deleted. Switch to another model first.";
            _log.Error("models: refused to delete active model=" + entry.FileName);
            return new ModelDeleteResult(
                ModelDeleteStatus.ActiveModelProtected,
                entry,
                finalPath,
                Message: message);
        }

        if (!confirmed)
        {
            return new ModelDeleteResult(
                ModelDeleteStatus.ConfirmationRequired,
                entry,
                finalPath,
                Message: "Deleting an inactive Transcription Model requires explicit confirmation.");
        }

        long removedBytes = 0;
        var removedAny = false;
        try
        {
            if (File.Exists(finalPath))
            {
                removedBytes += new FileInfo(finalPath).Length;
                File.Delete(finalPath);
                removedAny = true;
            }

            if (File.Exists(partPath))
            {
                removedBytes += new FileInfo(partPath).Length;
                File.Delete(partPath);
                removedAny = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("models: failed to delete model=" + entry.FileName, ex);
            return new ModelDeleteResult(
                ModelDeleteStatus.FileError,
                entry,
                finalPath,
                removedBytes,
                ex,
                $"Could not delete {entry.FileName}.");
        }

        if (!removedAny)
        {
            return new ModelDeleteResult(
                ModelDeleteStatus.NotInstalled,
                entry,
                finalPath,
                Message: $"{entry.DisplayName} is not installed.");
        }

        _log.Info($"models: deleted model={entry.FileName} bytes={removedBytes}");
        return new ModelDeleteResult(ModelDeleteStatus.Deleted, entry, finalPath, removedBytes);
    }

    public ModelActivationResult ActivateModel(
        TranscriptionModelEntry entry,
        bool backendLoaded,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var targetPath = NormalizePath(entry.LocalPath(ModelsDirectory));
        var state = ReadState(targetPath, entry.ExactBytes, out _);
        if (state != InstalledModelState.Installed)
        {
            var message = state == InstalledModelState.Partial
                ? $"{entry.DisplayName} is only partially downloaded and cannot be activated."
                : $"{entry.DisplayName} is not installed.";
            return new ModelActivationResult(
                ModelActivationStatus.NotInstalled,
                entry,
                targetPath,
                RestartRequired: false,
                Message: message);
        }

        var activePath = ReadActiveModelPath();
        if (activePath is not null &&
            string.Equals(activePath, targetPath, StringComparison.OrdinalIgnoreCase))
        {
            return new ModelActivationResult(
                ModelActivationStatus.AlreadyActive,
                entry,
                targetPath,
                RestartRequired: false);
        }

        var write = _configStore.SetModelFile(targetPath, resolveConflict);
        switch (write.Status)
        {
            case ConfigWriteStatus.Saved:
            {
                var restartRequired = backendLoaded;
                _log.Info(
                    $"models: activated model={entry.FileName} restartRequired={restartRequired}");
                return new ModelActivationResult(
                    ModelActivationStatus.Activated,
                    entry,
                    targetPath,
                    restartRequired,
                    write,
                    restartRequired ? "Restart stt to use the new Transcription Model." : null);
            }
            case ConfigWriteStatus.Conflict:
                return new ModelActivationResult(
                    ModelActivationStatus.ConfigConflict,
                    entry,
                    targetPath,
                    RestartRequired: false,
                    write,
                    write.Message ?? "model.file changed externally; choose Reload, Overwrite, or Cancel.");
            case ConfigWriteStatus.Cancelled:
                return new ModelActivationResult(
                    ModelActivationStatus.ConfigCancelled,
                    entry,
                    targetPath,
                    RestartRequired: false,
                    write,
                    write.Message ?? "Model switch cancelled.");
            case ConfigWriteStatus.Reloaded:
                return new ModelActivationResult(
                    ModelActivationStatus.ConfigReloaded,
                    entry,
                    targetPath,
                    RestartRequired: false,
                    write,
                    "Config was reloaded after an external change; select the model again.");
            default:
                return new ModelActivationResult(
                    ModelActivationStatus.ConfigWriteFailed,
                    entry,
                    targetPath,
                    RestartRequired: false,
                    write,
                    write.Message ?? $"Could not save model.file ({write.Status}).");
        }
    }

    private string? ReadActiveModelPath()
    {
        try
        {
            var result = ConfigLoader.LoadOrCreate(_paths.ConfigPath, NullLog.Instance);
            if (result.ConfigInvalid)
                _log.Error("models: config is invalid while reading active model.file");
            var configured = result.Config.ResolveModelPath();
            return string.IsNullOrWhiteSpace(configured) ? null : NormalizePath(configured);
        }
        catch (Exception ex)
        {
            _log.Error("models: failed to read active model.file from config", ex);
            return null;
        }
    }

    private static InstalledModelState ReadState(string finalPath, long exactBytes, out long sizeBytes)
    {
        sizeBytes = 0;
        try
        {
            if (File.Exists(finalPath))
            {
                var length = new FileInfo(finalPath).Length;
                sizeBytes = length;
                return length == exactBytes ? InstalledModelState.Installed : InstalledModelState.Partial;
            }

            var partPath = finalPath + ".part";
            if (File.Exists(partPath))
            {
                sizeBytes = new FileInfo(partPath).Length;
                return InstalledModelState.Partial;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return InstalledModelState.Missing;
        }

        return InstalledModelState.Missing;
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
}
