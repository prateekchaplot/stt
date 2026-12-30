using Stt.Autostart;
using Stt.Config;
using Stt.Hardware;
using Stt.Hotkeys;
using Stt.Models;
using Stt.Sessions;
using Stt.Settings;
using Stt.Vocabulary;

namespace Stt.Tests;

internal sealed class FakeModelsDiagnosticsShell : IModelsDiagnosticsShell
{
    public List<string> OpenedFolders { get; } = new();
    public List<string> ClipboardTexts { get; } = new();
    public Action<string>? OnOpenFolder { get; set; }
    public Action<string>? OnSetClipboardText { get; set; }

    public void OpenFolder(string path)
    {
        OpenedFolders.Add(path);
        OnOpenFolder?.Invoke(path);
    }

    public void SetClipboardText(string text)
    {
        ClipboardTexts.Add(text);
        OnSetClipboardText?.Invoke(text);
    }
}

internal sealed class TestRestartCoordinator : IAppRestartCoordinator
{
    public int Calls { get; private set; }
    public Exception? ThrowOnRequest { get; set; }

    public void RequestShutdown()
    {
        Calls++;
        if (ThrowOnRequest is not null)
            throw ThrowOnRequest;
    }
}

internal sealed class ModelsDiagnosticsTestHarness : IDisposable
{
    public const string DefaultAppVersion = "1.1-test";

    public ModelsDiagnosticsTestHarness(
        ModelCatalog? catalog = null,
        HardwareReport? hardware = null,
        ModelArtifact? vadArtifact = null,
        string? initialModelFile = null,
        bool backendLoaded = false,
        string appVersion = DefaultAppVersion)
    {
        Temp = new TempDirectory();
        Log = new RecordingLog();
        Paths = AppPaths.ForRoot(Temp.Path);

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
        Fp16 = fp16;
        Q8 = q8;
        Catalog = catalog ?? ModelCatalog.FromEntries(new[] { fp16, q8 });
        VadArtifact = vadArtifact ?? ModelTestData.VadArtifact("vad!");
        Hardware = hardware ?? SupportedHardware();
        BackendLoaded = backendLoaded;
        _loadedBackendModelPath = initialModelFile ?? Path.GetFullPath(fp16.LocalPath(Paths.ModelsDirectory));
        _loadedBackendRuntime = AppConfig.DefaultRuntime;

        Directory.CreateDirectory(Paths.DataDirectory);
        var activePath = _loadedBackendModelPath;
        var escaped = activePath.Replace("\\", "\\\\");
        File.WriteAllText(
            Paths.ConfigPath,
            "{\n" +
            "  \"hotkey\": \"Ctrl+Alt+D\",\n" +
            "  \"autostart\": false,\n" +
            $"  \"model\": {{ \"file\": \"{escaped}\" }},\n" +
            "  \"silence\": { \"timeoutSeconds\": 3 }\n" +
            "}\n");

        ConfigStore = new SettingsConfigStore(Paths.ConfigPath, Log);
        var initialConfig = ConfigStore.Load().Config;
        Registrar = new FakeHotkeyRegistrarUi();
        Hotkeys = new ToggleHotkeyManager(Registrar, Log);
        Assert.NotNull(Hotkeys.BindInitial(initialConfig.Hotkey.ToString()));
        Autostart = new FakeAutostartSyncUi();
        Restart = new TestRestartCoordinator();
        Session = new StubSessionRuntimeUi();
        VocabStore = new VocabularyStore(Paths.VocabularyPath, Log);
        var vocabulary = VocabStore.Load().Content;
        Saver = new VocabularyAutoSaver(VocabStore, vocabulary, Log, Scheduler);
        Settings = new SettingsService(
            ConfigStore,
            initialConfig,
            Session,
            Hotkeys,
            Autostart,
            @"C:\apps\stt\stt.exe",
            Saver,
            Restart,
            Log,
            loadedBackend: () => BackendLoaded
                ? new LoadedBackendState(_loadedBackendModelPath!, _loadedBackendRuntime)
                : null);

        Source = new FakeDownloadSource();
        Disk = new FakeDiskSpaceProbe();
        Provisioning = new ModelProvisioningService(
            Paths, Source, Disk, Log, options: null, vadArtifact: VadArtifact);
        Store = new InstalledModelStore(Paths, Catalog, Settings, Log, vadArtifact: VadArtifact);
        Shell = new FakeModelsDiagnosticsShell();
        Models = new ModelsDiagnosticsPresenter(
            Settings,
            Catalog,
            Hardware,
            Provisioning,
            Store,
            Paths,
            appVersion,
            Shell,
            Log);
        Models.SetupStateChanged += state => SetupStates.Add(state);
        Models.Confirm = message =>
        {
            ConfirmMessages.Add(message);
            return ConfirmResult;
        };
        Models.ResolveConflict = conflict =>
        {
            Conflicts.Add(conflict);
            return ConflictDecision;
        };
    }

