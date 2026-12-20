namespace AorusControl.Core.Services;

public enum EcMutexAcquireOutcome
{
    Acquired,
    AcquiredAfterAbandon,
    TimedOutProceeding,
    NoMutex
}

/// <summary>
/// Cross-process WMI/EC write mutex shared between HardwareReconciler and aorus-watchdog.exe.
/// - Logs loudly if the Global\ mutex cannot be created/opened and Local\ fallback is used.
/// - Handles AbandonedMutexException cleanly.
/// - Provides a bounded watchdog restore wait (~2 s) so a hung writer never blocks emergency recovery.
/// </summary>
public sealed class EcWriteMutex : IDisposable
{
    public const string DefaultGlobalMutexName = @"Global\AorusControl_WmiEcWriteLock";
    public const int DefaultWriterWaitMs = 5000;
    public const int DefaultWatchdogWaitMs = 2000;

    private readonly Mutex? _mutex;
    private bool _disposed;

    public string RequestedMutexName { get; }
    public string EffectiveMutexName { get; }
    public bool UsingLocalFallback { get; }

    public EcWriteMutex(string mutexName = DefaultGlobalMutexName, Action<string>? log = null)
    {
        RequestedMutexName = string.IsNullOrWhiteSpace(mutexName) ? DefaultGlobalMutexName : mutexName;
        EffectiveMutexName = RequestedMutexName;

        try
        {
            _mutex = new Mutex(false, RequestedMutexName);
        }
        catch (UnauthorizedAccessException ex)
        {
            if (RequestedMutexName.StartsWith(@"Global\", StringComparison.OrdinalIgnoreCase))
            {
                string localName = @"Local\" + RequestedMutexName[@"Global\".Length..];
                UsingLocalFallback = true;
                EffectiveMutexName = localName;
                log?.Invoke(FormatLocalFallbackWarning(RequestedMutexName, localName, ex.Message));
                try
                {
                    _mutex = new Mutex(false, localName);
                }
                catch (Exception inner)
                {
                    log?.Invoke($"[ERROR][EC_MUTEX] Local fallback mutex '{localName}' also failed ({inner.Message}); proceeding without OS mutex serialization.");
                    _mutex = null;
                }
            }
            else
            {
                log?.Invoke($"[ERROR][EC_MUTEX] Failed to create/open mutex '{RequestedMutexName}' ({ex.Message}); proceeding without OS mutex serialization.");
                _mutex = null;
            }
        }
        catch (Exception ex)
        {
            log?.Invoke($"[ERROR][EC_MUTEX] Failed to create/open mutex '{RequestedMutexName}' ({ex.Message}); proceeding without OS mutex serialization.");
            _mutex = null;
        }
    }

    public static string FormatLocalFallbackWarning(string globalName, string localName, string detail) =>
        $"[WARNING][EC_MUTEX] Failed to create/open Global mutex '{globalName}' ({detail}); falling back to Local mutex '{localName}' — cross-session serialization is degraded!";

    public (EcMutexAcquireOutcome Outcome, bool MustRelease) AcquireForWrite(int timeoutMs = DefaultWriterWaitMs, Action<string>? log = null)
    {
        if (_mutex == null)
            return (EcMutexAcquireOutcome.NoMutex, false);

        try
        {
            if (_mutex.WaitOne(timeoutMs))
                return (EcMutexAcquireOutcome.Acquired, true);
        }
        catch (AbandonedMutexException)
        {
            log?.Invoke($"[WARNING][EC_MUTEX] Acquired ABANDONED EC mutex '{EffectiveMutexName}' (previous writer crashed or exited uncleanly).");
            return (EcMutexAcquireOutcome.AcquiredAfterAbandon, true);
        }

        throw new TimeoutException($"Timed out acquiring EC write mutex '{EffectiveMutexName}' after {timeoutMs} ms.");
    }

    public (EcMutexAcquireOutcome Outcome, bool MustRelease) AcquireForWatchdogRestore(int timeoutMs = DefaultWatchdogWaitMs, Action<string>? log = null)
    {
        if (_mutex == null)
            return (EcMutexAcquireOutcome.NoMutex, false);

        int boundedMs = Math.Clamp(timeoutMs, 1, 10000);
        try
        {
            if (_mutex.WaitOne(boundedMs))
                return (EcMutexAcquireOutcome.Acquired, true);

            log?.Invoke($"[WATCHDOG][EC_MUTEX] EC write mutex '{EffectiveMutexName}' still held after {boundedMs}ms (hung writer); proceeding with emergency failsafe restore anyway!");
            return (EcMutexAcquireOutcome.TimedOutProceeding, false);
        }
        catch (AbandonedMutexException)
        {
            log?.Invoke($"[WATCHDOG][EC_MUTEX] Acquired ABANDONED EC mutex '{EffectiveMutexName}' (previous writer exited uncleanly); proceeding with failsafe restore.");
            return (EcMutexAcquireOutcome.AcquiredAfterAbandon, true);
        }
    }

    public void ReleaseSafe(bool mustRelease)
    {
        if (!mustRelease || _mutex == null)
            return;

        try
        {
            _mutex.ReleaseMutex();
        }
        catch
        {
            // Best-effort release
        }
    }

    public static T RunWithBoundedRestoreLock<T>(
        string mutexName,
        int timeoutMs,
        Action<string>? log,
        Func<EcMutexAcquireOutcome, T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        using var ecMutex = new EcWriteMutex(mutexName, log);
        var (outcome, mustRelease) = ecMutex.AcquireForWatchdogRestore(timeoutMs, log);
        try
        {
            return action(outcome);
        }
        finally
        {
            ecMutex.ReleaseSafe(mustRelease);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _mutex?.Dispose();
    }
}
