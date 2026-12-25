using Stt.Sessions;
using Stt.Settings;

namespace Stt.Tests;

internal sealed class FakeSettingsWindow : ISettingsWindow
{
    public event Action? WindowClosed;

    public int ShowCalls { get; private set; }
    public int ActivateCalls { get; private set; }

    public void ShowAndActivate() => ShowCalls++;

    public void ActivateExisting() => ActivateCalls++;

    public void CloseWithoutGuard()
    {
        CloseCalls++;
        WindowClosed?.Invoke();
    }

    public int CloseCalls { get; private set; }

    public void SimulateUserClose() => WindowClosed?.Invoke();
}

public sealed class SettingsWindowCoordinatorTests
{
    private sealed class CoordinatorHarness : IDisposable
    {
        public CoordinatorHarness(SetupState? setupState = null)
        {
            Settings = new SettingsTestHarness(setupState: setupState);
            Notices = new List<string>();
            Coordinator = new SettingsWindowCoordinator(
                Settings.Service,
                Settings.Presenter,
                presenter =>
                {
                    var window = new FakeSettingsWindow();
                    Windows.Add(window);
                    return window;
                },
                notice => Notices.Add(notice),
                Settings.Log);
        }

        public SettingsTestHarness Settings { get; }
        public List<FakeSettingsWindow> Windows { get; } = new();
        public List<string> Notices { get; } = new();
        public SettingsWindowCoordinator Coordinator { get; }

        public void Dispose()
        {
            Coordinator.Dispose();
            Settings.Dispose();
        }
    }

    [Fact]
    public void Tray_open_creates_one_modeless_window_suspends_hotkey_and_second_open_focuses_existing()
    {
        using var h = new CoordinatorHarness();
        Assert.Equal("Ctrl+Alt+D", h.Settings.Registrar.Registered);

        var first = h.Coordinator.RequestOpenFromTray();

        Assert.True(first.Opened);
        Assert.True(h.Coordinator.IsWindowOpen);
        Assert.Single(h.Windows);
        Assert.Equal(1, h.Windows[0].ShowCalls);
        Assert.Equal(0, h.Windows[0].ActivateCalls);
        Assert.True(h.Settings.Service.IsSettingsOpen);
        Assert.True(h.Settings.Hotkeys.IsSuspended);
        Assert.Null(h.Settings.Registrar.Registered);
        Assert.Empty(h.Notices);

        var second = h.Coordinator.RequestOpenFromTray();

        Assert.True(second.Opened);
        Assert.Single(h.Windows);
        Assert.Equal(1, h.Windows[0].ShowCalls);
        Assert.Equal(1, h.Windows[0].ActivateCalls);
        Assert.Empty(h.Notices);
    }

    [Fact]
    public void Second_launch_entry_opens_when_closed_and_focuses_existing_window_when_open()
    {
        using var h = new CoordinatorHarness();

        var opened = h.Coordinator.RequestOpenFromSecondLaunch();

        Assert.True(opened.Opened);
        Assert.Single(h.Windows);
        Assert.Equal(1, h.Windows[0].ShowCalls);

        var focused = h.Coordinator.RequestOpenFromSecondLaunch();

        Assert.True(focused.Opened);
        Assert.Single(h.Windows);
        Assert.Equal(1, h.Windows[0].ShowCalls);
        Assert.Equal(1, h.Windows[0].ActivateCalls);
        Assert.Equal(1, h.Settings.Registrar.UnregisterCalls);
    }

    [Fact]
    public void Open_is_refused_during_active_dictation_session_with_tray_notice_and_no_window()
    {
        using var h = new CoordinatorHarness();

        foreach (var state in new[] { DictationSessionState.Listening, DictationSessionState.Transcribing })
        {
            h.Settings.Session.State = state;
            h.Notices.Clear();

            var result = h.Coordinator.RequestOpenFromTray();

            Assert.False(result.Opened);
            Assert.Equal(SettingsOpenStatus.RefusedActiveSession, result.Status);
            Assert.Single(h.Notices);
            Assert.False(string.IsNullOrWhiteSpace(h.Notices[0]));
            Assert.Empty(h.Windows);
            Assert.False(h.Settings.Service.IsSettingsOpen);
            Assert.False(h.Settings.Hotkeys.IsSuspended);
            Assert.Equal("Ctrl+Alt+D", h.Settings.Registrar.Registered);
        }
    }

