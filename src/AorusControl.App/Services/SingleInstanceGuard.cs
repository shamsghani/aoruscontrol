namespace AorusControl.App.Services;

/// <summary>
/// Per-session single-instance guard using a Local named mutex plus an AutoReset
/// EventWaitHandle so a second launch can signal the running instance to show its window.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string MutexName = @"Local\AorusControl_SingleInstance_v1";
    public const string ShowEventName = @"Local\AorusControl_ShowWindowEvent_v1";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _waitRegistration;
    private bool _ownsMutex;
    private bool _disposed;

    private SingleInstanceGuard(Mutex mutex, EventWaitHandle showEvent, Action onShowRequested)
    {
        _mutex = mutex;
        _showEvent = showEvent;
        _ownsMutex = true;
        _waitRegistration = ThreadPool.RegisterWaitForSingleObject(
            _showEvent,
            (_, _) => onShowRequested(),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    public static bool TryAcquirePrimary(Action onSecondInstanceRequested, out SingleInstanceGuard? guard)
    {
        ArgumentNullException.ThrowIfNull(onSecondInstanceRequested);
        guard = null;

        var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            try
            {
                using var existing = EventWaitHandle.OpenExisting(ShowEventName);
                _ = existing.Set();
            }
            catch
            {
                // Primary may still be starting or exiting.
            }
            return false;
        }

        var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        guard = new SingleInstanceGuard(mutex, showEvent, onSecondInstanceRequested);
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _waitRegistration?.Unregister(null); } catch { /* ignore */ }
        _waitRegistration = null;

        try { _showEvent?.Dispose(); } catch { /* ignore */ }
        _showEvent = null;

        if (_mutex != null)
        {
            if (_ownsMutex)
            {
                try { _mutex.ReleaseMutex(); } catch { /* ignore */ }
                _ownsMutex = false;
            }
            _mutex.Dispose();
            _mutex = null;
        }
    }
}
