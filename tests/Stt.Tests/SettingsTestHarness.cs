using System.Text.Json;
using Stt.Autostart;
using Stt.Config;
using Stt.Hotkeys;
using Stt.Sessions;
using Stt.Settings;
using Stt.Vocabulary;

namespace Stt.Tests;

internal sealed class FakeHotkeyRegistrar : IHotkeyRegistrar
{
    private readonly HashSet<string> _unavailable = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _registerFailures = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Attempts { get; } = new();
    public List<string> RegisterAttempts { get; } = new();
    public List<string> RegisteredHistory { get; } = new();
    public string? Registered { get; private set; }
    public int ProbeCalls { get; private set; }
    public int UnregisterCalls { get; private set; }
    public bool Disposed { get; private set; }
    public bool RejectRegister { get; set; }
    public bool RejectProbe { get; set; }

    public event Action? HotkeyPressed;

    public void Fail(string gesture)
    {
        FailProbe(gesture);
        FailRegister(gesture);
    }

    public void FailProbe(string gesture) => _unavailable.Add(gesture);
    public void FailRegister(string gesture) => _registerFailures.Add(gesture);
    public void Press() => HotkeyPressed?.Invoke();

    public bool TryProbe(HotkeyGesture gesture, out int errorCode)
    {
        var label = gesture.ToString();
        ProbeCalls++;
        Attempts.Add("probe:" + label);
        if (RejectProbe || _unavailable.Contains(label))
        {
            errorCode = 1409;
            return false;
        }

        errorCode = 0;
        return true;
    }

    public bool TryRegister(HotkeyGesture gesture, out int errorCode)
    {
        var label = gesture.ToString();
        Attempts.Add("register:" + label);
        RegisterAttempts.Add(label);
        if (Registered is not null)
        {
            UnregisterCalls++;
            Registered = null;
        }

        if (RejectRegister || _registerFailures.Contains(label))
        {
            errorCode = 1409;
            return false;
        }

        Registered = label;
        RegisteredHistory.Add(label);
        errorCode = 0;
        return true;
    }

    public void Unregister()
    {
        if (Registered is not null)
        {
            UnregisterCalls++;
            Registered = null;
        }
    }

    public void Dispose() => Disposed = true;
}

internal sealed class FakeAutostartSync : IAutostartSync
{
    public List<(bool Enabled, string ExePath)> Calls { get; } = new();
    public Func<bool, AutostartSyncResult>? OnSync { get; set; }

    public AutostartSyncResult Sync(bool enabled, string exePath)
    {
        Calls.Add((enabled, exePath));
        if (OnSync is not null)
            return OnSync(enabled);

        return new AutostartSyncResult(
            enabled ? AutostartAction.Created : AutostartAction.Removed,
            Path.Combine("Startup", "murmur.lnk"));
    }
}

internal sealed class FakeRestartCoordinator : IAppRestartCoordinator
{
    public int Calls { get; private set; }
    public void RequestShutdown() => Calls++;
}

internal sealed class StubSessionRuntime : ISessionRuntime
{
    public DictationSessionState State { get; set; } = DictationSessionState.Idle;
    public List<double> SilenceUpdates { get; } = new();
    public List<string?> VocabularyUpdates { get; } = new();

    public void UpdateSilenceTimeoutSeconds(double timeoutSeconds) => SilenceUpdates.Add(timeoutSeconds);
    public void UpdateVocabularyBias(string? vocabularyBias) => VocabularyUpdates.Add(vocabularyBias);
}

internal sealed class FakeDownloadGuard : ISettingsDownloadGuard
{
    public bool IsDownloadActive { get; set; }
    public int CancelCalls { get; private set; }
    public int WaitCalls { get; private set; }
    public Func<Task>? WaitOverride { get; set; }

    public void CancelDownload() => CancelCalls++;

    public Task WaitForDownloadToStopAsync()
    {
        WaitCalls++;
        IsDownloadActive = false;
        return WaitOverride?.Invoke() ?? Task.CompletedTask;
    }
}

internal sealed class SettingsTestHarness : IDisposable
{
    public const string ExePath = @"C:\apps\stt\stt.exe";

