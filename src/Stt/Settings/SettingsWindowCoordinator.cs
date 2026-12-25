using Stt.Logging;
using Stt.Settings;

namespace Stt.Settings;

public interface ISettingsWindow
{
    event Action? WindowClosed;

    void ShowAndActivate();

    void ActivateExisting();

    /// <summary>Closes after the presenter close guard has already approved the close.</summary>
    void CloseWithoutGuard();
}

/// <summary>
/// Owns the single modeless Settings Window instance and entry points (tray menu, tray
/// double-click, second launch, startup auto-open). Refuses opening during an active
/// Dictation Session with a tray notice; closing releases SettingsService hotkey/flush state.
/// </summary>
public sealed class SettingsWindowCoordinator : IDisposable
{
    private readonly SettingsService _service;
    private readonly SettingsPresenter _presenter;
    private readonly Func<SettingsPresenter, ISettingsWindow> _createWindow;
    private readonly Action<string> _showNotice;
    private readonly IAppLog _log;
    private ISettingsWindow? _window;
    private bool _disposed;

    public SettingsWindowCoordinator(
        SettingsService service,
        SettingsPresenter presenter,
        Func<SettingsPresenter, ISettingsWindow> createWindow,
        Action<string> showNotice,
        IAppLog log)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
        _createWindow = createWindow ?? throw new ArgumentNullException(nameof(createWindow));
        _showNotice = showNotice ?? throw new ArgumentNullException(nameof(showNotice));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public bool IsWindowOpen => _window is not null;

    public SettingsOpenResult RequestOpenFromTray() => RequestOpen("tray-menu");

    public SettingsOpenResult RequestOpenFromSecondLaunch() => RequestOpen("second-launch");

    public SettingsOpenResult RequestAutoOpen() => RequestOpen("setup-auto-open");

    public SettingsOpenResult RequestOpen(string trigger)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var result = _service.TryOpenSettings();
        if (!result.Opened)
        {
            _log.Info($"settings: open refused trigger={trigger}; session active");
            _showNotice(result.Message ?? SettingsMessages.ActiveSessionMessage);
            return result;
        }

        if (_window is not null)
        {
            _log.Info($"settings: focus existing window trigger={trigger}");
            _window.ActivateExisting();
            return result;
        }

        var window = _createWindow(_presenter);
        _window = window;
        window.WindowClosed += OnWindowClosed;
        _log.Info($"settings: opening window trigger={trigger}");
        window.ShowAndActivate();
        return result;
    }

    /// <summary>
    /// Runs the Settings close guard (download cancel/wait, unwritten Vocabulary, failed write
    /// warnings) for the open window and closes it only when approved. Used by tray Exit and
    /// app shutdown paths before the owner form closes.
    /// </summary>
    public async Task<bool> TryCloseWindowAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var window = _window;
        if (window is null)
            return true;

        if (!await _presenter.TryCloseAsync())
            return false;

        if (_window == window)
            window.CloseWithoutGuard();
        return true;
    }

    private void OnWindowClosed()
    {
        var window = _window;
        if (window is null)
            return;

        _window = null;
        window.WindowClosed -= OnWindowClosed;
        _log.Info("settings: window closed");
        var close = _service.CloseSettings();
        if (!close.HotkeyRearmed)
        {
            _log.Error($"settings: hotkey re-arm failed after close; win32Error={close.HotkeyErrorCode}");
            _showNotice(SettingsUiMessages.HotkeyRearmFailed);
        }

        if (close.VocabularySave is { Saved: false })
        {
            _log.Error("settings: vocabulary save failed while closing");
            _showNotice(SettingsUiMessages.VocabularySaveFailed);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_window is not null)
        {
            _window.WindowClosed -= OnWindowClosed;
            _window = null;
        }

        _service.CloseSettings();
    }
}
