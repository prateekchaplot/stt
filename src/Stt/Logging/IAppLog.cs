namespace Stt.Logging;

public interface IAppLog
{
    /// <summary>
    /// Privacy boundary: events, timings, model/backend state, and exceptions only.
    /// Never pass transcript text, audio data, clipboard contents, or Vocabulary term text.
    /// </summary>
    void Info(string message);

    void Error(string message, Exception? exception = null);
}

public sealed class NullLog : IAppLog
{
    public static readonly NullLog Instance = new();

    private NullLog()
    {
    }

    public void Info(string message)
    {
    }

    public void Error(string message, Exception? exception = null)
    {
    }
}
