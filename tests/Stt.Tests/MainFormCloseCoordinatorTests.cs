using Stt.Settings;
using Stt.Tray;

namespace Stt.Tests;

public sealed class MainFormCloseCoordinatorTests
{
    private sealed class Harness : IDisposable
    {
        public Harness()
        {
            Settings = new SettingsTestHarness();
            Coordinator = new SettingsWindowCoordinator(
                Settings.Service,
                Settings.Presenter,
                presenter =>
                {
                    var window = new FakeSettingsWindow();
                    Windows.Add(window);
                    return window;
                },
                _ => { },
                Settings.Log);
        }

        public SettingsTestHarness Settings { get; }
        public List<FakeSettingsWindow> Windows { get; } = new();
        public SettingsWindowCoordinator Coordinator { get; }

        public void Dispose()
        {
            Coordinator.Dispose();
            Settings.Dispose();
        }
    }

    [Fact]
    public async Task Exit_with_open_settings_cancels_main_close_waits_for_guard_and_closes_settings_then_main_form()
    {
        using var h = new Harness();
        Assert.True(h.Coordinator.RequestOpenFromTray().Opened);
        h.Settings.DownloadGuard.IsDownloadActive = true;

        var mainCloseCalls = 0;
        var settingsOpenAtMainClose = true;
        var nestedCloseCancelled = false;
        MainFormCloseCoordinator? mainClose = null;
        mainClose = new MainFormCloseCoordinator(
            h.Coordinator,
            isMainFormDisposed: () => false,
            closeMainForm: () =>
            {
                mainCloseCalls++;
                settingsOpenAtMainClose = h.Coordinator.IsWindowOpen;
                mainClose!.HandleClosingAsync(CloseReason.UserClosing, () => nestedCloseCancelled = true)
                    .GetAwaiter().GetResult();
            });

        h.Settings.ConfirmResult = false;
        var cancelled = false;
        await mainClose.HandleClosingAsync(CloseReason.UserClosing, () => cancelled = true);

        Assert.True(cancelled);
        Assert.Equal(0, mainCloseCalls);
        Assert.True(h.Coordinator.IsWindowOpen);
        Assert.Equal(0, h.Settings.DownloadGuard.CancelCalls);
        Assert.Equal(0, h.Windows[0].CloseCalls);

        h.Settings.ConfirmResult = true;
        cancelled = false;
        await mainClose.HandleClosingAsync(CloseReason.UserClosing, () => cancelled = true);

        Assert.True(cancelled);
        Assert.Equal(1, mainCloseCalls);
        Assert.False(settingsOpenAtMainClose);
        Assert.False(nestedCloseCancelled);
        Assert.Equal(1, h.Settings.DownloadGuard.CancelCalls);
        Assert.Equal(1, h.Settings.DownloadGuard.WaitCalls);
        Assert.Equal(1, h.Windows[0].CloseCalls);
        Assert.False(h.Coordinator.IsWindowOpen);
        Assert.False(h.Settings.Service.IsSettingsOpen);
        Assert.Equal("Ctrl+Alt+D", h.Settings.Registrar.Registered);
    }

    [Fact]
    public async Task Exit_with_open_settings_and_no_download_runs_guard_and_closes_both_in_order()
    {
        using var h = new Harness();
        Assert.True(h.Coordinator.RequestOpenFromTray().Opened);

        var settingsOpenAtMainClose = true;
        var mainCloseCalls = 0;
        var mainClose = new MainFormCloseCoordinator(
            h.Coordinator,
            isMainFormDisposed: () => false,
            closeMainForm: () =>
            {
                mainCloseCalls++;
                settingsOpenAtMainClose = h.Coordinator.IsWindowOpen;
            });

        var cancelled = false;
        await mainClose.HandleClosingAsync(CloseReason.UserClosing, () => cancelled = true);

        Assert.True(cancelled);
        Assert.Equal(1, mainCloseCalls);
        Assert.False(settingsOpenAtMainClose);
        Assert.Equal(1, h.Windows[0].CloseCalls);
        Assert.False(h.Coordinator.IsWindowOpen);
        Assert.False(h.Settings.Service.IsSettingsOpen);
        Assert.Equal("Ctrl+Alt+D", h.Settings.Registrar.Registered);
    }

