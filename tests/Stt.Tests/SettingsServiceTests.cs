using Stt.Autostart;
using Stt.Config;
using Stt.Hotkeys;
using Stt.Sessions;
using Stt.Settings;
using Stt.Vocabulary;

namespace Stt.Tests;

public sealed class SettingsServiceTests
{
    private const string ExePath = @"C:\apps\stt\stt.exe";

    private sealed class FakeHotkeyRegistrar : IHotkeyRegistrar
    {
        private readonly HashSet<string> _unavailable = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _registerFailures = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Attempts { get; } = new();
        public string? Registered { get; private set; }
        public int UnregisterCalls { get; private set; }
        public bool Disposed { get; private set; }
        public event Action? HotkeyPressed;

        public void FailProbe(string gesture) => _unavailable.Add(gesture);
        public void FailRegister(string gesture) => _registerFailures.Add(gesture);
        public void Press() => HotkeyPressed?.Invoke();

        public bool TryProbe(HotkeyGesture gesture, out int errorCode)
        {
            var label = gesture.ToString();
            Attempts.Add("probe:" + label);
            if (_unavailable.Contains(label))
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
            if (Registered is not null)
            {
                UnregisterCalls++;
                Registered = null;
            }

            if (_registerFailures.Contains(label))
            {
                errorCode = 1409;
                return false;
            }

            Registered = label;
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

    private sealed class FakeAutostartSync : IAutostartSync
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
                Path.Combine("Startup", "stt.lnk"));
        }
    }

    private sealed class FakeRestartCoordinator : IAppRestartCoordinator
    {
        public int Calls { get; private set; }
        public void RequestShutdown() => Calls++;
    }

    private sealed class StubSessionRuntime : ISessionRuntime
    {
        public DictationSessionState State { get; set; } = DictationSessionState.Idle;
        public List<double> SilenceUpdates { get; } = new();
        public List<string?> VocabularyUpdates { get; } = new();

        public void UpdateSilenceTimeoutSeconds(double timeoutSeconds) => SilenceUpdates.Add(timeoutSeconds);
        public void UpdateVocabularyBias(string? vocabularyBias) => VocabularyUpdates.Add(vocabularyBias);
    }

    private sealed class ControllerHost : IDisposable
    {
        public ControllerHost(AppConfig? config = null, string? vocabularyBias = null)
        {
            Config = config ?? AppConfig.Defaults;
            Feedback = new FakeFeedback();
            Cues = new FakeSoundCues();
            CaptureFactory = new FakeCaptureFactory();
            Backend = new FakeBackend();
            Delivery = new FakeDelivery();
            Log = new RecordingLog();
            Controller = new DictationController(
                Config,
                Backend,
                CaptureFactory,
                Delivery,
                Feedback,
                Cues,
                Log,
                vocabularyBias);
        }

        public AppConfig Config { get; }
        public FakeFeedback Feedback { get; }
        public FakeSoundCues Cues { get; }
        public FakeCaptureFactory CaptureFactory { get; }
        public FakeBackend Backend { get; }
        public FakeDelivery Delivery { get; }
        public RecordingLog Log { get; }
        public DictationController Controller { get; }

        public void Dispose() => Controller.Dispose();
    }

    private sealed class Harness : IDisposable
    {
        public Harness(
            ISessionRuntime? session = null,
            string? initialVocabularyText = null,
            Func<LoadedBackendState?>? loadedBackend = null)
        {
            LoadedBackendProvider = loadedBackend;
            Temp = new TempDirectory();
            Log = new RecordingLog();
            ConfigPath = Path.Combine(Temp.Path, "config.json");
            File.WriteAllText(ConfigPath, ConfigTemplates.DefaultJson);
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
            if (initialVocabularyText is not null)
                File.WriteAllText(VocabPath, initialVocabularyText);
            VocabStore = new VocabularyStore(VocabPath, Log);
            var vocabLoad = VocabStore.Load();
            Saver = new VocabularyAutoSaver(VocabStore, vocabLoad.Content, Log, Scheduler);
            Service = new SettingsService(
                Store,
                InitialConfig,
                Session,
                Hotkeys,
                Autostart,
                ExePath,
                Saver,
                Restart,
                Log,
                loadedBackend);
        }

        public Func<LoadedBackendState?>? LoadedBackendProvider { get; }

        public TempDirectory Temp { get; }
        public RecordingLog Log { get; }
        public string ConfigPath { get; }
        public SettingsConfigStore Store { get; }
        public AppConfig InitialConfig { get; }
        public FakeHotkeyRegistrar Registrar { get; }
        public ToggleHotkeyManager Hotkeys { get; }
        public FakeAutostartSync Autostart { get; }
        public FakeRestartCoordinator Restart { get; }
        public ISessionRuntime Session { get; }
        public string VocabPath { get; }
        public VocabularyStore VocabStore { get; }
        public ManualVocabularyScheduler Scheduler { get; } = new();
        public VocabularyAutoSaver Saver { get; }
        public SettingsService Service { get; }

        public AppConfig ReadConfigFile() => ConfigLoader.LoadOrCreate(ConfigPath, new RecordingLog()).Config;

        public void Dispose()
        {
            Service.Dispose();
            Temp.Dispose();
        }
    }

    [Fact]
    public void Hotkey_change_probes_swaps_and_saves_normalized_hotkey()
    {
        using var h = new Harness();
        HotkeyGesture? notified = null;
        h.Service.ActiveHotkeyChanged += gesture => notified = gesture;

        var result = h.Service.SetHotkey("ctrl+shift+k");

        Assert.Equal(SettingsApplyStatus.Applied, result.Status);
        Assert.True(result.Succeeded);
        Assert.Equal("Ctrl+Shift+K", result.ActiveHotkey!.ToString());
        Assert.Equal("Ctrl+Shift+K", h.Hotkeys.ActiveGesture!.ToString());
        Assert.Equal("Ctrl+Shift+K", h.Registrar.Registered);
        Assert.Equal(new[] { "probe:Ctrl+Shift+K", "register:Ctrl+Shift+K" }, h.Registrar.Attempts);
        Assert.Equal("Ctrl+Shift+K", h.ReadConfigFile().Hotkey.ToString());
        Assert.Equal("Ctrl+Shift+K", notified!.ToString());
        Assert.Equal("Ctrl+Shift+K", h.Service.CurrentConfig.Hotkey.ToString());
    }

    [Fact]
    public void Hotkey_probe_failure_keeps_previous_binding_and_config_without_fallback()
    {
        using var h = new Harness();
        h.Registrar.FailProbe("Ctrl+Shift+K");
        var before = File.ReadAllText(h.ConfigPath);

        var result = h.Service.SetHotkey("Ctrl+Shift+K");

        Assert.Equal(SettingsApplyStatus.RegistrationFailed, result.Status);
        Assert.False(result.Succeeded);
        Assert.Equal(1409, result.HotkeyErrorCode);
        Assert.Equal("Ctrl+Alt+D", result.ActiveHotkey!.ToString());
        Assert.Equal("Ctrl+Alt+D", h.Hotkeys.ActiveGesture!.ToString());
        Assert.Equal("Ctrl+Alt+D", h.Registrar.Registered);
        Assert.Equal(new[] { "probe:Ctrl+Shift+K" }, h.Registrar.Attempts);
        Assert.Equal(before, File.ReadAllText(h.ConfigPath));
        Assert.Equal("Ctrl+Alt+D", h.ReadConfigFile().Hotkey.ToString());
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public void Hotkey_swap_registration_failure_restores_previous_binding_and_does_not_save()
    {
        using var h = new Harness();
        h.Registrar.FailRegister("Ctrl+Shift+K");
        var before = File.ReadAllText(h.ConfigPath);

        var result = h.Service.SetHotkey("Ctrl+Shift+K");

        Assert.Equal(SettingsApplyStatus.RegistrationFailed, result.Status);
        Assert.Equal("Ctrl+Alt+D", result.ActiveHotkey!.ToString());
        Assert.Equal("Ctrl+Alt+D", h.Hotkeys.ActiveGesture!.ToString());
        Assert.Equal("Ctrl+Alt+D", h.Registrar.Registered);
        Assert.Equal(
            new[] { "probe:Ctrl+Shift+K", "register:Ctrl+Shift+K", "register:Ctrl+Alt+D" },
            h.Registrar.Attempts);
        Assert.Equal(before, File.ReadAllText(h.ConfigPath));
    }

    [Fact]
    public void Hotkey_config_write_failure_rolls_back_active_binding()
    {
        using var h = new Harness();
        using var lockStream = new FileStream(h.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read);

        var result = h.Service.SetHotkey("Ctrl+Shift+K");

        Assert.Equal(SettingsApplyStatus.ConfigWriteFailed, result.Status);
        Assert.False(result.Succeeded);
        Assert.Equal("Ctrl+Alt+D", h.Hotkeys.ActiveGesture!.ToString());
        Assert.Equal("Ctrl+Alt+D", h.Registrar.Registered);
        Assert.Contains("register:Ctrl+Alt+D", h.Registrar.Attempts);
        Assert.Equal("Ctrl+Alt+D", h.Service.CurrentConfig.Hotkey.ToString());
    }

    [Fact]
    public void Hotkey_change_refused_while_session_listening_or_transcribing()
    {
        var session = new StubSessionRuntime();
        using var h = new Harness(session);
        foreach (var state in new[] { DictationSessionState.Listening, DictationSessionState.Transcribing })
        {
            session.State = state;
            var before = h.Registrar.Attempts.Count;

            var result = h.Service.SetHotkey("Ctrl+Shift+K");

            Assert.Equal(SettingsApplyStatus.RefusedActiveSession, result.Status);
            Assert.False(result.Succeeded);
            Assert.Equal(before, h.Registrar.Attempts.Count);
            Assert.Equal("Ctrl+Alt+D", h.Hotkeys.ActiveGesture!.ToString());
            Assert.Equal("Ctrl+Alt+D", h.ReadConfigFile().Hotkey.ToString());
        }
    }

    [Fact]
    public void Invalid_hotkey_is_rejected_without_probing_or_saving()
    {
        using var h = new Harness();
        var before = File.ReadAllText(h.ConfigPath);

        var result = h.Service.SetHotkey("Ctrl+Alt+Banana");

        Assert.Equal(SettingsApplyStatus.InvalidValue, result.Status);
        Assert.Empty(h.Registrar.Attempts);
        Assert.Equal(before, File.ReadAllText(h.ConfigPath));
    }

    [Fact]
    public void Autostart_change_syncs_shortcut_and_saves_config()
    {
        using var h = new Harness();

        var result = h.Service.SetAutostart(false);

        Assert.Equal(SettingsApplyStatus.Applied, result.Status);
        Assert.True(result.Succeeded);
        Assert.False(result.EffectiveAutostart);
        Assert.Equal(new[] { (false, ExePath) }, h.Autostart.Calls);
        Assert.Equal(AutostartAction.Removed, result.SyncResult!.Action);
        Assert.False(h.ReadConfigFile().Autostart);
        Assert.False(h.Service.CurrentConfig.Autostart);

        var reenabled = h.Service.SetAutostart(true);

        Assert.Equal(SettingsApplyStatus.Applied, reenabled.Status);
        Assert.True(reenabled.EffectiveAutostart);
        Assert.True(h.ReadConfigFile().Autostart);
        Assert.Equal(new[] { (false, ExePath), (true, ExePath) }, h.Autostart.Calls);
    }

    [Fact]
    public void Autostart_sync_failure_keeps_previous_effective_value_and_does_not_save()
    {
        using var h = new Harness();
        h.Autostart.OnSync = _ => new AutostartSyncResult(
            AutostartAction.Failed,
            Path.Combine("Startup", "stt.lnk"),
            new IOException("access denied"));
        var before = File.ReadAllText(h.ConfigPath);

        var result = h.Service.SetAutostart(false);

        Assert.Equal(SettingsApplyStatus.ShortcutSyncFailed, result.Status);
        Assert.False(result.Succeeded);
        Assert.True(result.EffectiveAutostart);
        Assert.Equal(AutostartAction.Failed, result.SyncResult!.Action);
        Assert.Equal(before, File.ReadAllText(h.ConfigPath));
        Assert.True(h.Service.CurrentConfig.Autostart);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public void Autostart_config_write_failure_rolls_back_shortcut_to_previous_value()
    {
        using var h = new Harness();
        using var lockStream = new FileStream(h.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read);

        var result = h.Service.SetAutostart(false);

        Assert.Equal(SettingsApplyStatus.ConfigWriteFailed, result.Status);
        Assert.False(result.Succeeded);
        Assert.True(result.EffectiveAutostart);
        Assert.Equal(new[] { (false, ExePath), (true, ExePath) }, h.Autostart.Calls);
        Assert.True(h.Service.CurrentConfig.Autostart);
        Assert.True(h.ReadConfigFile().Autostart);
    }

    [Fact]
    public async Task Silence_timeout_update_applies_live_to_next_rule_evaluation_without_restart()
    {
        using var host = new ControllerHost();
        using var h = new Harness(host.Controller);
        Assert.Equal(3d, h.Service.CurrentConfig.Silence.TimeoutSeconds);

        var result = h.Service.SetSilenceTimeoutSeconds(0.5);

        Assert.Equal(SettingsApplyStatus.Applied, result.Status);
        Assert.Equal(0.5d, result.EffectiveTimeoutSeconds);
        Assert.Equal(0.5d, h.Service.CurrentConfig.Silence.TimeoutSeconds);
        Assert.Equal(0.5d, h.ReadConfigFile().Silence.TimeoutSeconds);

        await host.Controller.ToggleAsync();
        var capture = host.CaptureFactory.Captures[0];
        capture.EmitMono16kConstant(8000, 0.5f); // speech
        capture.EmitMono16kConstant(8000, 0f); // 0.5 s live silence threshold

        await host.Feedback.WaitForStateAsync(DictationSessionState.Idle);

        Assert.Equal(DictationSessionState.Idle, host.Controller.State);
        Assert.Equal(1, host.Backend.TranscribeCalls);
        Assert.Equal(new[] { "hello world" }, host.Delivery.Delivered);
        Assert.Empty(host.Feedback.Notifications);
    }

    [Fact]
    public async Task Silence_timeout_update_mid_session_applies_on_next_evaluation()
    {
        using var host = new ControllerHost();
        using var h = new Harness(host.Controller);
        await host.Controller.ToggleAsync();
        var capture = host.CaptureFactory.Captures[0];
        capture.EmitMono16kConstant(8000, 0.5f);

        var result = h.Service.SetSilenceTimeoutSeconds(0.5);

        Assert.Equal(SettingsApplyStatus.Applied, result.Status);
        capture.EmitMono16kConstant(8000, 0f);

        await host.Feedback.WaitForStateAsync(DictationSessionState.Idle);

        Assert.Equal(DictationSessionState.Idle, host.Controller.State);
        Assert.Equal(1, host.Backend.TranscribeCalls);
    }

    [Fact]
    public async Task Zero_silence_timeout_update_disables_auto_stop_without_restart()
    {
        using var host = new ControllerHost();
        using var h = new Harness(host.Controller);

        var result = h.Service.SetSilenceTimeoutSeconds(0);

        Assert.Equal(SettingsApplyStatus.Applied, result.Status);
        Assert.Equal(0d, result.EffectiveTimeoutSeconds);
        Assert.Equal(0d, h.ReadConfigFile().Silence.TimeoutSeconds);

        await host.Controller.ToggleAsync();
        var capture = host.CaptureFactory.Captures[0];
        capture.EmitMono16kConstant(8000, 0.5f);
        capture.EmitMono16kConstant(16000 * 5, 0f);

        Assert.Equal(DictationSessionState.Listening, host.Controller.State);
        Assert.Equal(0, host.Cues.StopCount);

        await host.Controller.ToggleAsync();

        Assert.Equal(DictationSessionState.Idle, host.Controller.State);
        Assert.Equal(1, host.Backend.TranscribeCalls);
    }

    [Fact]
    public void Invalid_silence_timeout_is_rejected_without_changing_effective_value()
    {
        using var h = new Harness();
        var before = File.ReadAllText(h.ConfigPath);

        foreach (var invalid in new[] { -0.5, double.NaN, double.PositiveInfinity })
        {
            var result = h.Service.SetSilenceTimeoutSeconds(invalid);

            Assert.Equal(SettingsApplyStatus.InvalidValue, result.Status);
            Assert.Equal(3d, result.EffectiveTimeoutSeconds);
            Assert.Equal(before, File.ReadAllText(h.ConfigPath));
            Assert.Equal(3d, h.Service.CurrentConfig.Silence.TimeoutSeconds);
        }
    }

    [Fact]
    public async Task Vocabulary_update_applies_live_to_next_batch_transcription_without_restart()
    {
        using var host = new ControllerHost();
        using var h = new Harness(host.Controller, initialVocabularyText: "Kubernetes\n");

        await host.Controller.ToggleAsync();
        host.CaptureFactory.Captures[0].EmitMono16k(0.3f);
        await host.Controller.ToggleAsync();
        Assert.Equal("Kubernetes.", host.Backend.LastVocabularyBias);

        var updated = h.Service.UpdateVocabulary("Kubernetes\ngRPC\n");

        Assert.True(updated.AppliedLive);
        Assert.Equal(2, updated.Content.TermCount);
        Assert.Equal("Kubernetes, gRPC.", updated.Content.Prompt);
        Assert.True(h.Saver.HasPendingSave);

        await host.Controller.ToggleAsync();
        host.CaptureFactory.Captures[1].EmitMono16k(0.3f);
        await host.Controller.ToggleAsync();
        Assert.Equal("Kubernetes, gRPC.", host.Backend.LastVocabularyBias);
        Assert.Equal(2, host.Backend.TranscribeCalls);

        h.Scheduler.Fire();
        Assert.Equal("Kubernetes\ngRPC\n", File.ReadAllText(h.VocabPath));
        Assert.False(h.Saver.HasPendingSave);
    }

    [Fact]
    public void Model_file_change_persists_and_exposes_restart_required()
    {
        using var h = new Harness();
        var changes = new List<bool>();
        h.Service.RestartRequiredChanged += changes.Add;
        Assert.False(h.Service.RestartRequired);
        var newModel = Path.Combine(h.Temp.Path, "models", "ggml-large-v3-turbo-q8_0.bin");

        var changed = h.Service.SetModelFile(newModel);

        Assert.Equal(SettingsApplyStatus.Applied, changed.Status);
        Assert.True(changed.RestartRequired);
        Assert.True(h.Service.RestartRequired);
        Assert.Equal(new[] { true }, changes);
        Assert.Equal(newModel, h.ReadConfigFile().Model.File);
        Assert.Equal(newModel, h.Service.CurrentConfig.Model.File);

        var reverted = h.Service.SetModelFile(h.InitialConfig.Model.File);

        Assert.Equal(SettingsApplyStatus.Applied, reverted.Status);
        Assert.False(reverted.RestartRequired);
        Assert.False(h.Service.RestartRequired);
        Assert.Equal(new[] { true, false }, changes);
    }

    [Fact]
    public void External_backend_runtime_change_is_detected_and_exposes_restart_required()
    {
        using var h = new Harness();
        var changes = new List<bool>();
        h.Service.RestartRequiredChanged += changes.Add;
        var external = File.ReadAllText(h.ConfigPath).Replace("\"runtime\": \"cuda\"", "\"runtime\": \"cpu\"");
        File.WriteAllText(h.ConfigPath, external);

        var saved = h.Service.SetSilenceTimeoutSeconds(1);

        Assert.Equal(SettingsApplyStatus.Applied, saved.Status);
        Assert.Equal(BackendRuntime.Cpu, h.Service.CurrentConfig.Backend.Runtime);
        Assert.True(h.Service.RestartRequired);
        Assert.Equal(new[] { true }, changes);
        Assert.Equal(BackendRuntime.Cpu, h.ReadConfigFile().Backend.Runtime);
    }

    [Fact]
    public void Restart_required_uses_loaded_backend_baseline_and_switching_back_clears_it()
    {
        LoadedBackendState? loaded = null;
        using var h = new Harness(loadedBackend: () => loaded);
        var changed = Path.Combine(h.Temp.Path, "models", "changed.bin");
        var stable = Path.Combine(h.Temp.Path, "models", "loaded.bin");

        var preLoad = h.Service.SetModelFile(changed);
        Assert.Equal(SettingsApplyStatus.Applied, preLoad.Status);
        Assert.False(preLoad.RestartRequired);
        Assert.False(h.Service.RestartRequired);

        loaded = new LoadedBackendState(stable, BackendRuntime.Cuda);
        var switchedAway = h.Service.SetModelFile(h.InitialConfig.Model.File);
        Assert.True(switchedAway.RestartRequired);
        Assert.True(h.Service.RestartRequired);

        var backToLoaded = h.Service.SetModelFile(stable);
        Assert.False(backToLoaded.RestartRequired);
        Assert.False(h.Service.RestartRequired);
        Assert.Equal(stable, h.Service.LoadedModelPath);
    }

    [Fact]
    public void Hotkey_conflict_reload_adopts_external_hotkey_into_live_binding_and_notifies()
    {
        using var h = new Harness();
        var notified = new List<HotkeyGesture>();
        h.Service.ActiveHotkeyChanged += notified.Add;
        File.WriteAllText(h.ConfigPath, File.ReadAllText(h.ConfigPath).Replace("\"Ctrl+Alt+D\"", "\"Ctrl+Alt+E\""));

        var result = h.Service.SetHotkey("Ctrl+Shift+K", _ => ConfigConflictDecision.Reload);

        Assert.Equal(SettingsApplyStatus.ConfigReloaded, result.Status);
        Assert.Equal("Ctrl+Alt+E", h.Service.CurrentConfig.Hotkey.ToString());
        Assert.Equal("Ctrl+Alt+E", h.Hotkeys.ActiveGesture!.ToString());
        Assert.Equal("Ctrl+Alt+E", h.Registrar.Registered);
        Assert.Equal("Ctrl+Alt+E", result.ActiveHotkey!.ToString());
        Assert.Contains(notified, gesture => gesture.ToString() == "Ctrl+Alt+E");
    }

    [Fact]
    public void Hotkey_conflict_reload_while_suspended_rearms_external_hotkey_on_close()
    {
        using var h = new Harness();
        Assert.True(h.Service.TryOpenSettings().Opened);
        File.WriteAllText(h.ConfigPath, File.ReadAllText(h.ConfigPath).Replace("\"Ctrl+Alt+D\"", "\"Ctrl+Alt+E\""));

        var result = h.Service.SetHotkey("Ctrl+Shift+K", _ => ConfigConflictDecision.Reload);

        Assert.Equal(SettingsApplyStatus.ConfigReloaded, result.Status);
        Assert.Equal("Ctrl+Alt+E", h.Hotkeys.ActiveGesture!.ToString());
        Assert.Null(h.Registrar.Registered);
        Assert.True(h.Service.CloseSettings().HotkeyRearmed);
        Assert.Equal("Ctrl+Alt+E", h.Registrar.Registered);
    }

    [Fact]
    public void Autostart_conflict_reload_syncs_shortcut_to_external_config_value()
    {
        using var h = new Harness();
        File.WriteAllText(h.ConfigPath, File.ReadAllText(h.ConfigPath).Replace("\"autostart\": true", "\"autostart\": false"));

        var result = h.Service.SetAutostart(true, _ => ConfigConflictDecision.Reload);

        Assert.Equal(SettingsApplyStatus.ConfigReloaded, result.Status);
        Assert.False(h.Service.CurrentConfig.Autostart);
        Assert.False(result.EffectiveAutostart);
        Assert.False(h.Autostart.Calls[^1].Enabled);
        Assert.False(h.ReadConfigFile().Autostart);
    }

    [Fact]
    public void Invalid_model_file_is_rejected_and_does_not_require_restart()
    {
        using var h = new Harness();
        var before = File.ReadAllText(h.ConfigPath);

        var result = h.Service.SetModelFile(@"relative\model.bin");

        Assert.Equal(SettingsApplyStatus.InvalidValue, result.Status);
        Assert.False(result.RestartRequired);
        Assert.False(h.Service.RestartRequired);
        Assert.Equal(before, File.ReadAllText(h.ConfigPath));
    }

    [Fact]
    public void Restart_is_requested_only_when_idle()
    {
        var session = new StubSessionRuntime();
        using var h = new Harness(session);

        Assert.True(h.Service.CanRestart);
        var requested = h.Service.Restart();
        Assert.Equal(RestartStatus.Requested, requested.Status);
        Assert.True(requested.Requested);
        Assert.Equal(1, h.Restart.Calls);

        foreach (var state in new[] { DictationSessionState.Listening, DictationSessionState.Transcribing })
        {
            session.State = state;
            Assert.False(h.Service.CanRestart);
            var refused = h.Service.Restart();
            Assert.Equal(RestartStatus.RefusedActiveSession, refused.Status);
            Assert.False(refused.Requested);
            Assert.Equal(1, h.Restart.Calls);
            Assert.False(string.IsNullOrWhiteSpace(refused.Message));
        }

        session.State = DictationSessionState.Idle;
        Assert.True(h.Service.Restart().Requested);
        Assert.Equal(2, h.Restart.Calls);
    }

    [Fact]
    public void Opening_settings_suspends_hotkey_and_closing_rearms_it()
    {
        using var h = new Harness();
        Assert.Equal("Ctrl+Alt+D", h.Registrar.Registered);

        var opened = h.Service.TryOpenSettings();

        Assert.True(opened.Opened);
        Assert.True(h.Service.IsSettingsOpen);
        Assert.True(h.Hotkeys.IsSuspended);
        Assert.Null(h.Registrar.Registered);
        Assert.Equal(1, h.Registrar.UnregisterCalls);

        var secondOpen = h.Service.TryOpenSettings();
        Assert.True(secondOpen.Opened);
        Assert.Equal(1, h.Registrar.UnregisterCalls);

        var closed = h.Service.CloseSettings();

        Assert.True(closed.HotkeyRearmed);
        Assert.False(h.Service.IsSettingsOpen);
        Assert.False(h.Hotkeys.IsSuspended);
        Assert.Equal("Ctrl+Alt+D", h.Registrar.Registered);
    }

    [Fact]
    public void Opening_settings_is_refused_while_listening_or_transcribing()
    {
        var session = new StubSessionRuntime();
        using var h = new Harness(session);

        foreach (var state in new[] { DictationSessionState.Listening, DictationSessionState.Transcribing })
        {
            session.State = state;
            Assert.False(h.Service.CanOpenSettings);

            var result = h.Service.TryOpenSettings();

            Assert.Equal(SettingsOpenStatus.RefusedActiveSession, result.Status);
            Assert.False(result.Opened);
            Assert.False(string.IsNullOrWhiteSpace(result.Message));
            Assert.False(h.Service.IsSettingsOpen);
            Assert.False(h.Hotkeys.IsSuspended);
            Assert.Equal("Ctrl+Alt+D", h.Registrar.Registered);
        }
    }

    [Fact]
    public void Hotkey_change_while_settings_open_probes_saves_and_rearms_new_binding_on_close()
    {
        using var h = new Harness();
        Assert.True(h.Service.TryOpenSettings().Opened);

        var result = h.Service.SetHotkey("Ctrl+Shift+K");

        Assert.Equal(SettingsApplyStatus.Applied, result.Status);
        Assert.Equal("Ctrl+Shift+K", h.Hotkeys.ActiveGesture!.ToString());
        Assert.Null(h.Registrar.Registered);
        Assert.Equal("Ctrl+Shift+K", h.ReadConfigFile().Hotkey.ToString());

        Assert.True(h.Service.CloseSettings().HotkeyRearmed);
        Assert.Equal("Ctrl+Shift+K", h.Registrar.Registered);
    }

    [Fact]
    public void Closing_settings_flushes_pending_vocabulary_and_applies_it_live()
    {
        var session = new StubSessionRuntime();
        using var h = new Harness(session);
        Assert.True(h.Service.TryOpenSettings().Opened);
        h.Service.UpdateVocabulary("# terms\nAlpha\n");
        Assert.True(h.Saver.HasPendingSave);
        Assert.Equal("Alpha.", session.VocabularyUpdates[^1]);

        var closed = h.Service.CloseSettings();

        Assert.False(h.Saver.HasPendingSave);
        Assert.NotNull(closed.VocabularySave);
        Assert.True(closed.VocabularySave!.Saved);
        Assert.Equal("# terms\nAlpha\n", File.ReadAllText(h.VocabPath));
    }
}