    [Fact]
    public void Window_close_rearms_hotkey_with_current_gesture_and_next_open_creates_new_window()
    {
        using var h = new CoordinatorHarness();
        Assert.True(h.Coordinator.RequestOpenFromTray().Opened);
        h.Settings.Presenter.SetHotkey("Ctrl+Shift+K");

        h.Windows[0].SimulateUserClose();

        Assert.False(h.Coordinator.IsWindowOpen);
        Assert.False(h.Settings.Service.IsSettingsOpen);
        Assert.False(h.Settings.Hotkeys.IsSuspended);
        Assert.Equal("Ctrl+Shift+K", h.Settings.Registrar.Registered);
        Assert.Empty(h.Notices);

        var reopened = h.Coordinator.RequestOpenFromTray();

        Assert.True(reopened.Opened);
        Assert.Equal(2, h.Windows.Count);
        Assert.Equal(1, h.Windows[1].ShowCalls);
        Assert.True(h.Settings.Service.IsSettingsOpen);
    }

    [Fact]
    public void Window_close_reports_hotkey_rearm_failure_as_tray_notice()
    {
        using var h = new CoordinatorHarness();
        Assert.True(h.Coordinator.RequestOpenFromTray().Opened);
        h.Settings.Registrar.FailRegister("Ctrl+Alt+D");

        h.Windows[0].SimulateUserClose();

        Assert.Single(h.Notices);
        Assert.Contains("hotkey", h.Notices[0], StringComparison.OrdinalIgnoreCase);
        Assert.False(h.Settings.Service.IsSettingsOpen);
    }

    [Fact]
    public async Task Tray_or_owner_close_guard_confirms_cancels_waits_and_closes_settings_window()
    {
        using var h = new CoordinatorHarness();
        Assert.True(h.Coordinator.RequestOpenFromTray().Opened);
        h.Settings.DownloadGuard.IsDownloadActive = true;

        h.Settings.ConfirmResult = false;
        Assert.False(await h.Coordinator.TryCloseWindowAsync());
        Assert.True(h.Coordinator.IsWindowOpen);
        Assert.Equal(0, h.Settings.DownloadGuard.CancelCalls);
        Assert.Equal(0, h.Windows[0].CloseCalls);

        h.Settings.ConfirmResult = true;
        Assert.True(await h.Coordinator.TryCloseWindowAsync());

        Assert.False(h.Coordinator.IsWindowOpen);
        Assert.Equal(1, h.Settings.DownloadGuard.CancelCalls);
        Assert.Equal(1, h.Settings.DownloadGuard.WaitCalls);
        Assert.Equal(1, h.Windows[0].CloseCalls);
        Assert.False(h.Settings.Service.IsSettingsOpen);
        Assert.Equal("Ctrl+Alt+D", h.Settings.Registrar.Registered);
    }

    [Fact]
    public void Auto_open_entry_opens_settings_without_changing_tray_state_or_notifying_when_idle()
    {
        var setupState = new SetupState(ModelMissing: true, VadMissing: false, HardwareUnsupported: false);
        using var h = new CoordinatorHarness(setupState);

        var result = h.Coordinator.RequestAutoOpen();

        Assert.True(result.Opened);
        Assert.Single(h.Windows);
        Assert.Equal(1, h.Windows[0].ShowCalls);
        Assert.Empty(h.Notices);
        Assert.True(h.Settings.Service.IsSettingsOpen);
        Assert.True(h.Settings.Presenter.IsSetupRequired);
    }
}
