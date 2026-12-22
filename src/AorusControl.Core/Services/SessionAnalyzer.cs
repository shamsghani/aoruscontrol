using System.Globalization;
using System.Text;
using System.Text.Json;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public sealed record ChannelStats(int SampleCount, double? Min, double? Avg, double? P95, double? Max);

public sealed record EventMarkEntry(
    DateTime TimestampLocal,
    string Tag,
    double? CpuC,
    double? CpuPkgC,
    double? GpuC,
    double? GpuHotspotC,
    double? GpuPowerW,
    double? CpuPkgPowerW,
    int? Fan1Rpm,
    int? Fan2Rpm);

public sealed record GovernorTriggerEvent(
    DateTime TimestampLocal,
    string Action,
    string StateTransition,
    double? CpuTempC,
    double? GpuTempC,
    double? PreRiseCpuCPerSec,
    double? PreRiseGpuCPerSec,
    string PredictorTiming); // "early", "on time", "late", "step-down", "fault"

public sealed record CompanionAppsReport(
    int RecordedRowCount,
    int TotalRowCount,
    int GccRunningRows,
    int AutoPowerPlanRunningRows,
    int AfterburnerRunningRows,
    string GccStatus,
    string AutoPowerPlanStatus,
    string AfterburnerStatus);

public sealed record LegacyReplayTransition(
    DateTime TimestampLocal,
    string Transition,
    string Action,
    int GpuTempC,
    double? GpuFilteredC,
    double? GpuSlopeCPerSec,
    double? GpuProjectedC,
    double? PowerWatts,
    string Reason);

public sealed record LegacyReplayReport
{
    public string CsvPath { get; init; } = string.Empty;
    public string Format { get; init; } = string.Empty;
    public bool Interpolated1Hz { get; init; }
    public int RawSampleCount { get; init; }
    public int EvaluatedSampleCount { get; init; }
    public double MedianRawCadenceSec { get; init; }
    public double DurationSeconds { get; init; }
    public int GpuMinC { get; init; }
    public int GpuMaxC { get; init; }
    public double? PeakPowerW { get; init; }
    public double? PeakGpuSlopeCPerSec { get; init; }
    public string FinalState { get; init; } = string.Empty;
    public IReadOnlyList<LegacyReplayTransition> Transitions { get; init; } = [];
}

public sealed record SessionSummaryReport
{
    public string CsvPath { get; init; } = string.Empty;
    public bool IsGovernorReplay { get; init; }
    public DateTime? StartLocal { get; init; }
    public DateTime? EndLocal { get; init; }
    public double DurationSeconds { get; init; }
    public int RowCount { get; init; }
    public double AcDurationSeconds { get; init; }
    public double BatteryDurationSeconds { get; init; }

    public ChannelStats EcCpuTempC { get; init; } = new(0, null, null, null, null);
    public ChannelStats HwinfoCpuPkgTempC { get; init; } = new(0, null, null, null, null);
    public ChannelStats HwinfoCoreMaxTempC { get; init; } = new(0, null, null, null, null);
    public ChannelStats HwinfoCpuPkgPowerW { get; init; } = new(0, null, null, null, null);
    public ChannelStats GpuTempC { get; init; } = new(0, null, null, null, null);
    public ChannelStats GpuHotspotTempC { get; init; } = new(0, null, null, null, null);
    public ChannelStats GpuPowerW { get; init; } = new(0, null, null, null, null);
    public ChannelStats Fan1Rpm { get; init; } = new(0, null, null, null, null);
    public ChannelStats Fan2Rpm { get; init; } = new(0, null, null, null, null);
    public ChannelStats PcoreMaxMHz { get; init; } = new(0, null, null, null, null);
    public ChannelStats EcoreMaxMHz { get; init; } = new(0, null, null, null, null);

    public double CpuTimeAboveWarnSec { get; init; }   // > 87 C
    public double CpuTimeAboveAlarmSec { get; init; }  // >= 88 C
    public double CpuTimeAboveClampSec { get; init; }  // > 95 C
    public double GpuTimeAboveWarnSec { get; init; }   // > 80 C
    public double GpuTimeAboveAlarmSec { get; init; }  // >= 82 C
    public double GpuTimeAboveClampSec { get; init; }  // > 85 C

    public double BatteryDrainOnAcSeconds { get; init; }
    public double SuspectedBatterySignFlipSeconds { get; init; }
    public double? MinBatteryRateOnAcWatts { get; init; }
    public int HwinfoThermalThrottleHitCount { get; init; }
    public int HwinfoPowerLimitHitCount { get; init; }
    public int NvmlThermalThrottleHitCount { get; init; }

    public CompanionAppsReport? CompanionApps { get; init; }
    public IReadOnlyDictionary<string, ChannelStats> HwinfoAuxTempStats { get; init; } = new Dictionary<string, ChannelStats>();

    public int WouldWarnCount { get; init; }
    public int WouldClampCount { get; init; }
    public int WouldModerateClampCount { get; init; }
    public int WouldHardClampCount { get; init; }
    public int WouldStepDownCount { get; init; }
    public int WouldReleaseCount { get; init; }
    public int SensorFaultCount { get; init; }
    public int RecordedGuardCutoffRowCount { get; init; }
    public DateTime? FirstRecordedGuardCutoffLocal { get; init; }
    public string? FirstRecordedGuardCutoffMessage { get; init; }

    public int EarlyPredictorCount { get; init; }
    public int OnTimePredictorCount { get; init; }
    public int LatePredictorCount { get; init; }

    public IReadOnlyList<EventMarkEntry> Marks { get; init; } = [];
    public IReadOnlyList<GovernorTriggerEvent> Triggers { get; init; } = [];
    public IReadOnlyList<string> ThresholdProposals { get; init; } = [];
}

public sealed record FullCsvGuardCutoffScanResult
{
    public string CsvPath { get; init; } = string.Empty;
    public int TotalRows { get; init; }
    public int CutoffRowCount { get; init; }
    public DateTime? FirstCutoffLocal { get; init; }
    public string? FirstCutoffMessage { get; init; }
    public DateTime? LastCutoffLocal { get; init; }
    public bool HasCutoff => CutoffRowCount > 0;
}

public sealed record ThermalGuardReplayReport
{
    public string CsvPath { get; init; } = string.Empty;
    public int RowCount { get; init; }
    public int WarningRowCount { get; init; }
    public int CutoffRowCount { get; init; }
    public int TriggerRowCount { get; init; }
    public DateTime? FirstWarningLocal { get; init; }
    public string? FirstWarningMessage { get; init; }
    public DateTime? FirstCutoffLocal { get; init; }
    public string? FirstCutoffMessage { get; init; }
    public int? PeakCpuC { get; init; }
    public int? PeakGpuC { get; init; }
}

/// <summary>
/// Summarizes Stage 4 telemetry CSV sessions (optionally merged with an external HWiNFO CSV),
/// tracks predictor earliness/lateness, battery drain on AC, and generates threshold proposals
/// without altering any default settings.
/// </summary>
public static class SessionAnalyzer
{
    private const int MaxStoredListEntries = 5000;
    private const int MaxSlidingHistoryRows = 256;

    /// <summary>
    /// Bounded-memory streaming channel statistics accumulator.
    /// Keeps exact samples up to MaxP95Buffer (8192, ~2.3 h at 1 Hz) so P95 is exact for all
    /// normal sessions; beyond that uses deterministic reservoir sampling (Random(42)) so
    /// per-channel memory stays O(1) (&lt;= 64 KB) on arbitrarily large CSV files.
    /// </summary>
    private sealed class BoundedChannelStats
    {
        private const int MaxP95Buffer = 8192;
        private readonly List<double> _samples = [];
        private readonly Random _rng = new(42);
        private int _count;
        private double _min = double.MaxValue;
        private double _max = double.MinValue;
        private double _sum;

        public int Count => _count;
        public double? Max => _count > 0 ? Math.Round(_max, 1) : null;

        public void Add(double value)
        {
            _count++;
            _sum += value;
            if (value < _min) _min = value;
            if (value > _max) _max = value;

            if (_samples.Count < MaxP95Buffer)
            {
                _samples.Add(value);
            }
            else
            {
                int slot = _rng.Next(_count);
                if (slot < MaxP95Buffer)
                    _samples[slot] = value;
            }
        }