    public TempDirectory Temp { get; }
    public RecordingLog Log { get; }
    public AppPaths Paths { get; }
    public TranscriptionModelEntry Fp16 { get; }
    public TranscriptionModelEntry Q8 { get; }
    public ModelCatalog Catalog { get; }
    public ModelArtifact VadArtifact { get; }
    public HardwareReport Hardware { get; }
    public SettingsConfigStore ConfigStore { get; }
    public FakeHotkeyRegistrarUi Registrar { get; }
    public ToggleHotkeyManager Hotkeys { get; }
    public FakeAutostartSyncUi Autostart { get; }
    public TestRestartCoordinator Restart { get; }
    public StubSessionRuntimeUi Session { get; }
    public VocabularyStore VocabStore { get; }
    public ManualVocabularyScheduler Scheduler { get; } = new();
    public VocabularyAutoSaver Saver { get; }
    public SettingsService Settings { get; }
    public FakeDownloadSource Source { get; }
    public FakeDiskSpaceProbe Disk { get; }
    public ModelProvisioningService Provisioning { get; }
    public InstalledModelStore Store { get; }
    public FakeModelsDiagnosticsShell Shell { get; }
    public ModelsDiagnosticsPresenter Models { get; }
    public List<SetupState> SetupStates { get; } = new();
    public List<string> ConfirmMessages { get; } = new();
    public List<ConfigConflict> Conflicts { get; } = new();
    public bool ConfirmResult { get; set; } = true;
    public ConfigConflictDecision ConflictDecision { get; set; } = ConfigConflictDecision.Cancel;
    public bool BackendLoaded { get; set; }
    private string? _loadedBackendModelPath;
    private BackendRuntime _loadedBackendRuntime;

    public void LoadBackend(string? modelPath = null)
    {
        _loadedBackendModelPath = modelPath ?? Settings.CurrentConfig.ResolveModelPath();
        _loadedBackendRuntime = Settings.CurrentConfig.Backend.Runtime;
        BackendLoaded = true;
    }

    public static HardwareReport SupportedHardware(
        string gpuName = "NVIDIA GeForce RTX 4060 Laptop GPU",
        int vramMb = 8188,
        long freeDiskBytes = 200_000_000_000L)
    {
        return new HardwareReport(
            NvidiaGpuName: gpuName,
            TotalVramMb: vramMb,
            FreeDiskBytes: freeDiskBytes,
            RuntimeStatus: CudaRuntimeStatus.Available,
            MissingRuntimeFiles: Array.Empty<string>(),
            SupportStatus: HardwareSupportStatus.Supported,
            Guidance: string.Empty);
    }

    public static HardwareReport UnsupportedNoGpuHardware() => new(
        NvidiaGpuName: null,
        TotalVramMb: null,
        FreeDiskBytes: 200_000_000_000L,
        RuntimeStatus: CudaRuntimeStatus.Missing,
        MissingRuntimeFiles: CudaRuntimeFiles.Required,
        SupportStatus: HardwareSupportStatus.UnsupportedNoNvidiaGpu,
        Guidance: HardwareDetector.NoNvidiaGpuGuidance);

    public static HardwareReport UnsupportedRuntimeHardware(string gpuName = "NVIDIA GeForce RTX 4060 Laptop GPU") => new(
        NvidiaGpuName: gpuName,
        TotalVramMb: 8188,
        FreeDiskBytes: 200_000_000_000L,
        RuntimeStatus: CudaRuntimeStatus.Missing,
        MissingRuntimeFiles: new[] { "cudart64_12.dll", "cudnn64_9.dll" },
        SupportStatus: HardwareSupportStatus.UnsupportedCudaRuntimeMissing,
        Guidance:
            $"NVIDIA GPU detected ({gpuName}), but the bundled CUDA 12 runtime is incomplete " +
            "(missing: cudart64_12.dll, cudnn64_9.dll). Replace the Murmur app folder with a complete package. " +
            "Only the NVIDIA graphics driver is required; do not install a system-wide CUDA runtime.");

    public AppConfig ReadConfigFile() => ConfigLoader.LoadOrCreate(Paths.ConfigPath, new RecordingLog()).Config;

    public void InstallModel(TranscriptionModelEntry entry) =>
        WriteModelFile(entry.LocalPath(Paths.ModelsDirectory), ContentFor(entry));

    public void InstallVad() =>
        WriteModelFile(VadArtifact.LocalPath(Paths.ModelsDirectory), ContentForVad());

    public string ContentFor(TranscriptionModelEntry entry) => entry.Id switch
    {
        "test-fp16" => "abc",
        "test-q8" => "q8!!",
        _ => throw new InvalidOperationException("Unknown test entry " + entry.Id),
    };

    public string ContentForVad() => "vad!";

    private static void WriteModelFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public void Dispose()
    {
        Models.Dispose();
        Provisioning.Dispose();
        Settings.Dispose();
        Temp.Dispose();
    }
}
