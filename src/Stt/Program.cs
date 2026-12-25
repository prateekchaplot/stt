using System.Diagnostics;
using Stt.Audio;
using Stt.Autostart;
using Stt.Backend;
using Stt.Clipboard;
using Stt.Config;
using Stt.Hardware;
using Stt.Hotkeys;
using Stt.Insertion;
using Stt.Logging;
using Stt.Models;
using Stt.Sessions;
using Stt.Settings;
using Stt.SingleInstance;
using Stt.Tray;
using Stt.Vocabulary;

namespace Stt;

internal static class Program
{
    private sealed record RunResult(int ExitCode, bool RestartRequested);

    [STAThread]
    private static int Main()
    {
        ApplicationConfiguration.Initialize();

        var paths = AppPaths.ForCurrentUser();
        IAppLog log = NullLog.Instance;
        RotatingFileLogger? fileLogger = null;
        SingleInstanceGuard? guard = null;
        try
        {
            guard = SingleInstanceGuard.Acquire();
            if (!guard.IsPrimary)
            {
                // Acknowledgement, not an error: ask the running instance to flash its tray icon.
                SingleInstanceGuard.SignalPrimary();
                return 0;
            }

            fileLogger = new RotatingFileLogger(paths.LogsDirectory);
            log = fileLogger;
            var result = RunPrimary(paths, log, guard);

            // Release single-instance ownership before relaunching so the new process becomes primary.
            guard.Dispose();
            guard = null;
            if (result.RestartRequested)
                Relaunch(log, Environment.ProcessPath ?? Application.ExecutablePath);
            return result.ExitCode;
        }
        catch (Exception ex)
        {
            log.Error("fatal: unhandled startup error", ex);
            return 1;
        }
        finally
        {
            guard?.Dispose();
            fileLogger?.Dispose();
        }
    }

