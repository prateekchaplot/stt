using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Stt.Io;
using Stt.Logging;

namespace Stt.Config;

public enum ConfigField
{
    Hotkey,
    Autostart,
    SilenceTimeoutSeconds,
    ModelFile,
}

public enum ConfigWriteStatus
{
    Saved,
    Conflict,
    Cancelled,
    Reloaded,
    InvalidValue,
    ReadFailed,
    ParseFailed,
    WriteFailed,
}

public enum ConfigConflictDecision
{
    Reload,
    Overwrite,
    Cancel,
}

public sealed record ConfigConflict(ConfigField Field, string? LoadedValue, string? CurrentValue);

public sealed record ConfigWriteResult(
    ConfigWriteStatus Status,
    AppConfig? Config,
    ConfigConflict? Conflict = null,
    Exception? Error = null,
    string? Message = null)
{
    public bool Saved => Status == ConfigWriteStatus.Saved;
}

/// <summary>
/// File-backed Settings persistence for config.json. Each save re-reads the file and
/// changes only the targeted key, preserving unknown keys, order, and external edits.
/// </summary>
public sealed class SettingsConfigStore
{
    private static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions IndentedJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    };

    private readonly string _configPath;
    private readonly IAppLog _log;
    private readonly object _gate = new();
    private Dictionary<ConfigField, string?>? _snapshot;
    private AppConfig? _current;

    public SettingsConfigStore(string configPath, IAppLog log)
    {
        _configPath = configPath;
        _log = log;
    }

    public string ConfigPath => _configPath;

    public ConfigLoadResult Load()
    {
        lock (_gate)
        {
            var result = ConfigLoader.LoadOrCreate(_configPath, _log);
            _snapshot = TryReadSnapshotFromDisk();
            _current = result.Config;
            return result;
        }
    }

    public ConfigWriteResult SetHotkey(
        string hotkey,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null)
    {
        if (!HotkeyGesture.TryParse(hotkey, out var gesture) || gesture is null)
            return Invalid(ConfigField.Hotkey, $"Invalid hotkey: '{hotkey}'.");

        return SaveField(ConfigField.Hotkey, JsonValue.Create(gesture.ToString()), resolveConflict);
    }

    public ConfigWriteResult SetAutostart(
        bool autostart,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null) =>
        SaveField(ConfigField.Autostart, JsonValue.Create(autostart), resolveConflict);

    public ConfigWriteResult SetSilenceTimeoutSeconds(
        double timeoutSeconds,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null)
    {
        if (!double.IsFinite(timeoutSeconds) || timeoutSeconds < 0)
            return Invalid(ConfigField.SilenceTimeoutSeconds, "silence.timeoutSeconds must be a finite value >= 0.");

        if (timeoutSeconds == 0)
            timeoutSeconds = 0;

        return SaveField(
            ConfigField.SilenceTimeoutSeconds,
            JsonValue.Create(timeoutSeconds),
            resolveConflict);
    }

    public ConfigWriteResult SetModelFile(
        string modelFile,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null)
    {
        if (!IsValidModelFile(modelFile))
            return Invalid(ConfigField.ModelFile, "model.file must be a fully qualified path.");

        return SaveField(ConfigField.ModelFile, JsonValue.Create(modelFile), resolveConflict);
    }

    private ConfigWriteResult SaveField(
        ConfigField field,
        JsonNode? value,
        Func<ConfigConflict, ConfigConflictDecision>? resolveConflict = null)
    {
        lock (_gate)
        {
            EnsureLoadedLocked();

            string json;
            try
            {
                json = File.ReadAllText(_configPath);
            }
            catch (Exception ex)
            {
                _log.Error($"config: failed to read before saving {FieldName(field)}", ex);
                return new ConfigWriteResult(ConfigWriteStatus.ReadFailed, _current, Error: ex);
            }

            JsonObject? root;
            try
            {
                root = JsonNode.Parse(json, nodeOptions: new JsonNodeOptions { PropertyNameCaseInsensitive = false }) as JsonObject;
            }
            catch (JsonException ex)
            {
                _log.Error($"config: failed to parse before saving {FieldName(field)}", ex);
                return new ConfigWriteResult(ConfigWriteStatus.ParseFailed, _current, Error: ex);
            }

            if (root is null)
            {
                _log.Error("config: root must be a JSON object");
                return new ConfigWriteResult(ConfigWriteStatus.ParseFailed, _current, Message: "Config root must be a JSON object.");
            }

            var currentRaw = GetRaw(root, field);
            var loadedRaw = _snapshot![field];
            if (!string.Equals(currentRaw, loadedRaw, StringComparison.Ordinal))
            {
                var conflict = new ConfigConflict(field, loadedRaw, currentRaw);
                var decision = resolveConflict?.Invoke(conflict) ?? ConfigConflictDecision.Cancel;
                if (resolveConflict is null)
                    return new ConfigWriteResult(ConfigWriteStatus.Conflict, _current, Conflict: conflict);

                if (decision == ConfigConflictDecision.Cancel)
                    return new ConfigWriteResult(ConfigWriteStatus.Cancelled, _current, Conflict: conflict);

                if (decision == ConfigConflictDecision.Reload)
                    return ReloadLocked();
            }

            if (!TrySetField(root, field, value, out var structureError))
                return new ConfigWriteResult(ConfigWriteStatus.ParseFailed, _current, Message: structureError);

            string mergedJson;
            try
            {
                mergedJson = root.ToJsonString(IndentedJsonOptions) + "\n";
            }
            catch (Exception ex)
            {
                _log.Error($"config: failed to serialize after editing {FieldName(field)}", ex);
                return new ConfigWriteResult(ConfigWriteStatus.WriteFailed, _current, Error: ex);
            }

            try
            {
                AtomicFile.WriteAllText(_configPath, mergedJson);
            }
            catch (Exception ex)
            {
                _log.Error($"config: failed to write {FieldName(field)}", ex);
                return new ConfigWriteResult(ConfigWriteStatus.WriteFailed, _current, Error: ex);
            }

            var parsed = ConfigParser.Parse(mergedJson, _log);
            _current = parsed.Config;
            _snapshot![field] = GetRaw(root, field);
            _log.Info($"config: saved {FieldName(field)}");
            return new ConfigWriteResult(ConfigWriteStatus.Saved, parsed.Config);
        }
    }

    private ConfigWriteResult ReloadLocked()
    {
        var result = ConfigLoader.LoadOrCreate(_configPath, _log);
        _snapshot = TryReadSnapshotFromDisk();
        _current = result.Config;
        _log.Info("config: reloaded after conflict");
        return new ConfigWriteResult(ConfigWriteStatus.Reloaded, result.Config);
    }

    private void EnsureLoadedLocked()
    {
        if (_snapshot is not null)
            return;

        var result = ConfigLoader.LoadOrCreate(_configPath, _log);
        _snapshot = TryReadSnapshotFromDisk();
        _current = result.Config;
    }

    private Dictionary<ConfigField, string?> TryReadSnapshotFromDisk()
    {
        var snapshot = new Dictionary<ConfigField, string?>
        {
            [ConfigField.Hotkey] = null,
            [ConfigField.Autostart] = null,
            [ConfigField.SilenceTimeoutSeconds] = null,
            [ConfigField.ModelFile] = null,
        };

        try
        {
            if (!File.Exists(_configPath))
                return snapshot;

            var root = JsonNode.Parse(File.ReadAllText(_configPath)) as JsonObject;
            if (root is null)
                return snapshot;

            foreach (var field in snapshot.Keys.ToArray())
                snapshot[field] = GetRaw(root, field);
        }
        catch
        {
            // Load reports invalid config; save paths re-read and surface typed failures.
        }

        return snapshot;
    }

    private ConfigWriteResult Invalid(ConfigField field, string message)
    {
        _log.Error($"config: rejected {FieldName(field)}: {message}");
        return new ConfigWriteResult(ConfigWriteStatus.InvalidValue, _current, Message: message);
    }

    private static string? GetRaw(JsonObject root, ConfigField field)
    {
        return field switch
        {
            ConfigField.Hotkey => root["hotkey"]?.ToJsonString(CompactJsonOptions),
            ConfigField.Autostart => root["autostart"]?.ToJsonString(CompactJsonOptions),
            ConfigField.SilenceTimeoutSeconds => GetSectionValue(root, "silence", "timeoutSeconds")?.ToJsonString(CompactJsonOptions),
            ConfigField.ModelFile => GetSectionValue(root, "model", "file")?.ToJsonString(CompactJsonOptions),
            _ => null,
        };
    }

    private static JsonNode? GetSectionValue(JsonObject root, string sectionName, string key)
    {
        return root[sectionName] is JsonObject section ? section[key] : null;
    }

    private static bool TrySetField(JsonObject root, ConfigField field, JsonNode? value, out string? error)
    {
        error = null;
        switch (field)
        {
            case ConfigField.Hotkey:
                root["hotkey"] = value;
                return true;
            case ConfigField.Autostart:
                root["autostart"] = value;
                return true;
            case ConfigField.SilenceTimeoutSeconds:
                return TrySetSectionValue(root, "silence", "timeoutSeconds", value, out error);
            case ConfigField.ModelFile:
                return TrySetSectionValue(root, "model", "file", value, out error);
            default:
                error = $"Unknown config field '{field}'.";
                return false;
        }
    }

    private static bool TrySetSectionValue(
        JsonObject root,
        string sectionName,
        string key,
        JsonNode? value,
        out string? error)
    {
        error = null;
        var existing = root[sectionName];
        if (existing is null)
        {
            var created = new JsonObject { [key] = value };
            root[sectionName] = created;
            return true;
        }

        if (existing is not JsonObject section)
        {
            error = $"Config section '{sectionName}' must be a JSON object.";
            return false;
        }

        section[key] = value;
        return true;
    }

    private static bool IsValidModelFile(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return false;

        var expanded = PathExpansion.Expand(candidate);
        if (expanded.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            return false;

        return Path.IsPathFullyQualified(expanded);
    }

    private static string FieldName(ConfigField field) => field switch
    {
        ConfigField.Hotkey => "hotkey",
        ConfigField.Autostart => "autostart",
        ConfigField.SilenceTimeoutSeconds => "silence.timeoutSeconds",
        ConfigField.ModelFile => "model.file",
        _ => field.ToString(),
    };
}
