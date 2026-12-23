using System.Diagnostics;

namespace Stt.SingleInstance;

/// <summary>
/// Named-mutex single-instance guard. The primary instance creates a named auto-reset event;
/// a second launch cannot acquire the mutex, signals that event so the primary flashes its tray
/// icon, and exits immediately.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string DefaultMutexName = @"Local\SttLocalDictation.Instance";
    public const string DefaultFlashEventName = @"Local\SttLocalDictation.Flash";

    private readonly Mutex? _mutex;
    private readonly EventWaitHandle? _flashEvent;
    private readonly object _listenGate = new();
    private RegisteredWaitHandle? _registeredWait;
    private int _disposed;

    public bool IsPrimary { get; }

    public event Action? FlashRequested;

    private SingleInstanceGuard(bool isPrimary, Mutex? mutex, EventWaitHandle? flashEvent)
    {
        IsPrimary = isPrimary;
        _mutex = mutex;
        _flashEvent = flashEvent;
    }

    public static SingleInstanceGuard Acquire(
        string mutexName = DefaultMutexName,
        string flashEventName = DefaultFlashEventName)
    {
        var mutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return new SingleInstanceGuard(false, null, null);
        }

        EventWaitHandle? flashEvent = null;
        try
        {
            // Auto-reset: a signal that arrives before StartListening stays pending until consumed.
            flashEvent = new EventWaitHandle(false, EventResetMode.AutoReset, flashEventName);
            return new SingleInstanceGuard(true, mutex, flashEvent);
        }
        catch
        {
            flashEvent?.Dispose();
            try
            {
                mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }

            mutex.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Starts delivering FlashRequested callbacks. Call after subscribing; any signal that
    /// arrived earlier is delivered as soon as listening begins.
    /// </summary>
    public void StartListening()
    {
        if (!IsPrimary || _flashEvent is null)
            return;

        lock (_listenGate)
        {
            if (_disposed != 0 || _registeredWait is not null)
                return;

            _registeredWait = ThreadPool.RegisterWaitForSingleObject(
                _flashEvent,
                (_, timedOut) =>
                {
                    if (!timedOut)
                        FlashRequested?.Invoke();
                },
                state: null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }
    }

    public static bool SignalPrimary(string flashEventName = DefaultFlashEventName, int timeoutMs = 1500)
    {
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                using var flashEvent = EventWaitHandle.OpenExisting(flashEventName);
                flashEvent.Set();
                return true;
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                if (stopwatch.ElapsedMilliseconds >= timeoutMs)
                    return false;
                Thread.Sleep(50);
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        if (!IsPrimary)
            return;

        RegisteredWaitHandle? wait;
        lock (_listenGate)
        {
            wait = _registeredWait;
            _registeredWait = null;
        }

        wait?.Unregister(null);
        _flashEvent?.Dispose();

        if (_mutex is not null)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }

            _mutex.Dispose();
        }
    }
}