    public const string CustomConfigJson =
        "{\n" +
        "  \"unknownKey\": \"keep\",\n" +
        "  \"hotkey\": \"Ctrl+Shift+K\",\n" +
        "  \"beamSize\": 4,\n" +
        "  \"silence\": { \"timeoutSeconds\": 12.5, \"rmsThreshold\": 0.02 },\n" +
        "  \"model\": { \"file\": \"C:\\\\models\\\\custom.bin\", \"extra\": \"keep\" },\n" +
        "  \"vad\": { \"threshold\": 0.6 },\n" +
        "  \"backend\": { \"runtime\": \"cuda\" },\n" +
        "  \"autostart\": false\n" +
        "}\n";

    public SettingsTestHarness(
        string? configJson = null,
        string? vocabularyText = null,
        SetupState? setupState = null,
        StubSessionRuntime? session = null)
    {
        Temp = new TempDirectory();
        Log = new RecordingLog();
        ConfigPath = Path.Combine(Temp.Path, "config.json");
        File.WriteAllText(ConfigPath, configJson ?? ConfigTemplates.DefaultJson);
        Store = new SettingsConfigStore(ConfigPath, Log);
        InitialConfig = Store.Load().Config;
        Registrar = new FakeHotkeyRegistrar();
        Hotkeys = new ToggleHotkeyManager(Registrar, Log);
        Assert.NotNull(Hotkeys.BindInitial(InitialConfig.Hotkey.ToString()));
        Registrar.Attempts.Clear();
        Autostart = new FakeAutostartSync();
        Restart = new FakeRestartCoordinator();
        Session = session ?? new StubSessionRuntime();
        VocabPath = Path.Combine(Temp.Path, "vocabulary.txt");
        if (vocabularyText is not null)
            File.WriteAllText(VocabPath, vocabularyText);
        VocabStore = new VocabularyStore(VocabPath, Log);
        var vocabulary = VocabStore.Load().Content;
        Saver = new VocabularyAutoSaver(VocabStore, vocabulary, Log, Scheduler);
        Service = new SettingsService(
            Store,
            InitialConfig,
            Session,
            Hotkeys,
            Autostart,
            ExePath,
            Saver,
            Restart,
            Log);
        DownloadGuard = new FakeDownloadGuard();
        Presenter = new SettingsPresenter(Service, setupState ?? SetupState.Ready, Log, DownloadGuard);
        Presenter.Confirm = message =>
        {
            ConfirmMessages.Add(message);
            return ConfirmResult;
        };
        Presenter.ResolveConflict = conflict =>
        {
            Conflicts.Add(conflict);
            return ConflictDecision;
        };
    }

    public TempDirectory Temp { get; }
    public RecordingLog Log { get; }
    public string ConfigPath { get; }
    public SettingsConfigStore Store { get; }
    public AppConfig InitialConfig { get; }
    public FakeHotkeyRegistrar Registrar { get; }
    public ToggleHotkeyManager Hotkeys { get; }
    public FakeAutostartSync Autostart { get; }
    public FakeRestartCoordinator Restart { get; }
    public StubSessionRuntime Session { get; }
    public string VocabPath { get; }
    public VocabularyStore VocabStore { get; }
    public ManualVocabularyScheduler Scheduler { get; } = new();
    public VocabularyAutoSaver Saver { get; }
    public SettingsService Service { get; }
    public FakeDownloadGuard DownloadGuard { get; }
    public SettingsPresenter Presenter { get; }
    public List<string> ConfirmMessages { get; } = new();
    public List<ConfigConflict> Conflicts { get; } = new();
    public bool ConfirmResult { get; set; } = true;
    public ConfigConflictDecision ConflictDecision { get; set; } = ConfigConflictDecision.Cancel;

    public AppConfig ReadConfigFile() => ConfigLoader.LoadOrCreate(ConfigPath, new RecordingLog()).Config;

    public string ReadConfigText() => File.ReadAllText(ConfigPath);

    public void Dispose()
    {
        Presenter.Dispose();
        Service.Dispose();
        Temp.Dispose();
    }
}
