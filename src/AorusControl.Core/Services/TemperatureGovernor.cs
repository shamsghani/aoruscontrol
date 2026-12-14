using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

/// <summary>
/// Stage 2 Temperature Governor (Log-Only Mode).
/// Samples CPU &amp; GPU temperatures, rejects single-sample spikes via 3-point median filter,
/// fits a 10s linear trend to project 15s ahead, manages Warning / Clamp / 30s StepDown states,
/// and detects missing or stuck sensor reads.
/// </summary>
public sealed class TemperatureGovernor
{
    private readonly List<(DateTime Utc, int TempC)> _cpuSamples = [];
    private readonly List<(DateTime Utc, int TempC)> _gpuSamples = [];

    private DateTime? _cpuMissingSinceUtc;
    private DateTime? _gpuMissingSinceUtc;
    private int? _lastRawCpu;
    private int? _lastRawGpu;
    private DateTime? _cpuUnchangedSinceUtc;
    private DateTime? _gpuUnchangedSinceUtc;
    private string? _faultReason;

    private DateTime? _warningEnteredAtUtc;
    private double? _warningEntryCpuC;
    private double? _warningEntryGpuC;
    private DateTime? _belowStepDownSinceUtc;
    private int _consecutiveCpuProjClamp;
    private int _consecutiveGpuProjClamp;

    private int? _lastFan1Rpm;
    private int? _lastFan2Rpm;
    private DateTime? _rpmChangedAtUtc;
    private double? _lastHwinfoPkgPowerW;
    private DateTime? _hwinfoPowerChangedAtUtc;
    private double? _lastHwinfoPkgTempC;
    private DateTime? _hwinfoPkgTempChangedAtUtc;
    private double? _lastGpuPowerW;
    private DateTime? _gpuPowerChangedAtUtc;

    public GovernorConfig Config { get; private set; }
    public GovernorState State { get; private set; } = GovernorState.Normal;
    public GovernorEvaluation? LastEvaluation { get; private set; }

    public TemperatureGovernor(GovernorConfig? config = null)
    {
        Config = config ?? new GovernorConfig();
    }

    public void UpdateConfig(GovernorConfig config) => Config = config;

    public void AcknowledgeFault(DateTime? nowUtc = null)
    {
        if (State != GovernorState.SensorFault)
            return;

        DateTime now = nowUtc ?? DateTime.UtcNow;
        _cpuUnchangedSinceUtc = now;
        _gpuUnchangedSinceUtc = now;
        _cpuMissingSinceUtc = null;
        _gpuMissingSinceUtc = null;
        _faultReason = null;
        _warningEnteredAtUtc = null;
        _belowStepDownSinceUtc = null;
        _consecutiveCpuProjClamp = 0;
        _consecutiveGpuProjClamp = 0;
        _lastFan1Rpm = null;
        _lastFan2Rpm = null;
        _rpmChangedAtUtc = null;
        _lastHwinfoPkgPowerW = null;
        _hwinfoPowerChangedAtUtc = null;
        _lastHwinfoPkgTempC = null;
        _hwinfoPkgTempChangedAtUtc = null;
        _lastGpuPowerW = null;
        _gpuPowerChangedAtUtc = null;
        _cpuSamples.Clear();
        _gpuSamples.Clear();
        State = GovernorState.Normal;
    }

