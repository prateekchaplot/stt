using Stt.Vocabulary;

namespace Stt.Tests;

public sealed class VocabularyTests
{
    [Fact]
    public void First_run_seeds_vocabulary_with_comment_header()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "stt", "vocabulary.txt");
        var log = new RecordingLog();

        var created = VocabularyFile.EnsureSeeded(path, log);

        Assert.True(created);
        Assert.True(File.Exists(path));
        var text = File.ReadAllText(path);
        Assert.Contains("#", text);
        Assert.Equal(VocabularyFile.Header, text);
        Assert.All(text.Split('\n', StringSplitOptions.RemoveEmptyEntries), line => Assert.StartsWith("#", line));
        Assert.True(log.Contains("vocabulary"));
    }

    [Fact]
    public void Existing_vocabulary_is_never_rewritten()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        const string userContent = "# my terms\nKubernetes\ngRPC\n";
        File.WriteAllText(path, userContent);
        var log = new RecordingLog();

        var created = VocabularyFile.EnsureSeeded(path, log);

        Assert.False(created);
        Assert.Equal(userContent, File.ReadAllText(path));
    }
}
