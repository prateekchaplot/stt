using Stt.Settings;

namespace Stt.Tray;

/// <summary>
/// Coordinates closing the hidden main form with the Settings Window close guard. Tray Exit
/// and owner close run the guard once; the first close is cancelled while the guard is
/// pending, and after approval the Settings Window closes and the main form is closed again.
/// </summary>
public sealed class MainFormCloseCoordinator
{
    private readonly SettingsWindowCoordinator _settings;
    private readonly Func<bool> _isMainFormDisposed;
    private readonly Action _closeMainForm;
    private bool _allowMainClose;
    private bool _checking;

    public MainFormCloseCoordinator(
        SettingsWindowCoordinator settings,
        Func<bool> isMainFormDisposed,
        Action closeMainForm)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _isMainFormDisposed = isMainFormDisposed ?? throw new ArgumentNullException(nameof(isMainFormDisposed));
        _closeMainForm = closeMainForm ?? throw new ArgumentNullException(nameof(closeMainForm));
    }

    public static bool IsForcedCloseReason(CloseReason reason) =>
        reason is CloseReason.WindowsShutDown
            or CloseReason.ApplicationExitCall
            or CloseReason.TaskManagerClosing;

    /// <summary>
    /// Main-form FormClosing handler body. Calls <paramref name="cancelClose"/> synchronously
    /// whenever the close is deferred to the Settings close guard. When the guard approves,
    /// closes the Settings Window first and then re-closes the main form.
    /// </summary>
    public async Task HandleClosingAsync(CloseReason reason, Action cancelClose)
    {
        ArgumentNullException.ThrowIfNull(cancelClose);

        if (_allowMainClose || IsForcedCloseReason(reason))
            return;
        if (!_settings.IsWindowOpen)
            return;

        cancelClose();
        if (_checking)
            return;

        _checking = true;
        try
        {
            if (!await _settings.TryCloseWindowAsync())
                return;
            if (_isMainFormDisposed())
                return;

            _allowMainClose = true;
            _closeMainForm();
        }
        finally
        {
            _checking = false;
        }
    }
}