    public GovernorEvaluation Evaluate(
        DateTime nowUtc,
        EcTelemetry ec,
        GpuTelemetry gpu,
        bool? onAcPower = null,
        HwinfoTelemetry? hwinfo = null)
    {
        GovernorState prev = State;
        int? rawCpu = TelemetrySanity.SanitizeTempC(ec.CpuTempC);
        int? ecGpu = TelemetrySanity.SanitizeEcGpuTempC(ec.GpuTempC, out bool ecGpuZero);
        int? nvmlGpu = TelemetrySanity.SanitizeTempC(gpu.TempC);
        int? rawGpu = MaxNullable(ecGpu, nvmlGpu);

        double? safeGpuPowerW = TelemetrySanity.SanitizeGpuPowerWatts(gpu.PowerWatts, out double? rejectedPowerW);
        bool powerOutlierRejected = rejectedPowerW.HasValue || gpu.RejectedPowerWatts.HasValue;

        bool gpuAsleep = !rawGpu.HasValue
                         && ec.IsAvailable
                         && (ec.GpuTempSleeping || ecGpuZero || (onAcPower == false && !gpu.IsAvailable));

        if (gpuAsleep)
        {
            _gpuMissingSinceUtc = null;
            _gpuUnchangedSinceUtc = null;
            _lastRawGpu = null;
            _gpuSamples.Clear();
        }

        // Append valid samples & prune trend buffers
        if (rawCpu.HasValue)
            AddSample(_cpuSamples, nowUtc, rawCpu.Value);
        if (rawGpu.HasValue)
            AddSample(_gpuSamples, nowUtc, rawGpu.Value);

        ChannelTrend cpuTrend = ComputeTrend(_cpuSamples, nowUtc, rawCpu);
        ChannelTrend gpuTrend = ComputeTrend(_gpuSamples, nowUtc, rawGpu);

        UpdateCrossCheckLiveness(nowUtc, ec, safeGpuPowerW, hwinfo);

        // 1. Sensor health checks (missing or stuck reads)
        string? detectedFault = CheckSensorFault(nowUtc, rawCpu, rawGpu, safeGpuPowerW, gpuAsleep, hwinfo);
        if (detectedFault != null)
        {
            State = GovernorState.SensorFault;
            _faultReason = detectedFault;
            _warningEnteredAtUtc = null;
            _belowStepDownSinceUtc = null;
            _consecutiveCpuProjClamp = 0;
            _consecutiveGpuProjClamp = 0;

            return Record(new GovernorEvaluation
            {
                TimestampUtc = nowUtc,
                TimestampLocal = nowUtc.ToLocalTime(),
                PreviousState = prev,
                State = State,
                StateChanged = prev != State,
                IntendedAction = GovernorAction.WouldRestoreFirmware,
                Reason = detectedFault,
                ActionSummary = FormatActionSummary(GovernorAction.WouldRestoreFirmware, Config.LogOnly),
                Cpu = cpuTrend,
                Gpu = gpuTrend,
                WarnElapsedSec = 0,
                BelowStepDownElapsedSec = 0,
                LogOnly = Config.LogOnly,
                OnAcPower = onAcPower,
                GpuAsleep = gpuAsleep,
                PowerOutlierRejected = powerOutlierRejected
            });
        }

        if (!rawCpu.HasValue || (!gpuAsleep && !rawGpu.HasValue))
        {
            return Record(new GovernorEvaluation
            {
                TimestampUtc = nowUtc,
                TimestampLocal = nowUtc.ToLocalTime(),
                PreviousState = prev,
                State = State,
                StateChanged = false,
                IntendedAction = GovernorAction.None,
                Reason = "Waiting for valid sensor read (transient miss)",
                ActionSummary = FormatActionSummary(GovernorAction.None, Config.LogOnly),
                Cpu = cpuTrend,
                Gpu = gpuTrend,
                WarnElapsedSec = _warningEnteredAtUtc.HasValue ? (nowUtc - _warningEnteredAtUtc.Value).TotalSeconds : 0,
                BelowStepDownElapsedSec = _belowStepDownSinceUtc.HasValue ? (nowUtc - _belowStepDownSinceUtc.Value).TotalSeconds : 0,
                LogOnly = Config.LogOnly,
                OnAcPower = onAcPower,
                GpuAsleep = gpuAsleep,
                PowerOutlierRejected = powerOutlierRejected
            });
        }

        // Recover cleanly from SensorFault once valid changing reads return
        if (State == GovernorState.SensorFault)
        {
            _faultReason = null;
            _warningEnteredAtUtc = null;
            _belowStepDownSinceUtc = null;
            State = GovernorState.Normal;
            prev = GovernorState.SensorFault;
        }

        double cpuFilt = cpuTrend.FilteredTempC ?? rawCpu.Value;
        double? gpuFilt = rawGpu.HasValue ? (gpuTrend.FilteredTempC ?? rawGpu.Value) : null;

        bool cpuAboveClamp = cpuFilt > Config.CpuClampC;
        bool gpuAboveClamp = gpuFilt.HasValue && gpuFilt.Value > Config.GpuClampC;

        bool cpuAboveWarn = cpuFilt > Config.CpuWarnC;
        bool gpuAboveWarn = gpuFilt.HasValue && gpuFilt.Value > Config.GpuWarnC;

        bool cpuProjClamp = cpuFilt >= Config.CpuPredictiveArmTempC
                            && cpuTrend.SlopeCPerSec.HasValue
                            && cpuTrend.SlopeCPerSec.Value >= Config.RisingSlopeThresholdCPerSec
                            && cpuTrend.ProjectedTempC.HasValue
                            && cpuTrend.ProjectedTempC.Value >= Config.CpuClampC;

        bool gpuProjClamp = !gpuAsleep
                            && gpuFilt.HasValue
                            && gpuFilt.Value >= Config.GpuPredictiveArmTempC
                            && gpuTrend.SlopeCPerSec.HasValue
                            && gpuTrend.SlopeCPerSec.Value >= Config.RisingSlopeThresholdCPerSec
                            && gpuTrend.ProjectedTempC.HasValue
                            && gpuTrend.ProjectedTempC.Value >= Config.GpuClampC;

        _consecutiveCpuProjClamp = cpuProjClamp ? _consecutiveCpuProjClamp + 1 : 0;
        _consecutiveGpuProjClamp = gpuProjClamp ? _consecutiveGpuProjClamp + 1 : 0;

        int reqProjSamples = Math.Max(1, Config.PredictiveConsecutiveSamples);
        bool cpuProjWarnConfirmed = cpuProjClamp && _consecutiveCpuProjClamp >= reqProjSamples;
        bool gpuProjWarnConfirmed = gpuProjClamp && _consecutiveGpuProjClamp >= reqProjSamples;

        bool bothBelowStepDown = cpuFilt < Config.CpuStepDownC
                                 && (!gpuFilt.HasValue || gpuFilt.Value < Config.GpuStepDownC);
        if (State is GovernorState.Warning or GovernorState.Clamp && bothBelowStepDown)
            _belowStepDownSinceUtc ??= nowUtc;
        else
            _belowStepDownSinceUtc = null;

        double belowElapsed = _belowStepDownSinceUtc.HasValue
            ? (nowUtc - _belowStepDownSinceUtc.Value).TotalSeconds
            : 0.0;

        double warnElapsed = _warningEnteredAtUtc.HasValue
            ? (nowUtc - _warningEnteredAtUtc.Value).TotalSeconds
            : 0.0;

        GovernorAction action = GovernorAction.None;
        string reason = "Within normal limits";

        // 2. Hard clamp threshold (> 95 C CPU or > 85 C GPU)
        if (cpuAboveClamp || gpuAboveClamp)
        {
            if (State != GovernorState.Clamp)
            {
                State = GovernorState.Clamp;
                _belowStepDownSinceUtc = null;
                action = GovernorAction.WouldClampPower;
                reason = BuildThresholdText("Above clamp threshold", cpuAboveClamp, cpuFilt, Config.CpuClampC, gpuAboveClamp, gpuFilt ?? 0, Config.GpuClampC);
            }
            else
            {
                reason = BuildThresholdText("Holding Clamp", cpuAboveClamp, cpuFilt, Config.CpuClampC, gpuAboveClamp, gpuFilt ?? 0, Config.GpuClampC);
            }
            _warningEnteredAtUtc ??= nowUtc;
        }
        else if (State == GovernorState.Normal)
        {
            if (cpuAboveWarn || gpuAboveWarn || cpuProjWarnConfirmed || gpuProjWarnConfirmed)
            {
                State = GovernorState.Warning;
                _warningEnteredAtUtc = nowUtc;
                _belowStepDownSinceUtc = null;
                _warningEntryCpuC = cpuFilt;
                _warningEntryGpuC = gpuFilt;
                action = GovernorAction.WouldRampFans;
                reason = BuildWarnReason(cpuAboveWarn, cpuProjWarnConfirmed, cpuTrend, gpuAboveWarn, gpuProjWarnConfirmed, gpuTrend);
            }
        }
        else if (State == GovernorState.Warning)
        {
            bool cpuStillRising = cpuTrend.SlopeCPerSec.HasValue
                ? cpuTrend.SlopeCPerSec.Value >= Config.RisingSlopeThresholdCPerSec && cpuFilt >= Config.CpuWarnC - 3
                : _warningEntryCpuC.HasValue && cpuFilt > _warningEntryCpuC.Value + 2.0 && cpuFilt >= Config.CpuWarnC;

            bool gpuStillRising = gpuFilt.HasValue && (gpuTrend.SlopeCPerSec.HasValue
                ? gpuTrend.SlopeCPerSec.Value >= Config.RisingSlopeThresholdCPerSec && gpuFilt.Value >= Config.GpuWarnC - 3
                : _warningEntryGpuC.HasValue && gpuFilt.Value > _warningEntryGpuC.Value + 2.0 && gpuFilt.Value >= Config.GpuWarnC);

            string gpuDesc = gpuFilt.HasValue ? $"GPU {gpuFilt.Value:F1}C [{FmtSlope(gpuTrend.SlopeCPerSec)}]" : "GPU sleeping";
            if (warnElapsed >= Config.WarnToClampRiseSec && (cpuStillRising || gpuStillRising))
            {
                State = GovernorState.Clamp;
                action = GovernorAction.WouldClampPower;
                reason = $"Still rising {warnElapsed:F0}s after Warning (CPU {cpuFilt:F1}C [{FmtSlope(cpuTrend.SlopeCPerSec)}], {gpuDesc})";
            }
            else if (bothBelowStepDown && belowElapsed >= Config.StepDownHoldSec)
            {
                State = GovernorState.Normal;
                _warningEnteredAtUtc = null;
                _warningEntryCpuC = null;
                _warningEntryGpuC = null;
                _belowStepDownSinceUtc = null;
                action = GovernorAction.WouldReleaseToNormal;
                reason = gpuAsleep
                    ? $"CPU<{Config.CpuStepDownC}C (GPU sleeping) for {belowElapsed:F0}s"
                    : $"CPU<{Config.CpuStepDownC}C & GPU<{Config.GpuStepDownC}C for {belowElapsed:F0}s";
            }
            else
            {
                string gpuStat = gpuFilt.HasValue ? $"GPU {gpuFilt.Value:F1}C" : "GPU sleeping";
                reason = bothBelowStepDown
                    ? $"Cooling in Warning ({belowElapsed:F0}/{Config.StepDownHoldSec}s below {Config.CpuStepDownC}/{Config.GpuStepDownC}C)"
                    : $"Holding Warning ({warnElapsed:F0}s elapsed; CPU {cpuFilt:F1}C, {gpuStat})";
            }
        }
        else if (State == GovernorState.Clamp)
        {
            if (bothBelowStepDown && belowElapsed >= Config.StepDownHoldSec)
            {
                State = GovernorState.Warning;
                _belowStepDownSinceUtc = null;
                _warningEnteredAtUtc = nowUtc;
                _warningEntryCpuC = cpuFilt;
                _warningEntryGpuC = gpuFilt;
                action = GovernorAction.WouldStepDownToWarning;
                reason = gpuAsleep
                    ? $"Step down Clamp -> Warning after {belowElapsed:F0}s below {Config.CpuStepDownC}C (GPU sleeping)"
                    : $"Step down Clamp -> Warning after {belowElapsed:F0}s below {Config.CpuStepDownC}/{Config.GpuStepDownC}C";
            }
            else
            {
                string gpuStat = gpuFilt.HasValue ? $"GPU {gpuFilt.Value:F1}C" : "GPU sleeping";
                reason = bothBelowStepDown
                    ? $"Cooling in Clamp ({belowElapsed:F0}/{Config.StepDownHoldSec}s below {Config.CpuStepDownC}/{Config.GpuStepDownC}C)"
                    : $"Holding Clamp (CPU {cpuFilt:F1}C, {gpuStat})";
            }
        }

        return Record(new GovernorEvaluation
        {
            TimestampUtc = nowUtc,
            TimestampLocal = nowUtc.ToLocalTime(),
            PreviousState = prev,
            State = State,
            StateChanged = prev != State,
            IntendedAction = action,
            Reason = reason,
            ActionSummary = FormatActionSummary(action, Config.LogOnly),
            Cpu = cpuTrend,
            Gpu = gpuTrend,
            WarnElapsedSec = warnElapsed,
            BelowStepDownElapsedSec = belowElapsed,
            LogOnly = Config.LogOnly,
            OnAcPower = onAcPower,
            GpuAsleep = gpuAsleep,
            PowerOutlierRejected = powerOutlierRejected
        });
    }

