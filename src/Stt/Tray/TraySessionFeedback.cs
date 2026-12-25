using Stt.Sessions;

namespace Stt.Tray;

/// <summary>
/// Maps Dictation Session feedback onto the WinForms tray on the UI thread.
/// </summary>
public sealed class TraySessionFeedback : ISessionFeedback
{
    private readonly TrayIconController _tray;
    private readonly Control _dispatcher;

    public TraySessionFeedback(TrayIconController tray, Control dispatcher)
    {
        _tray = tray ?? throw new ArgumentNullException(nameof(tray));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public void SetState(DictationSessionState state)
    {
        RunOnUi(() => _tray.SetState(Map(state)));
    }

    public void ShowNotification(string title, string message, SessionNotificationSeverity severity)
    {
        RunOnUi(() => _tray.ShowNotification(title, message, Map(severity)));
    }

    private void RunOnUi(Action action)
    {
        if (_dispatcher.IsDisposed || !_dispatcher.IsHandleCreated)
            return;

        if (_dispatcher.InvokeRequired)
        {
            try
            {
                _dispatcher.BeginInvoke(action);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
            }
        }
        else
        {
            action();
        }
    }

    public static TrayState Map(DictationSessionState state) => state switch
    {
        DictationSessionState.Idle => TrayState.Idle,
        DictationSessionState.Listening => TrayState.Listening,
        DictationSessionState.Transcribing => TrayState.Transcribing,
        DictationSessionState.Failed => TrayState.Failed,
        _ => TrayState.Failed,
    };

    private static ToolTipIcon Map(SessionNotificationSeverity severity) => severity switch
    {
        SessionNotificationSeverity.Info => ToolTipIcon.Info,
        SessionNotificationSeverity.Warning => ToolTipIcon.Warning,
        SessionNotificationSeverity.Error => ToolTipIcon.Error,
        _ => ToolTipIcon.Warning,
    };
}