        public ChannelStats ToChannelStats()
        {
            if (_count == 0)
                return new ChannelStats(0, null, null, null, null);

            _samples.Sort();
            int p95Idx = Math.Clamp((int)Math.Ceiling(_samples.Count * 0.95) - 1, 0, _samples.Count - 1);
            return new ChannelStats(
                _count,
                Math.Round(_min, 1),
                Math.Round(_sum / _count, 1),
                Math.Round(_samples[p95Idx], 1),
                Math.Round(_max, 1));
        }
    }

    private sealed record SlidingRow(
        DateTime Ts,
        double? CpuEffC,
        double? GpuC,
        string GovAction);

    private sealed class PendingWarningTrigger
    {
        public required DateTime TriggerTs { get; init; }
        public required int TriggerListIndex { get; init; }
        public required bool AlreadyOverWarn { get; init; }
        public bool CrossedWarnWithin20s { get; set; }
        public DateTime? FirstClampTs { get; set; }
    }

    private sealed record RowData(
        DateTime Ts,
        bool? OnAc,
        double? BatteryRateW,
        int? BatteryRemainingMWh,
        bool DrainOnAc,
        bool SuspectedSignFlip,
        double? EcCpuC,
        double? GpuEcC,
        bool GpuEcZero,
        double? GpuNvmlC,
        double? GpuC,
        double? GpuPowerW,
        int? Fan1Rpm,
        int? Fan2Rpm,
        int? CpuFanDutyRaw,
        int? GpuFanDutyRaw,
        int? AutoFanStatus,
        int? FixedFanStatus,
        int? StepFanStatus,
        int? NvThermalTarget,
        int? PcoreMaxMHz,
        int? EcoreMaxMHz,
        double? CpuPkgC,
        double? CoreMaxC,
        double? CpuPkgW,
        double? GpuHotspotC,
        string HwinfoThrottle,
        string NvmlThrottle,
        string GovState,
        string GovAction,
        double? CpuSlope,
        double? GpuSlope,
        string EventMark,
        string HwinfoAuxTempsRaw,
        string RunningAppsRaw);

    public static SessionSummaryReport AnalyzeCsv(
        string csvPath,
        GovernorConfig? config = null,
        string? optionalHwinfoCsvPath = null,
        bool replayGovernor = false,
        bool ignoreHwinfo = false)
    {
        if (!File.Exists(csvPath))
            throw new FileNotFoundException("Telemetry CSV not found.", csvPath);

        GovernorConfig cfg = config ?? new GovernorConfig();
        Dictionary<long, (double? PkgC, double? CoreMaxC, double? PkgW, double? HotC, string Throt)>? hwinfoBySec =
            !string.IsNullOrWhiteSpace(optionalHwinfoCsvPath) && File.Exists(optionalHwinfoCsvPath)
                ? LoadExternalHwinfoCsv(optionalHwinfoCsvPath)
                : null;

        using var fs = new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sr = new StreamReader(fs, Encoding.UTF8);

        string? headerLine = sr.ReadLine();
        if (headerLine == null)
            return new SessionSummaryReport { CsvPath = csvPath, IsGovernorReplay = replayGovernor, RowCount = 0, ThresholdProposals = ["Insufficient samples (< 1 row) to propose threshold changes."] };

        List<string> hdr = SplitCsvLine(headerLine);
        var col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < hdr.Count; i++)
            col[hdr[i].Trim()] = i;

        var acDrainTracker = new AcBatteryDrainTracker();
        TemperatureGovernor? replayGov = replayGovernor ? new TemperatureGovernor(cfg) : null;

        int rowCount = 0;
        DateTime? firstTs = null;
        DateTime? lastTs = null;
        RowData? prevRow = null;
        string prevGovState = "";

        double totalDur = 0, acDur = 0, batDur = 0, drainAcDur = 0, signFlipDur = 0;
        double cpuWarnDur = 0, cpuAlarmDur = 0, cpuClampDur = 0;
        double gpuWarnDur = 0, gpuAlarmDur = 0, gpuClampDur = 0;
        double? minAcRate = null;
        int hwThermalThrotHits = 0, hwPwrLimHits = 0, nvmlThrotHits = 0;

        int recordedCutoffRows = 0;
        DateTime? firstCutoffLocal = null;
        string? firstCutoffMessage = null;

        var marks = new List<EventMarkEntry>();
        var triggers = new List<GovernorTriggerEvent>();
        var pendingWarnings = new Queue<PendingWarningTrigger>();
        var slidingHistory = new Queue<SlidingRow>();

        var ecCpuAcc = new BoundedChannelStats();
        var pkgAcc = new BoundedChannelStats();
        var coreMaxAcc = new BoundedChannelStats();
        var pkgPowerAcc = new BoundedChannelStats();
        var gpuAcc = new BoundedChannelStats();
        var hotAcc = new BoundedChannelStats();
        var gPwrAcc = new BoundedChannelStats();
        var f1Acc = new BoundedChannelStats();
        var f2Acc = new BoundedChannelStats();
        var pClkAcc = new BoundedChannelStats();
        var eClkAcc = new BoundedChannelStats();
        var auxBuckets = new Dictionary<string, BoundedChannelStats>(StringComparer.OrdinalIgnoreCase);

        int appRecordedRows = 0, gccRows = 0, appPlanRows = 0, afterburnerRows = 0;
        int warnCnt = 0, modClampCnt = 0, hardClampCnt = 0, stepCnt = 0, relCnt = 0, faultCnt = 0;
        int earlyCnt = 0, onTimeCnt = 0, lateCnt = 0;

        void FinalizeWarning(PendingWarningTrigger pw)
        {
            string timing;
            if (pw.FirstClampTs.HasValue && (pw.FirstClampTs.Value - pw.TriggerTs).TotalSeconds < 5.0)
                timing = "late";
            else if (!pw.AlreadyOverWarn && !pw.CrossedWarnWithin20s)
                timing = "early";
            else
                timing = "on time";

            if (timing == "early") earlyCnt++;
            else if (timing == "on time") onTimeCnt++;
            else if (timing == "late") lateCnt++;

            if (pw.TriggerListIndex >= 0 && pw.TriggerListIndex < triggers.Count)
                triggers[pw.TriggerListIndex] = triggers[pw.TriggerListIndex] with { PredictorTiming = timing };
        }