    private static RunResult RunPrimary(AppPaths paths, IAppLog log, SingleInstanceGuard guard)
    {
        var version = typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown";
        var exePath = Environment.ProcessPath ?? Application.ExecutablePath;
        log.Info($"lifecycle: stt {version} starting; exe={exePath}");
        log.Info($"lifecycle: dataDir={paths.DataDirectory}; logsDir={paths.LogsDirectory}");
        EnsureDataDirectory(paths, log);

        var configStore = new SettingsConfigStore(paths.ConfigPath, log);
        var configResult = configStore.Load();
        var config = configResult.Config;
        LogConfig(config, log);
        var vocabularyStore = new VocabularyStore(paths.VocabularyPath, log);
        var vocabulary = vocabularyStore.Load().Content;
        var hardwareReport = HardwareDetector.CreateDefault().Detect(paths.ModelsDirectory);
        var setupState = SetupStateEvaluator.Evaluate(config, null, hardwareReport);
        var setupGate = new SetupGate(setupState);
        log.Info(
            $"setup: blocked={setupState.IsBlocked} modelMissing={setupState.ModelMissing} " +
            $"vadMissing={setupState.VadMissing} hardwareUnsupported={setupState.HardwareUnsupported}");

        var startupFolder = AppPaths.ResolveStartupDirectory(Environment.GetEnvironmentVariable);
        var autostart = new AutostartManager(new WshShortcutStore(), startupFolder, log);
        autostart.Sync(config.Autostart, exePath);
        ConfigureExceptionHandlers(log);

        using var tray = new TrayIconController();
        using var form = new MainForm();
        _ = form.Handle; // create the handle before background flash signals can be marshalled
        tray.ExitRequested += (_, _) => form.Close();
        tray.SetState(TrayState.Idle);
        tray.Show();
        form.FormClosed += (_, _) => log.Info("lifecycle: exit requested");

        // Register the Toggle hotkey on the UI-thread message pump: configured primary, then
        // Ctrl+Alt+Space fallback. Neither binding wins -> tray error + exit.
        using var hotkeyRegistrar = new Win32HotkeyRegistrar(form.Handle);
        var hotkeys = new ToggleHotkeyManager(hotkeyRegistrar, log);
        var hotkeyBinding = hotkeys.BindInitial(config.Hotkey.ToString());
        if (hotkeyBinding is null)
            return new RunResult(RunHotkeyRegistrationFailure(tray, form, log), RestartRequested: false);

        tray.SetHotkey(hotkeyBinding.ActiveLabel);
        log.Info($"tray: active hotkey={hotkeyBinding.ActiveLabel}");

        SettingsService? settingsRef = null;
        using var backend = new LocalWhisperBackend(
            () => LocalWhisperBackendOptions.FromConfig(settingsRef?.CurrentConfig ?? config),
            log);
        var sessionFeedback = new TraySessionFeedback(tray, form);
        using var controller = CreateController(config, backend, sessionFeedback, log, vocabulary.Prompt);
        using var vocabularySaver = new VocabularyAutoSaver(vocabularyStore, vocabulary, log);
        var restartRequested = 0;
        var restartCoordinator = new CallbackRestartCoordinator(() =>
        {
            Interlocked.Exchange(ref restartRequested, 1);
            if (form.IsDisposed)
                return;
            if (form.InvokeRequired)
            {
                try
                {
                    form.BeginInvoke(() =>
                    {
                        if (!form.IsDisposed)
                            form.Close();
                    });
                }
                catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
                {
                }
            }
            else
            {
                form.Close();
            }
        });
        using var settings = new SettingsService(
            configStore,
            config,
            controller,
            hotkeys,
            autostart,
            exePath,
            vocabularySaver,
            restartCoordinator,
            log,
            () => backend.IsLoaded &&
                  backend.LoadedModelPath is { } loadedModelPath &&
                  backend.LoadedRuntime is { } loadedRuntime
                ? new LoadedBackendState(loadedModelPath, loadedRuntime)
                : null);
        settingsRef = settings;
        settings.ActiveHotkeyChanged += gesture => tray.SetHotkey(gesture.ToString());

        var catalog = ModelCatalog.Default;
        using var provisioning = ModelProvisioningService.CreateDefault(paths, log);
        var installedModelStore = new InstalledModelStore(paths, catalog, settings, log);
        using var modelsDiagnostics = new ModelsDiagnosticsPresenter(
            settings,
            catalog,
            hardwareReport,
            provisioning,
            installedModelStore,
            paths,
            version,
            new SystemModelsDiagnosticsShell(),
            log)
        {
            UiThreadInvoke = action => InvokeOnUiThreadAsync(form, action),
        };

        using var presenter = new SettingsPresenter(settings, setupState, log, modelsDiagnostics);
        modelsDiagnostics.SetupStateChanged += state =>
        {
            setupGate.Update(state);
            presenter.UpdateSetupState(state);
        };
        using var settingsCoordinator = new SettingsWindowCoordinator(
            settings,
            presenter,
            p => new SettingsForm(p, form, modelsDiagnostics),
            message => tray.ShowNotification("stt", message, ToolTipIcon.Warning),
            log);
        var allowMainClose = false;
        var mainCloseChecking = false;
        form.FormClosing += async (_, e) =>
        {
            if (allowMainClose ||
                e.CloseReason is CloseReason.WindowsShutDown
                    or CloseReason.ApplicationExitCall
                    or CloseReason.TaskManagerClosing)
            {
                return;
            }

            if (!settingsCoordinator.IsWindowOpen)
                return;

            e.Cancel = true;
            if (mainCloseChecking)
                return;

            mainCloseChecking = true;
            try
            {
                if (await settingsCoordinator.TryCloseWindowAsync())
                {
                    if (form.IsDisposed)
                        return;
                    allowMainClose = true;
                    form.Close();
                }
            }
            finally
            {
                mainCloseChecking = false;
            }
        };
        tray.SettingsRequested += (_, _) =>
        {
            try
            {
                if (form.IsDisposed || !form.IsHandleCreated)
                    return;
                form.BeginInvoke(() => settingsCoordinator.RequestOpenFromTray());
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
                // App is shutting down.
            }
        };

        var setupToggleGate = new SetupToggleGate(setupGate);
        var onHotkeyPressed = CreateToggleHandler(controller, setupToggleGate, sessionFeedback, log);
        hotkeyRegistrar.HotkeyPressed += onHotkeyPressed;
        AttachFlashHandler(guard, form, settingsCoordinator, log);

        log.Info("tray: shell initialized (state=idle)");
        // Start delivering flash signals only after the tray and handler exist. An AutoReset
        // event keeps a second-launch signal that arrived during startup pending.
        guard.StartListening();
        NotifyConfigInvalid(configResult, tray, log);
        if (setupState.IsBlocked)
        {
            // Auto-open on the message pump without adding a new tray state.
            form.BeginInvoke(() => settingsCoordinator.RequestAutoOpen());
        }

        Application.Run(form);

        hotkeyRegistrar.HotkeyPressed -= onHotkeyPressed;
        try
        {
            controller.ShutdownAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            log.Error("lifecycle: shutdown error", ex);
        }

        log.Info("lifecycle: shutdown complete");
        return new RunResult(0, Volatile.Read(ref restartRequested) != 0);
    }

