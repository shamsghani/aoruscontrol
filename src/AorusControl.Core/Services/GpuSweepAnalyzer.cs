using System.Globalization;
using System.Text;

namespace AorusControl.Core.Services;

public sealed record GpuSweepRunSpec(
    int RunNumber,
    string Slug,
    string DisplayName,
    bool DisableDynamicBoost,
    int? LockMaxClockMHz);

public sealed record GpuSweepRunSummary(
    int RunNumber,
    string DisplayName,
    string CsvPath,
    int TotalRows,
    int ActiveRows,
    double? AvgFps,
    double? MinFps,
    double? MaxFps,
    double? AvgGpuPowerW,
    double? PeakGpuPowerW,
    double? AvgEnforcedLimitW,
    double? AvgGpuClockMHz,
    double? PeakGpuClockMHz,
    double? AvgGpuEcTempC,
    double? PeakGpuEcTempC,
    double? AvgGpuNvmlTempC,
    double? PeakGpuNvmlTempC,
    double? AvgGpuHotspotC,
    double? PeakGpuHotspotC,
    double? AvgCpuTempC,
    double? PeakCpuTempC,
    double? AvgFan1Rpm,
    double? AvgFan2Rpm,
    bool Aborted,
    string? AbortReason,
    int GuardCutoffRowCount = 0,
    DateTime? FirstGuardCutoffLocal = null);

/// <summary>
/// Defines the 6-run GPU frame-rate sweep (unlocked, Dynamic Boost OFF 95 W, 2100/1800/1500 MHz,
/// and final unlocked repeat for heat-drift tracking) and summarizes each run's active benchmark rows.
/// </summary>
public static class GpuSweepAnalyzer
{
    public static IReadOnlyList<GpuSweepRunSpec> DefaultRuns { get; } =
    [
        new(1, "run1-unlocked", "Unlocked (Dyn ON, 120 W)", DisableDynamicBoost: false, LockMaxClockMHz: null),
        new(2, "run2-dynoff-95w", "Dynamic Boost OFF (95 W)", DisableDynamicBoost: true, LockMaxClockMHz: null),
        new(3, "run3-lock-2100", "2100 MHz Max Clock", DisableDynamicBoost: false, LockMaxClockMHz: 2100),
        new(4, "run4-lock-1800", "1800 MHz Max Clock", DisableDynamicBoost: false, LockMaxClockMHz: 1800),
        new(5, "run5-lock-1500", "1500 MHz Max Clock", DisableDynamicBoost: false, LockMaxClockMHz: 1500),
        new(6, "run6-unlocked-repeat", "Unlocked Repeat (Heat Drift)", DisableDynamicBoost: false, LockMaxClockMHz: null)
    ];

    public static GpuSweepRunSummary AnalyzeRunCsv(
        GpuSweepRunSpec spec,
        string csvPath,
        double? avgFps,
        double? minFps,
        double? maxFps,
        bool aborted,
        string? abortReason)
    {
        if (!File.Exists(csvPath))
        {
            return new GpuSweepRunSummary(
                spec.RunNumber, spec.DisplayName, csvPath, 0, 0,
                avgFps, minFps, maxFps,
                null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
                aborted, abortReason);
        }

        string[] lines = File.ReadAllLines(csvPath, Encoding.UTF8);
        if (lines.Length < 2)
        {
            return new GpuSweepRunSummary(
                spec.RunNumber, spec.DisplayName, csvPath, 0, 0,
                avgFps, minFps, maxFps,
                null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
                aborted, abortReason);
        }

        List<string> hdr = SessionAnalyzer.SplitCsvLine(lines[0]);
        var col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < hdr.Count; i++)
            col[hdr[i].Trim()] = i;

