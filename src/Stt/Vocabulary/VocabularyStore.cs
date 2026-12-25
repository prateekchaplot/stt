using System.Text;
using Stt.Io;
using Stt.Logging;

namespace Stt.Vocabulary;

public enum VocabularyLoadStatus
{
    Loaded,
    Seeded,
    Failed,
}

public sealed record VocabularyLoadResult(
    VocabularyLoadStatus Status,
    VocabularyContent Content,
    Exception? Error = null)
{
    public bool Succeeded => Status != VocabularyLoadStatus.Failed;
}

public enum VocabularySaveStatus
{
    Saved,
    WriteFailed,
}

public sealed record VocabularySaveResult(
    VocabularySaveStatus Status,
    VocabularyContent Content,
    Exception? Error = null)
{
    public bool Saved => Status == VocabularySaveStatus.Saved;
}

/// <summary>
/// File-backed app-owned Vocabulary persistence. The Settings Window is the only
/// supported editing path; external edits are overwritten on the next save.
/// </summary>
public sealed class VocabularyStore
{
    private readonly string _path;
    private readonly IAppLog _log;
    private readonly object _gate = new();

    public VocabularyStore(string path, IAppLog log)
    {
        _path = path;
        _log = log;
    }

    public string VocabularyPath => _path;

    public VocabularyLoadResult Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path))
            {
                try
                {
                    AtomicFile.WriteAllText(_path, VocabularyFile.Header);
                    _log.Info("vocabulary: wrote header template");
                }
                catch (Exception ex)
                {
                    _log.Error("vocabulary: failed to seed vocabulary file", ex);
                    return new VocabularyLoadResult(
                        VocabularyLoadStatus.Failed,
                        VocabularyFile.Analyze(string.Empty),
                        ex);
                }

                return new VocabularyLoadResult(
                    VocabularyLoadStatus.Seeded,
                    VocabularyFile.Analyze(VocabularyFile.Header));
            }

            string content;
            try
            {
                content = File.ReadAllText(_path, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                _log.Error("vocabulary: failed to read vocabulary file", ex);
                return new VocabularyLoadResult(
                    VocabularyLoadStatus.Failed,
                    VocabularyFile.Analyze(string.Empty),
                    ex);
            }

            var analyzed = VocabularyFile.Analyze(content);
            LogContent("loaded", analyzed);
            return new VocabularyLoadResult(VocabularyLoadStatus.Loaded, analyzed);
        }
    }

    public VocabularySaveResult Save(string content)
    {
        content ??= string.Empty;
        lock (_gate)
        {
            var analyzed = VocabularyFile.Analyze(content);
            try
            {
                AtomicFile.WriteAllText(_path, content);
            }
            catch (Exception ex)
            {
                _log.Error("vocabulary: failed to write vocabulary file", ex);
                return new VocabularySaveResult(VocabularySaveStatus.WriteFailed, analyzed, ex);
            }

            LogContent("saved", analyzed);
            return new VocabularySaveResult(VocabularySaveStatus.Saved, analyzed);
        }
    }

    private void LogContent(string action, VocabularyContent content)
    {
        _log.Info(
            $"vocabulary: {action} terms={content.TermCount} chars={content.CharacterCount} " +
            $"prompt={(content.Prompt is null ? "off" : "on")}");
        if (content.ExceedsSizeWarning)
        {
            _log.Info(
                $"vocabulary: warning: file exceeds {VocabularyFile.SizeWarningThreshold} chars " +
                $"(rough token-size proxy; engine may truncate prompt); " +
                $"terms={content.TermCount} chars={content.CharacterCount}");
        }
    }
}