    private static void EnsureDataDirectory(AppPaths paths, IAppLog log)
    {
        try
        {
            Directory.CreateDirectory(paths.DataDirectory);
        }
        catch (Exception ex)
        {
            log.Error("lifecycle: failed to create data directory", ex);
        }
    }

    private static void LogConfig(AppConfig config, IAppLog log)
    {
        log.Info(
            $"config: hotkey={config.Hotkey} beamSize={config.BeamSize} " +
            $"silence.timeoutSeconds={config.Silence.TimeoutSeconds} silence.rmsThreshold={config.Silence.RmsThreshold} " +
            $"vad.threshold={config.Vad.Threshold} backend.runtime={AppConfig.RuntimeName(config.Backend.Runtime)} " +
            $"autostart={config.Autostart} model.file={config.ResolveModelPath()}");
    }

    private static void Relaunch(IAppLog log, string exePath)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? string.Empty,
            };
            Process.Start(startInfo);
            log.Info("lifecycle: relaunched app after restart request");
        }
        catch (Exception ex)
        {
            log.Error("lifecycle: failed to relaunch app after restart request", ex);
        }
    }

    private static void ConfigureExceptionHandlers(IAppLog log)
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => log.Error("unhandled: UI thread exception", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Error("unhandled: process exception", e.ExceptionObject as Exception);
    }

    private static int RunHotkeyRegistrationFailure(TrayIconController tray, Form form, IAppLog log)
    {
        tray.SetState(TrayState.Failed);
        tray.ShowNotification("stt", "could not register hotkey — exiting", ToolTipIcon.Error);
        log.Error("hotkey: no combo could be registered; showing tray error and exiting");
        var exitTimer = new System.Windows.Forms.Timer { Interval = 2500 };
        exitTimer.Tick += (_, _) =>
        {
            exitTimer.Stop();
            exitTimer.Dispose();
            form.Close();
        };
        exitTimer.Start();
        Application.Run(form);
        log.Info("lifecycle: shutdown complete");
        return 1;
    }

    private static InsertionTranscriptDelivery CreateDelivery(IAppLog log)
    {
        var clipboardWriter = new WindowsClipboardWriter(new Win32ClipboardNative(), log);
        var foreground = new Win32ForegroundWindowProvider();
        return new InsertionTranscriptDelivery(
            clipboardWriter,
            foreground,
            new ForegroundFocusVerifier(foreground),
            new Win32IntegrityLevelChecker(),
            new Win32ModifierStateProvider(),
            new Win32SendInputWrapper(),
            log);
    }

    private static DictationController CreateController(
        AppConfig config,
        ITranscriptionBackend backend,
        ISessionFeedback feedback,
        IAppLog log,
        string? vocabularyBias) =>
        new(
            config,
            backend,
            new DefaultAudioCaptureFactory(),
            CreateDelivery(log),
            feedback,
            new SystemSoundCues(),
            log,
            vocabularyBias);

    private static Action CreateToggleHandler(
        DictationController controller,
        SetupToggleGate setupToggleGate,
        ISessionFeedback feedback,
        IAppLog log)
    {
        async void OnHotkeyPressed()
        {
            if (setupToggleGate.TryBlock(feedback))
            {
                log.Info("settings: toggle refused; not set up — open Settings");
                return;
            }

            try
            {
                await controller.ToggleAsync();
            }
            catch (Exception ex)
            {
                log.Error("session: unhandled toggle error", ex);
            }
        }

        return OnHotkeyPressed;
    }

    private static void AttachFlashHandler(
        SingleInstanceGuard guard,
        Form form,
        SettingsWindowCoordinator settingsCoordinator,
        IAppLog log)
    {
        guard.FlashRequested += () =>
        {
            try
            {
                if (form.IsDisposed || !form.IsHandleCreated)
                    return;

                form.BeginInvoke(() =>
                {
                    log.Info("single-instance: second launch acknowledged; opening/focusing Settings Window");
                    settingsCoordinator.RequestOpenFromSecondLaunch();
                });
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
                // App is shutting down; the second launch still exits cleanly.
            }
        };
    }

    private static Task InvokeOnUiThreadAsync(Form form, Func<Task> action)
    {
        if (form.IsDisposed)
            return Task.CompletedTask;

        if (!form.InvokeRequired)
            return action();

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            form.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await action();
                    tcs.TrySetResult();
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            }));
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
        {
            tcs.TrySetResult();
        }

        return tcs.Task;
    }

    private static void NotifyConfigInvalid(ConfigLoadResult configResult, TrayIconController tray, IAppLog log)
    {
        if (!configResult.ConfigInvalid)
            return;
        tray.ShowNotification("stt", "config invalid — using defaults", ToolTipIcon.Warning);
        log.Info("tray: config invalid notification shown");
    }
}
