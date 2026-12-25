namespace Stt.Sessions;

public enum SessionNotificationSeverity
{
    Info,
    Warning,
    Error,
}

public interface ISessionFeedback
{
    void SetState(DictationSessionState state);

    void ShowNotification(string title, string message, SessionNotificationSeverity severity);
}

public interface ISoundCues
{
    void PlayStart();

    void PlayStop();
}