    private void UpdateCrossCheckLiveness(DateTime nowUtc, EcTelemetry ec, double? safeGpuPowerW, HwinfoTelemetry? hwinfo)
    {
        if (ec.Fan1Rpm.HasValue)
        {
            if (_lastFan1Rpm.HasValue && _lastFan1Rpm.Value != ec.Fan1Rpm.Value)
                _rpmChangedAtUtc = nowUtc;
            _lastFan1Rpm = ec.Fan1Rpm.Value;
        }

        if (ec.Fan2Rpm.HasValue)
        {
            if (_lastFan2Rpm.HasValue && _lastFan2Rpm.Value != ec.Fan2Rpm.Value)
                _rpmChangedAtUtc = nowUtc;
            _lastFan2Rpm = ec.Fan2Rpm.Value;
        }

        if (safeGpuPowerW.HasValue)
        {
            if (_lastGpuPowerW.HasValue && Math.Abs(_lastGpuPowerW.Value - safeGpuPowerW.Value) >= 0.5)
                _gpuPowerChangedAtUtc = nowUtc;
            _lastGpuPowerW = safeGpuPowerW.Value;
        }

        if (hwinfo is { IsAvailable: true })
        {
            if (hwinfo.CpuPackagePowerW.HasValue)
            {
                if (_lastHwinfoPkgPowerW.HasValue && Math.Abs(_lastHwinfoPkgPowerW.Value - hwinfo.CpuPackagePowerW.Value) >= 0.2)
                    _hwinfoPowerChangedAtUtc = nowUtc;
                _lastHwinfoPkgPowerW = hwinfo.CpuPackagePowerW.Value;
            }

            if (hwinfo.CpuPackageTempC.HasValue)
            {
                if (_lastHwinfoPkgTempC.HasValue && Math.Abs(_lastHwinfoPkgTempC.Value - hwinfo.CpuPackageTempC.Value) >= 0.1)
                    _hwinfoPkgTempChangedAtUtc = nowUtc;
                _lastHwinfoPkgTempC = hwinfo.CpuPackageTempC.Value;
            }
        }
    }

