using System.Text.Json;
using Stt.Logging;

namespace Stt.Config;

public static class ConfigTemplates
{
    public const string DefaultJson =
        "{\n" +
        "  \"hotkey\": \"Ctrl+Alt+D\",\n" +
        "  \"beamSize\": 1,\n" +
        "  \"silence\": { \"timeoutSeconds\": 3, \"rmsThreshold\": 0.01 },\n" +
        "  \"model\":   { \"file\": \"%LOCALAPPDATA%\\\\stt\\\\models\\\\ggml-large-v3-turbo.bin\" },\n" +
        "  \"vad\":     { \"threshold\": 0.5 },\n" +
        "  \"backend\": { \"runtime\": \"cuda\" },\n" +
        "  \"autostart\": true\n" +
        "}\n";
}

public sealed record ConfigLoadResult(AppConfig Config, bool ConfigInvalid, bool CreatedDefaults);

public static class ConfigLoader
{
    public static ConfigLoadResult LoadOrCreate(string configPath, IAppLog log)
    {
        if (!File.Exists(configPath))
        {
            try
            {
                var directory = Path.GetDirectoryName(configPath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                File.WriteAllText(configPath, ConfigTemplates.DefaultJson, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                log.Info("config: wrote default template");
            }
            catch (Exception ex)
            {
                log.Error("config: failed to write default template", ex);
            }

            return new ConfigLoadResult(AppConfig.Defaults, ConfigInvalid: false, CreatedDefaults: true);
        }

        string json;
        try
        {
            json = File.ReadAllText(configPath);
        }
        catch (Exception ex)
        {
            log.Error("config: failed to read config file; using defaults", ex);
            return new ConfigLoadResult(AppConfig.Defaults, ConfigInvalid: true, CreatedDefaults: false);
        }

        return ConfigParser.Parse(json, log);
    }
}

public static class ConfigParser
{
    private static readonly HashSet<string> SilenceKeys = new(StringComparer.Ordinal) { "timeoutSeconds", "rmsThreshold" };
    private static readonly HashSet<string> ModelKeys = new(StringComparer.Ordinal) { "file" };
    private static readonly HashSet<string> VadKeys = new(StringComparer.Ordinal) { "threshold" };
    private static readonly HashSet<string> BackendKeys = new(StringComparer.Ordinal) { "runtime" };

    public static ConfigLoadResult Parse(string json, IAppLog log)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false,
            });
        }
        catch (JsonException ex)
        {
            log.Error("config: failed to parse JSON; using defaults", ex);
            return new ConfigLoadResult(AppConfig.Defaults, ConfigInvalid: true, CreatedDefaults: false);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                log.Error("config: root must be a JSON object; using defaults");
                return new ConfigLoadResult(AppConfig.Defaults, ConfigInvalid: true, CreatedDefaults: false);
            }

            var defaults = AppConfig.Defaults;
            var hotkey = defaults.Hotkey;
            var beamSize = defaults.BeamSize;
            var timeoutSeconds = defaults.Silence.TimeoutSeconds;
            var rmsThreshold = defaults.Silence.RmsThreshold;
            var modelFile = defaults.Model.File;
            var vadThreshold = defaults.Vad.Threshold;
            var runtime = defaults.Backend.Runtime;
            var autostart = defaults.Autostart;
            var invalid = false;

            foreach (var property in root.EnumerateObject())
            {
                switch (property.Name)
                {
                    case "hotkey":
                        if (property.Value.ValueKind == JsonValueKind.String &&
                            HotkeyGesture.TryParse(property.Value.GetString(), out var parsedHotkey) &&
                            parsedHotkey is not null)
                        {
                            hotkey = parsedHotkey;
                        }
                        else
                        {
                            invalid = true;
                            log.Info("config: invalid value for 'hotkey'; using default Ctrl+Alt+D");
                        }

                        break;

                    case "beamSize":
                        if (property.Value.ValueKind == JsonValueKind.Number &&
                            property.Value.TryGetInt32(out var parsedBeamSize) &&
                            parsedBeamSize >= 1)
                        {
                            beamSize = parsedBeamSize;
                        }
                        else
                        {
                            invalid = true;
                            log.Info("config: invalid value for 'beamSize'; using default 1");
                        }

                        break;

                    case "silence":
                        Section(property.Value, "silence", SilenceKeys, log, ref invalid, (name, value) =>
                        {
                            switch (name)
                            {
                                case "timeoutSeconds":
                                    if (TryGetNumber(value, out var parsedTimeout) && parsedTimeout >= 0)
                                        timeoutSeconds = parsedTimeout;
                                    else
                                    {
                                        invalid = true;
                                        log.Info("config: invalid value for 'silence.timeoutSeconds'; using default 3");
                                    }
                                    break;
                                case "rmsThreshold":
                                    if (TryGetNumber(value, out var parsedRms) && parsedRms > 0)
                                        rmsThreshold = parsedRms;
                                    else
                                    {
                                        invalid = true;
                                        log.Info("config: invalid value for 'silence.rmsThreshold'; using default 0.01");
                                    }
                                    break;
                            }
                        });
                        break;

                    case "model":
                        Section(property.Value, "model", ModelKeys, log, ref invalid, (name, value) =>
                        {
                            if (name == "file")
                            {
                                var candidate = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                                if (IsValidModelFile(candidate))
                                {
                                    modelFile = candidate!;
                                }
                                else
                                {
                                    invalid = true;
                                    log.Info("config: invalid value for 'model.file'; using default");
                                }
                            }
                        });
                        break;

                    case "vad":
                        Section(property.Value, "vad", VadKeys, log, ref invalid, (name, value) =>
                        {
                            if (name == "threshold")
                            {
                                if (TryGetNumber(value, out var parsedThreshold) && parsedThreshold is >= 0 and <= 1)
                                {
                                    vadThreshold = parsedThreshold;
                                }
                                else
                                {
                                    invalid = true;
                                    log.Info("config: invalid value for 'vad.threshold'; using default 0.5");
                                }
                            }
                        });
                        break;

                    case "backend":
                        Section(property.Value, "backend", BackendKeys, log, ref invalid, (name, value) =>
                        {
                            if (name == "runtime")
                            {
                                if (value.ValueKind == JsonValueKind.String &&
                                    TryParseRuntime(value.GetString(), out var parsedRuntime))
                                {
                                    runtime = parsedRuntime;
                                }
                                else
                                {
                                    invalid = true;
                                    log.Info("config: invalid value for 'backend.runtime'; using default cuda");
                                }
                            }
                        });
                        break;

                    case "autostart":
                        if (property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        {
                            autostart = property.Value.GetBoolean();
                        }
                        else
                        {
                            invalid = true;
                            log.Info("config: invalid value for 'autostart'; using default true");
                        }

                        break;

                    default:
                        log.Info($"config: unknown key '{property.Name}' ignored");
                        break;
                }
            }

            var config = new AppConfig
            {
                Hotkey = hotkey,
                BeamSize = beamSize,
                Silence = new SilenceConfig { TimeoutSeconds = timeoutSeconds, RmsThreshold = rmsThreshold },
                Model = new ModelConfig { File = modelFile },
                Vad = new VadConfig { Threshold = vadThreshold },
                Backend = new BackendConfig { Runtime = runtime },
                Autostart = autostart,
            };

            if (invalid)
                log.Info("config: invalid values fell back to defaults");
            else
                log.Info("config: loaded");

            return new ConfigLoadResult(config, ConfigInvalid: invalid, CreatedDefaults: false);
        }
    }

    private static void Section(
        JsonElement section,
        string sectionName,
        HashSet<string> knownKeys,
        IAppLog log,
        ref bool invalid,
        Action<string, JsonElement> handle)
    {
        if (section.ValueKind != JsonValueKind.Object)
        {
            invalid = true;
            log.Info($"config: invalid value for '{sectionName}'; using defaults");
            return;
        }

        foreach (var property in section.EnumerateObject())
        {
            if (knownKeys.Contains(property.Name))
                handle(property.Name, property.Value);
            else
                log.Info($"config: unknown key '{sectionName}.{property.Name}' ignored");
        }
    }

    private static bool TryGetNumber(JsonElement element, out double value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number &&
               element.TryGetDouble(out value) &&
               double.IsFinite(value);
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

    private static bool TryParseRuntime(string? text, out BackendRuntime runtime)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "cuda":
                runtime = BackendRuntime.Cuda;
                return true;
            case "cpu":
                runtime = BackendRuntime.Cpu;
                return true;
            case "vulkan":
                runtime = BackendRuntime.Vulkan;
                return true;
            default:
                runtime = default;
                return false;
        }
    }
}