        void ProcessRow(RowData row, double dt, bool includeInTotalDuration)
        {
            if (includeInTotalDuration) totalDur += dt;

            if (row.OnAc == true) acDur += dt;
            else if (row.OnAc == false) batDur += dt;

            if (row.OnAc == true && row.BatteryRateW.HasValue)
                minAcRate = minAcRate.HasValue ? Math.Min(minAcRate.Value, row.BatteryRateW.Value) : row.BatteryRateW.Value;
            if (row.DrainOnAc) drainAcDur += dt;
            else if (row.SuspectedSignFlip) signFlipDur += dt;

            double? cpuEff = row.CpuPkgC ?? row.EcCpuC;
            if (cpuEff.HasValue)
            {
                if (cpuEff.Value > cfg.CpuWarnC) cpuWarnDur += dt;
                if (cpuEff.Value >= 88.0) cpuAlarmDur += dt;
                if (cpuEff.Value > cfg.CpuClampC) cpuClampDur += dt;
            }

            if (row.GpuC.HasValue)
            {
                if (row.GpuC.Value > cfg.GpuWarnC) gpuWarnDur += dt;
                if (row.GpuC.Value >= 82.0) gpuAlarmDur += dt;
                if (row.GpuC.Value > cfg.GpuClampC) gpuClampDur += dt;
            }

            if (row.EcCpuC.HasValue) ecCpuAcc.Add(row.EcCpuC.Value);
            if (row.CpuPkgC.HasValue) pkgAcc.Add(row.CpuPkgC.Value);
            if (row.CoreMaxC.HasValue) coreMaxAcc.Add(row.CoreMaxC.Value);
            if (row.CpuPkgW.HasValue) pkgPowerAcc.Add(row.CpuPkgW.Value);
            if (row.GpuC.HasValue) gpuAcc.Add(row.GpuC.Value);
            if (row.GpuHotspotC.HasValue) hotAcc.Add(row.GpuHotspotC.Value);
            if (row.GpuPowerW.HasValue) gPwrAcc.Add(row.GpuPowerW.Value);
            if (row.Fan1Rpm.HasValue) f1Acc.Add(row.Fan1Rpm.Value);
            if (row.Fan2Rpm.HasValue) f2Acc.Add(row.Fan2Rpm.Value);
            if (row.PcoreMaxMHz.HasValue) pClkAcc.Add(row.PcoreMaxMHz.Value);
            if (row.EcoreMaxMHz.HasValue) eClkAcc.Add(row.EcoreMaxMHz.Value);

            if (!string.IsNullOrEmpty(row.HwinfoThrottle) && !row.HwinfoThrottle.Equals("None", StringComparison.OrdinalIgnoreCase))
            {
                if (row.HwinfoThrottle.Contains("ThermThrot", StringComparison.OrdinalIgnoreCase)
                    || row.HwinfoThrottle.Contains("PROCHOT", StringComparison.OrdinalIgnoreCase))
                {
                    hwThermalThrotHits++;
                }
                if (row.HwinfoThrottle.Contains("PwrLimExceeded", StringComparison.OrdinalIgnoreCase))
                {
                    hwPwrLimHits++;
                }
            }
            if (row.NvmlThrottle.Contains("Thermal", StringComparison.OrdinalIgnoreCase))
                nvmlThrotHits++;

            ParseAuxTempsInto(row.HwinfoAuxTempsRaw, auxBuckets);
            CompanionAppsStatus? appStatus = CompanionAppsStatus.ParseSummary(row.RunningAppsRaw);
            if (appStatus != null)
            {
                appRecordedRows++;
                if (appStatus.GccRunning) gccRows++;
                if (appStatus.AutoPowerPlanRunning) appPlanRows++;
                if (appStatus.AfterburnerRunning) afterburnerRows++;
            }

            if (!string.IsNullOrWhiteSpace(row.EventMark) && marks.Count < MaxStoredListEntries)
            {
                marks.Add(new EventMarkEntry(row.Ts, row.EventMark, row.EcCpuC, row.CpuPkgC, row.GpuC, row.GpuHotspotC, row.GpuPowerW, row.CpuPkgW, row.Fan1Rpm, row.Fan2Rpm));
            }

            // Update any in-flight warning timing windows
            while (pendingWarnings.Count > 0 && (row.Ts - pendingWarnings.Peek().TriggerTs).TotalSeconds > 20.0)
                FinalizeWarning(pendingWarnings.Dequeue());

            foreach (PendingWarningTrigger pw in pendingWarnings)
            {
                double jCpu = cpuEff ?? 0;
                double jGpu = row.GpuC ?? 0;
                if (jCpu > cfg.CpuWarnC || jGpu > cfg.GpuWarnC) pw.CrossedWarnWithin20s = true;
                if (!pw.FirstClampTs.HasValue && (jCpu > cfg.CpuClampC || jGpu > cfg.GpuClampC || row.GovAction is "WouldClampPower" or "WouldEscalateToHardClamp"))
                    pw.FirstClampTs = row.Ts;
            }

            bool isTransition = !string.IsNullOrWhiteSpace(row.GovAction) && !row.GovAction.Equals("None", StringComparison.OrdinalIgnoreCase);
            if (isTransition)
            {
                double? riseCpu = row.CpuSlope ?? EstimatePreTriggerSlope(slidingHistory, row.Ts, cpuEff, static x => x.CpuEffC);
                double? riseGpu = row.GpuSlope ?? EstimatePreTriggerSlope(slidingHistory, row.Ts, row.GpuC, static x => x.GpuC);
                string timing = "n/a";
                bool enqueueWarning = false;

                switch (row.GovAction)
                {
                    case "WouldRampFans":
                        warnCnt++;
                        timing = "pending";
                        enqueueWarning = true;
                        break;
                    case "WouldClampPower":
                        modClampCnt++;
                        timing = ClassifyClampTiming(slidingHistory, row.Ts);
                        if (timing == "late") lateCnt++;
                        break;
                    case "WouldEscalateToHardClamp":
                        hardClampCnt++;
                        timing = ClassifyClampTiming(slidingHistory, row.Ts);
                        if (timing == "late") lateCnt++;
                        break;
                    case "WouldStepDownToModerate":
                    case "WouldStepDownToWarning":
                        stepCnt++;
                        timing = "step-down";
                        break;
                    case "WouldReleaseToNormal":
                        relCnt++;
                        timing = "release";
                        break;
                    case "WouldRestoreFirmware":
                        faultCnt++;
                        timing = "fault";
                        break;
                }

                int triggerIdx = -1;
                if (triggers.Count < MaxStoredListEntries)
                {
                    triggerIdx = triggers.Count;
                    triggers.Add(new GovernorTriggerEvent(
                        row.Ts,
                        row.GovAction,
                        $"{prevGovState} -> {row.GovState}",
                        cpuEff,
                        row.GpuC,
                        riseCpu,
                        riseGpu,
                        timing));
                }

                if (enqueueWarning)
                {
                    bool alreadyOverWarn = (cpuEff ?? 0) > cfg.CpuWarnC || (row.GpuC ?? 0) > cfg.GpuWarnC;
                    pendingWarnings.Enqueue(new PendingWarningTrigger
                    {
                        TriggerTs = row.Ts,
                        TriggerListIndex = triggerIdx,
                        AlreadyOverWarn = alreadyOverWarn,
                        CrossedWarnWithin20s = alreadyOverWarn
                    });
                }
            }

            slidingHistory.Enqueue(new SlidingRow(row.Ts, cpuEff, row.GpuC, row.GovAction));
            while (slidingHistory.Count > MaxSlidingHistoryRows ||
                   (slidingHistory.Count > 0 && (row.Ts - slidingHistory.Peek().Ts).TotalSeconds > 65.0))
            {
                slidingHistory.Dequeue();
            }

            prevGovState = row.GovState;
        }