        var allRows = new List<ParsedRow>(lines.Length - 1);
        for (int r = 1; r < lines.Length; r++)
        {
            if (string.IsNullOrWhiteSpace(lines[r])) continue;
            List<string> f = SessionAnalyzer.SplitCsvLine(lines[r]);
            if (f.Count < 4) continue;

            double? gpuPwr = TelemetrySanity.SanitizeGpuPowerWatts(GetDbl(f, col, "gpu_power_w"), out _);
            double? gpuLim = TelemetrySanity.SanitizePowerLimitWatts(GetDbl(f, col, "gpu_limit_w"));
            double? gpuClk = GetDbl(f, col, "gpu_clock_mhz");
            int? gpuUtil = GetInt(f, col, "gpu_util_pct");
            int? gpuEc = TelemetrySanity.SanitizeEcGpuTempC(GetInt(f, col, "gpu_temp_ec_c"), out _);
            int? gpuNv = TelemetrySanity.SanitizeTempC(GetInt(f, col, "gpu_temp_nvml_c"));
            double? hotspot = GetDbl(f, col, "hwinfo_gpu_hotspot_c");
            int? cpuEc = TelemetrySanity.SanitizeTempC(GetInt(f, col, "cpu_temp_c"));
            double? cpuPkg = GetDbl(f, col, "hwinfo_cpu_pkg_c");
            double? cpuEff = MaxNullable(cpuEc, cpuPkg);
            int? cpuDuty = GetInt(f, col, "cpu_duty_raw");
            int? gpuDuty = GetInt(f, col, "gpu_duty_raw");
            int? fan1 = TelemetrySanity.SanitizeFanRpm(GetInt(f, col, "fan1_rpm"), cpuDuty);
            int? fan2 = TelemetrySanity.SanitizeFanRpm(GetInt(f, col, "fan2_rpm"), gpuDuty);

            allRows.Add(new ParsedRow(gpuPwr, gpuLim, gpuClk, gpuUtil, gpuEc, gpuNv, hotspot, cpuEff, fan1, fan2));
        }

        List<ParsedRow> active = allRows
            .Where(x => (x.GpuUtilPct.HasValue && x.GpuUtilPct.Value >= 50) || (x.GpuPowerW.HasValue && x.GpuPowerW.Value >= 30.0))
            .ToList();
        List<ParsedRow> bucket = active.Count >= 5 ? active : allRows;

        FullCsvGuardCutoffScanResult cutoffScan = SessionAnalyzer.ScanLiveCsvForGuardCutoffs(csvPath);
        bool finalAborted = aborted;
        string? finalAbortReason = abortReason;
        if (cutoffScan.HasCutoff && !finalAborted)
        {
            finalAborted = true;
            string tsLabel = cutoffScan.FirstCutoffLocal.HasValue
                ? cutoffScan.FirstCutoffLocal.Value.ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                : "unknown time";
            finalAbortReason = $"Full-CSV ThermalGuard Cutoff detected at {tsLabel} ({cutoffScan.CutoffRowCount} rows): {cutoffScan.FirstCutoffMessage}";
        }

