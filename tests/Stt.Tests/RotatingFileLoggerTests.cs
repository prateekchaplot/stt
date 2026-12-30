using Stt.Logging;

namespace Stt.Tests;

public sealed class RotatingFileLoggerTests
{
    [Fact]
    public void Writes_info_and_error_entries_with_timestamp_level_and_exception()
    {
        using var temp = new TempDirectory();
        var logDir = Path.Combine(temp.Path, "nested", "logs");
        using var log = new RotatingFileLogger(logDir);

        log.Info("startup complete");
        log.Error("something failed", new InvalidOperationException("boom"));

        var current = Path.Combine(logDir, "murmur.log");
        Assert.True(File.Exists(current));
        var text = File.ReadAllText(current);
        Assert.Contains("[INFO] startup complete", text);
        Assert.Contains("[ERROR] something failed", text);
        Assert.Contains("InvalidOperationException", text);
        Assert.Contains("boom", text);
        var firstLine = text.Split('\n')[0];
        Assert.Matches(@"^\[\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}[+-]\d{2}:\d{2}\] \[INFO\] ", firstLine);
    }

    [Fact]
    public void Appends_across_logger_instances()
    {
        using var temp = new TempDirectory();
        var logDir = Path.Combine(temp.Path, "logs");

        using (var first = new RotatingFileLogger(logDir))
            first.Info("first message");

        using (var second = new RotatingFileLogger(logDir))
            second.Info("second message");

        var text = File.ReadAllText(Path.Combine(logDir, "murmur.log"));
        Assert.Contains("first message", text);
        Assert.Contains("second message", text);
        Assert.True(text.IndexOf("first message", StringComparison.Ordinal) < text.IndexOf("second message", StringComparison.Ordinal));
    }

    [Fact]
    public void Rotates_at_max_bytes_keeping_three_files_and_trimming_oldest()
    {
        using var temp = new TempDirectory();
        var logDir = Path.Combine(temp.Path, "logs");
        const long maxBytes = 300;

        using (var log = new RotatingFileLogger(logDir, maxBytes: maxBytes, maxFiles: 3))
        {
            for (var i = 0; i < 40; i++)
                log.Info($"entry-{i:000}");
        }

        var files = Directory.GetFiles(logDir, "murmur*.log").Select(Path.GetFileName).OrderBy(n => n).ToArray();
        Assert.Equal(new[] { "murmur.1.log", "murmur.2.log", "murmur.log" }, files);
        Assert.False(File.Exists(Path.Combine(logDir, "murmur.3.log")));

        var current = File.ReadAllText(Path.Combine(logDir, "murmur.log"));
        Assert.Contains("entry-039", current);
        Assert.DoesNotContain("entry-000", current);

        var all = string.Concat(Directory.GetFiles(logDir, "murmur*.log").Select(File.ReadAllText));
        Assert.DoesNotContain("entry-000", all);
        Assert.Contains("entry-039", all);

        foreach (var file in Directory.GetFiles(logDir, "murmur*.log"))
            Assert.True(new FileInfo(file).Length <= maxBytes, $"{Path.GetFileName(file)} exceeded max bytes: {new FileInfo(file).Length}");

        var one = File.ReadAllText(Path.Combine(logDir, "murmur.1.log"));
        var two = File.ReadAllText(Path.Combine(logDir, "murmur.2.log"));
        Assert.True(IndexOfEntry(current) > IndexOfEntry(one), "current log should hold newer entries than murmur.1.log");
        Assert.True(IndexOfEntry(one) > IndexOfEntry(two), "murmur.1.log should hold newer entries than murmur.2.log");

        static int IndexOfEntry(string content)
        {
            var match = System.Text.RegularExpressions.Regex.Match(content, @"entry-(\d+)");
            return match.Success ? int.Parse(match.Groups[1].Value) : -1;
        }
    }

    [Fact]
    public void Concurrent_writes_do_not_corrupt_or_drop_entries()
    {
        using var temp = new TempDirectory();
        var logDir = Path.Combine(temp.Path, "logs");
        using var log = new RotatingFileLogger(logDir, maxBytes: 10 * 1024 * 1024, maxFiles: 3);

        Parallel.For(0, 8, worker =>
        {
            for (var i = 0; i < 30; i++)
                log.Info($"w{worker}-m{i:00}");
        });

        var lines = File.ReadAllLines(Path.Combine(logDir, "murmur.log"));
        Assert.Equal(240, lines.Length);
        for (var worker = 0; worker < 8; worker++)
            Assert.Equal(30, lines.Count(l => l.Contains($"w{worker}-m")));
    }

    [Fact]
    public void Logging_failure_does_not_throw_to_caller()
    {
        using var temp = new TempDirectory();
        var filePath = Path.Combine(temp.Path, "blocked");
        File.WriteAllText(filePath, "not a directory");
        using var log = new RotatingFileLogger(Path.Combine(filePath, "logs"));

        var exception = Record.Exception(() => log.Info("still safe"));
        Assert.Null(exception);
    }
}
