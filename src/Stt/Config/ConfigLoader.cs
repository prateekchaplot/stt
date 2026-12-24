using System.Globalization;
using System.Text.Json;
using Stt.Logging;

namespace Stt.Config;

public static class ConfigTemplates
{
    public static readonly string DefaultJson = BuildDefaultJson();

    private static string BuildDefaultJson()
    {
        var modelFile = AppConfig.DefaultModelFile.Replace("\\", "\\\\");
        return "{\n" +
               $"  \"hotkey\": \"{AppConfig.DefaultHotkey}\",\n" +
               $"  \"beamSize\": {Number(AppConfig.DefaultBeamSize)},\n" +
               $"  \"silence\": {{ \"timeoutSeconds\": {Number(AppConfig.DefaultSilenceTimeoutSeconds)}, " +
               $"\"rmsThreshold\": {Number(AppConfig.DefaultSilenceRmsThreshold)} }},\n" +
               $"  \"model\":   {{ \"file\": \"{modelFile}\" }},\n" +
               $"  \"vad\":     {{ \"threshold\": {Number(AppConfig.DefaultVadThreshold)} }},\n" +
               $"  \"backend\": {{ \"runtime\": \"{AppConfig.RuntimeName(AppConfig.DefaultRuntime)}\" }},\n" +
               $"  \"autostart\": {(AppConfig.DefaultAutostart ? "true" : "false")}\n" +
               "}\n";
    }

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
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

            var state = new ParseState();
            foreach (var property in root.EnumerateObject())
                ParseTopLevel(property, state, log);

            if (state.Invalid)
                log.Info("config: invalid values fell back to defaults");
            else
                log.Info("config: loaded");

