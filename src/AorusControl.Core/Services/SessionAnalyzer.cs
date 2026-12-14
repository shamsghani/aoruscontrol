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
    public double? MinBatteryRateOnAcWatts { get; init; }
    public int HwinfoThermalThrottleHitCount { get; init; }
    public int HwinfoPowerLimitHitCount { get; init; }
    public int NvmlThermalThrottleHitCount { get; init; }

    public CompanionAppsReport? CompanionApps { get; init; }
    public IReadOnlyDictionary<string, ChannelStats> HwinfoAuxTempStats { get; init; } = new Dictionary<string, ChannelStats>();

    public int WouldWarnCount { get; init; }
    public int WouldClampCount { get; init; }
    public int WouldStepDownCount { get; init; }
    public int WouldReleaseCount { get; init; }
    public int SensorFaultCount { get; init; }

    public int EarlyPredictorCount { get; init; }
    public int OnTimePredictorCount { get; init; }
    public int LatePredictorCount { get; init; }

    public IReadOnlyList<EventMarkEntry> Marks { get; init; } = [];
    public IReadOnlyList<GovernorTriggerEvent> Triggers { get; init; } = [];
    public IReadOnlyList<string> ThresholdProposals { get; init; } = [];
}

/// <summary>
/// Summarizes Stage 4 telemetry CSV sessions (optionally merged with an external HWiNFO CSV),
/// tracks predictor earliness/lateness, battery drain on AC, and generates threshold proposals
/// without altering any default settings.
/// </summary>
public static class SessionAnalyzer
{
    private sealed record RowData(
        DateTime Ts,
        bool? OnAc,
        double? BatteryRateW,
        bool DrainOnAc,
        double? EcCpuC,
        double? GpuEcC,
        bool GpuEcZero,
        double? GpuNvmlC,
        double? GpuC,
        double? GpuPowerW,
        int? Fan1Rpm,
        int? Fan2Rpm,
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
        bool replayGovernor = false)
    {
        if (!File.Exists(csvPath))
            throw new FileNotFoundException("Telemetry CSV not found.", csvPath);

        string[] lines;
        using (var fs = new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var sr = new StreamReader(fs, Encoding.UTF8))
        {
            lines = sr.ReadToEnd().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        }

        if (lines.Length < 2)
            return new SessionSummaryReport { CsvPath = csvPath, IsGovernorReplay = replayGovernor, RowCount = 0, ThresholdProposals = ["Insufficient samples (< 1 row) to propose threshold changes."] };

        GovernorConfig cfg = config ?? new GovernorConfig();
        Dictionary<long, (double? PkgC, double? CoreMaxC, double? PkgW, double? HotC, string Throt)>? hwinfoBySec =
            !string.IsNullOrWhiteSpace(optionalHwinfoCsvPath) && File.Exists(optionalHwinfoCsvPath)
                ? LoadExternalHwinfoCsv(optionalHwinfoCsvPath)
                : null;

        List<string> hdr = SplitCsvLine(lines[0]);
        var col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < hdr.Count; i++)
            col[hdr[i].Trim()] = i;

