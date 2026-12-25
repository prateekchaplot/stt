using System.Text.Json;
using Stt.Config;

namespace Stt.Tests;

public sealed class SettingsConfigStoreTests
{
    private const string Original =
        "{\n" +
        "  \"mysteryTop\": { \"keep\": true },\n" +
        "  \"hotkey\": \"Ctrl+Alt+D\",\n" +
        "  \"model\": { \"file\": \"C:\\\\models\\\\a.bin\", \"extra\": \"keep\" },\n" +
        "  \"silence\": { \"timeoutSeconds\": 3, \"rmsThreshold\": 0.01, \"unknownNested\": [1, 2] },\n" +
        "  \"autostart\": true,\n" +
        "  \"trailingUnknown\": \"keep\"\n" +
        "}";

    [Fact]
    public void Config_edit_changes_only_target_key_and_preserves_unknown_keys_and_order()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(path, Original);
        var log = new RecordingLog();
        var store = new SettingsConfigStore(path, log);

        var load = store.Load();
        Assert.False(load.ConfigInvalid);

        var result = store.SetAutostart(false);

        Assert.Equal(ConfigWriteStatus.Saved, result.Status);
        Assert.False(result.Config!.Autostart);

        var written = File.ReadAllText(path);
        using var document = JsonDocument.Parse(written);
        var names = document.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
        Assert.Equal(
            new[] { "mysteryTop", "hotkey", "model", "silence", "autostart", "trailingUnknown" },
            names);
        Assert.True(document.RootElement.GetProperty("mysteryTop").GetProperty("keep").GetBoolean());
        Assert.Equal("C:\\models\\a.bin", document.RootElement.GetProperty("model").GetProperty("file").GetString());
        Assert.Equal("keep", document.RootElement.GetProperty("model").GetProperty("extra").GetString());
        Assert.Equal(3d, document.RootElement.GetProperty("silence").GetProperty("timeoutSeconds").GetDouble());
        Assert.Equal(0.01d, document.RootElement.GetProperty("silence").GetProperty("rmsThreshold").GetDouble());
        Assert.Equal("keep", document.RootElement.GetProperty("trailingUnknown").GetString());
        Assert.False(document.RootElement.GetProperty("autostart").GetBoolean());
    }

    [Fact]
    public void Per_field_edits_preserve_external_edits_to_other_keys()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        var modelA = Path.Combine(temp.Path, "models", "a.bin");
        var modelC = Path.Combine(temp.Path, "models", "c.bin");
        var original =
            "{\n" +
            "  \"hotkey\": \"Ctrl+Alt+D\",\n" +
            "  \"beamSize\": 1,\n" +
            "  \"silence\": { \"timeoutSeconds\": 3, \"rmsThreshold\": 0.01 },\n" +
            "  \"model\": { \"file\": \"" + modelA.Replace("\\", "\\\\") + "\" },\n" +
            "  \"vad\": { \"threshold\": 0.5 },\n" +
            "  \"backend\": { \"runtime\": \"cuda\" },\n" +
            "  \"autostart\": true\n" +
            "}";
        File.WriteAllText(path, original);
        var log = new RecordingLog();
        var store = new SettingsConfigStore(path, log);
        store.Load();

        // External edit to a different key must survive a hotkey edit.
        var external = original.Replace("\"beamSize\": 1", "\"beamSize\": 4");
        File.WriteAllText(path, external);
        var hotkey = store.SetHotkey("ctrl+shift+space", _ => ConfigConflictDecision.Cancel);
        Assert.Equal(ConfigWriteStatus.Saved, hotkey.Status);
        Assert.Equal("Ctrl+Shift+Space", hotkey.Config!.Hotkey.ToString());
        Assert.Equal(4, hotkey.Config.BeamSize);
        Assert.Equal(4, JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("beamSize").GetInt32());

        // External edit to backend.runtime must survive a silence edit.
        var withExternalBackend = File.ReadAllText(path).Replace("\"runtime\": \"cuda\"", "\"runtime\": \"cpu\"");
        File.WriteAllText(path, withExternalBackend);
        var timeout = store.SetSilenceTimeoutSeconds(0.5);
        Assert.Equal(ConfigWriteStatus.Saved, timeout.Status);
        Assert.Equal(0.5d, timeout.Config!.Silence.TimeoutSeconds);
        Assert.Equal(BackendRuntime.Cpu, timeout.Config.Backend.Runtime);
        Assert.Equal(0.01d, timeout.Config.Silence.RmsThreshold);

        // Another external edit to an unrelated key survives the model edit.
        var withExternalVad = File.ReadAllText(path).Replace("\"threshold\": 0.5", "\"threshold\": 0.7");
        File.WriteAllText(path, withExternalVad);
        var model = store.SetModelFile(modelC);
        Assert.Equal(ConfigWriteStatus.Saved, model.Status);
        Assert.Equal(modelC, model.Config!.Model.File);
        Assert.Equal(0.7d, model.Config.Vad.Threshold);
        Assert.True(model.Config.Autostart);

        var final = ConfigLoader.LoadOrCreate(path, new RecordingLog()).Config;
        Assert.Equal("Ctrl+Shift+Space", final.Hotkey.ToString());
        Assert.Equal(0.5d, final.Silence.TimeoutSeconds);
        Assert.Equal(modelC, final.Model.File);
        Assert.False(ConfigLoader.LoadOrCreate(path, new RecordingLog()).ConfigInvalid);
    }

    [Fact]
    public void Same_key_external_change_returns_conflict_and_never_overwrites()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(path, Original);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();

        var external = Original.Replace("\"hotkey\": \"Ctrl+Alt+D\"", "\"hotkey\": \"Ctrl+Alt+E\"");
        File.WriteAllText(path, external);

        var result = store.SetHotkey("Ctrl+Shift+Space");

        Assert.Equal(ConfigWriteStatus.Conflict, result.Status);
        Assert.NotNull(result.Conflict);
        Assert.Equal(ConfigField.Hotkey, result.Conflict!.Field);
        Assert.Equal("\"Ctrl+Alt+D\"", result.Conflict.LoadedValue);
        Assert.Equal("\"Ctrl+Alt+E\"", result.Conflict.CurrentValue);
        Assert.Equal(external, File.ReadAllText(path));
    }

    [Fact]
    public void Conflict_cancel_leaves_external_file_untouched()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(path, Original);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();
        var external = Original.Replace("\"timeoutSeconds\": 3", "\"timeoutSeconds\": 5");
        File.WriteAllText(path, external);

        var result = store.SetSilenceTimeoutSeconds(1.5, _ => ConfigConflictDecision.Cancel);

        Assert.Equal(ConfigWriteStatus.Cancelled, result.Status);
        Assert.Equal(ConfigField.SilenceTimeoutSeconds, result.Conflict!.Field);
        Assert.Equal(external, File.ReadAllText(path));
    }

    [Fact]
    public void Conflict_overwrite_writes_target_and_preserves_unknown_keys()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(path, Original);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();
        File.WriteAllText(path, Original.Replace("\"timeoutSeconds\": 3", "\"timeoutSeconds\": 5"));

        var result = store.SetSilenceTimeoutSeconds(1.5, _ => ConfigConflictDecision.Overwrite);

        Assert.Equal(ConfigWriteStatus.Saved, result.Status);
        Assert.Equal(1.5d, result.Config!.Silence.TimeoutSeconds);
        Assert.True(result.Config.Autostart);
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(1.5d, document.RootElement.GetProperty("silence").GetProperty("timeoutSeconds").GetDouble());
        Assert.Equal(0.01d, document.RootElement.GetProperty("silence").GetProperty("rmsThreshold").GetDouble());
        Assert.Equal("keep", document.RootElement.GetProperty("trailingUnknown").GetString());
        Assert.True(document.RootElement.GetProperty("mysteryTop").GetProperty("keep").GetBoolean());
    }

    [Fact]
    public void Conflict_reload_adopts_external_config_and_updates_snapshot()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(path, Original);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();
        var external = Original.Replace("\"hotkey\": \"Ctrl+Alt+D\"", "\"hotkey\": \"Ctrl+Alt+E\"");
        File.WriteAllText(path, external);

        var reloaded = store.SetHotkey("Ctrl+Shift+Space", _ => ConfigConflictDecision.Reload);

        Assert.Equal(ConfigWriteStatus.Reloaded, reloaded.Status);
        Assert.Equal("Ctrl+Alt+E", reloaded.Config!.Hotkey.ToString());
        Assert.Equal(external, File.ReadAllText(path));

        var saved = store.SetHotkey("Ctrl+Shift+Space");
        Assert.Equal(ConfigWriteStatus.Saved, saved.Status);
        Assert.Equal("Ctrl+Shift+Space", saved.Config!.Hotkey.ToString());
    }

    [Fact]
    public void Nested_same_key_conflict_is_detected_for_model_file()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(path, Original);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();
        var external = Original.Replace("C:\\\\models\\\\a.bin", "C:\\\\models\\\\external.bin");
        File.WriteAllText(path, external);

        var result = store.SetModelFile(@"C:\models\new.bin");

        Assert.Equal(ConfigWriteStatus.Conflict, result.Status);
        Assert.Equal(ConfigField.ModelFile, result.Conflict!.Field);
        Assert.Equal(external, File.ReadAllText(path));
    }

    [Fact]
    public void Malformed_or_unreadable_config_surfaces_typed_failure_without_clobbering()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        const string malformed = "{ \"hotkey\": ";
        File.WriteAllText(path, malformed);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();

        var parse = store.SetAutostart(false);
        Assert.Equal(ConfigWriteStatus.ParseFailed, parse.Status);
        Assert.Equal(malformed, File.ReadAllText(path));

        File.WriteAllText(path, Original);
        var store2 = new SettingsConfigStore(path, new RecordingLog());
        store2.Load();
        using (var lockStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var read = store2.SetAutostart(false);
            Assert.Equal(ConfigWriteStatus.ReadFailed, read.Status);
        }

        Assert.Equal(Original, File.ReadAllText(path));
    }

    [Fact]
    public void Write_failure_returns_typed_failure_and_leaves_original_and_no_temp_file()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(path, Original);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();

        ConfigWriteResult result;
        using (var lockStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = store.SetAutostart(false);
        }

        Assert.Equal(ConfigWriteStatus.WriteFailed, result.Status);
        Assert.NotNull(result.Error);
        Assert.Equal(Original, File.ReadAllText(path));
        Assert.Equal(new[] { "config.json" }, Directory.GetFiles(temp.Path).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void Invalid_field_values_are_rejected_without_changing_the_file()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        File.WriteAllText(path, Original);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();

        Assert.Equal(ConfigWriteStatus.InvalidValue, store.SetHotkey("not-a-hotkey").Status);
        Assert.Equal(ConfigWriteStatus.InvalidValue, store.SetSilenceTimeoutSeconds(-1).Status);
        Assert.Equal(ConfigWriteStatus.InvalidValue, store.SetSilenceTimeoutSeconds(double.NaN).Status);
        Assert.Equal(ConfigWriteStatus.InvalidValue, store.SetSilenceTimeoutSeconds(double.PositiveInfinity).Status);
        Assert.Equal(ConfigWriteStatus.InvalidValue, store.SetModelFile("relative/model.bin").Status);
        Assert.Equal(ConfigWriteStatus.InvalidValue, store.SetModelFile("   ").Status);
        Assert.Equal(Original, File.ReadAllText(path));
    }

    [Fact]
    public void Malformed_target_section_surfaces_parse_failure_without_clobbering()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        const string content = "{ \"silence\": 5, \"mystery\": true }";
        File.WriteAllText(path, content);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();

        var result = store.SetSilenceTimeoutSeconds(1);

        Assert.Equal(ConfigWriteStatus.ParseFailed, result.Status);
        Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public void Missing_known_key_is_added_without_disturbing_existing_order_or_values()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "config.json");
        const string original = "{\n  \"mystery\": 1,\n  \"hotkey\": \"Ctrl+Alt+D\"\n}";
        File.WriteAllText(path, original);
        var store = new SettingsConfigStore(path, new RecordingLog());
        store.Load();

        var result = store.SetAutostart(false);

        Assert.Equal(ConfigWriteStatus.Saved, result.Status);
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var names = document.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
        Assert.Equal(new[] { "mystery", "hotkey", "autostart" }, names);
        Assert.Equal(1, document.RootElement.GetProperty("mystery").GetInt32());
        Assert.False(document.RootElement.GetProperty("autostart").GetBoolean());
    }
}