        while (sr.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            List<string> f = SplitCsvLine(line);
            if (f.Count < 4) continue;
            if (!DateTime.TryParse(GetStr(f, col, "timestamp_local"), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime ts))
                continue;

            rowCount++;
            if (!firstTs.HasValue) firstTs = ts;
            lastTs = ts;

            string guardState = GetStr(f, col, "guard_state");
            if (string.Equals(guardState, "Cutoff", StringComparison.OrdinalIgnoreCase))
            {
                recordedCutoffRows++;
                if (!firstCutoffLocal.HasValue)
                {
                    firstCutoffLocal = ts;
                    firstCutoffMessage = GetStr(f, col, "guard_message");
                }
            }

            double? ecCpu = GetDbl(f, col, "cpu_temp_c");
            double? gpuNv = GetDbl(f, col, "gpu_temp_nvml_c");
            double? gpuEcRaw = GetDbl(f, col, "gpu_temp_ec_c");
            bool gpuEcZero = gpuEcRaw.HasValue && gpuEcRaw.Value == 0.0;
            double? gpuEc = gpuEcZero ? null : gpuEcRaw;
            double? gpuT = MaxNullable(gpuNv, gpuEc);

            double? gPwr = TelemetrySanity.SanitizeGpuPowerWatts(GetDbl(f, col, "gpu_power_w"), out _);
            bool? onAc = GetBool(f, col, "on_ac");
            double? battRate = GetDbl(f, col, "battery_rate_w");
            int? battRemMWh = GetInt(f, col, "battery_rem_mwh");
            DateTime utcTs = DateTime.SpecifyKind(ts, DateTimeKind.Local).ToUniversalTime();
            AcBatteryDrainState drainState = acDrainTracker.Update(utcTs, onAc, battRate, battRemMWh);

            int? cpuDutyRaw = GetInt(f, col, "cpu_duty_raw");
            int? gpuDutyRaw = GetInt(f, col, "gpu_duty_raw");
            int? fan1Rpm = TelemetrySanity.SanitizeFanRpm(GetInt(f, col, "fan1_rpm"), cpuDutyRaw);
            int? fan2Rpm = TelemetrySanity.SanitizeFanRpm(GetInt(f, col, "fan2_rpm"), gpuDutyRaw);

            double? pkgC = ignoreHwinfo ? null : GetDbl(f, col, "hwinfo_cpu_pkg_c");
            double? coreMaxC = ignoreHwinfo ? null : GetDbl(f, col, "hwinfo_core_max_c");
            double? pkgW = ignoreHwinfo ? null : GetDbl(f, col, "hwinfo_cpu_pkg_w");
            double? hotC = ignoreHwinfo ? null : GetDbl(f, col, "hwinfo_gpu_hotspot_c");
            string hwThrot = ignoreHwinfo ? "" : GetStr(f, col, "hwinfo_throttle_flags");

            if (!ignoreHwinfo && hwinfoBySec != null && hwinfoBySec.TryGetValue(new DateTimeOffset(ts).ToUnixTimeSeconds(), out var ext))
            {
                pkgC ??= ext.PkgC;
                coreMaxC ??= ext.CoreMaxC;
                pkgW ??= ext.PkgW;
                hotC ??= ext.HotC;
                if (string.IsNullOrEmpty(hwThrot) || hwThrot == "None")
                    hwThrot = ext.Throt;
            }

            var row = new RowData(
                ts,
                onAc,
                battRate,
                battRemMWh,
                drainState.IsConfirmedDrain,
                drainState.IsSuspectedSignFlip,
                ecCpu,
                gpuEc,
                gpuEcZero,
                gpuNv,
                gpuT,
                gPwr,
                fan1Rpm,
                fan2Rpm,
                cpuDutyRaw,
                gpuDutyRaw,
                GetInt(f, col, "auto_fan"),
                GetInt(f, col, "fixed_fan"),
                GetInt(f, col, "step_fan"),
                GetInt(f, col, "nv_thermal_target"),
                GetInt(f, col, "pcore_max_mhz"),
                GetInt(f, col, "ecore_max_mhz"),
                pkgC,
                coreMaxC,
                pkgW,
                hotC,
                hwThrot,
                GetStr(f, col, "gpu_throttle"),
                GetStr(f, col, "gov_state"),
                GetStr(f, col, "gov_action"),
                GetDbl(f, col, "cpu_slope_cs"),
                GetDbl(f, col, "gpu_slope_cs"),
                GetStr(f, col, "event_mark"),
                ignoreHwinfo ? "" : GetStr(f, col, "hwinfo_aux_temps"),
                GetStr(f, col, "running_apps"));

            if (replayGov != null)
            {
                var ec = new EcTelemetry
                {
                    IsAvailable = row.EcCpuC.HasValue || row.GpuEcC.HasValue || row.GpuEcZero || row.Fan1Rpm.HasValue || row.Fan2Rpm.HasValue,
                    CpuTempC = RoundInt(row.EcCpuC),
                    GpuTempC = row.GpuEcZero ? 0 : RoundInt(row.GpuEcC),
                    GpuTempSleeping = row.GpuEcZero,
                    Fan1Rpm = row.Fan1Rpm,
                    Fan2Rpm = row.Fan2Rpm,
                    CpuFanDutyRaw = row.CpuFanDutyRaw,
                    GpuFanDutyRaw = row.GpuFanDutyRaw,
                    AutoFanStatus = row.AutoFanStatus,
                    FixedFanStatus = row.FixedFanStatus,
                    StepFanStatus = row.StepFanStatus,
                    NvThermalTarget = row.NvThermalTarget
                };
                var gpu = new GpuTelemetry
                {
                    IsAvailable = row.GpuNvmlC.HasValue || row.GpuPowerW.HasValue,
                    TempC = RoundInt(row.GpuNvmlC),
                    PowerWatts = row.GpuPowerW
                };
                HwinfoTelemetry? hw = (row.CpuPkgC.HasValue || row.CpuPkgW.HasValue || row.GpuHotspotC.HasValue)
                    ? new HwinfoTelemetry
                    {
                        IsAvailable = true,
                        CpuPackageTempC = row.CpuPkgC,
                        CpuPackagePowerW = row.CpuPkgW,
                        GpuHotspotTempC = row.GpuHotspotC
                    }
                    : null;

                GovernorEvaluation ev = replayGov.Evaluate(utcTs, ec, gpu, row.OnAc, hw);
                row = row with
                {
                    GovState = ev.StateDisplayName,
                    GovAction = ev.IntendedAction == GovernorAction.None ? "None" : ev.IntendedAction.ToString(),
                    CpuSlope = ev.Cpu.SlopeCPerSec,
                    GpuSlope = ev.Gpu.SlopeCPerSec
                };
            }

            if (prevRow != null)
            {
                double dt = Math.Clamp((row.Ts - prevRow.Ts).TotalSeconds, 0.1, 5.0);
                ProcessRow(prevRow, dt, includeInTotalDuration: true);
            }
            prevRow = row;
        }

        if (rowCount == 0)
            return new SessionSummaryReport { CsvPath = csvPath, IsGovernorReplay = replayGovernor, RowCount = 0, ThresholdProposals = ["No valid timestamped rows parsed."] };

        if (prevRow != null)
            ProcessRow(prevRow, 1.0, includeInTotalDuration: false);

        while (pendingWarnings.Count > 0)
            FinalizeWarning(pendingWarnings.Dequeue());

        ChannelStats ecCpuStats = ecCpuAcc.ToChannelStats();
        ChannelStats pkgStats = pkgAcc.ToChannelStats();
        ChannelStats coreMaxStats = coreMaxAcc.ToChannelStats();
        ChannelStats pkgPowerStats = pkgPowerAcc.ToChannelStats();
        ChannelStats gpuStats = gpuAcc.ToChannelStats();
        ChannelStats hotStats = hotAcc.ToChannelStats();
        ChannelStats gPwrStats = gPwrAcc.ToChannelStats();
        ChannelStats f1Stats = f1Acc.ToChannelStats();
        ChannelStats f2Stats = f2Acc.ToChannelStats();
        ChannelStats pClkStats = pClkAcc.ToChannelStats();
        ChannelStats eClkStats = eClkAcc.ToChannelStats();

        var auxStats = auxBuckets
            .Select(kv => new KeyValuePair<string, ChannelStats>(kv.Key, kv.Value.ToChannelStats()))
            .OrderByDescending(kv => kv.Value.Max ?? double.MinValue)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        var companionApps = new CompanionAppsReport(
            appRecordedRows,
            rowCount,
            gccRows,
            appPlanRows,
            afterburnerRows,
            FormatAppPresence(gccRows, appRecordedRows),
            FormatAppPresence(appPlanRows, appRecordedRows),
            FormatAppPresence(afterburnerRows, appRecordedRows));

        int clampCnt = modClampCnt + hardClampCnt;
        List<string> proposals = BuildThresholdProposals(
            cfg, ecCpuStats, pkgStats, gpuStats, hotStats,
            drainAcDur, minAcRate, hwThermalThrotHits, nvmlThrotHits,
            earlyCnt, onTimeCnt, lateCnt, warnCnt, clampCnt);

