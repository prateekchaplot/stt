using Stt.SingleInstance;

namespace Stt.Tests;

public sealed class SingleInstanceTests
{
    private static (string MutexName, string EventName) UniqueNames() =>
        ($@"Local\SttTest-{Guid.NewGuid():N}", $@"Local\SttTestFlash-{Guid.NewGuid():N}");

    [Fact]
    public void Default_synchronization_names_use_murmur_identity()
    {
        Assert.Equal(@"Local\Murmur.Instance", SingleInstanceGuard.DefaultMutexName);
        Assert.Equal(@"Local\Murmur.Flash", SingleInstanceGuard.DefaultFlashEventName);
    }

    [Fact]
    public void First_instance_is_primary_and_second_instance_is_not()
    {
        var (mutex, evt) = UniqueNames();
        using var primary = SingleInstanceGuard.Acquire(mutex, evt);
        using var secondary = SingleInstanceGuard.Acquire(mutex, evt);

        Assert.True(primary.IsPrimary);
        Assert.False(secondary.IsPrimary);
    }

    [Fact]
    public void Second_launch_signals_primary_to_flash_and_primary_receives_each_signal()
    {
        var (mutex, evt) = UniqueNames();
        using var primary = SingleInstanceGuard.Acquire(mutex, evt);
        using var secondary = SingleInstanceGuard.Acquire(mutex, evt);
        using var firstSignal = new ManualResetEventSlim(false);
        var count = 0;
        primary.FlashRequested += () =>
        {
            Interlocked.Increment(ref count);
            firstSignal.Set();
        };
        primary.StartListening();

        var signaled = SingleInstanceGuard.SignalPrimary(evt, timeoutMs: 1000);

        Assert.True(signaled);
        Assert.True(firstSignal.Wait(TimeSpan.FromSeconds(3)));
        Assert.Equal(1, count);

        Assert.True(SingleInstanceGuard.SignalPrimary(evt, timeoutMs: 1000));
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (Volatile.Read(ref count) < 2 && DateTime.UtcNow < deadline)
            Thread.Sleep(20);
        Assert.Equal(2, count);
    }

    [Fact]
    public void Flash_signal_arriving_before_listening_starts_is_delivered_once_listening_begins()
    {
        var (mutex, evt) = UniqueNames();
        using var primary = SingleInstanceGuard.Acquire(mutex, evt);
        using var secondary = SingleInstanceGuard.Acquire(mutex, evt);

        Assert.True(SingleInstanceGuard.SignalPrimary(evt, timeoutMs: 1000));

        using var delivered = new ManualResetEventSlim(false);
        primary.FlashRequested += () => delivered.Set();
        primary.StartListening();

        Assert.True(delivered.Wait(TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public void Primary_released_allows_next_launch_to_become_primary()
    {
        var (mutex, evt) = UniqueNames();
        var first = SingleInstanceGuard.Acquire(mutex, evt);
        Assert.True(first.IsPrimary);
        first.Dispose();

        using var second = SingleInstanceGuard.Acquire(mutex, evt);
        Assert.True(second.IsPrimary);
    }

    [Fact]
    public void Signal_without_running_primary_returns_false_after_timeout()
    {
        var (_, evt) = UniqueNames();

        var signaled = SingleInstanceGuard.SignalPrimary(evt, timeoutMs: 150);

        Assert.False(signaled);
    }

    [Fact]
    public void Disposing_non_primary_guard_does_not_release_primary()
    {
        var (mutex, evt) = UniqueNames();
        using var primary = SingleInstanceGuard.Acquire(mutex, evt);
        var secondary = SingleInstanceGuard.Acquire(mutex, evt);
        secondary.Dispose();

        using var third = SingleInstanceGuard.Acquire(mutex, evt);

        Assert.True(primary.IsPrimary);
        Assert.False(third.IsPrimary);
    }
}
