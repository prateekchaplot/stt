using System.Globalization;
using System.Text;

namespace Stt.Logging;

public sealed class RotatingFileLogger : IAppLog, IDisposable
{
    public const long DefaultMaxBytes = 1024 * 1024;
    public const int DefaultMaxFiles = 3;
    private const string FileNamePrefix = "murmur";
    public const string CurrentFileName = $"{FileNamePrefix}.log";

    private readonly object _gate = new();
    private readonly long _maxBytes;
    private readonly int _maxFiles;
    private bool _disabled;

    public string LogDirectory { get; }

    public string CurrentLogPath => Path.Combine(LogDirectory, CurrentFileName);

    public RotatingFileLogger(string logDirectory, long maxBytes = DefaultMaxBytes, int maxFiles = DefaultMaxFiles)
    {
        if (string.IsNullOrWhiteSpace(logDirectory))
            throw new ArgumentException("Log directory is required.", nameof(logDirectory));
        if (maxBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxBytes));
        if (maxFiles < 1)
            throw new ArgumentOutOfRangeException(nameof(maxFiles));

        LogDirectory = logDirectory;
        _maxBytes = maxBytes;
        _maxFiles = maxFiles;

        try
        {
            Directory.CreateDirectory(logDirectory);
        }
        catch
        {
            _disabled = true;
        }
    }

    public void Info(string message) => Write("INFO", message, null);

    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    public void Dispose()
    {
        // File handles are opened per write, so nothing stays open.
    }

    private void Write(string level, string message, Exception? exception)
    {
        if (_disabled)
            return;

        var timestamp = DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture);
        var builder = new StringBuilder();
        builder.Append('[').Append(timestamp).Append("] [").Append(level).Append("] ").Append(message);
        if (exception is not null)
        {
            builder.Append(" | ").Append(exception.GetType().FullName).Append(": ").Append(exception.Message);
            if (!string.IsNullOrEmpty(exception.StackTrace))
                builder.AppendLine().Append(exception.StackTrace);
        }

        builder.Append('\n');
        var bytes = Encoding.UTF8.GetBytes(builder.ToString());

        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                if (File.Exists(CurrentLogPath))
                {
                    var length = new FileInfo(CurrentLogPath).Length;
                    if (length > 0 && length + bytes.Length > _maxBytes)
                        Rotate();
                }

                using var stream = new FileStream(CurrentLogPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.Write(bytes, 0, bytes.Length);
            }
            catch
            {
                // Logging must never take down the app.
            }
        }
    }

    private string ArchiveLogPath(int index) => Path.Combine(LogDirectory, $"{FileNamePrefix}.{index}.log");

    private void Rotate()
    {
        if (_maxFiles == 1)
        {
            File.Delete(CurrentLogPath);
            return;
        }

        var oldest = ArchiveLogPath(_maxFiles - 1);
        if (File.Exists(oldest))
            File.Delete(oldest);

        for (var index = _maxFiles - 2; index >= 1; index--)
        {
            var source = ArchiveLogPath(index);
            var destination = ArchiveLogPath(index + 1);
            if (File.Exists(source))
                File.Move(source, destination, overwrite: true);
        }

        File.Move(CurrentLogPath, ArchiveLogPath(1), overwrite: true);
    }
}
