using System.Text.Json;
using Stt.Config;
using Stt.Hotkeys;
using Stt.Models;
using Stt.Sessions;
using Stt.Settings;
using Stt.Vocabulary;

namespace Stt.Tests;

public sealed class InstalledModelStoreTests
{
    private const string ConfigWithUnknownsTemplate =
        "{\n" +
        "  \"mysteryTop\": { \"keep\": true },\n" +
        "  \"hotkey\": \"Ctrl+Alt+D\",\n" +
        "  \"model\": { \"file\": \"__ACTIVE__\", \"extra\": \"keep\" },\n" +
        "  \"silence\": { \"timeoutSeconds\": 3, \"rmsThreshold\": 0.01 },\n" +
        "  \"autostart\": true,\n" +
        "  \"trailingUnknown\": \"keep\"\n" +
        "}";

    [Fact]
    public void Scan_reports_active_installed_partial_and_missing_states_with_sizes_and_shared_vad()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore) = SetUp(temp);
        var (fp16, q8, extra, missing) = entries;
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(fp16.LocalPath(paths.ModelsDirectory), "abc");
        File.WriteAllText(q8.LocalPath(paths.ModelsDirectory), "q8");
        File.WriteAllText(extra.LocalPath(paths.ModelsDirectory) + ".part", "ex");
        File.WriteAllText(vad.LocalPath(paths.ModelsDirectory), "vad!");
        configStore.Load();
        Assert.Equal(ConfigWriteStatus.Saved, configStore.SetModelFile(fp16.LocalPath(paths.ModelsDirectory)).Status);

        var store = CreateStore(paths, catalog, configStore, vad, new RecordingLog());
        var scan = store.Scan();

        Assert.Equal(paths.ModelsDirectory, scan.ModelsDirectory);
        var active = scan.Models.Single(m => m.Model.Id == fp16.Id);
        Assert.Equal(InstalledModelState.Installed, active.State);
        Assert.True(active.IsActive);
        Assert.Equal(fp16.ExactBytes, active.SizeBytes);

        var partialFinal = scan.Models.Single(m => m.Model.Id == q8.Id);
        Assert.Equal(InstalledModelState.Partial, partialFinal.State);
        Assert.False(partialFinal.IsActive);
        Assert.Equal(2, partialFinal.SizeBytes);

        var partialPart = scan.Models.Single(m => m.Model.Id == extra.Id);
        Assert.Equal(InstalledModelState.Partial, partialPart.State);
        Assert.False(partialPart.IsActive);
        Assert.Equal(2, partialPart.SizeBytes);

        var absent = scan.Models.Single(m => m.Model.Id == missing.Id);
        Assert.Equal(InstalledModelState.Missing, absent.State);
        Assert.False(absent.IsActive);
        Assert.Equal(0, absent.SizeBytes);

        Assert.Equal(InstalledModelState.Installed, scan.Vad.State);
        Assert.Equal(vad.ExactBytes, scan.Vad.SizeBytes);
        Assert.Equal(Path.GetFullPath(vad.LocalPath(paths.ModelsDirectory)), scan.Vad.FilePath);
    }

    [Fact]
    public void Scan_reports_missing_vad_when_only_model_is_installed()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore) = SetUp(temp);
        var (fp16, _, _, _) = entries;
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(fp16.LocalPath(paths.ModelsDirectory), "abc");
        configStore.Load();
        configStore.SetModelFile(fp16.LocalPath(paths.ModelsDirectory));

        var store = CreateStore(paths, catalog, configStore, vad, new RecordingLog());
        var scan = store.Scan();

        Assert.Equal(InstalledModelState.Missing, scan.Vad.State);
        Assert.Equal(0, scan.Vad.SizeBytes);
        Assert.Equal(Path.GetFullPath(vad.LocalPath(paths.ModelsDirectory)), scan.Vad.FilePath);
    }

    [Fact]
    public void Deleting_inactive_model_requires_explicit_confirmation_and_keeps_active_model_and_silero_vad()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore) = SetUp(temp);
        var (fp16, q8, _, _) = entries;
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(fp16.LocalPath(paths.ModelsDirectory), "abc");
        File.WriteAllText(q8.LocalPath(paths.ModelsDirectory), "q8!!");
        File.WriteAllText(q8.LocalPath(paths.ModelsDirectory) + ".part", "stale");
        File.WriteAllText(vad.LocalPath(paths.ModelsDirectory), "vad!");
        configStore.Load();
        configStore.SetModelFile(fp16.LocalPath(paths.ModelsDirectory));
        var log = new RecordingLog();
        var store = CreateStore(paths, catalog, configStore, vad, log);

        var unconfirmed = store.DeleteModel(q8, confirmed: false);
        Assert.Equal(ModelDeleteStatus.ConfirmationRequired, unconfirmed.Status);
        Assert.True(File.Exists(q8.LocalPath(paths.ModelsDirectory)));

        var deleted = store.DeleteModel(q8, confirmed: true);
        Assert.Equal(ModelDeleteStatus.Deleted, deleted.Status);
        Assert.Equal(q8.ExactBytes + "stale".Length, deleted.RemovedBytes);
        Assert.False(File.Exists(q8.LocalPath(paths.ModelsDirectory)));
        Assert.False(File.Exists(q8.LocalPath(paths.ModelsDirectory) + ".part"));
        Assert.True(File.Exists(fp16.LocalPath(paths.ModelsDirectory)));
        Assert.True(File.Exists(vad.LocalPath(paths.ModelsDirectory)));
        Assert.Equal("vad!", File.ReadAllText(vad.LocalPath(paths.ModelsDirectory)));
        Assert.True(log.Contains("deleted"));
    }

    [Fact]
    public void Active_model_cannot_be_deleted_even_when_confirmed()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore) = SetUp(temp);
        var (fp16, _, _, _) = entries;
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(fp16.LocalPath(paths.ModelsDirectory), "abc");
        File.WriteAllText(vad.LocalPath(paths.ModelsDirectory), "vad!");
        configStore.Load();
        configStore.SetModelFile(fp16.LocalPath(paths.ModelsDirectory));
        var store = CreateStore(paths, catalog, configStore, vad, new RecordingLog());

        var result = store.DeleteModel(fp16, confirmed: true);
        var unconfirmed = store.DeleteModel(fp16, confirmed: false);

        Assert.Equal(ModelDeleteStatus.ActiveModelProtected, result.Status);
        Assert.Equal(ModelDeleteStatus.ActiveModelProtected, unconfirmed.Status);
        Assert.True(File.Exists(fp16.LocalPath(paths.ModelsDirectory)));
        Assert.True(File.Exists(vad.LocalPath(paths.ModelsDirectory)));
    }

    [Fact]
    public void Deleting_missing_model_reports_not_installed_without_touching_vad()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore) = SetUp(temp);
        var (_, q8, _, _) = entries;
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(vad.LocalPath(paths.ModelsDirectory), "vad!");
        configStore.Load();
        var store = CreateStore(paths, catalog, configStore, vad, new RecordingLog());

        var result = store.DeleteModel(q8, confirmed: true);

        Assert.Equal(ModelDeleteStatus.NotInstalled, result.Status);
        Assert.True(File.Exists(vad.LocalPath(paths.ModelsDirectory)));
    }

    [Fact]
    public void Switching_active_model_writes_only_model_file_preserves_unknown_keys_and_requires_restart_after_load()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore, log) = SetUpWithConfigTemplate(temp);
        var (fp16, q8, _, _) = entries;
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(fp16.LocalPath(paths.ModelsDirectory), "abc");
        File.WriteAllText(q8.LocalPath(paths.ModelsDirectory), "q8!!");
        File.WriteAllText(vad.LocalPath(paths.ModelsDirectory), "vad!");
        var activePath = Path.GetFullPath(fp16.LocalPath(paths.ModelsDirectory));
        var originalJson = ConfigWithUnknownsTemplate.Replace(
            "__ACTIVE__",
            activePath.Replace("\\", "\\\\"));
        File.WriteAllText(paths.ConfigPath, originalJson);
        configStore.Load();
        var store = CreateStore(
            paths,
            catalog,
            configStore,
            vad,
            log,
            loadedBackend: () => new LoadedBackendState(activePath, BackendRuntime.Cuda));
        var targetPath = Path.GetFullPath(q8.LocalPath(paths.ModelsDirectory));

        var result = store.ActivateModel(q8);

        Assert.Equal(ModelActivationStatus.Activated, result.Status);
        Assert.True(result.RestartRequired);
        Assert.Equal(targetPath, result.TargetModelPath);
        Assert.NotNull(result.ConfigResult);
        Assert.Equal(ConfigWriteStatus.Saved, result.ConfigResult!.Status);
        Assert.True(log.Contains("activated"));
        using var document = JsonDocument.Parse(File.ReadAllText(paths.ConfigPath));
        var root = document.RootElement;
        Assert.Equal(targetPath, root.GetProperty("model").GetProperty("file").GetString());
        Assert.Equal("keep", root.GetProperty("model").GetProperty("extra").GetString());
        Assert.Equal("keep", root.GetProperty("trailingUnknown").GetString());
        Assert.True(root.GetProperty("mysteryTop").GetProperty("keep").GetBoolean());
        Assert.Equal("Ctrl+Alt+D", root.GetProperty("hotkey").GetString());
        Assert.True(root.GetProperty("autostart").GetBoolean());
        Assert.Equal(3d, root.GetProperty("silence").GetProperty("timeoutSeconds").GetDouble());
        var scan = store.Scan();
        Assert.True(scan.Models.Single(m => m.Model.Id == q8.Id).IsActive);
        Assert.False(scan.Models.Single(m => m.Model.Id == fp16.Id).IsActive);

        var again = store.ActivateModel(q8);
        Assert.Equal(ModelActivationStatus.AlreadyActive, again.Status);
        Assert.False(again.RestartRequired);
    }

    [Fact]
    public void Loaded_model_is_protected_from_deletion_after_switch_and_switching_back_clears_restart_required()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore, log) = SetUpWithConfigTemplate(temp);
        var (fp16, q8, _, _) = entries;
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(fp16.LocalPath(paths.ModelsDirectory), "abc");
        File.WriteAllText(q8.LocalPath(paths.ModelsDirectory), "q8!!");
        File.WriteAllText(vad.LocalPath(paths.ModelsDirectory), "vad!");
        var fp16Path = Path.GetFullPath(fp16.LocalPath(paths.ModelsDirectory));
        var originalJson = ConfigWithUnknownsTemplate.Replace(
            "__ACTIVE__",
            fp16Path.Replace("\\", "\\\\"));
        File.WriteAllText(paths.ConfigPath, originalJson);
        configStore.Load();
        var store = CreateStore(
            paths,
            catalog,
            configStore,
            vad,
            log,
            loadedBackend: () => new LoadedBackendState(fp16Path, BackendRuntime.Cuda));

        var switched = store.ActivateModel(q8);
        Assert.True(switched.RestartRequired);

        var protectedLoaded = store.DeleteModel(fp16, confirmed: true);
        Assert.Equal(ModelDeleteStatus.ActiveModelProtected, protectedLoaded.Status);
        Assert.True(File.Exists(fp16.LocalPath(paths.ModelsDirectory)));

        var backToLoaded = store.ActivateModel(fp16);
        Assert.Equal(ModelActivationStatus.Activated, backToLoaded.Status);
        Assert.False(backToLoaded.RestartRequired);
    }

    [Fact]
    public void First_run_activation_before_backend_load_writes_config_and_does_not_require_restart()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore, log) = SetUpWithConfigTemplate(temp);
        var (fp16, q8, _, _) = entries;
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(fp16.LocalPath(paths.ModelsDirectory), "abc");
        File.WriteAllText(vad.LocalPath(paths.ModelsDirectory), "vad!");
        // Start from an unrelated active path so activation is a real change.
        File.WriteAllText(
            paths.ConfigPath,
            ConfigWithUnknownsTemplate.Replace(
                "__ACTIVE__",
                Path.Combine(temp.Path, "not-installed.bin").Replace("\\", "\\\\")));
        configStore.Load();
        var store = CreateStore(paths, catalog, configStore, vad, log);
        var targetPath = Path.GetFullPath(fp16.LocalPath(paths.ModelsDirectory));

        var notInstalled = store.ActivateModel(q8);
        Assert.Equal(ModelActivationStatus.NotInstalled, notInstalled.Status);
        Assert.False(notInstalled.RestartRequired);

        var firstRun = store.ActivateModel(fp16);

        Assert.Equal(ModelActivationStatus.Activated, firstRun.Status);
        Assert.False(firstRun.RestartRequired);
        Assert.Equal(targetPath, firstRun.TargetModelPath);
        using var document = JsonDocument.Parse(File.ReadAllText(paths.ConfigPath));
        Assert.Equal(targetPath, document.RootElement.GetProperty("model").GetProperty("file").GetString());
    }

    [Fact]
    public void Activation_propagates_same_key_config_conflict_without_writing_or_restart()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore, log) = SetUpWithConfigTemplate(temp);
        var (fp16, q8, _, _) = entries;
        Directory.CreateDirectory(paths.ModelsDirectory);
        File.WriteAllText(fp16.LocalPath(paths.ModelsDirectory), "abc");
        File.WriteAllText(q8.LocalPath(paths.ModelsDirectory), "q8!!");
        File.WriteAllText(vad.LocalPath(paths.ModelsDirectory), "vad!");
        var activePath = Path.GetFullPath(fp16.LocalPath(paths.ModelsDirectory));
        var originalJson = ConfigWithUnknownsTemplate.Replace(
            "__ACTIVE__",
            activePath.Replace("\\", "\\\\"));
        File.WriteAllText(paths.ConfigPath, originalJson);
        configStore.Load();
        var externalJson = originalJson.Replace(
            JsonEncoded(activePath),
            JsonEncoded(Path.Combine(temp.Path, "external-model.bin")));
        File.WriteAllText(paths.ConfigPath, externalJson);
        var store = CreateStore(paths, catalog, configStore, vad, log);

        var result = store.ActivateModel(q8);

        Assert.Equal(ModelActivationStatus.ConfigConflict, result.Status);
        Assert.False(result.RestartRequired);
        Assert.NotNull(result.ConfigResult);
        Assert.Equal(ConfigWriteStatus.Conflict, result.ConfigResult!.Status);
        Assert.Equal(externalJson, File.ReadAllText(paths.ConfigPath));
    }

    [Fact]
    public async Task Provisioning_first_model_before_backend_load_needs_no_restart_and_post_load_switch_does()
    {
        using var temp = new TempDirectory();
        var (paths, catalog, entries, vad, configStore, log) = SetUpWithConfigTemplate(temp);
        var (fp16, q8, _, _) = entries;
        File.WriteAllText(
            paths.ConfigPath,
            ConfigWithUnknownsTemplate.Replace(
                "__ACTIVE__",
                Path.Combine(temp.Path, "not-installed.bin").Replace("\\", "\\\\")));
        configStore.Load();
        var source = new FakeDownloadSource();
        source.ServeText(fp16.DownloadUrl, "abc");
        source.ServeText(q8.DownloadUrl, "q8!!");
        source.ServeText(vad.DownloadUrl, "vad!");
        using var provisioner = new ModelProvisioningService(
            paths, source, new FakeDiskSpaceProbe(), log, options: null, vadArtifact: vad);
        LoadedBackendState? loaded = null;
        var store = CreateStore(paths, catalog, configStore, vad, log, loadedBackend: () => loaded);

        var firstProvision = await provisioner.ProvisionAsync(fp16);
        Assert.Equal(ModelProvisioningStatus.Installed, firstProvision.Status);
        var firstActivation = store.ActivateModel(fp16);
        Assert.Equal(ModelActivationStatus.Activated, firstActivation.Status);
        Assert.False(firstActivation.RestartRequired);
        loaded = new LoadedBackendState(
            Path.GetFullPath(fp16.LocalPath(paths.ModelsDirectory)),
            BackendRuntime.Cuda);

        var secondProvision = await provisioner.ProvisionAsync(q8);
        Assert.Equal(ModelProvisioningStatus.Installed, secondProvision.Status);
        var postLoadSwitch = store.ActivateModel(q8);
        Assert.Equal(ModelActivationStatus.Activated, postLoadSwitch.Status);
        Assert.True(postLoadSwitch.RestartRequired);

        var scan = store.Scan();
        Assert.Equal(InstalledModelState.Installed, scan.Models.Single(m => m.Model.Id == fp16.Id).State);
        Assert.Equal(InstalledModelState.Installed, scan.Models.Single(m => m.Model.Id == q8.Id).State);
        Assert.False(scan.Models.Single(m => m.Model.Id == fp16.Id).IsActive);
        Assert.True(scan.Models.Single(m => m.Model.Id == q8.Id).IsActive);
        Assert.Equal(InstalledModelState.Installed, scan.Vad.State);
    }

    private static string JsonEncoded(string path) => path.Replace("\\", "\\\\");

    private static InstalledModelStore CreateStore(
        AppPaths paths,
        ModelCatalog catalog,
        SettingsConfigStore configStore,
        ModelArtifact vad,
        RecordingLog log,
        Func<LoadedBackendState?>? loadedBackend = null)
    {
        var initial = ConfigLoader.LoadOrCreate(configStore.ConfigPath, log).Config;
        var hotkeys = new ToggleHotkeyManager(new FakeHotkeyRegistrarUi(), log);
        var vocabStore = new VocabularyStore(paths.VocabularyPath, log);
        var vocab = vocabStore.Load().Content;
        var saver = new VocabularyAutoSaver(vocabStore, vocab, log, new ManualVocabularyScheduler());
        var settings = new SettingsService(
            configStore,
            initial,
            new StubSessionRuntimeUi(),
            hotkeys,
            new FakeAutostartSyncUi(),
            @"C:\apps\stt\stt.exe",
            saver,
            new FakeRestartCoordinatorUi(),
            log,
            loadedBackend ?? (() => null));
        return new InstalledModelStore(paths, catalog, settings, log, vadArtifact: vad);
    }

    private static (
        AppPaths Paths,
        ModelCatalog Catalog,
        (TranscriptionModelEntry Fp16, TranscriptionModelEntry Q8, TranscriptionModelEntry Extra, TranscriptionModelEntry Missing) Entries,
        ModelArtifact Vad,
        SettingsConfigStore ConfigStore) SetUp(TempDirectory temp)
    {
        var (paths, catalog, entries, vad, configStore, _) = SetUpWithConfigTemplate(temp);
        return (paths, catalog, entries, vad, configStore);
    }

    private static (
        AppPaths Paths,
        ModelCatalog Catalog,
        (TranscriptionModelEntry Fp16, TranscriptionModelEntry Q8, TranscriptionModelEntry Extra, TranscriptionModelEntry Missing) Entries,
        ModelArtifact Vad,
        SettingsConfigStore ConfigStore,
        RecordingLog Log) SetUpWithConfigTemplate(TempDirectory temp)
    {
        var paths = AppPaths.ForRoot(temp.Path);
        var fp16 = ModelTestData.Entry(
            "test-fp16",
            "ggml-test-fp16.bin",
            "abc",
            "https://example.test/models/test-fp16.bin");
        var q8 = ModelTestData.Entry(
            "test-q8",
            "ggml-test-q8.bin",
            "q8!!",
            "https://example.test/models/test-q8.bin");
        var extra = ModelTestData.Entry(
            "test-extra",
            "ggml-test-extra.bin",
            "extra!",
            "https://example.test/models/test-extra.bin");
        var missing = ModelTestData.Entry(
            "test-missing",
            "ggml-test-missing.bin",
            "missing",
            "https://example.test/models/test-missing.bin");
        var catalog = ModelCatalog.FromEntries(new[] { fp16, q8, extra, missing });
        var vad = ModelTestData.VadArtifact("vad!");
        var log = new RecordingLog();
        var configStore = new SettingsConfigStore(paths.ConfigPath, log);
        return (paths, catalog, (fp16, q8, extra, missing), vad, configStore, log);
    }
}
