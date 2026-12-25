namespace Stt.Logging;

public interface IAppLog
{
    /// <summary>
    /// Privacy boundary (spec §7): events, timings, model/backend state, and exceptions only.
    /// Never pass transcript text, audio data, or clipboard contents.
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
