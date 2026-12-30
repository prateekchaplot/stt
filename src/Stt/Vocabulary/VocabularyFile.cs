using System.Text;
using Stt.Io;
using Stt.Logging;

namespace Stt.Vocabulary;

public sealed record VocabularyPrompt(string? Text, int TermCount, int CharacterCount);

public sealed record VocabularyContent(
    string Content,
    IReadOnlyList<string> Terms,
    string? Prompt,
    int TermCount,
    int CharacterCount)
{
    public bool ExceedsSizeWarning => CharacterCount > VocabularyFile.SizeWarningThreshold;
}

/// <summary>
/// App-owned Vocabulary storage. Settings edits the full content; comments, order,
/// and blank lines are preserved as stored. Prompt assembly joins terms with commas and a trailing period.
/// </summary>
public static class VocabularyFile
{
    public const string TermSeparator = ", ";
    public const string PromptTerminator = ".";
    public const int SizeWarningThreshold = 1500;

    public const string Header =
        "# Vocabulary: one term per line, spelled as it should appear in the transcript.\n" +
        "# Lines starting with # are ignored. Managed by Murmur Settings.\n";

    public static VocabularyContent Analyze(string content)
    {
        content ??= string.Empty;
        var terms = ParseTerms(content);
        var prompt = JoinPrompt(terms);
        return new VocabularyContent(content, terms, prompt, terms.Count, content.Length);
    }

    public static IReadOnlyList<string> ParseTerms(string content)
    {
        if (string.IsNullOrEmpty(content))
            return Array.Empty<string>();

        var terms = new List<string>();
        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;
            terms.Add(line);
        }

        return terms;
    }

    public static string? JoinPrompt(IReadOnlyList<string> terms)
    {
        if (terms.Count == 0)
            return null;
        return string.Join(TermSeparator, terms) + PromptTerminator;
    }

    public const string TruncationWarning =
        "rough token-size proxy; Transcription Backend may truncate prompt";

    public static VocabularyPrompt LoadOrSeed(string path, IAppLog log)
    {
        EnsureSeeded(path, log);
        return Load(path, log);
    }

    public static VocabularyPrompt Load(string path, IAppLog log)
    {
        if (!TryReadContent(path, log, out var content, out _))
            return new VocabularyPrompt(null, 0, 0);

        var analyzed = Analyze(content);
        LogContent("loaded", analyzed, log);
        return new VocabularyPrompt(analyzed.Prompt, analyzed.TermCount, analyzed.CharacterCount);
    }

    public static bool EnsureSeeded(string path, IAppLog log) =>
        SeedIfMissing(path, log, out _) != VocabularySeedOutcome.AlreadyExists;

    internal enum VocabularySeedOutcome
    {
        AlreadyExists,
        Seeded,
        Failed,
    }

    internal static VocabularySeedOutcome SeedIfMissing(string path, IAppLog log, out Exception? error)
    {
        error = null;
        if (File.Exists(path))
            return VocabularySeedOutcome.AlreadyExists;

        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            AtomicFile.WriteAllText(path, Header);
            log.Info("vocabulary: wrote header template");
            return VocabularySeedOutcome.Seeded;
        }
        catch (Exception ex)
        {
            log.Error("vocabulary: failed to seed vocabulary file", ex);
            error = ex;
            return VocabularySeedOutcome.Failed;
        }
    }

    internal static bool TryReadContent(string path, IAppLog log, out string content, out Exception? error)
    {
        content = string.Empty;
        error = null;
        try
        {
            content = File.ReadAllText(path, Encoding.UTF8);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception ex)
        {
            log.Error("vocabulary: failed to read vocabulary file", ex);
            error = ex;
            return false;
        }
    }

    internal static void LogContent(string action, VocabularyContent content, IAppLog log)
    {
        log.Info(
            $"vocabulary: {action} terms={content.TermCount} chars={content.CharacterCount} " +
            $"prompt={(content.Prompt is null ? "off" : "on")}");
        if (content.ExceedsSizeWarning)
        {
            log.Info(
                $"vocabulary: warning: file exceeds {SizeWarningThreshold} chars " +
                $"({TruncationWarning}); terms={content.TermCount} chars={content.CharacterCount}");
        }
    }
}
