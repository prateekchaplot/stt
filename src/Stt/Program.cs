using Stt.Audio;
using Stt.Autostart;
using Stt.Backend;
using Stt.Clipboard;
using Stt.Config;
using Stt.Hotkeys;
using Stt.Insertion;
using Stt.Logging;
using Stt.Sessions;
using Stt.SingleInstance;
using Stt.Tray;
using Stt.Vocabulary;

namespace Stt;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        ApplicationConfiguration.Initialize();

        using var guard = SingleInstanceGuard.Acquire();
        if (!guard.IsPrimary)
        {
            // Acknowledgement, not an error: ask the running instance to flash its tray icon.
            SingleInstanceGuard.SignalPrimary();
            return 0;
        }

        var paths = AppPaths.ForCurrentUser();
        IAppLog log = NullLog.Instance;
        RotatingFileLogger? fileLogger = null;
        try
        {
            fileLogger = new RotatingFileLogger(paths.LogsDirectory);
            log = fileLogger;
            return RunPrimary(paths, log, guard);
        }
        catch (Exception ex)
        {
            log.Error("fatal: unhandled startup error", ex);
            return 1;
        }
        finally
        {
            fileLogger?.Dispose();
        }
    }

    private static int RunPrimary(AppPaths paths, IAppLog log, SingleInstanceGuard guard)
    {
        var version = typeof(Program).Assembly.GetName().Version?.ToString() ?? "unknown";
        var exePath = Environment.ProcessPath ?? Application.ExecutablePath;
        log.Info($"lifecycle: stt {version} starting; exe={exePath}");
        log.Info($"lifecycle: dataDir={paths.DataDirectory}; logsDir={paths.LogsDirectory}");
        EnsureDataDirectory(paths, log);

        var configResult = ConfigLoader.LoadOrCreate(paths.ConfigPath, log);
        var config = configResult.Config;
        LogConfig(config, log);
        var vocabulary = VocabularyFile.LoadOrSeed(paths.VocabularyPath, log);

        SyncAutostart(exePath, config.Autostart, log);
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
        var hotkeyBinding = HotkeyBinder.Bind(hotkeyRegistrar, config.Hotkey.ToString(), log);
        if (hotkeyBinding is null)
            return RunHotkeyRegistrationFailure(tray, form, log);

        tray.SetHotkey(hotkeyBinding.ActiveLabel);
        log.Info($"tray: active hotkey={hotkeyBinding.ActiveLabel}");

        using var backend = new LocalWhisperBackend(LocalWhisperBackendOptions.FromConfig(config), log);
        using var controller = CreateController(config, backend, tray, form, log, vocabulary.Text);

        var onHotkeyPressed = CreateToggleHandler(controller, log);
        hotkeyRegistrar.HotkeyPressed += onHotkeyPressed;
        AttachFlashHandler(guard, form, tray, log);

        log.Info("tray: shell initialized (state=idle)");
        // Start delivering flash signals only after the tray and handler exist. An AutoReset
        // event keeps a second-launch signal that arrived during startup pending.
        guard.StartListening();
        NotifyConfigInvalid(configResult, tray, log);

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
        return 0;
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

    private static void SyncAutostart(string exePath, bool enabled, IAppLog log)
    {
        var startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        var autostart = new AutostartManager(new WshShortcutStore(), startupFolder, log);
        autostart.Sync(enabled, exePath);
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
        TrayIconController tray,
        Form form,
        IAppLog log,
        string? vocabularyBias) =>
        new(
            config,
            backend,
            new DefaultAudioCaptureFactory(),
            CreateDelivery(log),
            new TraySessionFeedback(tray, form),
            new SystemSoundCues(),
            log,
            vocabularyBias);

    private static Action CreateToggleHandler(DictationController controller, IAppLog log)
    {
        async void OnHotkeyPressed()
        {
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
        TrayIconController tray,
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
                    log.Info("single-instance: second launch acknowledged; flashing tray icon");
                    tray.Flash();
                });
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
                // App is shutting down; the second launch still exits cleanly.
            }
        };
    }

    private static void NotifyConfigInvalid(ConfigLoadResult configResult, TrayIconController tray, IAppLog log)
    {
        if (!configResult.ConfigInvalid)
            return;
        tray.ShowNotification("stt", "config invalid — using defaults", ToolTipIcon.Warning);
        log.Info("tray: config invalid notification shown");
    }
}
