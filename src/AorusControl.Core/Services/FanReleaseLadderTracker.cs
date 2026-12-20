using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public enum FanReleaseLadderRung
{
    None = 0,
    Rung2 = 1,
    Rung1 = 2,
    WarningMax = 3
}

/// <summary>
/// Configurable staged fan release ladder (229 -> Rung1 -> Rung2 -> firmware) with a
/// non-rising slope guard and 180 s re-trigger anti-oscillation hold.
/// Rung duties are plain fixed duties (not tied to EC curve entries).
/// </summary>
public sealed class FanReleaseLadderTracker
{
    private DateTime? _rungHoldSinceUtc;
    private DateTime? _antiOscClearSinceUtc;

    public FanReleaseLadderRung CurrentRung { get; private set; } = FanReleaseLadderRung.None;
    public int? ActiveFixedDuty { get; private set; }
    public bool AntiOscillationHoldActive { get; private set; }
    public DateTime? LastStepDownUtc { get; private set; }

    public string StatusSummary => CurrentRung switch
    {
        FanReleaseLadderRung.Rung1 => AntiOscillationHoldActive
            ? $"Ladder({ActiveFixedDuty}, anti-osc hold)"
            : $"Ladder({ActiveFixedDuty})",
        FanReleaseLadderRung.Rung2 => $"Ladder({ActiveFixedDuty})",
        FanReleaseLadderRung.WarningMax => "WarningMax(229)",
        _ => "Idle"
    };

    public void Reset()
    {
        CurrentRung = FanReleaseLadderRung.None;
        ActiveFixedDuty = null;
        AntiOscillationHoldActive = false;
        LastStepDownUtc = null;
        _rungHoldSinceUtc = null;
        _antiOscClearSinceUtc = null;
    }

    /// <summary>
    /// Clears hold timers on sleep/wake without forgetting the active rung duty.
    /// </summary>
    public void ResetTimersOnResume()
    {
        _rungHoldSinceUtc = null;
        _antiOscClearSinceUtc = null;
    }

    public int? Evaluate(
        DateTime nowUtc,
        GovernorEvaluation govEval,
        bool governorActionsArmed,
        bool externalTurboPreExisting,
        double? gpuPowerW,
        FanReleaseLadderSettings settings,
        GovernorConfig govConfig)
    {
        ArgumentNullException.ThrowIfNull(govEval);
        ArgumentNullException.ThrowIfNull(govConfig);

        FanReleaseLadderSettings safe = (settings ?? new FanReleaseLadderSettings()).Sanitize();
        if (!safe.Enabled || !governorActionsArmed || externalTurboPreExisting || govEval.State == GovernorState.SensorFault)
        {
            Reset();
            return null;
        }

        if (govEval.State is GovernorState.Warning or GovernorState.Clamp)
        {
            if (CurrentRung != FanReleaseLadderRung.WarningMax &&
                LastStepDownUtc.HasValue &&
                (nowUtc - LastStepDownUtc.Value).TotalSeconds <= safe.RetriggerWindowSec)
            {
                AntiOscillationHoldActive = true;
            }

            CurrentRung = FanReleaseLadderRung.WarningMax;
            ActiveFixedDuty = null;
            _rungHoldSinceUtc = null;
            _antiOscClearSinceUtc = null;
            return null;
        }

        // GovernorState.Normal
        if (CurrentRung == FanReleaseLadderRung.WarningMax)
        {
            CurrentRung = FanReleaseLadderRung.Rung1;
            LastStepDownUtc = nowUtc;
            _rungHoldSinceUtc = null;
            _antiOscClearSinceUtc = null;
            ActiveFixedDuty = safe.Rung1FixedDuty;
            return ActiveFixedDuty;
        }

        if (CurrentRung == FanReleaseLadderRung.None)
        {
            ActiveFixedDuty = null;
            return null;
        }

        double? cpuFilt = govEval.Cpu.FilteredTempC ?? govEval.Cpu.RawTempC;
        double? gpuFilt = govEval.Gpu.FilteredTempC ?? govEval.Gpu.RawTempC;
        double? cpuSlope = govEval.Cpu.SlopeCPerSec;
        double? gpuSlope = govEval.Gpu.SlopeCPerSec;

        if (CurrentRung == FanReleaseLadderRung.Rung1 && AntiOscillationHoldActive)
        {
            bool coolClear = (!cpuFilt.HasValue || cpuFilt.Value <= safe.RetriggerClearCpuC) &&
                             (!gpuFilt.HasValue || gpuFilt.Value <= safe.RetriggerClearGpuC);
            bool lowLoadClear = gpuPowerW.HasValue && gpuPowerW.Value < safe.RetriggerClearGpuPowerW;

            if (coolClear || lowLoadClear)
            {
                _antiOscClearSinceUtc ??= nowUtc;
                if ((nowUtc - _antiOscClearSinceUtc.Value).TotalSeconds >= safe.RetriggerClearHoldSec)
                {
                    AntiOscillationHoldActive = false;
                    _antiOscClearSinceUtc = null;
                    _rungHoldSinceUtc = null;
                }
            }
            else
            {
                _antiOscClearSinceUtc = null;
            }

            ActiveFixedDuty = safe.Rung1FixedDuty;
            return ActiveFixedDuty;
        }

        bool belowStep = (!cpuFilt.HasValue || cpuFilt.Value < govConfig.CpuStepDownC) &&
                         (!gpuFilt.HasValue || gpuFilt.Value < govConfig.GpuStepDownC);
        bool notRising = (!cpuSlope.HasValue || cpuSlope.Value <= safe.MaxStepDownSlopeCPerSec) &&
                         (!gpuSlope.HasValue || gpuSlope.Value <= safe.MaxStepDownSlopeCPerSec);

        if (belowStep && notRising)
        {
            _rungHoldSinceUtc ??= nowUtc;
            if ((nowUtc - _rungHoldSinceUtc.Value).TotalSeconds >= safe.RungHoldSec)
            {
                _rungHoldSinceUtc = null;
                LastStepDownUtc = nowUtc;
                if (CurrentRung == FanReleaseLadderRung.Rung1)
                {
                    CurrentRung = FanReleaseLadderRung.Rung2;
                    ActiveFixedDuty = safe.Rung2FixedDuty;
                }
                else
                {
                    CurrentRung = FanReleaseLadderRung.None;
                    ActiveFixedDuty = null;
                }
            }
        }
        else
        {
            _rungHoldSinceUtc = null;
        }

        return ActiveFixedDuty;
    }
}
