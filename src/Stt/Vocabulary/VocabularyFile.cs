using System.Text;
using Stt.Logging;

namespace Stt.Vocabulary;

public sealed record VocabularyPrompt(string? Text, int TermCount, int CharacterCount);

/// <summary>
/// Spec §4.8: %LOCALAPPDATA%\stt\vocabulary.txt is created once with a comment header,
/// never rewritten. Missing or empty file means no Vocabulary prompt.
/// </summary>
public static class VocabularyFile
{
    public const string TermSeparator = ", ";
    public const string PromptTerminator = ".";
    public const int SizeWarningThreshold = 1500;

    public const string Header =
        "# Vocabulary: one term per line, spelled as it should appear in the transcript.\n" +
        "# Lines starting with # are ignored. Restart the application after editing.\n";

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

    public static VocabularyPrompt LoadOrSeed(string path, IAppLog log)
    {
        EnsureSeeded(path, log);
        return Load(path, log);
    }

    public static VocabularyPrompt Load(string path, IAppLog log)
    {
        string content;
        try
        {
            content = File.ReadAllText(path, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new VocabularyPrompt(null, 0, 0);
        }
        catch (Exception ex)
        {
            log.Error("vocabulary: failed to read vocabulary file", ex);
            return new VocabularyPrompt(null, 0, 0);
        }

        var terms = ParseTerms(content);
        var prompt = JoinPrompt(terms);
        log.Info($"vocabulary: terms={terms.Count} chars={content.Length} prompt={(prompt is null ? "off" : "on")}");
        if (content.Length > SizeWarningThreshold)
        {
            log.Info(
                $"vocabulary: warning: file exceeds {SizeWarningThreshold} chars " +
                $"(rough token-size proxy; engine may truncate prompt); terms={terms.Count} chars={content.Length}");
        }

        return new VocabularyPrompt(prompt, terms.Count, content.Length);
    }

    public static bool EnsureSeeded(string path, IAppLog log)
    {
        if (File.Exists(path))
            return false;

        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.WriteAllText(path, Header, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            log.Info("vocabulary: wrote header template");
        }
        catch (Exception ex)
        {
            log.Error("vocabulary: failed to seed vocabulary file", ex);
        }

        return true;
    }
}
