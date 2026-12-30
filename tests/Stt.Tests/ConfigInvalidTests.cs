using Stt.Config;

namespace Stt.Tests;

public sealed class ConfigInvalidTests
{
    private static ConfigLoadResult LoadJson(string json, TempDirectory temp, RecordingLog log)
    {
        var configPath = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(configPath, json);
        var result = ConfigLoader.LoadOrCreate(configPath, log);
        Assert.Equal(json, File.ReadAllText(configPath));
        return result;
    }

    [Theory]
    [InlineData("{\"hotkey\": \"Ctrl+Alt\"}", "hotkey")]
    [InlineData("{\"hotkey\": \"Ctrl+Alt+1\"}", "hotkey")]
    [InlineData("{\"hotkey\": \"Ctrl+Alt+D+E\"}", "hotkey")]
    [InlineData("{\"hotkey\": \"\"}", "hotkey")]
    [InlineData("{\"hotkey\": 42}", "hotkey")]
    [InlineData("{\"beamSize\": 0}", "beamSize")]
    [InlineData("{\"beamSize\": -2}", "beamSize")]
    [InlineData("{\"beamSize\": 1.5}", "beamSize")]
    [InlineData("{\"beamSize\": \"5\"}", "beamSize")]
    [InlineData("{\"silence\": {\"timeoutSeconds\": -0.1}}", "silence.timeoutSeconds")]
    [InlineData("{\"silence\": {\"timeoutSeconds\": \"3\"}}", "silence.timeoutSeconds")]
    [InlineData("{\"silence\": {\"rmsThreshold\": 0}}", "silence.rmsThreshold")]
    [InlineData("{\"silence\": {\"rmsThreshold\": -0.01}}", "silence.rmsThreshold")]
    [InlineData("{\"silence\": 5}", "silence")]
    [InlineData("{\"model\": {\"file\": \"models\\\\x.bin\"}}", "model.file")]
    [InlineData("{\"model\": {\"file\": \"\"}}", "model.file")]
    [InlineData("{\"model\": {\"file\": 7}}", "model.file")]
    [InlineData("{\"model\": {\"file\": \"%STT_NO_SUCH_VAR_XYZ%\\\\m.bin\"}}", "model.file")]
    [InlineData("{\"vad\": {\"threshold\": -0.1}}", "vad.threshold")]
    [InlineData("{\"vad\": {\"threshold\": 1.01}}", "vad.threshold")]
    [InlineData("{\"vad\": {\"threshold\": \"0.5\"}}", "vad.threshold")]
    [InlineData("{\"backend\": {\"runtime\": \"metal\"}}", "backend.runtime")]
    [InlineData("{\"backend\": {\"runtime\": 1}}", "backend.runtime")]
    [InlineData("{\"backend\": []}", "backend")]
    [InlineData("{\"autostart\": \"true\"}", "autostart")]
    [InlineData("{\"autostart\": 1}", "autostart")]
    public void Invalid_value_falls_back_to_default_logs_and_marks_config_invalid(string json, string expectedKeyInLog)
    {
        using var temp = new TempDirectory();
        var log = new RecordingLog();

        var result = LoadJson(json, temp, log);

        Assert.True(result.ConfigInvalid);
        Assert.True(log.Contains(expectedKeyInLog), $"Expected log to mention '{expectedKeyInLog}'. Log:\n{string.Join("\n", log.Lines)}");
        AssertDefaults(result.Config);
    }

    [Fact]
    public void Invalid_value_does_not_clobber_valid_sibling_keys()
    {
        using var temp = new TempDirectory();
        var log = new RecordingLog();
        var json = "{\"beamSize\": 0, \"silence\": {\"timeoutSeconds\": 7, \"rmsThreshold\": -1}, \"autostart\": false}";

        var result = LoadJson(json, temp, log);

        Assert.True(result.ConfigInvalid);
        Assert.Equal(1, result.Config.BeamSize);
        Assert.Equal(7d, result.Config.Silence.TimeoutSeconds);
        Assert.Equal(0.01d, result.Config.Silence.RmsThreshold);
        Assert.False(result.Config.Autostart);
        Assert.True(log.Contains("beamSize"));
        Assert.True(log.Contains("silence.rmsThreshold"));
    }

    [Theory]
    [InlineData("{ \"beamSize\": 1,")]
    [InlineData("[]")]
    [InlineData("\"hello\"")]
    [InlineData("")]
    [InlineData("{ \"beamSize\": 1, /* comment */ }")]
    public void Malformed_or_non_object_config_falls_back_to_all_defaults_and_marks_invalid(string json)
    {
        using var temp = new TempDirectory();
        var log = new RecordingLog();

        var result = LoadJson(json, temp, log);

        Assert.True(result.ConfigInvalid);
        AssertDefaults(result.Config);
        Assert.True(log.Contains("ERROR"));
    }

    [Fact]
    public void Valid_edge_values_are_accepted_without_invalid_flag()
    {
        using var temp = new TempDirectory();
        var log = new RecordingLog();
        var json =
            "{\"hotkey\": \"Ctrl+Alt+Space\", \"beamSize\": 1, \"silence\": {\"timeoutSeconds\": 0, \"rmsThreshold\": 0.0001}, " +
            "\"vad\": {\"threshold\": 0}, \"backend\": {\"runtime\": \"cpu\"}, \"autostart\": false}";

        var result = LoadJson(json, temp, log);

        Assert.False(result.ConfigInvalid);
        Assert.Equal(0d, result.Config.Silence.TimeoutSeconds);
        Assert.Equal(0d, result.Config.Vad.Threshold);
        Assert.Equal(BackendRuntime.Cpu, result.Config.Backend.Runtime);
    }

    private static void AssertDefaults(AppConfig config)
    {
        Assert.Equal("Ctrl+Alt+D", config.Hotkey.ToString());
        Assert.Equal(1, config.BeamSize);
        Assert.Equal(3d, config.Silence.TimeoutSeconds);
        Assert.Equal(0.01d, config.Silence.RmsThreshold);
        Assert.Equal(@"%LOCALAPPDATA%\murmur\models\ggml-large-v3-turbo.bin", config.Model.File);
        Assert.Equal(0.5d, config.Vad.Threshold);
        Assert.Equal(BackendRuntime.Cuda, config.Backend.Runtime);
        Assert.True(config.Autostart);
    }
}