            return new ConfigLoadResult(state.Build(), ConfigInvalid: state.Invalid, CreatedDefaults: false);
        }
    }

    private static void ParseTopLevel(JsonProperty property, ParseState state, IAppLog log)
    {
        switch (property.Name)
        {
            case "hotkey":
                ParseHotkey(property.Value, state, log);
                break;
            case "beamSize":
                ParseBeamSize(property.Value, state, log);
                break;
            case "silence":
                ParseSilence(property.Value, state, log);
                break;
            case "model":
                ParseModel(property.Value, state, log);
                break;
            case "vad":
                ParseVad(property.Value, state, log);
                break;
            case "backend":
                ParseBackend(property.Value, state, log);
                break;
            case "autostart":
                ParseAutostart(property.Value, state, log);
                break;
            default:
                log.Info($"config: unknown key '{property.Name}' ignored");
                break;
        }
    }

    private static void ParseHotkey(JsonElement value, ParseState state, IAppLog log)
    {
        if (value.ValueKind == JsonValueKind.String &&
            HotkeyGesture.TryParse(value.GetString(), out var parsedHotkey) &&
            parsedHotkey is not null)
        {
            state.Hotkey = parsedHotkey;
            return;
        }

        MarkInvalid(state, log, $"config: invalid value for 'hotkey'; using default {AppConfig.DefaultHotkey}");
    }

    private static void ParseBeamSize(JsonElement value, ParseState state, IAppLog log)
    {
        if (value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt32(out var parsedBeamSize) &&
            parsedBeamSize >= 1)
        {
            state.BeamSize = parsedBeamSize;
            return;
        }

        MarkInvalid(state, log, $"config: invalid value for 'beamSize'; using default {AppConfig.DefaultBeamSize}");
    }

    private static void ParseSilence(JsonElement section, ParseState state, IAppLog log)
    {
        if (!EnsureSectionObject(section, "silence", state, log))
            return;

        foreach (var property in section.EnumerateObject())
        {
            switch (property.Name)
            {
                case "timeoutSeconds":
                    if (TryGetNumber(property.Value, out var parsedTimeout) && parsedTimeout >= 0)
                    {
                        state.SilenceTimeoutSeconds = parsedTimeout;
                    }
                    else
                    {
                        MarkInvalid(state, log,
                            $"config: invalid value for 'silence.timeoutSeconds'; using default {Number(AppConfig.DefaultSilenceTimeoutSeconds)}");
                    }

                    break;
                case "rmsThreshold":
                    if (TryGetNumber(property.Value, out var parsedRms) && parsedRms > 0)
                    {
                        state.SilenceRmsThreshold = parsedRms;
                    }
                    else
                    {
                        MarkInvalid(state, log,
                            $"config: invalid value for 'silence.rmsThreshold'; using default {Number(AppConfig.DefaultSilenceRmsThreshold)}");
                    }

                    break;
                default:
                    log.Info($"config: unknown key 'silence.{property.Name}' ignored");
                    break;
            }
        }
    }

    private static void ParseModel(JsonElement section, ParseState state, IAppLog log)
    {
        if (!EnsureSectionObject(section, "model", state, log))
            return;

        foreach (var property in section.EnumerateObject())
        {
            if (property.Name != "file")
            {
                log.Info($"config: unknown key 'model.{property.Name}' ignored");
                continue;
            }

            var candidate = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
            if (IsValidModelFile(candidate))
                state.ModelFile = candidate!;
            else
                MarkInvalid(state, log, "config: invalid value for 'model.file'; using default");
        }
    }

    private static void ParseVad(JsonElement section, ParseState state, IAppLog log)
    {
        if (!EnsureSectionObject(section, "vad", state, log))
            return;

        foreach (var property in section.EnumerateObject())
        {
            if (property.Name != "threshold")
            {
                log.Info($"config: unknown key 'vad.{property.Name}' ignored");
                continue;
            }

            if (TryGetNumber(property.Value, out var parsedThreshold) && parsedThreshold is >= 0 and <= 1)
                state.VadThreshold = parsedThreshold;
            else
                MarkInvalid(state, log, $"config: invalid value for 'vad.threshold'; using default {Number(AppConfig.DefaultVadThreshold)}");
        }
    }

    private static void ParseBackend(JsonElement section, ParseState state, IAppLog log)
    {
        if (!EnsureSectionObject(section, "backend", state, log))
            return;

        foreach (var property in section.EnumerateObject())
        {
            if (property.Name != "runtime")
            {
                log.Info($"config: unknown key 'backend.{property.Name}' ignored");
                continue;
            }

            if (property.Value.ValueKind == JsonValueKind.String &&
                TryParseRuntime(property.Value.GetString(), out var parsedRuntime))
            {
                state.Runtime = parsedRuntime;
            }
            else
            {
                MarkInvalid(state, log,
                    $"config: invalid value for 'backend.runtime'; using default {AppConfig.RuntimeName(AppConfig.DefaultRuntime)}");
            }
        }
    }

    private static void ParseAutostart(JsonElement value, ParseState state, IAppLog log)
    {
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            state.Autostart = value.GetBoolean();
            return;
        }

        MarkInvalid(state, log,
            $"config: invalid value for 'autostart'; using default {(AppConfig.DefaultAutostart ? "true" : "false")}");
    }

    private static bool EnsureSectionObject(JsonElement section, string sectionName, ParseState state, IAppLog log)
    {
        if (section.ValueKind == JsonValueKind.Object)
            return true;

        MarkInvalid(state, log, $"config: invalid value for '{sectionName}'; using defaults");
        return false;
    }

    private static void MarkInvalid(ParseState state, IAppLog log, string message)
    {
        state.Invalid = true;
        log.Info(message);
    }

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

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

    private sealed class ParseState
    {
        private static readonly AppConfig Defaults = AppConfig.Defaults;

        public HotkeyGesture Hotkey { get; set; } = Defaults.Hotkey;
        public int BeamSize { get; set; } = Defaults.BeamSize;
        public double SilenceTimeoutSeconds { get; set; } = Defaults.Silence.TimeoutSeconds;
        public double SilenceRmsThreshold { get; set; } = Defaults.Silence.RmsThreshold;
        public string ModelFile { get; set; } = Defaults.Model.File;
        public double VadThreshold { get; set; } = Defaults.Vad.Threshold;
        public BackendRuntime Runtime { get; set; } = Defaults.Backend.Runtime;
        public bool Autostart { get; set; } = Defaults.Autostart;
        public bool Invalid { get; set; }

        public AppConfig Build() => new()
        {
            Hotkey = Hotkey,
            BeamSize = BeamSize,
            Silence = new SilenceConfig { TimeoutSeconds = SilenceTimeoutSeconds, RmsThreshold = SilenceRmsThreshold },
            Model = new ModelConfig { File = ModelFile },
            Vad = new VadConfig { Threshold = VadThreshold },
            Backend = new BackendConfig { Runtime = Runtime },
            Autostart = Autostart,
        };
    }
}
