using Stt.Logging;

namespace Stt.Vocabulary;

public interface IVocabularySaveScheduler
{
    /// <summary>Schedules a save after delay, replacing any previously scheduled callback.</summary>
    void Schedule(TimeSpan delay, Action save);

    /// <summary>Cancels any scheduled callback.</summary>
    void Cancel();
}

/// <summary>
/// Debounced Vocabulary auto-save seam (~500 ms idle) with an explicit Flush for close.
/// Stats update immediately; failed writes stay pending for Retry/flush.
/// </summary>
public sealed class VocabularyAutoSaver : IDisposable
{
    public static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(500);

    private readonly VocabularyStore _store;
    private readonly IAppLog _log;
    private readonly IVocabularySaveScheduler _scheduler;
    private readonly TimeSpan _debounce;
    private readonly object _gate = new();
    private VocabularyContent _current;
    private string? _pendingContent;
    private VocabularySaveResult? _lastResult;
    private bool _disposed;

    public VocabularyAutoSaver(
        VocabularyStore store,
        VocabularyContent initialContent,
        IAppLog log,
        IVocabularySaveScheduler? scheduler = null,
        TimeSpan? debounce = null)
    {
        _store = store;
        _current = initialContent;
        _log = log;
        _scheduler = scheduler ?? new TimerVocabularySaveScheduler();
        _debounce = debounce ?? DefaultDebounce;
    }

    public TimeSpan Debounce => _debounce;

    public VocabularyContent Current
    {
        get
        {
            lock (_gate)
                return _current;
        }
    }

    public VocabularySaveResult? LastResult
    {
        get
        {
            lock (_gate)
                return _lastResult;
        }
    }

    public bool HasPendingSave
    {
        get
        {
            lock (_gate)
                return _pendingContent is not null;
        }
    }

    public event Action<VocabularySaveResult>? SaveCompleted;

    public VocabularyContent Update(string content)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var analyzed = VocabularyFile.Analyze(content);
            _current = analyzed;
            _pendingContent = content;
            _scheduler.Schedule(_debounce, OnDebounceElapsed);
            return analyzed;
        }
    }

    public VocabularySaveResult? Flush()
    {
        VocabularySaveResult? result;
        lock (_gate)
        {
            _scheduler.Cancel();
            result = SavePendingLocked();
        }

        if (result is not null)
            SaveCompleted?.Invoke(result);
        return result;
    }

    public void Dispose()
    {
        VocabularySaveResult? result;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _scheduler.Cancel();
            result = SavePendingLocked();
        }

        if (result is not null)
            SaveCompleted?.Invoke(result);

        if (_scheduler is IDisposable disposableScheduler)
            disposableScheduler.Dispose();
    }

    private void OnDebounceElapsed()
    {
        VocabularySaveResult? result;
        lock (_gate)
        {
            if (_disposed)
                return;

            result = SavePendingLocked();
        }

        if (result is not null)
            SaveCompleted?.Invoke(result);
    }

    private VocabularySaveResult? SavePendingLocked()
    {
        if (_pendingContent is null)
            return null;

        var result = _store.Save(_pendingContent);
        _lastResult = result;
        if (result.Saved)
            _pendingContent = null;

        _log.Info($"vocabulary: autosave {(result.Saved ? "saved" : "failed")}");
        return result;
    }
}

internal sealed class TimerVocabularySaveScheduler : IVocabularySaveScheduler, IDisposable
{
    private readonly object _gate = new();
    private System.Threading.Timer? _timer;

    public void Schedule(TimeSpan delay, Action save)
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = new System.Threading.Timer(_ => save(), null, delay, Timeout.InfiniteTimeSpan);
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    public void Dispose() => Cancel();
}