        return new SessionSummaryReport
        {
            CsvPath = csvPath,
            IsGovernorReplay = replayGovernor,
            StartLocal = firstTs,
            EndLocal = lastTs,
            DurationSeconds = Math.Round(totalDur, 1),
            RowCount = rowCount,
            AcDurationSeconds = Math.Round(acDur, 1),
            BatteryDurationSeconds = Math.Round(batDur, 1),
            EcCpuTempC = ecCpuStats,
            HwinfoCpuPkgTempC = pkgStats,
            HwinfoCoreMaxTempC = coreMaxStats,
            HwinfoCpuPkgPowerW = pkgPowerStats,
            GpuTempC = gpuStats,
            GpuHotspotTempC = hotStats,
            GpuPowerW = gPwrStats,
            Fan1Rpm = f1Stats,
            Fan2Rpm = f2Stats,
            PcoreMaxMHz = pClkStats,
            EcoreMaxMHz = eClkStats,
            CpuTimeAboveWarnSec = Math.Round(cpuWarnDur, 1),
            CpuTimeAboveAlarmSec = Math.Round(cpuAlarmDur, 1),
            CpuTimeAboveClampSec = Math.Round(cpuClampDur, 1),
            GpuTimeAboveWarnSec = Math.Round(gpuWarnDur, 1),
            GpuTimeAboveAlarmSec = Math.Round(gpuAlarmDur, 1),
            GpuTimeAboveClampSec = Math.Round(gpuClampDur, 1),
            BatteryDrainOnAcSeconds = Math.Round(drainAcDur, 1),
            SuspectedBatterySignFlipSeconds = Math.Round(signFlipDur, 1),
            MinBatteryRateOnAcWatts = minAcRate,
            HwinfoThermalThrottleHitCount = hwThermalThrotHits,
            HwinfoPowerLimitHitCount = hwPwrLimHits,
            NvmlThermalThrottleHitCount = nvmlThrotHits,
            CompanionApps = companionApps,
            HwinfoAuxTempStats = auxStats,
            WouldWarnCount = warnCnt,
            WouldClampCount = clampCnt,
            WouldModerateClampCount = modClampCnt,
            WouldHardClampCount = hardClampCnt,
            WouldStepDownCount = stepCnt,
            WouldReleaseCount = relCnt,
            SensorFaultCount = faultCnt,
            RecordedGuardCutoffRowCount = recordedCutoffRows,
            FirstRecordedGuardCutoffLocal = firstCutoffLocal,
            FirstRecordedGuardCutoffMessage = firstCutoffMessage,
            EarlyPredictorCount = earlyCnt,
            OnTimePredictorCount = onTimeCnt,
            LatePredictorCount = lateCnt,
            Marks = marks,
            Triggers = triggers,
            ThresholdProposals = proposals
        };
    }

    public static (string MarkdownPath, string JsonPath) SaveReport(SessionSummaryReport report, string? outputDir = null)
    {
        string dir = string.IsNullOrWhiteSpace(outputDir)
            ? (Path.GetDirectoryName(report.CsvPath) ?? AppContext.BaseDirectory)
            : outputDir;
        Directory.CreateDirectory(dir);

        string stamp = (report.StartLocal ?? DateTime.Now).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string suffix = report.IsGovernorReplay ? "-replay" : string.Empty;
        string mdPath = Path.Combine(dir, $"summary-{stamp}{suffix}.md");
        string jsonPath = Path.Combine(dir, $"summary-{stamp}{suffix}.json");

        File.WriteAllText(mdPath, FormatMarkdownReport(report), new UTF8Encoding(false));
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        return (mdPath, jsonPath);
    }

    public static string FormatMarkdownReport(SessionSummaryReport r)
    {
        var sb = new StringBuilder();
        string titleMode = r.IsGovernorReplay ? " [OFFLINE GOVERNOR REPLAY]" : string.Empty;
        sb.AppendLine($"# Stage 4 Session Summary{titleMode} — {Path.GetFileName(r.CsvPath)}");
        sb.AppendLine($"- **Window:** {r.StartLocal:yyyy-MM-dd HH:mm:ss} -> {r.EndLocal:HH:mm:ss} ({r.DurationSeconds:F0} s, {r.RowCount} rows; AC={r.AcDurationSeconds:F0}s, Batt={r.BatteryDurationSeconds:F0}s)");
        if (r.CompanionApps is { } apps)
            sb.AppendLine($"- **Companion Apps:** GCC={apps.GccStatus} | AutoPowerPlan={apps.AutoPowerPlanStatus} | MSI Afterburner={apps.AfterburnerStatus}");
        sb.AppendLine($"- **EC `getCpuTemp`:** Avg {FmtD(r.EcCpuTempC.Avg)}°C | P95 {FmtD(r.EcCpuTempC.P95)}°C | Peak {FmtD(r.EcCpuTempC.Max)}°C");
        if (r.HwinfoCpuPkgTempC.SampleCount > 0)
            sb.AppendLine($"- **HWiNFO CPU Package:** Avg {FmtD(r.HwinfoCpuPkgTempC.Avg)}°C | Peak {FmtD(r.HwinfoCpuPkgTempC.Max)}°C | CoreMax Peak {FmtD(r.HwinfoCoreMaxTempC.Max)}°C | PkgPower Avg/Peak {FmtD(r.HwinfoCpuPkgPowerW.Avg)}/{FmtD(r.HwinfoCpuPkgPowerW.Max)} W");
        sb.AppendLine($"- **GPU Core / Hotspot:** Avg {FmtD(r.GpuTempC.Avg)}°C | Peak {FmtD(r.GpuTempC.Max)}°C | Hotspot Peak {FmtD(r.GpuHotspotTempC.Max)}°C | GPU Power Avg/Peak {FmtD(r.GpuPowerW.Avg)}/{FmtD(r.GpuPowerW.Max)} W");
        sb.AppendLine($"- **Fans / Clocks:** Fan1 Avg/Peak {FmtD(r.Fan1Rpm.Avg)}/{FmtD(r.Fan1Rpm.Max)} RPM | Fan2 {FmtD(r.Fan2Rpm.Avg)}/{FmtD(r.Fan2Rpm.Max)} RPM | P-max Peak {FmtD(r.PcoreMaxMHz.Max)} MHz | E-max Peak {FmtD(r.EcoreMaxMHz.Max)} MHz");
        string signFlipNote = r.SuspectedBatterySignFlipSeconds > 0
            ? $" (suspected EC sign-flip: {r.SuspectedBatterySignFlipSeconds:F0}s)"
            : "";
        sb.AppendLine($"- **Battery on AC & Flags:** AC drain time = {r.BatteryDrainOnAcSeconds:F0}s{signFlipNote} (min rate {FmtD(r.MinBatteryRateOnAcWatts)} W) | HWiNFO Thermal/PROCHOT = {r.HwinfoThermalThrottleHitCount} | HWiNFO PowerLimit = {r.HwinfoPowerLimitHitCount} | NVML Thermal = {r.NvmlThermalThrottleHitCount}");
        sb.AppendLine($"- **Time Above Thresholds:** CPU >87°C: {r.CpuTimeAboveWarnSec:F0}s | >=88°C: {r.CpuTimeAboveAlarmSec:F0}s | >95°C: {r.CpuTimeAboveClampSec:F0}s || GPU >80°C: {r.GpuTimeAboveWarnSec:F0}s | >=82°C: {r.GpuTimeAboveAlarmSec:F0}s | >85°C: {r.GpuTimeAboveClampSec:F0}s");
        sb.AppendLine($"- **Governor Counterfactuals:** WouldWarn={r.WouldWarnCount}, WouldClamp={r.WouldClampCount} (Mod={r.WouldModerateClampCount}, Hard={r.WouldHardClampCount}), StepDown={r.WouldStepDownCount}, Release={r.WouldReleaseCount}, SensorFault={r.SensorFaultCount}");
        if (r.RecordedGuardCutoffRowCount > 0)
            sb.AppendLine($"- **Recorded ThermalGuard Cutoffs (Full CSV):** {r.RecordedGuardCutoffRowCount} rows — first at `{r.FirstRecordedGuardCutoffLocal:yyyy-MM-dd HH:mm:ss.fff}` ({r.FirstRecordedGuardCutoffMessage})");
        else
            sb.AppendLine("- **Recorded ThermalGuard Cutoffs (Full CSV):** 0 rows");
        sb.AppendLine($"- **Trend Predictor Timing:** Early={r.EarlyPredictorCount}, OnTime={r.OnTimePredictorCount}, Late={r.LatePredictorCount}");

        if (r.HwinfoAuxTempStats.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Auxiliary Temperatures (HWiNFO VRM / Board / EC / SSD)");
            foreach (var kv in r.HwinfoAuxTempStats)
                sb.AppendLine($"- **{kv.Key}:** Avg {FmtD(kv.Value.Avg)}°C | P95 {FmtD(kv.Value.P95)}°C | Peak {FmtD(kv.Value.Max)}°C (n={kv.Value.SampleCount})");
        }

        if (r.Marks.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Manual Event Marks");
            foreach (EventMarkEntry m in r.Marks)
                sb.AppendLine($"- `{m.TimestampLocal:HH:mm:ss}` **{m.Tag}** — CPU {FmtD(m.CpuC)}°C (Pkg {FmtD(m.CpuPkgC)}°C / {FmtD(m.CpuPkgPowerW)}W), GPU {FmtD(m.GpuC)}°C (Hot {FmtD(m.GpuHotspotC)}°C / {FmtD(m.GpuPowerW)}W), Fans {m.Fan1Rpm}/{m.Fan2Rpm}");
        }

        if (r.Triggers.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Governor Trigger Log");
            foreach (GovernorTriggerEvent t in r.Triggers)
                sb.AppendLine($"- `{t.TimestampLocal:HH:mm:ss}` {t.StateTransition} (`{t.Action}`, **{t.PredictorTiming}**) — CPU {FmtD(t.CpuTempC)}°C (slope {FmtS(t.PreRiseCpuCPerSec)}), GPU {FmtD(t.GpuTempC)}°C (slope {FmtS(t.PreRiseGpuCPerSec)})");
        }

        sb.AppendLine();
        sb.AppendLine("## Threshold Proposals (Read-Only — Not Applied)");
        foreach (string p in r.ThresholdProposals)
            sb.AppendLine($"- {p}");

        return sb.ToString();
    }

    public static List<string> SplitCsvLine(string line)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    sb.Append(c);
                }
            }
            else if (c == '"')
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                result.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }

        result.Add(sb.ToString());
        return result;
    }

    private static string ClassifyClampTiming(IEnumerable<SlidingRow> history, DateTime clampTs)
    {
        foreach (SlidingRow item in history)
        {
            double dt = (clampTs - item.Ts).TotalSeconds;
            if (dt > 60.0 || dt < 0) continue;
            if (item.GovAction == "WouldRampFans")
                return dt < 5.0 ? "late" : "on time";
        }
        return "late";
    }

    private static double? EstimatePreTriggerSlope(IEnumerable<SlidingRow> history, DateTime tEnd, double? endVal, Func<SlidingRow, double?> selector)
    {
        if (!endVal.HasValue) return null;

        SlidingRow? startRow = null;
        double? startVal = null;
        foreach (SlidingRow item in history)
        {
            double dt = (tEnd - item.Ts).TotalSeconds;
            if (dt > 10.5 || dt < 0) continue;
            double? v = selector(item);
            if (v.HasValue)
            {
                startRow = item;
                startVal = v;
                break; // history is oldest -> newest, so first match within 10.5s is earliest anchor
            }
        }

        if (startRow == null || !startVal.HasValue) return null;
        double span = (tEnd - startRow.Ts).TotalSeconds;
        return span >= 2.0 ? Math.Round((endVal.Value - startVal.Value) / span, 2) : null;
    }

    private static List<string> BuildThresholdProposals(
        GovernorConfig cfg,
        ChannelStats ecCpu,
        ChannelStats pkgCpu,
        ChannelStats gpu,
        ChannelStats hotspot,
        double drainAcSec,
        double? minAcRate,
        int hwThermalThrotHits,
        int nvmlThrotHits,
        int earlyCnt,
        int onTimeCnt,
        int lateCnt,
        int warnCnt,
        int clampCnt)
    {
        var list = new List<string>();
        double? cpuMax = pkgCpu.Max ?? ecCpu.Max;

        if (drainAcSec > 0)
            list.Add($"AC Battery Drain Observed ({drainAcSec:F0}s, min {minAcRate:F1}W while on AC): laptop is drawing battery under load; verify 230W brick and consider lowering sustained CPU/GPU caps before enabling active clamps.");

        if (hotspot.Max.HasValue && gpu.Max.HasValue && (hotspot.Max.Value - gpu.Max.Value) >= 18.0)
            list.Add($"Elevated GPU Hotspot Delta ({hotspot.Max.Value - gpu.Max.Value:F1}°C: Hot={hotspot.Max:F1}°C vs Core={gpu.Max:F1}°C): keep GpuWarnC <= {Math.Min(cfg.GpuWarnC, 78)}°C and inspect heatsink/TIM contact.");

        if (hwThermalThrotHits > 0 || nvmlThrotHits > 0)
            list.Add($"Hardware Thermal Throttling Detected (HWiNFO thermal/PROCHOT={hwThermalThrotHits}, NVML thermal={nvmlThrotHits}): consider lowering Warn threshold by 2–3°C to intervene before silicon throttle.");

        if (earlyCnt > onTimeCnt && earlyCnt > 0)
            list.Add($"Predictor Fired Early ({earlyCnt} early vs {onTimeCnt} on-time): consider raising RisingSlopeThresholdCPerSec from {cfg.RisingSlopeThresholdCPerSec:F2} to {cfg.RisingSlopeThresholdCPerSec + 0.10:F2}°C/s or shortening ProjectionHorizonSec from {cfg.ProjectionHorizonSec}s to 10–12s.");

        if (lateCnt > 0 || clampCnt > 0)
            list.Add($"Late / Clamp Triggers ({lateCnt} late, {clampCnt} clamp): consider lowering CpuWarnC ({cfg.CpuWarnC} -> {cfg.CpuWarnC - 3}°C) or GpuWarnC ({cfg.GpuWarnC} -> {cfg.GpuWarnC - 2}°C) so fans ramp earlier on steep climbs.");

        if (list.Count == 0 && warnCnt == 0 && (cpuMax ?? 0) < 84 && (gpu.Max ?? 0) < 78)
            list.Add($"Thermal headroom looks healthy in this session (CPU peak {FmtD(cpuMax)}°C, GPU peak {FmtD(gpu.Max)}°C, 0 triggers); keep current defaults (CPU 87/95/80°C, GPU 80/85/75°C) until tested on quieter fans.");

        if (list.Count == 0)
            list.Add("Current defaults (CPU 87/95/80°C, GPU 80/85/75°C) matched session behavior with no tuning changes required.");

        return list;
    }

    private static ChannelStats ComputeStats(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(x => x).ToList();
        if (sorted.Count == 0) return new ChannelStats(0, null, null, null, null);
        int p95Idx = Math.Clamp((int)Math.Ceiling(sorted.Count * 0.95) - 1, 0, sorted.Count - 1);
        return new ChannelStats(
            sorted.Count,
            Math.Round(sorted[0], 1),
            Math.Round(sorted.Average(), 1),
            Math.Round(sorted[p95Idx], 1),
            Math.Round(sorted[^1], 1));
    }

    private static Dictionary<long, (double? PkgC, double? CoreMaxC, double? PkgW, double? HotC, string Throt)> LoadExternalHwinfoCsv(string path)
    {
        var map = new Dictionary<long, (double?, double?, double?, double?, string)>();
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sr = new StreamReader(fs, Encoding.UTF8);
        string? headerLine = sr.ReadLine();
        if (headerLine == null) return map;

        List<string> hdr = SplitCsvLine(headerLine);
        int dateIdx = hdr.FindIndex(h => h.Equals("Date", StringComparison.OrdinalIgnoreCase));
        int timeIdx = hdr.FindIndex(h => h.Equals("Time", StringComparison.OrdinalIgnoreCase));
        int pkgIdx = hdr.FindIndex(h => h.Contains("CPU Package [", StringComparison.OrdinalIgnoreCase));
        int coreMaxIdx = hdr.FindIndex(h => h.Contains("Core Max [", StringComparison.OrdinalIgnoreCase));
        int pkgWIdx = hdr.FindIndex(h => h.Contains("CPU Package Power", StringComparison.OrdinalIgnoreCase));
        int hotIdx = hdr.FindIndex(h => h.Contains("GPU Hot Spot", StringComparison.OrdinalIgnoreCase));

        while (sr.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            List<string> c = SplitCsvLine(line);
            if (dateIdx < 0 || timeIdx < 0 || dateIdx >= c.Count || timeIdx >= c.Count) continue;
            if (!DateTime.TryParse($"{c[dateIdx]} {c[timeIdx]}", CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime dt))
                continue;
            long unix = new DateTimeOffset(dt).ToUnixTimeSeconds();
            double? TryVal(int ix) => ix >= 0 && ix < c.Count && double.TryParse(c[ix], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
            map[unix] = (TryVal(pkgIdx), TryVal(coreMaxIdx), TryVal(pkgWIdx), TryVal(hotIdx), "None");
        }
        return map;
    }

    private static string GetStr(List<string> row, Dictionary<string, int> col, string name) =>
        col.TryGetValue(name, out int idx) && idx < row.Count ? row[idx].Trim() : "";

    private static double? GetDbl(List<string> row, Dictionary<string, int> col, string name) =>
        double.TryParse(GetStr(row, col, name), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;

    private static int? GetInt(List<string> row, Dictionary<string, int> col, string name) =>
        int.TryParse(GetStr(row, col, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;

    private static bool? GetBool(List<string> row, Dictionary<string, int> col, string name)
    {
        string s = GetStr(row, col, name);
        if (s == "1") return true;
        if (s == "0") return false;
        return null;
    }

    private static string FmtD(double? v) => v.HasValue ? v.Value.ToString("F1", CultureInfo.InvariantCulture) : "--";
    private static string FmtS(double? v) => v.HasValue ? v.Value.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) : "--";

    private static double? MaxNullable(double? a, double? b) =>
        a.HasValue && b.HasValue ? Math.Max(a.Value, b.Value) : (a ?? b);

    private static int? RoundInt(double? v) =>
        v.HasValue ? (int)Math.Round(v.Value) : null;

    private static string FormatAppPresence(int activeRows, int recordedRows)
    {
        if (recordedRows == 0) return "Not recorded (legacy CSV)";
        if (activeRows == 0) return "Not running";
        if (activeRows == recordedRows) return $"Running (all {recordedRows} rows)";
        return $"Running ({activeRows}/{recordedRows} rows)";
    }

    private static void ParseAuxTempsInto(string raw, Dictionary<string, BoundedChannelStats> buckets)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return;

        foreach (string item in raw.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = item.IndexOf('=');
            if (eq <= 0 || eq >= item.Length - 1) continue;
            string key = item[..eq].Trim();
            string valStr = item[(eq + 1)..].Trim();
            if (string.IsNullOrEmpty(key) || !double.TryParse(valStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
                continue;

            if (!buckets.TryGetValue(key, out BoundedChannelStats? acc))
            {
                acc = new BoundedChannelStats();
                buckets[key] = acc;
            }
            acc.Add(val);
        }
    }

    private sealed record LegacySample(
        DateTime Ts,
        int GpuTempC,
        double? PowerWatts,
        int? Fan1Rpm,
        int? Fan2Rpm);

    public static LegacyReplayReport ReplayLegacyGpuCsv(
        string csvPath,
        GovernorConfig? config = null,
        bool interpolateTo1Hz = true)
    {
        if (!File.Exists(csvPath))
            throw new FileNotFoundException("Legacy GPU CSV not found.", csvPath);

        byte[] rawBytes = File.ReadAllBytes(csvPath);
        int startOff = (rawBytes.Length >= 2 && rawBytes[0] == 0xFF && rawBytes[1] == 0xFE)
                       || (rawBytes.Length >= 2 && rawBytes[0] == 0xFE && rawBytes[1] == 0xFF)
            ? 2
            : 0;
        byte[] noNulls = rawBytes.Skip(startOff).Where(b => b != 0).ToArray();
        string decoded = Encoding.UTF8.GetString(noNulls).TrimStart('\uFEFF');
        string[] lines = decoded.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
            throw new InvalidDataException($"Legacy GPU CSV has fewer than 2 lines: {csvPath}");

        List<string> hdr = SplitCsvLine(lines[0]).Select(h => h.Trim()).ToList();
        var col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < hdr.Count; i++)
            col[hdr[i]] = i;

        bool isGccFormat = col.ContainsKey("time") && col.ContainsKey("temp");
        bool isNvidiaSmiFormat = col.ContainsKey("timestamp") && col.ContainsKey("temperature.gpu");
        if (!isGccFormat && !isNvidiaSmiFormat)
            throw new InvalidDataException($"Unrecognized legacy GPU CSV header in {csvPath}: {lines[0]}");

        var rawSamples = new List<LegacySample>(lines.Length - 1);
        DateTime fallbackDate = new(2026, 12, 10);

        for (int r = 1; r < lines.Length; r++)
        {
            List<string> f = SplitCsvLine(lines[r]);
            if (f.Count < 2) continue;

            if (isNvidiaSmiFormat)
            {
                string tsStr = GetStr(f, col, "timestamp");
                if (!DateTime.TryParse(tsStr, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime ts))
                    continue;
                int? gTemp = ParseLeadingInt(GetStr(f, col, "temperature.gpu"));
                if (!gTemp.HasValue) continue;
                double? gPwr = ParseLeadingDouble(GetStr(f, col, "power.draw [W]"));
                rawSamples.Add(new LegacySample(ts, gTemp.Value, gPwr, null, null));
            }
            else
            {
                string timeStr = GetStr(f, col, "time");
                if (!TimeSpan.TryParse(timeStr, CultureInfo.InvariantCulture, out TimeSpan tod))
                    continue;
                int? gTemp = ParseLeadingInt(GetStr(f, col, "temp"));
                if (!gTemp.HasValue) continue;
                double? gPwr = ParseLeadingDouble(GetStr(f, col, "power"));
                int? rpm1 = ParseLeadingInt(GetStr(f, col, "rpm1"));
                int? rpm2 = ParseLeadingInt(GetStr(f, col, "rpm2"));
                rawSamples.Add(new LegacySample(fallbackDate.Add(tod), gTemp.Value, gPwr, rpm1, rpm2));
            }
        }

        if (rawSamples.Count == 0)
            throw new InvalidDataException($"No valid rows parsed from {csvPath}");

        var dts = new List<double>();
        for (int i = 1; i < rawSamples.Count; i++)
            dts.Add((rawSamples[i].Ts - rawSamples[i - 1].Ts).TotalSeconds);
        dts.Sort();
        double medianCadence = dts.Count > 0 ? Math.Round(dts[dts.Count / 2], 2) : 0.0;

        List<LegacySample> evalSamples = interpolateTo1Hz
            ? ExpandLegacySamplesTo1Hz(rawSamples)
            : rawSamples;

        GovernorConfig cfg = config ?? new GovernorConfig();
        var gov = new TemperatureGovernor(cfg);
        var transitions = new List<LegacyReplayTransition>();
        double? peakSlope = null;
        string finalState = GovernorState.Normal.ToString();
        string prevStateDisplay = GovernorState.Normal.ToString();

        for (int i = 0; i < evalSamples.Count; i++)
        {
            LegacySample s = evalSamples[i];
            DateTime utc = DateTime.SpecifyKind(s.Ts, DateTimeKind.Local).ToUniversalTime();
            var ec = new EcTelemetry
            {
                IsAvailable = true,
                CpuTempC = 70 + (i % 2), // inert oscillating CPU baseline so only GPU is tested
                GpuTempC = s.GpuTempC,
                Fan1Rpm = s.Fan1Rpm,
                Fan2Rpm = s.Fan2Rpm
            };
            var gpu = new GpuTelemetry
            {
                IsAvailable = true,
                TempC = s.GpuTempC,
                PowerWatts = s.PowerWatts
            };

            GovernorEvaluation ev = gov.Evaluate(utc, ec, gpu, onAcPower: true);
            string curStateDisplay = ev.StateDisplayName;
            finalState = curStateDisplay;
            if (ev.Gpu.SlopeCPerSec.HasValue)
                peakSlope = peakSlope.HasValue ? Math.Max(peakSlope.Value, ev.Gpu.SlopeCPerSec.Value) : ev.Gpu.SlopeCPerSec.Value;

            if (ev.StateChanged || ev.IntendedAction != GovernorAction.None)
            {
                transitions.Add(new LegacyReplayTransition(
                    s.Ts,
                    $"{prevStateDisplay} -> {curStateDisplay}",
                    ev.IntendedAction.ToString(),
                    s.GpuTempC,
                    ev.Gpu.FilteredTempC,
                    ev.Gpu.SlopeCPerSec,
                    ev.Gpu.ProjectedTempC,
                    s.PowerWatts.HasValue ? Math.Round(s.PowerWatts.Value, 1) : null,
                    ev.Reason));
            }
            prevStateDisplay = curStateDisplay;
        }

        double totalDur = (rawSamples[^1].Ts - rawSamples[0].Ts).TotalSeconds;
        double? peakPwr = rawSamples.Where(s => s.PowerWatts.HasValue).Select(s => s.PowerWatts!.Value).DefaultIfEmpty().Max();
        if (!rawSamples.Any(s => s.PowerWatts.HasValue)) peakPwr = null;

        return new LegacyReplayReport
        {
            CsvPath = csvPath,
            Format = isNvidiaSmiFormat ? "nvidia-smi (5s CSV)" : "GCC/NVML (5s mixed UTF-16LE CSV)",
            Interpolated1Hz = interpolateTo1Hz,
            RawSampleCount = rawSamples.Count,
            EvaluatedSampleCount = evalSamples.Count,
            MedianRawCadenceSec = medianCadence,
            DurationSeconds = Math.Round(totalDur, 1),
            GpuMinC = rawSamples.Min(s => s.GpuTempC),
            GpuMaxC = rawSamples.Max(s => s.GpuTempC),
            PeakPowerW = peakPwr.HasValue ? Math.Round(peakPwr.Value, 1) : null,
            PeakGpuSlopeCPerSec = peakSlope,
            FinalState = finalState,
            Transitions = transitions
        };
    }

    private static List<LegacySample> ExpandLegacySamplesTo1Hz(List<LegacySample> raw)
    {
        if (raw.Count <= 1) return [.. raw];
        var result = new List<LegacySample>();

        for (int i = 0; i < raw.Count - 1; i++)
        {
            LegacySample a = raw[i];
            LegacySample b = raw[i + 1];
            double spanSec = (b.Ts - a.Ts).TotalSeconds;
            int steps = Math.Max(1, (int)Math.Floor(spanSec));
            for (int k = 0; k < steps; k++)
            {
                double frac = k / (double)steps;
                int temp = (int)Math.Round(a.GpuTempC + (b.GpuTempC - a.GpuTempC) * frac);
                double? pwr = a.PowerWatts.HasValue && b.PowerWatts.HasValue
                    ? a.PowerWatts.Value + (b.PowerWatts.Value - a.PowerWatts.Value) * frac
                    : (a.PowerWatts ?? b.PowerWatts);
                int? rpm1 = a.Fan1Rpm.HasValue && b.Fan1Rpm.HasValue
                    ? (int)Math.Round(a.Fan1Rpm.Value + (b.Fan1Rpm.Value - a.Fan1Rpm.Value) * frac)
                    : (a.Fan1Rpm ?? b.Fan1Rpm);
                int? rpm2 = a.Fan2Rpm.HasValue && b.Fan2Rpm.HasValue
                    ? (int)Math.Round(a.Fan2Rpm.Value + (b.Fan2Rpm.Value - a.Fan2Rpm.Value) * frac)
                    : (a.Fan2Rpm ?? b.Fan2Rpm);
                result.Add(new LegacySample(a.Ts.AddSeconds(k), temp, pwr, rpm1, rpm2));
            }
        }

        result.Add(raw[^1]);
        return result;
    }

    private static int? ParseLeadingInt(string text)
    {
        double? d = ParseLeadingDouble(text);
        return d.HasValue ? (int)Math.Round(d.Value) : null;
    }

    /// <summary>
    /// Scans every row of a telemetry CSV (including unmarked inter-phase gaps and cooldown rows,
    /// safe while live logging is active via FileShare.ReadWrite) for recorded guard_state == Cutoff.
    /// </summary>
    public static FullCsvGuardCutoffScanResult ScanLiveCsvForGuardCutoffs(string csvPath)
    {
        if (!File.Exists(csvPath))
            throw new FileNotFoundException("Telemetry CSV not found.", csvPath);

        using var fs = new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sr = new StreamReader(fs, Encoding.UTF8);

        string? headerLine = sr.ReadLine();
        if (headerLine == null)
            return new FullCsvGuardCutoffScanResult { CsvPath = csvPath };

        List<string> hdr = SplitCsvLine(headerLine);
        var col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < hdr.Count; i++)
            col[hdr[i].Trim()] = i;

        int totalRows = 0;
        int cutoffRows = 0;
        DateTime? firstCutTs = null;
        string? firstCutMsg = null;
        DateTime? lastCutTs = null;

        while (sr.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            List<string> f = SplitCsvLine(line);
            if (f.Count < 4) continue;
            totalRows++;

            string guardState = GetStr(f, col, "guard_state");
            if (string.Equals(guardState, "Cutoff", StringComparison.OrdinalIgnoreCase))
            {
                cutoffRows++;
                DateTime? ts = DateTime.TryParse(GetStr(f, col, "timestamp_local"), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime parsed)
                    ? parsed
                    : null;
                if (!firstCutTs.HasValue)
                {
                    firstCutTs = ts;
                    firstCutMsg = GetStr(f, col, "guard_message");
                }
                if (ts.HasValue)
                    lastCutTs = ts;
            }
        }

        return new FullCsvGuardCutoffScanResult
        {
            CsvPath = csvPath,
            TotalRows = totalRows,
            CutoffRowCount = cutoffRows,
            FirstCutoffLocal = firstCutTs,
            FirstCutoffMessage = firstCutMsg,
            LastCutoffLocal = lastCutTs
        };
    }

    public static ThermalGuardReplayReport ReplayThermalGuard(
        string csvPath,
        int cpuWarnC = 84,
        int cpuCutoffC = 88,
        int gpuWarnC = 79,
        int gpuCutoffC = 82,
        int? gpuHotspotCutoffC = 98,
        int consecutiveSamplesRequired = 2,
        DateTime? windowStartLocal = null,
        DateTime? windowEndLocal = null)
    {
        if (!File.Exists(csvPath))
            throw new FileNotFoundException("Telemetry CSV not found.", csvPath);

        using var fs = new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var sr = new StreamReader(fs, Encoding.UTF8);

        string? headerLine = sr.ReadLine();
        if (headerLine == null)
            return new ThermalGuardReplayReport { CsvPath = csvPath };

        List<string> hdr = SplitCsvLine(headerLine);
        var col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < hdr.Count; i++)
            col[hdr[i].Trim()] = i;

        var guard = new ThermalGuard
        {
            CpuWarnC = cpuWarnC,
            CpuCutoffC = cpuCutoffC,
            GpuWarnC = gpuWarnC,
            GpuCutoffC = gpuCutoffC,
            GpuHotspotCutoffC = gpuHotspotCutoffC,
            ConsecutiveSamplesRequired = consecutiveSamplesRequired
        };
        var triggerGuard = new ThermalGuard
        {
            CpuWarnC = cpuWarnC,
            CpuCutoffC = cpuCutoffC,
            GpuWarnC = gpuWarnC,
            GpuCutoffC = gpuCutoffC,
            GpuHotspotCutoffC = gpuHotspotCutoffC,
            ConsecutiveSamplesRequired = consecutiveSamplesRequired
        };

        int rowCount = 0;
        int warnRows = 0;
        int cutoffRows = 0;
        int triggerRows = 0;
        DateTime? firstWarnTs = null;
        string? firstWarnMsg = null;
        DateTime? firstCutTs = null;
        string? firstCutMsg = null;

        while (sr.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            List<string> f = SplitCsvLine(line);
            if (f.Count < 4) continue;
            if (!DateTime.TryParse(GetStr(f, col, "timestamp_local"), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime ts))
                continue;
            if (windowStartLocal.HasValue && ts < windowStartLocal.Value) continue;
            if (windowEndLocal.HasValue && ts >= windowEndLocal.Value) continue;

            rowCount++;
            int? cpuEc = GetInt(f, col, "cpu_temp_c");
            int? gpuEc = GetInt(f, col, "gpu_temp_ec_c");
            int? gpuNv = GetInt(f, col, "gpu_temp_nvml_c");
            double? gpuPowerW = TelemetrySanity.SanitizeGpuPowerWatts(GetDbl(f, col, "gpu_power_w"), out _);
            double? pkgC = GetDbl(f, col, "hwinfo_cpu_pkg_c");
            double? coreMaxC = GetDbl(f, col, "hwinfo_core_max_c");
            double? hotC = GetDbl(f, col, "hwinfo_gpu_hotspot_c");

            var ec = new EcTelemetry { IsAvailable = true, CpuTempC = cpuEc, GpuTempC = gpuEc };
            var gpu = new GpuTelemetry { IsAvailable = gpuNv.HasValue, TempC = gpuNv, PowerWatts = gpuPowerW };
            var hwinfo = new HwinfoTelemetry
            {
                IsAvailable = pkgC.HasValue || coreMaxC.HasValue || hotC.HasValue,
                CpuPackageTempC = pkgC,
                CoreMaxTempC = coreMaxC,
                GpuHotspotTempC = hotC
            };

            var (state, msg) = guard.Evaluate(ec, gpu, hwinfo);
            var (trigState, _) = triggerGuard.Evaluate(ec, gpu, hwinfo);
            if (trigState == GuardState.Cutoff)
            {
                triggerRows++;
                triggerGuard.ResetCutoff();
            }

            if (state == GuardState.Warning)
            {
                warnRows++;
                if (!firstWarnTs.HasValue)
                {
                    firstWarnTs = ts;
                    firstWarnMsg = msg;
                }
            }
            else if (state == GuardState.Cutoff)
            {
                cutoffRows++;
                if (!firstCutTs.HasValue)
                {
                    firstCutTs = ts;
                    firstCutMsg = msg;
                }
            }
        }

        return new ThermalGuardReplayReport
        {
            CsvPath = csvPath,
            RowCount = rowCount,
            WarningRowCount = warnRows,
            CutoffRowCount = cutoffRows,
            TriggerRowCount = triggerRows,
            FirstWarningLocal = firstWarnTs,
            FirstWarningMessage = firstWarnMsg,
            FirstCutoffLocal = firstCutTs,
            FirstCutoffMessage = firstCutMsg,
            PeakCpuC = guard.PeakCpuC,
            PeakGpuC = guard.PeakGpuC
        };
    }

    private static double? ParseLeadingDouble(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string s = text.Trim();
        int end = 0;
        while (end < s.Length && (char.IsDigit(s[end]) || s[end] is '.' or '-' or '+'))
            end++;
        if (end == 0) return null;
        return double.TryParse(s[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
    }
}
