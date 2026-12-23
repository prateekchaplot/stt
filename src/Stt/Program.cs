using Stt.Autostart;
using Stt.Config;
using Stt.Logging;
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

        try
        {
            Directory.CreateDirectory(paths.DataDirectory);
        }
        catch (Exception ex)
        {
            log.Error("lifecycle: failed to create data directory", ex);
        }

        var configResult = ConfigLoader.LoadOrCreate(paths.ConfigPath, log);
        var config = configResult.Config;
        log.Info(
            $"config: hotkey={config.Hotkey} beamSize={config.BeamSize} " +
            $"silence.timeoutSeconds={config.Silence.TimeoutSeconds} silence.rmsThreshold={config.Silence.RmsThreshold} " +
            $"vad.threshold={config.Vad.Threshold} backend.runtime={config.Backend.Runtime.ToString().ToLowerInvariant()} " +
            $"autostart={config.Autostart} model.file={config.ResolveModelPath()}");

        VocabularyFile.EnsureSeeded(paths.VocabularyPath, log);

        var startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        var autostart = new AutostartManager(new WshShortcutStore(), startupFolder, log);
        autostart.Sync(config.Autostart, exePath);

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => log.Error("unhandled: UI thread exception", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Error("unhandled: process exception", e.ExceptionObject as Exception);

        using var tray = new TrayIconController();
        using var form = new MainForm();
        _ = form.Handle; // create the handle before background flash signals can be marshalled

        tray.ExitRequested += (_, _) => form.Close();
        tray.SetState(TrayState.Idle);
        tray.Show();
        form.FormClosed += (_, _) => log.Info("lifecycle: exit requested");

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

        log.Info("tray: shell initialized (state=idle)");

        // Start delivering flash signals only after the tray and handler exist. An AutoReset
        // event keeps a second-launch signal that arrived during startup pending.
        guard.StartListening();

        if (configResult.ConfigInvalid)
        {
            tray.ShowNotification("stt", "config invalid — using defaults", ToolTipIcon.Warning);
            log.Info("tray: config invalid notification shown");
        }

        Application.Run(form);
        log.Info("lifecycle: shutdown complete");
        return 0;
    }
}