    private static bool MovedRecently(DateTime? changedAtUtc, DateTime nowUtc, double windowSec) =>
        changedAtUtc.HasValue && (nowUtc - changedAtUtc.Value).TotalSeconds < windowSec;

    private string? CheckSensorFault(
        DateTime nowUtc,
        int? rawCpu,
        int? rawGpu,
        double? gpuPowerW,
        bool gpuAsleep,
        HwinfoTelemetry? hwinfo)
    {
        if (!rawCpu.HasValue)
        {
            _cpuMissingSinceUtc ??= nowUtc;
            double missSec = (nowUtc - _cpuMissingSinceUtc.Value).TotalSeconds;
            if (missSec >= Config.MissingReadFaultSec)
                return $"CPU temperature read unavailable for {missSec:F0}s";
        }
        else
        {
            _cpuMissingSinceUtc = null;
        }

        if (!gpuAsleep)
        {
            if (!rawGpu.HasValue)
            {
                _gpuMissingSinceUtc ??= nowUtc;
                double missSec = (nowUtc - _gpuMissingSinceUtc.Value).TotalSeconds;
                if (missSec >= Config.MissingReadFaultSec)
                    return $"GPU temperature read unavailable for {missSec:F0}s";
            }
            else
            {
                _gpuMissingSinceUtc = null;
            }
        }

        if (!rawCpu.HasValue || (!gpuAsleep && !rawGpu.HasValue))
            return State == GovernorState.SensorFault ? _faultReason : null;

        if (_lastRawCpu != rawCpu.Value)
        {
            _lastRawCpu = rawCpu.Value;
            _cpuUnchangedSinceUtc = nowUtc;
        }
        else
        {
            _cpuUnchangedSinceUtc ??= nowUtc;
        }

        double cpuStuckSec = (nowUtc - _cpuUnchangedSinceUtc.Value).TotalSeconds;
        double gpuStuckSec = 0.0;
        if (!gpuAsleep && rawGpu.HasValue)
        {
            if (_lastRawGpu != rawGpu.Value)
            {
                _lastRawGpu = rawGpu.Value;
                _gpuUnchangedSinceUtc = nowUtc;
            }
            else
            {
                _gpuUnchangedSinceUtc ??= nowUtc;
            }
            gpuStuckSec = (nowUtc - _gpuUnchangedSinceUtc.Value).TotalSeconds;
        }

        bool isActive = (gpuPowerW.HasValue && gpuPowerW.Value >= Config.ActiveLoadPowerWatts)
                        || rawCpu.Value >= Config.ActiveLoadTempC
                        || (!gpuAsleep && rawGpu.HasValue && rawGpu.Value >= Config.ActiveLoadTempC)
                        || State is GovernorState.Warning or GovernorState.Clamp;

        if (isActive)
        {
            // 1. Multi-sensor active freeze -> immediate fault after StuckActiveFaultSec
            if (!gpuAsleep && rawGpu.HasValue && cpuStuckSec >= Config.StuckActiveFaultSec && gpuStuckSec >= Config.StuckActiveFaultSec)
                return $"Both CPU ({rawCpu.Value}C) and GPU ({rawGpu.Value}C) sensors stuck for {Math.Min(cpuStuckSec, gpuStuckSec):F0}s under active load";

            // 2. CPU sensor flat -> cross-check against HWiNFO divergence, GPU temp, RPM, and HWiNFO CPU power/temp movement
            if (cpuStuckSec >= Config.StuckActiveFaultSec)
            {
                if (hwinfo is { IsAvailable: true, CpuPackageTempC: double pkgC }
                    && Math.Abs(pkgC - rawCpu.Value) >= Config.HwinfoCpuDivergenceFaultC)
                {
                    return $"CPU temp stuck at {rawCpu.Value}C for {cpuStuckSec:F0}s while HWiNFO Pkg reads {pkgC:F1}C";
                }

                bool gpuAlive = !gpuAsleep && rawGpu.HasValue && gpuStuckSec < Config.StuckActiveFaultSec;
                bool rpmAlive = MovedRecently(_rpmChangedAtUtc, nowUtc, Config.StuckActiveFaultSec);
                bool hwPowerAlive = MovedRecently(_hwinfoPowerChangedAtUtc, nowUtc, Config.StuckActiveFaultSec)
                                    || MovedRecently(_hwinfoPkgTempChangedAtUtc, nowUtc, Config.StuckActiveFaultSec);
                bool anyCrossCheckAlive = gpuAlive || rpmAlive || hwPowerAlive;

                if (!anyCrossCheckAlive)
                    return $"CPU temp stuck at {rawCpu.Value}C for {cpuStuckSec:F0}s under active load with no cross-check sensor movement";

                if (cpuStuckSec >= Config.StuckSingleSensorPlateauFaultSec)
                {
                    bool hwAgrees = hwinfo is { IsAvailable: true, CpuPackageTempC: double p }
                                    && Math.Abs(p - rawCpu.Value) <= 3.0;
                    if (!hwAgrees)
                        return $"CPU temp stuck at {rawCpu.Value}C for {cpuStuckSec:F0}s (exceeded plateau limit)";
                }
            }

            // 3. GPU sensor flat -> cross-check against CPU temp, RPM, and GPU power movement
            if (!gpuAsleep && rawGpu.HasValue && gpuStuckSec >= Config.StuckActiveFaultSec)
            {
                bool cpuAlive = cpuStuckSec < Config.StuckActiveFaultSec;
                bool rpmAlive = MovedRecently(_rpmChangedAtUtc, nowUtc, Config.StuckActiveFaultSec);
                bool gpuPwrAlive = MovedRecently(_gpuPowerChangedAtUtc, nowUtc, Config.StuckActiveFaultSec);

                if (!(cpuAlive || rpmAlive || gpuPwrAlive))
                    return $"GPU temp stuck at {rawGpu.Value}C for {gpuStuckSec:F0}s under active load with no cross-check sensor movement";

                if (gpuStuckSec >= Config.StuckSingleSensorPlateauFaultSec)
                    return $"GPU temp stuck at {rawGpu.Value}C for {gpuStuckSec:F0}s (exceeded plateau limit)";
            }
        }

        if (!gpuAsleep && rawGpu.HasValue && cpuStuckSec >= Config.StuckIdleFaultSec && gpuStuckSec >= Config.StuckIdleFaultSec)
            return $"Both CPU ({rawCpu.Value}C) and GPU ({rawGpu.Value}C) sensors unchanged for {Math.Min(cpuStuckSec, gpuStuckSec):F0}s";

        return null;
    }

