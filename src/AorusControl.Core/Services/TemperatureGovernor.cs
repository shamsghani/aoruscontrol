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
    private DateTime? _moderateEnteredAtUtc;
    private double? _warningEntryCpuC;
    private double? _warningEntryGpuC;
    private DateTime? _belowStepDownSinceUtc;
    private int _consecutiveCpuProjClamp;
    private int _consecutiveGpuProjClamp;

    private struct MinMaxTracker
    {
        public double? Min;
        public double? Max;

        public double Swing => (Min.HasValue && Max.HasValue) ? Max.Value - Min.Value : 0.0;

        public void Update(double? value)
        {
            if (!value.HasValue || double.IsNaN(value.Value) || double.IsInfinity(value.Value))
                return;
            double v = value.Value;
            if (!Min.HasValue || v < Min.Value) Min = v;
            if (!Max.HasValue || v > Max.Value) Max = v;
        }

        public void Reset()
        {
            Min = null;
            Max = null;
        }
    }

    private struct FlatWindowTrackers
    {
        public MinMaxTracker HwinfoCpuTemp;
        public MinMaxTracker HwinfoCpuPower;
        public MinMaxTracker HwinfoGpuHotspot;
        public MinMaxTracker EcGpuTemp;
        public MinMaxTracker NvmlGpuTemp;
        public MinMaxTracker GpuPower;

        public void Reset()
        {
            HwinfoCpuTemp.Reset();
            HwinfoCpuPower.Reset();
            HwinfoGpuHotspot.Reset();
            EcGpuTemp.Reset();
            NvmlGpuTemp.Reset();
            GpuPower.Reset();
        }
    }

    private DateTime? _hwinfoDivergentSinceUtc;
    private FlatWindowTrackers _cpuFlatTrackers;
    private FlatWindowTrackers _gpuFlatTrackers;
    private (int? Auto, int? Fixed, int? Step, int? NvTgt, int? Turbo, int? Whisper, int? AiBoost, bool? OnAc)? _lastEcModeTuple;
    private DateTime? _lastEcModeChangeUtc;
    private int? _cpuFlatMinDuty;
    private int? _cpuFlatLastDuty;

    public GovernorConfig Config { get; private set; }
    public GovernorState State { get; private set; } = GovernorState.Normal;
    public GovernorClampTier ClampTier { get; private set; } = GovernorClampTier.None;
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
        _moderateEnteredAtUtc = null;
        _belowStepDownSinceUtc = null;
        _consecutiveCpuProjClamp = 0;
        _consecutiveGpuProjClamp = 0;
        _hwinfoDivergentSinceUtc = null;
        _cpuFlatTrackers.Reset();
        _gpuFlatTrackers.Reset();
        _lastEcModeTuple = null;
        _lastEcModeChangeUtc = null;
        _cpuFlatMinDuty = null;
        _cpuFlatLastDuty = null;
        _cpuSamples.Clear();
        _gpuSamples.Clear();
        State = GovernorState.Normal;
        ClampTier = GovernorClampTier.None;
    }

    /// <summary>
    /// Clears pre-sleep trend and sensor-freeze timers after wake/resume without erasing
    /// the current Warning/Clamp state so hardware overrides can be re-verified post-wake.
    /// </summary>
    public void ResetTrendBuffersOnResume()
    {
        _cpuSamples.Clear();
        _gpuSamples.Clear();
        _cpuMissingSinceUtc = null;
        _gpuMissingSinceUtc = null;
        _cpuUnchangedSinceUtc = null;
        _gpuUnchangedSinceUtc = null;
        _moderateEnteredAtUtc = null;
        _consecutiveCpuProjClamp = 0;
        _consecutiveGpuProjClamp = 0;
        _hwinfoDivergentSinceUtc = null;
        _cpuFlatTrackers.Reset();
        _gpuFlatTrackers.Reset();
        _lastEcModeTuple = null;
        _lastEcModeChangeUtc = null;
        _cpuFlatMinDuty = null;
        _cpuFlatLastDuty = null;
    }

    public GovernorEvaluation Evaluate(
        DateTime nowUtc,
        EcTelemetry ec,
        GpuTelemetry gpu,
        bool? onAcPower = null,
        HwinfoTelemetry? hwinfo = null)
    {
        GovernorState prev = State;
        GovernorClampTier prevTier = ClampTier;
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
            _gpuFlatTrackers.Reset();
            _gpuSamples.Clear();
        }

        // Append valid samples & prune trend buffers
        if (rawCpu.HasValue)
            AddSample(_cpuSamples, nowUtc, rawCpu.Value);
        if (rawGpu.HasValue)
            AddSample(_gpuSamples, nowUtc, rawGpu.Value);

        ChannelTrend cpuTrend = ComputeTrend(_cpuSamples, nowUtc, rawCpu);
        ChannelTrend gpuTrend = ComputeTrend(_gpuSamples, nowUtc, rawGpu);

        // 1. Sensor health checks (missing or stuck reads)
        string? detectedFault = CheckSensorFault(nowUtc, ec, rawCpu, rawGpu, ecGpu, nvmlGpu, safeGpuPowerW, gpuAsleep, hwinfo, onAcPower);
        if (detectedFault != null)
        {
            State = GovernorState.SensorFault;
            ClampTier = GovernorClampTier.None;
            _faultReason = detectedFault;
            _warningEnteredAtUtc = null;
            _moderateEnteredAtUtc = null;
            _belowStepDownSinceUtc = null;
            _consecutiveCpuProjClamp = 0;
            _consecutiveGpuProjClamp = 0;

            return Record(new GovernorEvaluation
            {
                TimestampUtc = nowUtc,
                TimestampLocal = nowUtc.ToLocalTime(),
                PreviousState = prev,
                State = State,
                PreviousClampTier = prevTier,
                ClampTier = ClampTier,
                StateChanged = prev != State || prevTier != ClampTier,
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
                PreviousClampTier = prevTier,
                ClampTier = ClampTier,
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

        // Recover cleanly from SensorFault once valid changing reads return; purge stale pre-fault samples
        if (State == GovernorState.SensorFault)
        {
            _faultReason = null;
            _warningEnteredAtUtc = null;
            _moderateEnteredAtUtc = null;
            _belowStepDownSinceUtc = null;
            _consecutiveCpuProjClamp = 0;
            _consecutiveGpuProjClamp = 0;
            _hwinfoDivergentSinceUtc = null;
            _cpuFlatTrackers.Reset();
            _gpuFlatTrackers.Reset();
            _lastEcModeTuple = null;
            _lastEcModeChangeUtc = null;
            _cpuFlatMinDuty = null;
            _cpuFlatLastDuty = null;
            _cpuSamples.Clear();
            _gpuSamples.Clear();
            if (rawCpu.HasValue)
                AddSample(_cpuSamples, nowUtc, rawCpu.Value);
            if (rawGpu.HasValue)
                AddSample(_gpuSamples, nowUtc, rawGpu.Value);
            cpuTrend = ComputeTrend(_cpuSamples, nowUtc, rawCpu);
            gpuTrend = ComputeTrend(_gpuSamples, nowUtc, rawGpu);
            State = GovernorState.Normal;
            ClampTier = GovernorClampTier.None;
            prev = GovernorState.SensorFault;
        }

        double cpuFilt = cpuTrend.FilteredTempC ?? rawCpu.Value;
        double? gpuFilt = rawGpu.HasValue ? (gpuTrend.FilteredTempC ?? rawGpu.Value) : null;

        int cpuSevereThreshold = Config.CpuClampC + Config.HardClampSevereOvershootC;
        int gpuSevereThreshold = Config.GpuClampC + Config.HardClampSevereOvershootC;
        bool cpuSevereClamp = cpuFilt >= cpuSevereThreshold;
        bool gpuSevereClamp = gpuFilt.HasValue && gpuFilt.Value >= gpuSevereThreshold;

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

        double moderateElapsed = _moderateEnteredAtUtc.HasValue
            ? (nowUtc - _moderateEnteredAtUtc.Value).TotalSeconds
            : 0.0;

        bool cpuStillRising = cpuTrend.SlopeCPerSec.HasValue
            ? cpuTrend.SlopeCPerSec.Value >= Config.RisingSlopeThresholdCPerSec && cpuFilt >= Config.CpuWarnC
            : _warningEntryCpuC.HasValue && cpuFilt > _warningEntryCpuC.Value + 2.0 && cpuFilt >= Config.CpuWarnC;

        bool gpuStillRising = gpuFilt.HasValue && (gpuTrend.SlopeCPerSec.HasValue
            ? gpuTrend.SlopeCPerSec.Value >= Config.RisingSlopeThresholdCPerSec && gpuFilt.Value >= Config.GpuWarnC
            : _warningEntryGpuC.HasValue && gpuFilt.Value > _warningEntryGpuC.Value + 2.0 && gpuFilt.Value >= Config.GpuWarnC);

        GovernorAction action = GovernorAction.None;
        string reason = "Within normal limits";

        // 2a. Severe overshoot (>= 98 C CPU or >= 88 C GPU) jumps straight to Hard Clamp
        if (cpuSevereClamp || gpuSevereClamp)
        {
            if (State != GovernorState.Clamp || ClampTier != GovernorClampTier.Hard)
            {
                State = GovernorState.Clamp;
                ClampTier = GovernorClampTier.Hard;
                _moderateEnteredAtUtc ??= nowUtc;
                _belowStepDownSinceUtc = null;
                action = GovernorAction.WouldEscalateToHardClamp;
                reason = BuildThresholdText("Severe overshoot -> Hard Clamp", cpuSevereClamp, cpuFilt, cpuSevereThreshold, gpuSevereClamp, gpuFilt ?? 0, gpuSevereThreshold);
            }
            else
            {
                reason = BuildThresholdText("Holding Clamp(Hard)", cpuSevereClamp, cpuFilt, cpuSevereThreshold, gpuSevereClamp, gpuFilt ?? 0, gpuSevereThreshold);
            }
            _warningEnteredAtUtc ??= nowUtc;
        }
        // 2b. Clamp threshold (> 95 C CPU or > 85 C GPU): enters Moderate, escalates to Hard after ModerateToHardRiseSec
        else if (cpuAboveClamp || gpuAboveClamp)
        {
            if (State != GovernorState.Clamp)
            {
                State = GovernorState.Clamp;
                ClampTier = GovernorClampTier.Moderate;
                _moderateEnteredAtUtc = nowUtc;
                _belowStepDownSinceUtc = null;
                action = GovernorAction.WouldClampPower;
                reason = BuildThresholdText("Above clamp threshold (Moderate)", cpuAboveClamp, cpuFilt, Config.CpuClampC, gpuAboveClamp, gpuFilt ?? 0, Config.GpuClampC);
            }
            else if (ClampTier == GovernorClampTier.Moderate)
            {
                _moderateEnteredAtUtc ??= nowUtc;
                moderateElapsed = (nowUtc - _moderateEnteredAtUtc.Value).TotalSeconds;
                if (moderateElapsed >= Config.ModerateToHardRiseSec)
                {
                    ClampTier = GovernorClampTier.Hard;
                    _belowStepDownSinceUtc = null;
                    action = GovernorAction.WouldEscalateToHardClamp;
                    reason = BuildThresholdText($"Still above clamp {moderateElapsed:F0}s in Moderate -> Hard Clamp", cpuAboveClamp, cpuFilt, Config.CpuClampC, gpuAboveClamp, gpuFilt ?? 0, Config.GpuClampC);
                }
                else
                {
                    reason = BuildThresholdText($"Holding Clamp(Moderate) ({moderateElapsed:F0}/{Config.ModerateToHardRiseSec}s)", cpuAboveClamp, cpuFilt, Config.CpuClampC, gpuAboveClamp, gpuFilt ?? 0, Config.GpuClampC);
                }
            }
            else
            {
                reason = BuildThresholdText("Holding Clamp(Hard)", cpuAboveClamp, cpuFilt, Config.CpuClampC, gpuAboveClamp, gpuFilt ?? 0, Config.GpuClampC);
            }
            _warningEnteredAtUtc ??= nowUtc;
        }
        else if (State == GovernorState.Normal)
        {
            if (cpuAboveWarn || gpuAboveWarn || cpuProjWarnConfirmed || gpuProjWarnConfirmed)
            {
                State = GovernorState.Warning;
                ClampTier = GovernorClampTier.None;
                _moderateEnteredAtUtc = null;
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
            string gpuDesc = gpuFilt.HasValue ? $"GPU {gpuFilt.Value:F1}C [{FmtSlope(gpuTrend.SlopeCPerSec)}]" : "GPU sleeping";
            if (warnElapsed >= Config.WarnToClampRiseSec && (cpuStillRising || gpuStillRising))
            {
                State = GovernorState.Clamp;
                ClampTier = GovernorClampTier.Moderate;
                _moderateEnteredAtUtc = nowUtc;
                _belowStepDownSinceUtc = null;
                action = GovernorAction.WouldClampPower;
                reason = $"Still rising {warnElapsed:F0}s after Warning -> Moderate Clamp (CPU {cpuFilt:F1}C [{FmtSlope(cpuTrend.SlopeCPerSec)}], {gpuDesc})";
            }
            else if (bothBelowStepDown && belowElapsed >= Config.StepDownHoldSec)
            {
                State = GovernorState.Normal;
                ClampTier = GovernorClampTier.None;
                _moderateEnteredAtUtc = null;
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
            string gpuDesc = gpuFilt.HasValue ? $"GPU {gpuFilt.Value:F1}C [{FmtSlope(gpuTrend.SlopeCPerSec)}]" : "GPU sleeping";
            if (ClampTier == GovernorClampTier.Moderate)
            {
                _moderateEnteredAtUtc ??= nowUtc;
                moderateElapsed = (nowUtc - _moderateEnteredAtUtc.Value).TotalSeconds;
                if (moderateElapsed >= Config.ModerateToHardRiseSec && (cpuStillRising || gpuStillRising))
                {
                    ClampTier = GovernorClampTier.Hard;
                    _belowStepDownSinceUtc = null;
                    action = GovernorAction.WouldEscalateToHardClamp;
                    reason = $"Still rising {moderateElapsed:F0}s in Moderate Clamp -> Hard Clamp (CPU {cpuFilt:F1}C [{FmtSlope(cpuTrend.SlopeCPerSec)}], {gpuDesc})";
                }
                else if (bothBelowStepDown && belowElapsed >= Config.StepDownHoldSec)
                {
                    State = GovernorState.Warning;
                    ClampTier = GovernorClampTier.None;
                    _moderateEnteredAtUtc = null;
                    _belowStepDownSinceUtc = null;
                    _warningEnteredAtUtc = nowUtc;
                    _warningEntryCpuC = cpuFilt;
                    _warningEntryGpuC = gpuFilt;
                    action = GovernorAction.WouldStepDownToWarning;
                    reason = gpuAsleep
                        ? $"Step down Clamp(Moderate) -> Warning after {belowElapsed:F0}s below {Config.CpuStepDownC}C (GPU sleeping)"
                        : $"Step down Clamp(Moderate) -> Warning after {belowElapsed:F0}s below {Config.CpuStepDownC}/{Config.GpuStepDownC}C";
                }
                else
                {
                    string gpuStat = gpuFilt.HasValue ? $"GPU {gpuFilt.Value:F1}C" : "GPU sleeping";
                    reason = bothBelowStepDown
                        ? $"Cooling in Clamp(Moderate) ({belowElapsed:F0}/{Config.StepDownHoldSec}s below {Config.CpuStepDownC}/{Config.GpuStepDownC}C)"
                        : $"Holding Clamp(Moderate) ({moderateElapsed:F0}s elapsed; CPU {cpuFilt:F1}C, {gpuStat})";
                }
            }
            else
            {
                if (bothBelowStepDown && belowElapsed >= Config.StepDownHoldSec)
                {
                    ClampTier = GovernorClampTier.Moderate;
                    _moderateEnteredAtUtc = nowUtc;
                    _belowStepDownSinceUtc = null;
                    action = GovernorAction.WouldStepDownToModerate;
                    reason = gpuAsleep
                        ? $"Step down Hard -> Moderate Clamp after {belowElapsed:F0}s below {Config.CpuStepDownC}C (GPU sleeping)"
                        : $"Step down Hard -> Moderate Clamp after {belowElapsed:F0}s below {Config.CpuStepDownC}/{Config.GpuStepDownC}C";
                }
                else
                {
                    string gpuStat = gpuFilt.HasValue ? $"GPU {gpuFilt.Value:F1}C" : "GPU sleeping";
                    reason = bothBelowStepDown
                        ? $"Cooling in Clamp(Hard) ({belowElapsed:F0}/{Config.StepDownHoldSec}s below {Config.CpuStepDownC}/{Config.GpuStepDownC}C)"
                        : $"Holding Clamp(Hard) (CPU {cpuFilt:F1}C, {gpuStat})";
                }
            }
        }

        return Record(new GovernorEvaluation
        {
            TimestampUtc = nowUtc,
            TimestampLocal = nowUtc.ToLocalTime(),
            PreviousState = prev,
            State = State,
            PreviousClampTier = prevTier,
            ClampTier = ClampTier,
            StateChanged = prev != State || prevTier != ClampTier,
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

    private string? CheckSensorFault(
        DateTime nowUtc,
        EcTelemetry ec,
        int? rawCpu,
        int? rawGpu,
        int? ecGpu,
        int? nvmlGpu,
        double? gpuPowerW,
        bool gpuAsleep,
        HwinfoTelemetry? hwinfo,
        bool? onAcPower)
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
            _cpuFlatTrackers.Reset();
            _cpuFlatMinDuty = null;
            _cpuFlatLastDuty = null;
        }
        else
        {
            _cpuUnchangedSinceUtc ??= nowUtc;
        }

        _cpuFlatTrackers.HwinfoCpuTemp.Update(hwinfo is { IsAvailable: true } ? hwinfo.CpuPackageTempC : null);
        _cpuFlatTrackers.HwinfoCpuPower.Update(hwinfo is { IsAvailable: true } ? hwinfo.CpuPackagePowerW : null);
        _cpuFlatTrackers.EcGpuTemp.Update(ecGpu);
        _cpuFlatTrackers.NvmlGpuTemp.Update(nvmlGpu);
        _cpuFlatTrackers.GpuPower.Update(gpuPowerW);

        var curModeTuple = (ec.AutoFanStatus, ec.FixedFanStatus, ec.StepFanStatus, ec.NvThermalTarget, ec.TurboMode, ec.WhisperMode, ec.AiBoostStatus, onAcPower);
        if (_lastEcModeTuple.HasValue && _lastEcModeTuple.Value != curModeTuple)
        {
            _lastEcModeChangeUtc = nowUtc;
            _cpuFlatMinDuty = null;
            _cpuFlatLastDuty = null;
        }
        _lastEcModeTuple = curModeTuple;

        bool ecModeStable = ec.FixedFanStatus != 1 &&
                            (!_lastEcModeChangeUtc.HasValue || (nowUtc - _lastEcModeChangeUtc.Value).TotalSeconds >= Config.StuckFanDutyModeCooldownSec);
        if (ecModeStable && ec.CpuFanDutyRaw.HasValue)
        {
            int curDuty = ec.CpuFanDutyRaw.Value;
            if (!_cpuFlatMinDuty.HasValue || curDuty < _cpuFlatMinDuty.Value)
                _cpuFlatMinDuty = curDuty;
            _cpuFlatLastDuty = curDuty;
        }
        else if (!ecModeStable)
        {
            _cpuFlatMinDuty = null;
            _cpuFlatLastDuty = null;
        }

        double cpuStuckSec = (nowUtc - _cpuUnchangedSinceUtc.Value).TotalSeconds;
        double gpuStuckSec = 0.0;
        if (!gpuAsleep && rawGpu.HasValue)
        {
            if (_lastRawGpu != rawGpu.Value)
            {
                _lastRawGpu = rawGpu.Value;
                _gpuUnchangedSinceUtc = nowUtc;
                _gpuFlatTrackers.Reset();
            }
            else
            {
                _gpuUnchangedSinceUtc ??= nowUtc;
            }

            _gpuFlatTrackers.HwinfoGpuHotspot.Update(hwinfo is { IsAvailable: true } ? hwinfo.GpuHotspotTempC : null);
            _gpuFlatTrackers.EcGpuTemp.Update(ecGpu);
            _gpuFlatTrackers.NvmlGpuTemp.Update(nvmlGpu);
            _gpuFlatTrackers.GpuPower.Update(gpuPowerW);
            _gpuFlatTrackers.HwinfoCpuPower.Update(hwinfo is { IsAvailable: true } ? hwinfo.CpuPackagePowerW : null);

            gpuStuckSec = (nowUtc - _gpuUnchangedSinceUtc.Value).TotalSeconds;
        }

        if (hwinfo is { IsAvailable: true, CpuPackageTempC: double curPkgC }
            && Math.Abs(curPkgC - rawCpu.Value) >= Config.HwinfoCpuDivergenceFaultC)
        {
            _hwinfoDivergentSinceUtc ??= nowUtc;
        }
        else
        {
            _hwinfoDivergentSinceUtc = null;
        }

        // Physics-correct stuck-sensor fault:
        // A flat reading is only a fault when an independent signal moves significantly (>= 3C or >= 15W)
        // or HWiNFO disagrees beyond the divergence bound; flat temp with flat power is steady state / idle.
        if (cpuStuckSec >= Config.StuckActiveFaultSec)
        {
            if (_hwinfoDivergentSinceUtc.HasValue
                && (nowUtc - _hwinfoDivergentSinceUtc.Value).TotalSeconds >= Config.HwinfoCpuDivergenceHoldSec
                && hwinfo is { IsAvailable: true, CpuPackageTempC: double pkgC })
            {
                return $"CPU temp stuck at {rawCpu.Value}C for {cpuStuckSec:F0}s while HWiNFO Pkg reads {pkgC:F1}C";
            }

            if (_cpuFlatTrackers.HwinfoCpuTemp.Swing >= Config.StuckIndependentTempDeltaC)
                return $"CPU temp stuck at {rawCpu.Value}C for {cpuStuckSec:F0}s while HWiNFO Pkg moved {_cpuFlatTrackers.HwinfoCpuTemp.Swing:F1}C";

            if (_cpuFlatTrackers.HwinfoCpuPower.Swing >= Config.StuckIndependentPowerDeltaW)
                return $"CPU temp stuck at {rawCpu.Value}C for {cpuStuckSec:F0}s while CPU power moved {_cpuFlatTrackers.HwinfoCpuPower.Swing:F0}W";

            bool hwCpuTempAvailable = hwinfo is { IsAvailable: true, CpuPackageTempC: not null };
            bool hwCpuPowerAvailable = hwinfo is { IsAvailable: true, CpuPackagePowerW: not null };
            // Without HWiNFO CPU telemetry, Eco 30W saturation holds CPU flat while GPU load/temp vary;
            // only fall back to GPU signals when BOTH EC CPU and GPU sensors are frozen simultaneously.
            bool bothCpuAndGpuFlat = !gpuAsleep && rawGpu.HasValue && gpuStuckSec >= Config.StuckActiveFaultSec;
            if (!hwCpuTempAvailable && bothCpuAndGpuFlat)
            {
                if (_gpuFlatTrackers.GpuPower.Swing >= Config.StuckIndependentPowerDeltaW)
                    return $"CPU & GPU temps stuck at {rawCpu.Value}/{rawGpu!.Value}C for {Math.Min(cpuStuckSec, gpuStuckSec):F0}s while GPU power moved {_gpuFlatTrackers.GpuPower.Swing:F0}W";

                if (_gpuFlatTrackers.NvmlGpuTemp.Swing >= Config.StuckIndependentTempDeltaC)
                    return $"CPU & GPU temps stuck at {rawCpu.Value}/{rawGpu!.Value}C for {Math.Min(cpuStuckSec, gpuStuckSec):F0}s while NVML GPU temp moved {_gpuFlatTrackers.NvmlGpuTemp.Swing:F1}C";
            }

            if (!hwCpuTempAvailable && !hwCpuPowerAvailable && ecModeStable && _cpuFlatMinDuty.HasValue && _cpuFlatLastDuty.HasValue)
            {
                int dutyRise = _cpuFlatLastDuty.Value - _cpuFlatMinDuty.Value;
                bool gpuDecoupled = gpuAsleep || (
                    (rawGpu ?? 0) < Config.StuckFanDutyMaxGpuTempC &&
                    Math.Max(_cpuFlatTrackers.NvmlGpuTemp.Swing, _cpuFlatTrackers.EcGpuTemp.Swing) < Config.StuckIndependentTempDeltaC &&
                    _cpuFlatTrackers.GpuPower.Swing < Config.StuckIndependentPowerDeltaW);
                bool isIdleZeroRpmSpinUp = _cpuFlatMinDuty.Value == 0 && _cpuFlatLastDuty.Value <= 75;
                if (gpuDecoupled && !isIdleZeroRpmSpinUp && _cpuFlatLastDuty.Value >= 95 && dutyRise >= Config.StuckFanDutyRiseDelta)
                {
                    return $"CPU temp stuck at {rawCpu.Value}C for {cpuStuckSec:F0}s while EC fan duty rose +{dutyRise} raw (GPU decoupled)";
                }
            }
        }

        if (!gpuAsleep && rawGpu.HasValue && gpuStuckSec >= Config.StuckActiveFaultSec)
        {
            if (_gpuFlatTrackers.GpuPower.Swing >= Config.StuckIndependentPowerDeltaW)
                return $"GPU temp stuck at {rawGpu.Value}C for {gpuStuckSec:F0}s while GPU power moved {_gpuFlatTrackers.GpuPower.Swing:F0}W";

            if (_gpuFlatTrackers.HwinfoGpuHotspot.Swing >= Config.StuckIndependentTempDeltaC)
                return $"GPU temp stuck at {rawGpu.Value}C for {gpuStuckSec:F0}s while HWiNFO Hotspot moved {_gpuFlatTrackers.HwinfoGpuHotspot.Swing:F1}C";

            if (_gpuFlatTrackers.EcGpuTemp.Swing >= Config.StuckIndependentTempDeltaC
                || _gpuFlatTrackers.NvmlGpuTemp.Swing >= Config.StuckIndependentTempDeltaC)
            {
                double maxSensorSwing = Math.Max(_gpuFlatTrackers.EcGpuTemp.Swing, _gpuFlatTrackers.NvmlGpuTemp.Swing);
                return $"GPU max temp stuck at {rawGpu.Value}C for {gpuStuckSec:F0}s while EC/NVML sensor moved {maxSensorSwing:F1}C";
            }

            if (!gpuPowerW.HasValue && (hwinfo == null || !hwinfo.GpuHotspotTempC.HasValue)
                && _gpuFlatTrackers.HwinfoCpuPower.Swing >= Config.StuckIndependentPowerDeltaW)
            {
                return $"GPU temp stuck at {rawGpu.Value}C for {gpuStuckSec:F0}s while CPU power moved {_gpuFlatTrackers.HwinfoCpuPower.Swing:F0}W";
            }
        }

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
            // Hold buffer[0] on sample 2 so single spikes at n=2 are suppressed until n=3 confirms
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
        if (logOnly)
        {
            return action switch
            {
                GovernorAction.WouldRampFans => "[LOG-ONLY] WOULD_RAMP_FANS + notify",
                GovernorAction.WouldClampPower => "[LOG-ONLY] WOULD_CLAMP_MODERATE + ramp fans + notify",
                GovernorAction.WouldEscalateToHardClamp => "[LOG-ONLY] WOULD_CLAMP_HARD + ramp fans + notify",
                GovernorAction.WouldStepDownToModerate => "[LOG-ONLY] WOULD_STEP_DOWN_TO_MODERATE (relax hard -> moderate clamp)",
                GovernorAction.WouldStepDownToWarning => "[LOG-ONLY] WOULD_STEP_DOWN (release power clamp, keep Warning fans)",
                GovernorAction.WouldReleaseToNormal => "[LOG-ONLY] WOULD_RELEASE_TO_NORMAL (restore profile)",
                GovernorAction.WouldRestoreFirmware => "[LOG-ONLY] WOULD_RESTORE_FIRMWARE + alert",
                _ => "NO_ACTION"
            };
        }

        return action switch
        {
            GovernorAction.WouldRampFans => "RAMP_FANS + notify",
            GovernorAction.WouldClampPower => "CLAMP_MODERATE + ramp fans + notify",
            GovernorAction.WouldEscalateToHardClamp => "CLAMP_HARD + ramp fans + notify",
            GovernorAction.WouldStepDownToModerate => "STEP_DOWN_TO_MODERATE (relax hard -> moderate clamp)",
            GovernorAction.WouldStepDownToWarning => "STEP_DOWN (release power clamp, keep Warning fans)",
            GovernorAction.WouldReleaseToNormal => "RELEASE_TO_NORMAL (restore profile)",
            GovernorAction.WouldRestoreFirmware => "RESTORE_FIRMWARE + alert",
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
