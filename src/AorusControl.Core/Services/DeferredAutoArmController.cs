using AorusControl.Core.Services;

namespace AorusControl.Core.Services;

public enum DeferredAutoArmState
{
    Disabled,
    BlockedByBootLoop,
    WaitingForSensors,
    Armed,
    TimedOut,
    CancelledByUser,
    Failed
}

public sealed record DeferredAutoArmStep(
    DeferredAutoArmState State,
    bool ShouldArmNow,
    int ValidTicks,
    double ElapsedSec,
    string StatusText);

/// <summary>
/// Pure state machine for opt-in deferred governor auto-arming at launch.
/// Waits for consecutive valid EC sensor ticks within a bounded timeout and
/// respects the boot-loop breaker if repeated auto-armed boots ended uncleanly.
/// </summary>
public sealed class DeferredAutoArmController
{
    private readonly int _requiredValidTicks;
    private readonly double _timeoutSec;
    private DateTime? _startedUtc;
    private DateTime? _armedAtUtc;
    private int _validTicks;
    private string? _failureReason;

    public DeferredAutoArmState State { get; private set; }
    public bool Enabled { get; private set; }
    public bool IsAdmin { get; private set; }
    public bool BootLoopBreakerTripped { get; private set; }
    public int RequiredValidTicks => _requiredValidTicks;
    public double TimeoutSec => _timeoutSec;
    public string StatusText { get; private set; }

    public DeferredAutoArmController(
        bool enabled,
        bool isAdmin,
        bool bootLoopBreakerTripped,
        int requiredValidTicks = 3,
        double timeoutSec = 60.0)
    {
        Enabled = enabled;
        IsAdmin = isAdmin;
        BootLoopBreakerTripped = bootLoopBreakerTripped;
        _requiredValidTicks = Math.Max(1, requiredValidTicks);
        _timeoutSec = Math.Max(5.0, timeoutSec);

        if (!enabled)
        {
            State = DeferredAutoArmState.Disabled;
            StatusText = "Auto-arm OFF (manual arm required each launch).";
        }
        else if (!isAdmin)
        {
            State = DeferredAutoArmState.Disabled;
            StatusText = "Auto-arm paused (Administrator required).";
        }
        else if (bootLoopBreakerTripped)
        {
            State = DeferredAutoArmState.BlockedByBootLoop;
            StatusText = "BLOCKED by boot-loop breaker (>=2 unclean auto-armed boots). Manual arm or Reset Breaker required.";
        }
        else
        {
            State = DeferredAutoArmState.WaitingForSensors;
            StatusText = $"Waiting for {_requiredValidTicks} valid EC ticks (timeout {_timeoutSec:F0}s)...";
        }
    }

    public DeferredAutoArmStep EvaluateTick(
        DateTime nowUtc,
        bool ecAvailable,
        int? cpuTempC,
        int? gpuTempC,
        bool gpuSleeping)
    {
        if (State != DeferredAutoArmState.WaitingForSensors)
        {
            double elapsedStatic = _startedUtc.HasValue ? Math.Max(0, (nowUtc - _startedUtc.Value).TotalSeconds) : 0;
            return new DeferredAutoArmStep(State, ShouldArmNow: false, _validTicks, elapsedStatic, StatusText);
        }

        _startedUtc ??= nowUtc;
        double elapsed = Math.Max(0, (nowUtc - _startedUtc.Value).TotalSeconds);

        bool validCpu = cpuTempC.HasValue && TelemetrySanity.SanitizeTempC(cpuTempC.Value).HasValue;
        bool validGpu = gpuSleeping || (gpuTempC.HasValue && TelemetrySanity.SanitizeTempC(gpuTempC.Value).HasValue);
        bool tickValid = ecAvailable && validCpu && validGpu;

        if (tickValid)
            _validTicks++;
        else
            _validTicks = 0;

        if (_validTicks >= _requiredValidTicks)
        {
            StatusText = $"Sensor readiness confirmed ({_validTicks}/{_requiredValidTicks} ticks) — arming...";
            return new DeferredAutoArmStep(State, ShouldArmNow: true, _validTicks, elapsed, StatusText);
        }

        if (elapsed >= _timeoutSec)
        {
            State = DeferredAutoArmState.TimedOut;
            StatusText = $"Auto-arm timed out after {elapsed:F0}s without {_requiredValidTicks} valid EC ticks.";
            return new DeferredAutoArmStep(State, ShouldArmNow: false, _validTicks, elapsed, StatusText);
        }

        StatusText = $"Waiting for valid EC sensors ({_validTicks}/{_requiredValidTicks} ticks · {elapsed:F0}/{_timeoutSec:F0}s)...";
        return new DeferredAutoArmStep(State, ShouldArmNow: false, _validTicks, elapsed, StatusText);
    }

    public void MarkArmed(DateTime nowUtc)
    {
        State = DeferredAutoArmState.Armed;
        _armedAtUtc = nowUtc;
        _failureReason = null;
        StatusText = "Auto-armed cleanly after sensor readiness check.";
    }

    public void MarkFailed(string reason)
    {
        State = DeferredAutoArmState.Failed;
        _failureReason = reason;
        StatusText = $"Auto-arm failed: {_failureReason}";
    }

    public void CancelByUser()
    {
        if (State == DeferredAutoArmState.WaitingForSensors)
        {
            State = DeferredAutoArmState.CancelledByUser;
            StatusText = "Auto-arm cancelled by user.";
        }
    }

    public void ResetBreaker()
    {
        BootLoopBreakerTripped = false;
        if (State == DeferredAutoArmState.BlockedByBootLoop)
        {
            State = Enabled && IsAdmin ? DeferredAutoArmState.Disabled : DeferredAutoArmState.Disabled;
            StatusText = "Boot-loop breaker reset — will auto-arm on next launch (or arm manually now).";
        }
    }

    public bool ShouldClearBootLoopCounter(DateTime nowUtc, bool currentlyArmed, bool hasFault, double healthyHoldSec = 120.0)
    {
        if (State != DeferredAutoArmState.Armed || !currentlyArmed || hasFault || !_armedAtUtc.HasValue)
            return false;
        return (nowUtc - _armedAtUtc.Value).TotalSeconds >= healthyHoldSec;
    }
}