    private void AddSample(List<(DateTime Utc, int TempC)> buffer, DateTime nowUtc, int tempC)
    {
        buffer.Add((nowUtc, tempC));
        double retainSec = Config.TrendWindowSec + 2.0;
        while (buffer.Count > 0 && (nowUtc - buffer[0].Utc).TotalSeconds > retainSec)
            buffer.RemoveAt(0);
    }

    private ChannelTrend ComputeTrend(List<(DateTime Utc, int TempC)> buffer, DateTime nowUtc, int? rawCurrent)
    {
        if (buffer.Count == 0 || !rawCurrent.HasValue)
            return new ChannelTrend(rawCurrent, null, null, null, buffer.Count);

        int n = buffer.Count;
        var filtered = new double[n];
        if (n == 1)
        {
            filtered[0] = buffer[0].TempC;
        }
        else if (n == 2)
        {
            filtered[0] = buffer[0].TempC;
            filtered[1] = buffer[0].TempC;
        }
        else
        {
            filtered[0] = Median3(buffer[0].TempC, buffer[1].TempC, buffer[2].TempC);
            for (int i = 1; i < n - 1; i++)
                filtered[i] = Median3(buffer[i - 1].TempC, buffer[i].TempC, buffer[i + 1].TempC);
            filtered[n - 1] = Median3(buffer[n - 3].TempC, buffer[n - 2].TempC, buffer[n - 1].TempC);
        }

        double currentFiltered = filtered[n - 1];

        // Collect samples strictly within TrendWindowSec for linear regression
        var windowPoints = new List<(double X, double Y)>(n);
        DateTime? t0 = null;
        for (int i = 0; i < n; i++)
        {
            if ((nowUtc - buffer[i].Utc).TotalSeconds <= Config.TrendWindowSec)
            {
                t0 ??= buffer[i].Utc;
                windowPoints.Add(((buffer[i].Utc - t0.Value).TotalSeconds, filtered[i]));
            }
        }

        double? slope = null;
        if (windowPoints.Count >= 5 && (windowPoints[^1].X - windowPoints[0].X) >= 4.0)
        {
            double sumX = 0, sumY = 0;
            foreach (var (x, y) in windowPoints)
            {
                sumX += x;
                sumY += y;
            }
            double meanX = sumX / windowPoints.Count;
            double meanY = sumY / windowPoints.Count;

            double num = 0, den = 0;
            foreach (var (x, y) in windowPoints)
            {
                double dx = x - meanX;
                num += dx * (y - meanY);
                den += dx * dx;
            }

            if (den > 1e-9)
                slope = Math.Round(num / den, 3);
        }

        double? projected = slope.HasValue && slope.Value >= Config.RisingSlopeThresholdCPerSec
            ? Math.Round(currentFiltered + slope.Value * Config.ProjectionHorizonSec, 1)
            : Math.Round(currentFiltered, 1);

        return new ChannelTrend(rawCurrent, Math.Round(currentFiltered, 1), slope, projected, windowPoints.Count);
    }