    [Fact]
    public async Task Exit_without_open_settings_lets_original_main_close_proceed_without_guard_or_reclose()
    {
        using var h = new Harness();
        var mainCloseCalls = 0;
        var mainClose = new MainFormCloseCoordinator(
            h.Coordinator,
            isMainFormDisposed: () => false,
            closeMainForm: () => mainCloseCalls++);

        var cancelled = false;
        await mainClose.HandleClosingAsync(CloseReason.UserClosing, () => cancelled = true);

        Assert.False(cancelled);
        Assert.Equal(0, mainCloseCalls);
        Assert.False(h.Coordinator.IsWindowOpen);
    }

    [Theory]
    [InlineData(CloseReason.WindowsShutDown)]
    [InlineData(CloseReason.ApplicationExitCall)]
    [InlineData(CloseReason.TaskManagerClosing)]
    public async Task Forced_close_reasons_bypass_settings_guard_even_with_active_download(CloseReason reason)
    {
        using var h = new Harness();
        Assert.True(h.Coordinator.RequestOpenFromTray().Opened);
        h.Settings.DownloadGuard.IsDownloadActive = true;
        h.Settings.ConfirmResult = false;

        var mainCloseCalls = 0;
        var mainClose = new MainFormCloseCoordinator(
            h.Coordinator,
            isMainFormDisposed: () => false,
            closeMainForm: () => mainCloseCalls++);

        var cancelled = false;
        await mainClose.HandleClosingAsync(reason, () => cancelled = true);

        Assert.False(cancelled);
        Assert.Equal(0, mainCloseCalls);
        Assert.True(h.Coordinator.IsWindowOpen);
        Assert.Equal(0, h.Settings.DownloadGuard.CancelCalls);
        Assert.Equal(0, h.Windows[0].CloseCalls);
        Assert.Empty(h.Settings.ConfirmMessages);
    }

    [Fact]
    public async Task Repeated_exit_while_guard_is_pending_cancels_without_second_guard_or_duplicate_main_close()
    {
        using var h = new Harness();
        Assert.True(h.Coordinator.RequestOpenFromTray().Opened);
        h.Settings.DownloadGuard.IsDownloadActive = true;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Settings.DownloadGuard.WaitOverride = () => gate.Task;

        var mainCloseCalls = 0;
        var mainClose = new MainFormCloseCoordinator(
            h.Coordinator,
            isMainFormDisposed: () => false,
            closeMainForm: () => mainCloseCalls++);

        var firstCancelled = false;
        var first = mainClose.HandleClosingAsync(CloseReason.UserClosing, () => firstCancelled = true);

        Assert.True(firstCancelled);
        Assert.False(first.IsCompleted);
        Assert.Equal(1, h.Settings.DownloadGuard.WaitCalls);

        var secondCancelled = false;
        await mainClose.HandleClosingAsync(CloseReason.UserClosing, () => secondCancelled = true);

        Assert.True(secondCancelled);
        Assert.Equal(1, h.Settings.DownloadGuard.WaitCalls);
        Assert.Equal(0, mainCloseCalls);
        Assert.True(h.Coordinator.IsWindowOpen);

        gate.SetResult();
        await first;

        Assert.Equal(1, h.Settings.DownloadGuard.CancelCalls);
        Assert.Equal(1, h.Settings.DownloadGuard.WaitCalls);
        Assert.Equal(1, mainCloseCalls);
        Assert.False(h.Coordinator.IsWindowOpen);
        Assert.False(h.Settings.Service.IsSettingsOpen);
    }

    [Fact]
    public async Task User_closing_settings_keeps_app_alive_and_next_exit_without_settings_proceeds()
    {
        using var h = new Harness();
        Assert.True(h.Coordinator.RequestOpenFromTray().Opened);

        h.Windows[0].SimulateUserClose();

        Assert.False(h.Coordinator.IsWindowOpen);
        Assert.False(h.Settings.Service.IsSettingsOpen);
        Assert.Equal("Ctrl+Alt+D", h.Settings.Registrar.Registered);

        var mainCloseCalls = 0;
        var mainClose = new MainFormCloseCoordinator(
            h.Coordinator,
            isMainFormDisposed: () => false,
            closeMainForm: () => mainCloseCalls++);

        var cancelled = false;
        await mainClose.HandleClosingAsync(CloseReason.UserClosing, () => cancelled = true);

        Assert.False(cancelled);
        Assert.Equal(0, mainCloseCalls);
    }
}
