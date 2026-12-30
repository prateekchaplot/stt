using Stt.Config;

namespace Stt.Tests;

public sealed class ConfigTests
{
    private const string ExpectedTemplate =
        "{\n" +
        "  \"hotkey\": \"Ctrl+Alt+D\",\n" +
        "  \"beamSize\": 1,\n" +
        "  \"silence\": { \"timeoutSeconds\": 3, \"rmsThreshold\": 0.01 },\n" +
        "  \"model\":   { \"file\": \"%LOCALAPPDATA%\\\\murmur\\\\models\\\\ggml-large-v3-turbo.bin\" },\n" +
        "  \"vad\":     { \"threshold\": 0.5 },\n" +
        "  \"backend\": { \"runtime\": \"cuda\" },\n" +
        "  \"autostart\": true\n" +
        "}\n";

    [Fact]
    public void First_run_writes_default_config_template_once_and_returns_defaults()
    {
        using var temp = new TempDirectory();
        var configPath = Path.Combine(temp.Path, "stt", "config.json");
        var log = new RecordingLog();

        var result = ConfigLoader.LoadOrCreate(configPath, log);

        Assert.True(result.CreatedDefaults);
        Assert.False(result.ConfigInvalid);
        Assert.Equal(ExpectedTemplate, File.ReadAllText(configPath));
        Assert.Equal("Ctrl+Alt+D", result.Config.Hotkey.ToString());
        Assert.Equal(1, result.Config.BeamSize);
        Assert.Equal(3d, result.Config.Silence.TimeoutSeconds);
        Assert.Equal(0.01d, result.Config.Silence.RmsThreshold);
        Assert.Equal(@"%LOCALAPPDATA%\murmur\models\ggml-large-v3-turbo.bin", result.Config.Model.File);
        Assert.Equal(
            Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\murmur\models\ggml-large-v3-turbo.bin"),
            result.Config.ResolveModelPath());
        Assert.Equal(0.5d, result.Config.Vad.Threshold);
        Assert.Equal(BackendRuntime.Cuda, result.Config.Backend.Runtime);
        Assert.True(result.Config.Autostart);
        Assert.True(log.Contains("config"));
    }

    [Fact]
    public void Existing_config_is_read_once_and_never_rewritten_or_reordered()
    {
        using var temp = new TempDirectory();
        var configPath = Path.Combine(temp.Path, "config.json");
        var modelPath = Path.Combine(temp.Path, "models", "custom.bin");
        var original =
            "{\n" +
            "  \"autostart\": false,\n" +
            "  \"backend\": { \"runtime\": \"cpu\" },\n" +
            "  \"hotkey\": \"ctrl+alt+space\",\n" +
            "  \"beamSize\": 5,\n" +
            "  \"model\": { \"file\": \"" + modelPath.Replace("\\", "\\\\") + "\" },\n" +
            "  \"silence\": { \"rmsThreshold\": 0.02, \"timeoutSeconds\": 0 },\n" +
            "  \"vad\": { \"threshold\": 0.25 }\n" +
            "}";
        File.WriteAllText(configPath, original);
        var log = new RecordingLog();

        var first = ConfigLoader.LoadOrCreate(configPath, log);
        var second = ConfigLoader.LoadOrCreate(configPath, log);

        Assert.Equal(original, File.ReadAllText(configPath));
        Assert.False(first.CreatedDefaults);
        Assert.False(second.CreatedDefaults);
        Assert.False(first.ConfigInvalid);
        Assert.Equal("Ctrl+Alt+Space", first.Config.Hotkey.ToString());
        Assert.Equal(5, first.Config.BeamSize);
        Assert.Equal(0d, first.Config.Silence.TimeoutSeconds);
        Assert.Equal(0.02d, first.Config.Silence.RmsThreshold);
        Assert.Equal(modelPath, first.Config.Model.File);
        Assert.Equal(0.25d, first.Config.Vad.Threshold);
        Assert.Equal(BackendRuntime.Cpu, first.Config.Backend.Runtime);
        Assert.False(first.Config.Autostart);
        Assert.Equal(original, File.ReadAllText(configPath));
    }

    [Fact]
    public void Unknown_keys_are_ignored_and_logged_without_marking_config_invalid()
    {
        using var temp = new TempDirectory();
        var configPath = Path.Combine(temp.Path, "config.json");
        var modelPath = Path.Combine(temp.Path, "model.bin");
        File.WriteAllText(configPath,
            "{\n" +
            "  \"hotkey\": \"Ctrl+Alt+D\",\n" +
            "  \"beamSize\": 2,\n" +
            "  \"mysteryKey\": \"whatever\",\n" +
            "  \"silence\": { \"timeoutSeconds\": 4, \"unknownNested\": true },\n" +
            "  \"model\": { \"file\": \"" + modelPath.Replace("\\", "\\\\") + "\" },\n" +
            "  \"vad\": { \"threshold\": 0.6 },\n" +
            "  \"backend\": { \"runtime\": \"vulkan\", \"extra\": 1 },\n" +
            "  \"autostart\": true\n" +
            "}");
        var log = new RecordingLog();

        var result = ConfigLoader.LoadOrCreate(configPath, log);

        Assert.False(result.ConfigInvalid);
        Assert.Equal(2, result.Config.BeamSize);
        Assert.Equal(4d, result.Config.Silence.TimeoutSeconds);
        Assert.Equal(BackendRuntime.Vulkan, result.Config.Backend.Runtime);
        Assert.True(log.Contains("mysteryKey"));
        Assert.True(log.Contains("silence.unknownNested"));
        Assert.True(log.Contains("backend.extra"));
    }

    [Fact]
    public void Empty_object_config_is_valid_and_uses_all_defaults()
    {
        using var temp = new TempDirectory();
        var configPath = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(configPath, "{}");
        var log = new RecordingLog();

        var result = ConfigLoader.LoadOrCreate(configPath, log);

        Assert.False(result.ConfigInvalid);
        Assert.Equal("Ctrl+Alt+D", result.Config.Hotkey.ToString());
        Assert.Equal(1, result.Config.BeamSize);
        Assert.Equal(3d, result.Config.Silence.TimeoutSeconds);
        Assert.Equal(0.01d, result.Config.Silence.RmsThreshold);
        Assert.Equal(@"%LOCALAPPDATA%\murmur\models\ggml-large-v3-turbo.bin", result.Config.Model.File);
        Assert.Equal(0.5d, result.Config.Vad.Threshold);
        Assert.Equal(BackendRuntime.Cuda, result.Config.Backend.Runtime);
        Assert.True(result.Config.Autostart);
    }
}