        var rows = new List<RowData>(lines.Length - 1);
        for (int r = 1; r < lines.Length; r++)
        {
            List<string> f = SplitCsvLine(lines[r]);
            if (f.Count < 4) continue;
            if (!DateTime.TryParse(GetStr(f, col, "timestamp_local"), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime ts))
                continue;

            double? ecCpu = GetDbl(f, col, "cpu_temp_c");
            double? gpuNv = GetDbl(f, col, "gpu_temp_nvml_c");
            double? gpuEcRaw = GetDbl(f, col, "gpu_temp_ec_c");
            bool gpuEcZero = gpuEcRaw.HasValue && gpuEcRaw.Value == 0.0;
            double? gpuEc = gpuEcZero ? null : gpuEcRaw;
            double? gpuT = MaxNullable(gpuNv, gpuEc);

            double? gPwr = TelemetrySanity.SanitizeGpuPowerWatts(GetDbl(f, col, "gpu_power_w"), out _);
            bool? onAc = GetBool(f, col, "on_ac");
            double? battRate = GetDbl(f, col, "battery_rate_w");
            bool drainAc = (GetBool(f, col, "ac_battery_drain") == true) || (onAc == true && battRate < -1.0);

            double? pkgC = GetDbl(f, col, "hwinfo_cpu_pkg_c");
            double? coreMaxC = GetDbl(f, col, "hwinfo_core_max_c");
            double? pkgW = GetDbl(f, col, "hwinfo_cpu_pkg_w");
            double? hotC = GetDbl(f, col, "hwinfo_gpu_hotspot_c");
            string hwThrot = GetStr(f, col, "hwinfo_throttle_flags");

            if (hwinfoBySec != null && hwinfoBySec.TryGetValue(new DateTimeOffset(ts).ToUnixTimeSeconds(), out var ext))
            {
                pkgC ??= ext.PkgC;
                coreMaxC ??= ext.CoreMaxC;
                pkgW ??= ext.PkgW;
                hotC ??= ext.HotC;
                if (string.IsNullOrEmpty(hwThrot) || hwThrot == "None")
                    hwThrot = ext.Throt;
            }

            rows.Add(new RowData(
                ts,
                onAc,
                battRate,
                drainAc,
                ecCpu,
                gpuEc,
                gpuEcZero,
                gpuNv,
                gpuT,
                gPwr,
                GetInt(f, col, "fan1_rpm"),
                GetInt(f, col, "fan2_rpm"),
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
                GetStr(f, col, "hwinfo_aux_temps"),
                GetStr(f, col, "running_apps")));
        }

        if (rows.Count == 0)
            return new SessionSummaryReport { CsvPath = csvPath, IsGovernorReplay = replayGovernor, RowCount = 0, ThresholdProposals = ["No valid timestamped rows parsed."] };

        if (replayGovernor)
        {
            var replayGov = new TemperatureGovernor(cfg);
            for (int i = 0; i < rows.Count; i++)
            {
                RowData row = rows[i];
                DateTime utcTs = DateTime.SpecifyKind(row.Ts, DateTimeKind.Local).ToUniversalTime();
                var ec = new EcTelemetry
                {
                    IsAvailable = row.EcCpuC.HasValue || row.GpuEcC.HasValue || row.GpuEcZero || row.Fan1Rpm.HasValue || row.Fan2Rpm.HasValue,
                    CpuTempC = RoundInt(row.EcCpuC),
                    GpuTempC = row.GpuEcZero ? 0 : RoundInt(row.GpuEcC),
                    GpuTempSleeping = row.GpuEcZero,
                    Fan1Rpm = row.Fan1Rpm,
                    Fan2Rpm = row.Fan2Rpm
                };
                var gpu = new GpuTelemetry
                {
                    IsAvailable = row.GpuNvmlC.HasValue || row.GpuPowerW.HasValue,
                    TempC = RoundInt(row.GpuNvmlC),
                    PowerWatts = row.GpuPowerW
                };
                HwinfoTelemetry? hw = (row.CpuPkgC.HasValue || row.CpuPkgW.HasValue)
                    ? new HwinfoTelemetry
                    {
                        IsAvailable = true,
                        CpuPackageTempC = row.CpuPkgC,
                        CpuPackagePowerW = row.CpuPkgW
                    }
                    : null;

                GovernorEvaluation ev = replayGov.Evaluate(utcTs, ec, gpu, row.OnAc, hw);
                rows[i] = row with
                {
                    GovState = ev.State.ToString(),
                    GovAction = ev.IntendedAction == GovernorAction.None ? "None" : ev.IntendedAction.ToString(),
                    CpuSlope = ev.Cpu.SlopeCPerSec,
                    GpuSlope = ev.Gpu.SlopeCPerSec
                };
            }
        }