    private string BuildWarnReason(
        bool cpuWarn,
        bool cpuProj,
        ChannelTrend cpu,
        bool gpuWarn,
        bool gpuProj,
        ChannelTrend gpu)
    {
        var parts = new List<string>();
        if (cpuWarn) parts.Add($"CPU {cpu.FilteredTempC:F1}C > {Config.CpuWarnC}C");
        else if (cpuProj) parts.Add($"CPU proj {cpu.ProjectedTempC:F1}C in {Config.ProjectionHorizonSec}s ({FmtSlope(cpu.SlopeCPerSec)}) >= {Config.CpuClampC}C");

        if (gpuWarn) parts.Add($"GPU {gpu.FilteredTempC:F1}C > {Config.GpuWarnC}C");
        else if (gpuProj) parts.Add($"GPU proj {gpu.ProjectedTempC:F1}C in {Config.ProjectionHorizonSec}s ({FmtSlope(gpu.SlopeCPerSec)}) >= {Config.GpuClampC}C");

        return string.Join(" | ", parts);
    }

    private static string BuildThresholdText(
        string prefix,
        bool cpuHit,
        double cpuVal,
        int cpuLim,
        bool gpuHit,
        double gpuVal,
        int gpuLim)
    {
        var parts = new List<string>();
        if (cpuHit) parts.Add($"CPU {cpuVal:F1}C > {cpuLim}C");
        if (gpuHit) parts.Add($"GPU {gpuVal:F1}C > {gpuLim}C");
        return parts.Count > 0 ? $"{prefix}: {string.Join(" & ", parts)}" : prefix;
    }

