using Stt.Vocabulary;

namespace Stt.Tests;

public sealed class VocabularyStoreTests
{
    [Fact]
    public void Seeded_header_no_longer_invites_hand_editing_or_restart()
    {
        var header = VocabularyFile.Header.ToLowerInvariant();

        Assert.Contains("#", header);
        Assert.DoesNotContain("restart", header);
        Assert.DoesNotContain("hand", header);
        Assert.DoesNotContain("edit", header);
    }

    [Fact]
    public void Load_and_save_full_content_preserves_comments_order_and_blank_lines()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        const string content =
            "# my terms\n" +
            "\n" +
            "Kubernetes\n" +
            "gRPC\n" +
            "# between\n" +
            "  Let's Encrypt  \n" +
            "\n";
        File.WriteAllText(path, content);
        var log = new RecordingLog();
        var store = new VocabularyStore(path, log);

        var loaded = store.Load();

        Assert.Equal(VocabularyLoadStatus.Loaded, loaded.Status);
        Assert.Equal(content, loaded.Content.Content);
        Assert.Equal(3, loaded.Content.TermCount);
        Assert.Equal(content.Length, loaded.Content.CharacterCount);
        Assert.Equal("Kubernetes, gRPC, Let's Encrypt.", loaded.Content.Prompt);
        Assert.False(loaded.Content.ExceedsSizeWarning);

        // External edits are unsupported and overwritten on the next app save.
        File.WriteAllText(path, "external edit\n");
        const string edited =
            "# kept comment\n" +
            "\n" +
            "A Term\n" +
            "# ordering comment\n" +
            "B Term\n" +
            "\n";
        var saved = store.Save(edited);

        Assert.Equal(VocabularySaveStatus.Saved, saved.Status);
        Assert.Equal(edited, File.ReadAllText(path));
        Assert.Equal(2, saved.Content.TermCount);
        Assert.Equal(edited.Length, saved.Content.CharacterCount);
        Assert.Equal("A Term, B Term.", saved.Content.Prompt);
        Assert.False(saved.Content.ExceedsSizeWarning);
    }

    [Fact]
    public void Missing_vocabulary_is_seeded_with_header_and_full_content()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "stt", "vocabulary.txt");
        var log = new RecordingLog();
        var store = new VocabularyStore(path, log);

        var loaded = store.Load();

        Assert.Equal(VocabularyLoadStatus.Seeded, loaded.Status);
        Assert.True(File.Exists(path));
        Assert.Equal(VocabularyFile.Header, File.ReadAllText(path));
        Assert.Equal(VocabularyFile.Header, loaded.Content.Content);
        Assert.Equal(0, loaded.Content.TermCount);
        Assert.Null(loaded.Content.Prompt);
        Assert.Equal(VocabularyFile.Header.Length, loaded.Content.CharacterCount);
        Assert.False(loaded.Content.ExceedsSizeWarning);
        Assert.True(log.Contains("vocabulary"));
        Assert.DoesNotContain(log.Lines, line => line.Contains("warn", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Size_warning_triggers_only_over_1500_chars_and_logs_counts_not_terms()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        var terms = Enumerable.Range(0, 120).Select(i => $"SecretTerm{i:000}").ToList();
        var content = string.Join("\n", terms) + "\n";
        Assert.True(content.Length > 1500);
        File.WriteAllText(path, content);
        var log = new RecordingLog();
        var store = new VocabularyStore(path, log);

        var loaded = store.Load();

        Assert.True(loaded.Content.ExceedsSizeWarning);
        Assert.Equal(120, loaded.Content.TermCount);
        Assert.Equal(content.Length, loaded.Content.CharacterCount);
        Assert.StartsWith("SecretTerm000, SecretTerm001, ", loaded.Content.Prompt);
        Assert.True(log.Contains("warning"));
        Assert.True(log.Contains("1500"));
        Assert.True(log.Contains("terms=120"));
        Assert.True(log.Contains($"chars={content.Length}"));
        Assert.DoesNotContain(log.Lines, line => line.Contains("SecretTerm", StringComparison.Ordinal));

        var saved = store.Save(content);
        Assert.True(saved.Content.ExceedsSizeWarning);
        Assert.DoesNotContain(log.Lines, line => line.Contains("SecretTerm", StringComparison.Ordinal));
    }

    [Fact]
    public void Exactly_1500_chars_does_not_warn()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        const string term = "Kubernetes";
        var padding = new string('x', 1500 - 2 - 1 - term.Length);
        var content = "# " + padding + "\n" + term;
        Assert.Equal(1500, content.Length);
        File.WriteAllText(path, content);
        var store = new VocabularyStore(path, new RecordingLog());

        var loaded = store.Load();

        Assert.Equal("Kubernetes.", loaded.Content.Prompt);
        Assert.Equal(1500, loaded.Content.CharacterCount);
        Assert.False(loaded.Content.ExceedsSizeWarning);
    }

    [Fact]
    public void Vocabulary_write_failure_returns_typed_failure_and_preserves_file()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        const string original = "# keep\nKubernetes\n";
        File.WriteAllText(path, original);
        var store = new VocabularyStore(path, new RecordingLog());

        VocabularySaveResult result;
        using (var lockStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = store.Save("# changed\nChanged\n");
        }

        Assert.Equal(VocabularySaveStatus.WriteFailed, result.Status);
        Assert.NotNull(result.Error);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Equal(new[] { "vocabulary.txt" }, Directory.GetFiles(temp.Path).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void Vocabulary_read_failure_returns_typed_failure()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        File.WriteAllText(path, "Kubernetes\n");
        var store = new VocabularyStore(path, new RecordingLog());

        VocabularyLoadResult result;
        using (var lockStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            result = store.Load();
        }

        Assert.Equal(VocabularyLoadStatus.Failed, result.Status);
        Assert.NotNull(result.Error);
    }
}