        double totalDur = 0, acDur = 0, batDur = 0, drainAcDur = 0;
        double cpuWarnDur = 0, cpuAlarmDur = 0, cpuClampDur = 0;
        double gpuWarnDur = 0, gpuAlarmDur = 0, gpuClampDur = 0;
        double? minAcRate = null;
        int hwThermalThrotHits = 0, hwPwrLimHits = 0, nvmlThrotHits = 0;

        var marks = new List<EventMarkEntry>();
        var triggers = new List<GovernorTriggerEvent>();
        var auxBuckets = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
        int appRecordedRows = 0, gccRows = 0, appPlanRows = 0, afterburnerRows = 0;
        int warnCnt = 0, clampCnt = 0, stepCnt = 0, relCnt = 0, faultCnt = 0;
        int earlyCnt = 0, onTimeCnt = 0, lateCnt = 0;

        for (int i = 0; i < rows.Count; i++)
        {
            RowData row = rows[i];
            double dt = i + 1 < rows.Count ? Math.Clamp((rows[i + 1].Ts - row.Ts).TotalSeconds, 0.1, 5.0) : 1.0;
            if (i + 1 < rows.Count) totalDur += dt;

            if (row.OnAc == true) acDur += dt;
            else if (row.OnAc == false) batDur += dt;

            if (row.OnAc == true && row.BatteryRateW.HasValue)
                minAcRate = minAcRate.HasValue ? Math.Min(minAcRate.Value, row.BatteryRateW.Value) : row.BatteryRateW.Value;
            if (row.DrainOnAc) drainAcDur += dt;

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

            if (!string.IsNullOrWhiteSpace(row.EventMark))
            {
                marks.Add(new EventMarkEntry(row.Ts, row.EventMark, row.EcCpuC, row.CpuPkgC, row.GpuC, row.GpuHotspotC, row.GpuPowerW, row.CpuPkgW, row.Fan1Rpm, row.Fan2Rpm));
            }

            bool isTransition = !string.IsNullOrWhiteSpace(row.GovAction) && !row.GovAction.Equals("None", StringComparison.OrdinalIgnoreCase);
            if (!isTransition) continue;

            string prevGov = i > 0 ? rows[i - 1].GovState : "";
            double? riseCpu = row.CpuSlope ?? EstimatePreTriggerSlope(rows, i, static x => x.CpuPkgC ?? x.EcCpuC);
            double? riseGpu = row.GpuSlope ?? EstimatePreTriggerSlope(rows, i, static x => x.GpuC);
            string timing = "n/a";

            switch (row.GovAction)
            {
                case "WouldRampFans":
                    warnCnt++;
                    timing = ClassifyWarningTiming(rows, i, cfg);
                    if (timing == "early") earlyCnt++;
                    else if (timing == "on time") onTimeCnt++;
                    else if (timing == "late") lateCnt++;
                    break;
                case "WouldClampPower":
                    clampCnt++;
                    timing = ClassifyClampTiming(rows, i);
                    if (timing == "late") lateCnt++;
                    break;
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

            triggers.Add(new GovernorTriggerEvent(
                row.Ts,
                row.GovAction,
                $"{prevGov} -> {row.GovState}",
                cpuEff,
                row.GpuC,
                riseCpu,
                riseGpu,
                timing));
        }

        ChannelStats ecCpuStats = ComputeStats(rows.Where(r => r.EcCpuC.HasValue).Select(r => r.EcCpuC!.Value));
        ChannelStats pkgStats = ComputeStats(rows.Where(r => r.CpuPkgC.HasValue).Select(r => r.CpuPkgC!.Value));
        ChannelStats coreMaxStats = ComputeStats(rows.Where(r => r.CoreMaxC.HasValue).Select(r => r.CoreMaxC!.Value));
        ChannelStats pkgPowerStats = ComputeStats(rows.Where(r => r.CpuPkgW.HasValue).Select(r => r.CpuPkgW!.Value));
        ChannelStats gpuStats = ComputeStats(rows.Where(r => r.GpuC.HasValue).Select(r => r.GpuC!.Value));
        ChannelStats hotStats = ComputeStats(rows.Where(r => r.GpuHotspotC.HasValue).Select(r => r.GpuHotspotC!.Value));
        ChannelStats gPwrStats = ComputeStats(rows.Where(r => r.GpuPowerW.HasValue).Select(r => r.GpuPowerW!.Value));
        ChannelStats f1Stats = ComputeStats(rows.Where(r => r.Fan1Rpm.HasValue).Select(r => (double)r.Fan1Rpm!.Value));
        ChannelStats f2Stats = ComputeStats(rows.Where(r => r.Fan2Rpm.HasValue).Select(r => (double)r.Fan2Rpm!.Value));
        ChannelStats pClkStats = ComputeStats(rows.Where(r => r.PcoreMaxMHz.HasValue).Select(r => (double)r.PcoreMaxMHz!.Value));
        ChannelStats eClkStats = ComputeStats(rows.Where(r => r.EcoreMaxMHz.HasValue).Select(r => (double)r.EcoreMaxMHz!.Value));

        var auxStats = auxBuckets
            .Select(kv => new KeyValuePair<string, ChannelStats>(kv.Key, ComputeStats(kv.Value)))
            .OrderByDescending(kv => kv.Value.Max ?? double.MinValue)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        var companionApps = new CompanionAppsReport(
            appRecordedRows,
            rows.Count,
            gccRows,
            appPlanRows,
            afterburnerRows,
            FormatAppPresence(gccRows, appRecordedRows),
            FormatAppPresence(appPlanRows, appRecordedRows),
            FormatAppPresence(afterburnerRows, appRecordedRows));

        List<string> proposals = BuildThresholdProposals(
            cfg, ecCpuStats, pkgStats, gpuStats, hotStats,
            drainAcDur, minAcRate, hwThermalThrotHits, nvmlThrotHits,
            earlyCnt, onTimeCnt, lateCnt, warnCnt, clampCnt);

        return new SessionSummaryReport
        {
            CsvPath = csvPath,
            IsGovernorReplay = replayGovernor,
            StartLocal = rows[0].Ts,
            EndLocal = rows[^1].Ts,
            DurationSeconds = Math.Round(totalDur, 1),
            RowCount = rows.Count,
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
            MinBatteryRateOnAcWatts = minAcRate,
            HwinfoThermalThrottleHitCount = hwThermalThrotHits,
            HwinfoPowerLimitHitCount = hwPwrLimHits,
            NvmlThermalThrottleHitCount = nvmlThrotHits,
            CompanionApps = companionApps,
            HwinfoAuxTempStats = auxStats,
            WouldWarnCount = warnCnt,
            WouldClampCount = clampCnt,
            WouldStepDownCount = stepCnt,
            WouldReleaseCount = relCnt,
            SensorFaultCount = faultCnt,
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
        sb.AppendLine($"- **Battery on AC & Flags:** AC drain time = {r.BatteryDrainOnAcSeconds:F0}s (min rate {FmtD(r.MinBatteryRateOnAcWatts)} W) | HWiNFO Thermal/PROCHOT = {r.HwinfoThermalThrottleHitCount} | HWiNFO PowerLimit = {r.HwinfoPowerLimitHitCount} | NVML Thermal = {r.NvmlThermalThrottleHitCount}");
        sb.AppendLine($"- **Time Above Thresholds:** CPU >87°C: {r.CpuTimeAboveWarnSec:F0}s | >=88°C: {r.CpuTimeAboveAlarmSec:F0}s | >95°C: {r.CpuTimeAboveClampSec:F0}s || GPU >80°C: {r.GpuTimeAboveWarnSec:F0}s | >=82°C: {r.GpuTimeAboveAlarmSec:F0}s | >85°C: {r.GpuTimeAboveClampSec:F0}s");
        sb.AppendLine($"- **Governor Counterfactuals:** WouldWarn={r.WouldWarnCount}, WouldClamp={r.WouldClampCount}, StepDown={r.WouldStepDownCount}, Release={r.WouldReleaseCount}, SensorFault={r.SensorFaultCount}");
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

    private static string ClassifyWarningTiming(List<RowData> rows, int idx, GovernorConfig cfg)
    {
        RowData cur = rows[idx];
        double curCpu = cur.CpuPkgC ?? cur.EcCpuC ?? 0;
        double curGpu = cur.GpuC ?? 0;
        bool alreadyOverWarn = curCpu > cfg.CpuWarnC || curGpu > cfg.GpuWarnC;

        DateTime t0 = cur.Ts;
        bool crossedWarnWithin20s = alreadyOverWarn;
        DateTime? firstClampTs = null;

        for (int j = idx + 1; j < rows.Count; j++)
        {
            double dt = (rows[j].Ts - t0).TotalSeconds;
            if (dt > 20.0) break;

            double jCpu = rows[j].CpuPkgC ?? rows[j].EcCpuC ?? 0;
            double jGpu = rows[j].GpuC ?? 0;
            if (jCpu > cfg.CpuWarnC || jGpu > cfg.GpuWarnC) crossedWarnWithin20s = true;
            if (!firstClampTs.HasValue && (jCpu > cfg.CpuClampC || jGpu > cfg.GpuClampC || rows[j].GovAction == "WouldClampPower"))
                firstClampTs = rows[j].Ts;
        }

        if (firstClampTs.HasValue && (firstClampTs.Value - t0).TotalSeconds < 5.0)
            return "late";
        if (!alreadyOverWarn && !crossedWarnWithin20s)
            return "early";
        return "on time";
    }

    private static string ClassifyClampTiming(List<RowData> rows, int idx)
    {
        DateTime clampTs = rows[idx].Ts;
        for (int j = idx - 1; j >= 0; j--)
        {
            double dt = (clampTs - rows[j].Ts).TotalSeconds;
            if (dt > 60.0) break;
            if (rows[j].GovAction == "WouldRampFans")
                return dt < 5.0 ? "late" : "on time";
        }
        return "late";
    }

    private static double? EstimatePreTriggerSlope(List<RowData> rows, int idx, Func<RowData, double?> selector)
    {
        double? endVal = selector(rows[idx]);
        if (!endVal.HasValue) return null;

        DateTime tEnd = rows[idx].Ts;
        RowData? startRow = null;
        double? startVal = null;
        for (int j = idx - 1; j >= 0; j--)
        {
            double dt = (tEnd - rows[j].Ts).TotalSeconds;
            if (dt > 10.5) break;
            double? v = selector(rows[j]);
            if (v.HasValue)
            {
                startRow = rows[j];
                startVal = v;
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
        string[] lines = File.ReadAllLines(path);
        if (lines.Length < 2) return map;

        List<string> hdr = SplitCsvLine(lines[0]);
        int dateIdx = hdr.FindIndex(h => h.Equals("Date", StringComparison.OrdinalIgnoreCase));
        int timeIdx = hdr.FindIndex(h => h.Equals("Time", StringComparison.OrdinalIgnoreCase));
        int pkgIdx = hdr.FindIndex(h => h.Contains("CPU Package [", StringComparison.OrdinalIgnoreCase));
        int coreMaxIdx = hdr.FindIndex(h => h.Contains("Core Max [", StringComparison.OrdinalIgnoreCase));
        int pkgWIdx = hdr.FindIndex(h => h.Contains("CPU Package Power", StringComparison.OrdinalIgnoreCase));
        int hotIdx = hdr.FindIndex(h => h.Contains("GPU Hot Spot", StringComparison.OrdinalIgnoreCase));

        for (int r = 1; r < lines.Length; r++)
        {
            List<string> c = SplitCsvLine(lines[r]);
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

    private static void ParseAuxTempsInto(string raw, Dictionary<string, List<double>> buckets)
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

            if (!buckets.TryGetValue(key, out List<double>? list))
            {
                list = [];
                buckets[key] = list;
            }
            list.Add(val);
        }
    }
}
