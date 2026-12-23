using System.Text;
using Stt.Logging;

namespace Stt.Vocabulary;

/// <summary>
/// Spec §4.8: %LOCALAPPDATA%\stt\vocabulary.txt is created once with a comment header,
/// never rewritten. Missing or empty file means no Vocabulary prompt.
/// </summary>
public static class VocabularyFile
{
    public const string Header =
        "# Vocabulary: one term per line, spelled as it should appear in the transcript.\n" +
        "# Lines starting with # are ignored. Restart the application after editing.\n";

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
