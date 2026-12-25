using Stt.Vocabulary;

namespace Stt.Tests;

public sealed class VocabularyAutoSaverTests
{
    [Fact]
    public void Update_returns_stats_immediately_and_saves_latest_content_after_debounce()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        var log = new RecordingLog();
        var store = new VocabularyStore(path, log);
        var initial = store.Load();
        var scheduler = new ManualVocabularyScheduler();
        var results = new List<VocabularySaveResult>();
        using var saver = new VocabularyAutoSaver(store, initial.Content, log, scheduler);
        saver.SaveCompleted += results.Add;

        var first = saver.Update("# comment\nKubernetes\n");
        var second = saver.Update("# comment\nKubernetes\ngRPC\n");

        Assert.Equal(1, first.TermCount);
        Assert.Equal(2, second.TermCount);
        Assert.Equal("Kubernetes, gRPC.", second.Prompt);
        Assert.False(second.ExceedsSizeWarning);
        Assert.Equal(VocabularyAutoSaver.DefaultDebounce, scheduler.PendingDelay);
        Assert.Equal(2, scheduler.ScheduleCount);
        Assert.True(saver.HasPendingSave);
        Assert.Equal(VocabularyFile.Header, File.ReadAllText(path));

        scheduler.Fire();

        Assert.Equal("# comment\nKubernetes\ngRPC\n", File.ReadAllText(path));
        Assert.False(saver.HasPendingSave);
        Assert.NotNull(saver.LastResult);
        Assert.Equal(VocabularySaveStatus.Saved, saver.LastResult!.Status);
        Assert.Single(results);
        Assert.Equal("Kubernetes, gRPC.", results[0].Content.Prompt);
    }

    [Fact]
    public void Flush_on_close_saves_pending_content_immediately_and_cancels_timer()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        var log = new RecordingLog();
        var store = new VocabularyStore(path, log);
        var initial = store.Load();
        var scheduler = new ManualVocabularyScheduler();
        var saver = new VocabularyAutoSaver(store, initial.Content, log, scheduler);
        saver.Update("# close\nTerm One\n");

        var result = saver.Flush();

        Assert.NotNull(result);
        Assert.Equal(VocabularySaveStatus.Saved, result!.Status);
        Assert.Equal("# close\nTerm One\n", File.ReadAllText(path));
        Assert.Equal(1, scheduler.CancelCount);
        Assert.Null(scheduler.Pending);
        Assert.False(saver.HasPendingSave);
        Assert.Null(saver.Flush());
        saver.Dispose();
    }

    [Fact]
    public void Failed_write_keeps_pending_changes_for_retry_and_close_flush()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        var log = new RecordingLog();
        var store = new VocabularyStore(path, log);
        var initial = store.Load();
        var scheduler = new ManualVocabularyScheduler();
        using var saver = new VocabularyAutoSaver(store, initial.Content, log, scheduler);
        saver.Update("# retry\nTerm One\n");

        VocabularySaveResult? failed;
        using (var lockStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            failed = saver.Flush();
        }

        Assert.NotNull(failed);
        Assert.Equal(VocabularySaveStatus.WriteFailed, failed!.Status);
        Assert.True(saver.HasPendingSave);
        Assert.Equal(VocabularySaveStatus.WriteFailed, saver.LastResult!.Status);

        var retried = saver.Flush();

        Assert.NotNull(retried);
        Assert.Equal(VocabularySaveStatus.Saved, retried!.Status);
        Assert.Equal("# retry\nTerm One\n", File.ReadAllText(path));
        Assert.False(saver.HasPendingSave);
    }

    [Fact]
    public void Dispose_flushes_pending_changes_and_stops_future_saves()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "vocabulary.txt");
        var log = new RecordingLog();
        var store = new VocabularyStore(path, log);
        var initial = store.Load();
        var scheduler = new ManualVocabularyScheduler();
        var saver = new VocabularyAutoSaver(store, initial.Content, log, scheduler);
        saver.Update("# dispose\nTerm One\n");

        saver.Dispose();

        Assert.Equal("# dispose\nTerm One\n", File.ReadAllText(path));
        Assert.Null(scheduler.Pending);
        Assert.Throws<ObjectDisposedException>(() => saver.Update("Term Two\n"));
    }
}

internal sealed class ManualVocabularyScheduler : IVocabularySaveScheduler
{
    public TimeSpan? PendingDelay { get; private set; }
    public Action? Pending { get; private set; }
    public int ScheduleCount { get; private set; }
    public int CancelCount { get; private set; }

    public void Schedule(TimeSpan delay, Action save)
    {
        ScheduleCount++;
        PendingDelay = delay;
        Pending = save;
    }

    public void Cancel()
    {
        CancelCount++;
        Pending = null;
        PendingDelay = null;
    }

    public void Fire()
    {
        var action = Pending;
        Pending = null;
        PendingDelay = null;
        action?.Invoke();
    }
}
