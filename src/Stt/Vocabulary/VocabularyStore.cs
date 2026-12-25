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
            var seed = VocabularyFile.SeedIfMissing(_path, _log, out var seedError);
            if (seed == VocabularyFile.VocabularySeedOutcome.Failed)
            {
                return new VocabularyLoadResult(
                    VocabularyLoadStatus.Failed,
                    VocabularyFile.Analyze(string.Empty),
                    seedError);
            }

            if (!VocabularyFile.TryReadContent(_path, _log, out var content, out var readError))
            {
                return new VocabularyLoadResult(
                    VocabularyLoadStatus.Failed,
                    VocabularyFile.Analyze(string.Empty),
                    readError);
            }

            var analyzed = VocabularyFile.Analyze(content);
            if (seed == VocabularyFile.VocabularySeedOutcome.Seeded)
                return new VocabularyLoadResult(VocabularyLoadStatus.Seeded, analyzed);

            VocabularyFile.LogContent("loaded", analyzed, _log);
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

            VocabularyFile.LogContent("saved", analyzed, _log);
            return new VocabularySaveResult(VocabularySaveStatus.Saved, analyzed);
        }
    }
}
