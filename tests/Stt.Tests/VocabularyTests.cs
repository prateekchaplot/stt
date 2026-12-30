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
        Assert.Contains("Managed by Murmur Settings.", text);
        Assert.All(text.Split('\n', StringSplitOptions.RemoveEmptyEntries), line => Assert.StartsWith("#", line));
        Assert.True(log.Contains("vocabulary"));
    }

    [Fact]
    public void Terms_are_one_per_line_comments_ignored_and_spelling_preserved()
    {
        var terms = VocabularyFile.ParseTerms(
            "# comment\n\nKubernetes\r\ngRPC\n  Let's Encrypt  \n# another\nDATABASE_URL\n");

        Assert.Equal(new[] { "Kubernetes", "gRPC", "Let's Encrypt", "DATABASE_URL" }, terms);
    }

    [Fact]
    public void Terms_are_joined_with_code_constant_and_trailing_period()
    {
        var terms = new[] { "Kubernetes", "gRPC", "Let's Encrypt" };

        Assert.Equal("Kubernetes, gRPC, Let's Encrypt.", VocabularyFile.JoinPrompt(terms));
        Assert.Equal("Kubernetes.", VocabularyFile.JoinPrompt(new[] { "Kubernetes" }));
        Assert.Null(VocabularyFile.JoinPrompt(Array.Empty<string>()));
        Assert.Equal(", ", VocabularyFile.TermSeparator);
        Assert.Equal(".", VocabularyFile.PromptTerminator);
    }

    [Fact]
    public void Load_or_seed_reads_terms_assembles_prompt_and_logs_only_counts()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        const string content = "# my terms\nKubernetes\ngRPC\nLet's Encrypt\n";
        File.WriteAllText(path, content);
        var log = new RecordingLog();

        var result = VocabularyFile.LoadOrSeed(path, log);

        Assert.Equal("Kubernetes, gRPC, Let's Encrypt.", result.Text);
        Assert.Equal(3, result.TermCount);
        Assert.Equal(content.Length, result.CharacterCount);
        Assert.True(log.Contains("terms=3"));
        Assert.True(log.Contains($"chars={content.Length}"));
        Assert.DoesNotContain(log.Lines, line => line.Contains("Kubernetes", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, line => line.Contains("gRPC", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, line => line.Contains("Encrypt", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, line => line.Contains("warn", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Missing_vocabulary_is_seeded_and_yields_no_prompt_or_warning()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "stt", "vocabulary.txt");
        var log = new RecordingLog();

        var result = VocabularyFile.LoadOrSeed(path, log);

        Assert.True(File.Exists(path));
        Assert.StartsWith("#", File.ReadAllText(path));
        Assert.Null(result.Text);
        Assert.Equal(0, result.TermCount);
        Assert.Equal(VocabularyFile.Header.Length, result.CharacterCount);
        Assert.DoesNotContain(log.Lines, line => line.Contains("warn", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(log.Lines, line => line.Contains("exceed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Empty_or_comment_only_vocabulary_yields_no_prompt_or_warning_and_is_not_rewritten()
    {
        foreach (var content in new[] { "", "# only comments\n# second line\n" })
        {
            using var temp = new TempDirectory();
            var path = Path.Combine(temp.Path, "vocabulary.txt");
            File.WriteAllText(path, content);
            var log = new RecordingLog();

            var result = VocabularyFile.LoadOrSeed(path, log);

            Assert.Null(result.Text);
            Assert.Equal(0, result.TermCount);
            Assert.Equal(content.Length, result.CharacterCount);
            Assert.Equal(content, File.ReadAllText(path));
            Assert.DoesNotContain(log.Lines, line => line.Contains("warn", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(log.Lines, line => line.Contains("exceed", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Over_1500_char_vocabulary_logs_warning_with_counts_only_and_no_term_contents()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        var terms = Enumerable.Range(0, 120).Select(i => $"SecretTerm{i:000}").ToList();
        var content = string.Join("\n", terms) + "\n";
        Assert.True(content.Length > 1500);
        File.WriteAllText(path, content);
        var log = new RecordingLog();

        var result = VocabularyFile.LoadOrSeed(path, log);

        Assert.Equal(120, result.TermCount);
        Assert.Equal(content.Length, result.CharacterCount);
        Assert.StartsWith("SecretTerm000, SecretTerm001, ", result.Text);
        Assert.EndsWith(", SecretTerm119.", result.Text);
        Assert.True(log.Contains("warning"));
        Assert.True(log.Contains("1500"));
        Assert.True(log.Contains("terms=120"));
        Assert.True(log.Contains($"chars={content.Length}"));
        Assert.DoesNotContain(log.Lines, line => line.Contains("SecretTerm", StringComparison.Ordinal));
    }

    [Fact]
    public void Vocabulary_at_1500_chars_does_not_log_size_warning()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        const string term = "Kubernetes";
        var padding = new string('x', 1500 - 2 - 1 - term.Length);
        var content = "# " + padding + "\n" + term;
        Assert.Equal(1500, content.Length);
        File.WriteAllText(path, content);
        var log = new RecordingLog();

        var result = VocabularyFile.LoadOrSeed(path, log);

        Assert.Equal("Kubernetes.", result.Text);
        Assert.Equal(1500, result.CharacterCount);
        Assert.DoesNotContain(log.Lines, line => line.Contains("warn", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(log.Lines, line => line.Contains("exceed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validation_reference_vocabulary_assembles_prompt_matching_harness_format()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        File.WriteAllText(
            path,
            "# Test Vocabulary for validation. One term per line, exactly as it should be spelled.\n" +
            "# Comment lines are ignored by the harness (same format as %LOCALAPPDATA%\\murmur\\vocabulary.txt).\n" +
            "Kubernetes\n" +
            "gRPC\n" +
            "Redis cache\n" +
            "WebSocket\n" +
            "OAuth2\n" +
            "DATABASE_URL\n" +
            "Let's Encrypt\n" +
            "microservices\n" +
            "read replica\n" +
            "ingress controller\n" +
            "Priya Raman\n" +
            "Mateusz Kowalczyk\n" +
            "Cloudflare\n" +
            "HTTPS_PROXY\n" +
            "ENABLE_ASYNC_V2\n");

        var result = VocabularyFile.Load(path, new RecordingLog());

        Assert.Equal(15, result.TermCount);
        Assert.Equal(
            "Kubernetes, gRPC, Redis cache, WebSocket, OAuth2, DATABASE_URL, Let's Encrypt, microservices, read replica, ingress controller, Priya Raman, Mateusz Kowalczyk, Cloudflare, HTTPS_PROXY, ENABLE_ASYNC_V2.",
            result.Text);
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