        return new GpuSweepRunSummary(
            spec.RunNumber,
            spec.DisplayName,
            csvPath,
            allRows.Count,
            bucket.Count,
            avgFps,
            minFps,
            maxFps,
            Avg(bucket.Select(x => x.GpuPowerW)),
            Max(bucket.Select(x => x.GpuPowerW)),
            Avg(bucket.Select(x => x.GpuLimitW)),
            Avg(bucket.Select(x => x.GpuClockMHz)),
            Max(bucket.Select(x => x.GpuClockMHz)),
            Avg(bucket.Select(x => x.GpuEcC.HasValue ? (double?)x.GpuEcC.Value : null)),
            Max(bucket.Select(x => x.GpuEcC.HasValue ? (double?)x.GpuEcC.Value : null)),
            Avg(bucket.Select(x => x.GpuNvmlC.HasValue ? (double?)x.GpuNvmlC.Value : null)),
            Max(bucket.Select(x => x.GpuNvmlC.HasValue ? (double?)x.GpuNvmlC.Value : null)),
            Avg(bucket.Select(x => x.HotspotC)),
            Max(bucket.Select(x => x.HotspotC)),
            Avg(bucket.Select(x => x.CpuTempC)),
            Max(bucket.Select(x => x.CpuTempC)),
            Avg(bucket.Select(x => x.Fan1Rpm.HasValue ? (double?)x.Fan1Rpm.Value : null)),
            Avg(bucket.Select(x => x.Fan2Rpm.HasValue ? (double?)x.Fan2Rpm.Value : null)),
            finalAborted,
            finalAbortReason,
            cutoffScan.CutoffRowCount,
            cutoffScan.FirstCutoffLocal);
    }

    public static string FormatMarkdownReport(IReadOnlyList<GpuSweepRunSummary> runs)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# GPU Frame-Rate Sweep Summary (Fixed 229/229 Fans)");
        sb.AppendLine();
        sb.AppendLine("| Run | Mode | Avg FPS | % vs R1 | FPS/W | Avg/Peak W | Limit W | Avg/Peak MHz | GPU EC Avg/Peak | GPU NVML Avg/Peak | Peak Hotspot | CPU Avg/Peak | Status |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|");

        GpuSweepRunSummary? run1 = runs.FirstOrDefault(r => r.RunNumber == 1);
        double? baseFps = run1?.AvgFps;

        foreach (GpuSweepRunSummary r in runs)
        {
            string pct = (baseFps.HasValue && baseFps.Value > 0 && r.AvgFps.HasValue)
                ? $"{r.AvgFps.Value / baseFps.Value * 100.0:F1}%"
                : "--";
            string fpsW = (r.AvgFps.HasValue && r.AvgGpuPowerW.HasValue && r.AvgGpuPowerW.Value > 0)
                ? $"{r.AvgFps.Value / r.AvgGpuPowerW.Value:F2}"
                : "--";
            string status = r.Aborted ? $"ABORT: {r.AbortReason}" : "OK";

            sb.AppendLine(
                $"| {r.RunNumber} | {r.DisplayName} | {Fmt(r.AvgFps)} | {pct} | {fpsW} | {Fmt(r.AvgGpuPowerW)}/{Fmt(r.PeakGpuPowerW)} | {Fmt(r.AvgEnforcedLimitW)} | {Fmt0(r.AvgGpuClockMHz)}/{Fmt0(r.PeakGpuClockMHz)} | {Fmt(r.AvgGpuEcTempC)}/{Fmt(r.PeakGpuEcTempC)}°C | {Fmt(r.AvgGpuNvmlTempC)}/{Fmt(r.PeakGpuNvmlTempC)}°C | {Fmt(r.PeakGpuHotspotC)}°C | {Fmt(r.AvgCpuTempC)}/{Fmt(r.PeakCpuTempC)}°C | {status} |");
        }

        GpuSweepRunSummary? run6 = runs.FirstOrDefault(r => r.RunNumber == 6);
        if (run1 != null && run6 != null)
        {
            sb.AppendLine();
            sb.AppendLine("## Heat Drift Check (Run 6 vs Run 1)");
            sb.AppendLine($"- **ΔFPS:** {FmtDelta(run1.AvgFps, run6.AvgFps)}");
            sb.AppendLine($"- **ΔGPU Power (Avg):** {FmtDelta(run1.AvgGpuPowerW, run6.AvgGpuPowerW)} W");
            sb.AppendLine($"- **ΔGPU EC Temp (Avg):** {FmtDelta(run1.AvgGpuEcTempC, run6.AvgGpuEcTempC)} °C");
            sb.AppendLine($"- **ΔGPU NVML Temp (Avg):** {FmtDelta(run1.AvgGpuNvmlTempC, run6.AvgGpuNvmlTempC)} °C");
            sb.AppendLine($"- **ΔHotspot Temp (Peak):** {FmtDelta(run1.PeakGpuHotspotC, run6.PeakGpuHotspotC)} °C");
            sb.AppendLine($"- **ΔCPU Temp (Avg):** {FmtDelta(run1.AvgCpuTempC, run6.AvgCpuTempC)} °C");
        }

        return sb.ToString();
    }

    private sealed record ParsedRow(
        double? GpuPowerW,
        double? GpuLimitW,
        double? GpuClockMHz,
        int? GpuUtilPct,
        int? GpuEcC,
        int? GpuNvmlC,
        double? HotspotC,
        double? CpuTempC,
        int? Fan1Rpm,
        int? Fan2Rpm);

    private static double? MaxNullable(int? a, double? b)
    {
        if (a.HasValue && b.HasValue) return Math.Max(a.Value, b.Value);
        return a.HasValue ? a.Value : b;
    }

    private static double? Avg(IEnumerable<double?> vals)
    {
        var list = vals.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return list.Count > 0 ? Math.Round(list.Average(), 1) : null;
    }

    private static double? Max(IEnumerable<double?> vals)
    {
        var list = vals.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        return list.Count > 0 ? Math.Round(list.Max(), 1) : null;
    }

    private static string GetStr(List<string> row, Dictionary<string, int> col, string name) =>
        col.TryGetValue(name, out int idx) && idx < row.Count ? row[idx].Trim() : "";

    private static double? GetDbl(List<string> row, Dictionary<string, int> col, string name) =>
        double.TryParse(GetStr(row, col, name), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;

    private static int? GetInt(List<string> row, Dictionary<string, int> col, string name) =>
        int.TryParse(GetStr(row, col, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;

    private static string Fmt(double? v) => v.HasValue ? v.Value.ToString("F1", CultureInfo.InvariantCulture) : "--";
    private static string Fmt0(double? v) => v.HasValue ? v.Value.ToString("F0", CultureInfo.InvariantCulture) : "--";

    private static string FmtDelta(double? a, double? b)
    {
        if (!a.HasValue || !b.HasValue) return "--";
        double d = b.Value - a.Value;
        return d.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
    }
}
