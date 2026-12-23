using System.Collections.Concurrent;

namespace Stt.Tests;

public sealed class TempDirectory : IDisposable
{
    public string Path { get; }

    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "stt-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

public sealed class RecordingLog : Stt.Logging.IAppLog
{
    private readonly ConcurrentQueue<string> _lines = new();

    public IReadOnlyList<string> Lines => _lines.ToArray();

    public void Info(string message) => _lines.Enqueue("INFO " + message);

    public void Error(string message, Exception? exception = null) =>
        _lines.Enqueue("ERROR " + message + (exception is null ? "" : " | " + exception.GetType().Name + ": " + exception.Message));

    public bool Contains(string fragment) =>
        Lines.Any(line => line.Contains(fragment, StringComparison.OrdinalIgnoreCase));
}