    private static string FormatActionSummary(GovernorAction action, bool logOnly)
    {
        string prefix = logOnly ? "[LOG-ONLY] " : string.Empty;
        return action switch
        {
            GovernorAction.WouldRampFans => $"{prefix}WOULD_RAMP_FANS + notify",
            GovernorAction.WouldClampPower => $"{prefix}WOULD_CLAMP_POWER + ramp fans + notify",
            GovernorAction.WouldStepDownToWarning => $"{prefix}WOULD_STEP_DOWN (release power clamp, keep Warning fans)",
            GovernorAction.WouldReleaseToNormal => $"{prefix}WOULD_RELEASE_TO_NORMAL (restore profile)",
            GovernorAction.WouldRestoreFirmware => $"{prefix}WOULD_RESTORE_FIRMWARE + alert",
            _ => "NO_ACTION"
        };
    }

    private GovernorEvaluation Record(GovernorEvaluation eval)
    {
        LastEvaluation = eval;
        return eval;
    }

    private static string FmtSlope(double? slope) =>
        slope.HasValue ? $"{slope.Value:+0.00;-0.00;0.00}C/s" : "--C/s";

    private static int Median3(int a, int b, int c)
    {
        if ((a <= b && b <= c) || (c <= b && b <= a)) return b;
        if ((b <= a && a <= c) || (c <= a && a <= b)) return a;
        return c;
    }

    private static int? MaxNullable(int? a, int? b) =>
        a.HasValue && b.HasValue ? Math.Max(a.Value, b.Value) : (a ?? b);
}
