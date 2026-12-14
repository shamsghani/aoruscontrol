namespace AorusControl.Core.Services;

public enum PowerEventKind
{
    Poll,
    PowerStatusChange,
    AcDcChange,
    WakeResume,
    Manual
}

public sealed record PowerEventDecision(bool ShouldApply, bool ShouldProbe, string Disposition);

/// <summary>
/// Filters redundant WM_POWERBROADCAST(0xA) status ticks when AC/DC has not changed and
/// coalesces bursts of Modern Standby S0 wake notifications into one re-apply + one probe.
/// </summary>
public sealed class PowerEventDebouncer
{
    private readonly int _acDcCoalesceMs;
    private readonly int _wakeCoalesceMs;

    private bool? _lastAppliedOnAc;
    private DateTime _lastApplyUtc = DateTime.MinValue;
    private DateTime _lastWakeBurstStartUtc = DateTime.MinValue;

    public PowerEventDebouncer(int acDcCoalesceMs = 1500, int wakeCoalesceMs = 2500)
    {
        _acDcCoalesceMs = Math.Max(0, acDcCoalesceMs);
        _wakeCoalesceMs = Math.Max(0, wakeCoalesceMs);
    }

    public bool? LastAppliedOnAc => _lastAppliedOnAc;

    public void Reset()
    {
        _lastAppliedOnAc = null;
        _lastApplyUtc = DateTime.MinValue;
        _lastWakeBurstStartUtc = DateTime.MinValue;
    }

    public void RecordApplied(bool onAc, DateTime utcNow)
    {
        _lastAppliedOnAc = onAc;
        _lastApplyUtc = utcNow;
    }

    public PowerEventDecision Evaluate(PowerEventKind kind, bool currentOnAc, DateTime utcNow)
    {
        switch (kind)
        {
            case PowerEventKind.Manual:
                return new PowerEventDecision(true, true, "Manual apply");

            case PowerEventKind.Poll:
                if (!_lastAppliedOnAc.HasValue || _lastAppliedOnAc.Value != currentOnAc)
                    return new PowerEventDecision(true, true, "Poll detected AC/DC change");
                return new PowerEventDecision(false, false, "Poll steady");

            case PowerEventKind.PowerStatusChange:
                if (_lastAppliedOnAc.HasValue && _lastAppliedOnAc.Value == currentOnAc)
                    return new PowerEventDecision(false, false, "Ignored 0xA: AC/DC unchanged");

                if (_lastApplyUtc != DateTime.MinValue &&
                    _lastAppliedOnAc == currentOnAc &&
                    (utcNow - _lastApplyUtc).TotalMilliseconds < _acDcCoalesceMs)
                    return new PowerEventDecision(false, false, "Coalesced duplicate 0xA status change");

                return new PowerEventDecision(true, true, "0xA AC/DC changed");

            case PowerEventKind.AcDcChange:
                if (_lastAppliedOnAc.HasValue &&
                    _lastAppliedOnAc.Value == currentOnAc &&
                    _lastApplyUtc != DateTime.MinValue &&
                    (utcNow - _lastApplyUtc).TotalMilliseconds < _acDcCoalesceMs)
                    return new PowerEventDecision(false, false, "Coalesced duplicate AC/DC change");

                return new PowerEventDecision(true, true, "AC/DC changed");

            case PowerEventKind.WakeResume:
                if (_lastAppliedOnAc.HasValue && _lastAppliedOnAc.Value != currentOnAc)
                {
                    _lastWakeBurstStartUtc = utcNow;
                    return new PowerEventDecision(true, true, "Wake + AC/DC changed");
                }

                if (_lastWakeBurstStartUtc != DateTime.MinValue &&
                    (utcNow - _lastWakeBurstStartUtc).TotalMilliseconds < _wakeCoalesceMs)
                    return new PowerEventDecision(false, false, "Coalesced duplicate wake signal");

                _lastWakeBurstStartUtc = utcNow;
                return new PowerEventDecision(true, true, "Wake resume re-apply");

            default:
                return new PowerEventDecision(false, false, "Unknown event");
        }
    }
}
