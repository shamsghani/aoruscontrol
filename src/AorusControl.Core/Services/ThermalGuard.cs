using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

/// <summary>
/// Evaluates CPU and GPU temperatures against warning and hard-cutoff thresholds,
/// debouncing borderline spikes while tripping immediately on severe overshoots.
/// </summary>
public sealed class ThermalGuard
{
    private int _consecutiveCpuCutoff;
    private int _consecutiveGpuCutoff;
    private bool _cutoffLatched;

    public int CpuWarnC { get; set; } = 88;
    public int CpuCutoffC { get; set; } = 92;
    public int GpuWarnC { get; set; } = 82;
    public int GpuCutoffC { get; set; } = 85;
    public int ConsecutiveSamplesRequired { get; set; } = 2;

    public int? PeakCpuC { get; private set; }
    public int? PeakGpuC { get; private set; }
    public double? PeakGpuPowerW { get; private set; }
    public int? PeakFan1Rpm { get; private set; }
    public int? PeakFan2Rpm { get; private set; }

    public (GuardState State, string Message) Evaluate(EcTelemetry ec, GpuTelemetry gpu)
    {
        int? cpu = TelemetrySanity.SanitizeTempC(ec.CpuTempC);
        int? ecGpu = TelemetrySanity.SanitizeEcGpuTempC(ec.GpuTempC, out _);
        int? nvmlGpu = TelemetrySanity.SanitizeTempC(gpu.TempC);
        int? gpuTemp = MaxNullable(ecGpu, nvmlGpu);
        double? gpuPowerW = TelemetrySanity.SanitizeGpuPowerWatts(gpu.PowerWatts, out _);

        if (cpu.HasValue)
            PeakCpuC = PeakCpuC.HasValue ? Math.Max(PeakCpuC.Value, cpu.Value) : cpu.Value;
        if (gpuTemp.HasValue)
            PeakGpuC = PeakGpuC.HasValue ? Math.Max(PeakGpuC.Value, gpuTemp.Value) : gpuTemp.Value;
        if (gpuPowerW.HasValue)
            PeakGpuPowerW = PeakGpuPowerW.HasValue ? Math.Max(PeakGpuPowerW.Value, gpuPowerW.Value) : gpuPowerW.Value;
        if (ec.Fan1Rpm.HasValue)
            PeakFan1Rpm = PeakFan1Rpm.HasValue ? Math.Max(PeakFan1Rpm.Value, ec.Fan1Rpm.Value) : ec.Fan1Rpm.Value;
        if (ec.Fan2Rpm.HasValue)
            PeakFan2Rpm = PeakFan2Rpm.HasValue ? Math.Max(PeakFan2Rpm.Value, ec.Fan2Rpm.Value) : ec.Fan2Rpm.Value;

        bool cpuSevere = cpu.HasValue && cpu.Value >= CpuCutoffC + 3;
        bool gpuSevere = gpuTemp.HasValue && gpuTemp.Value >= GpuCutoffC + 3;

        if (cpu.HasValue && cpu.Value >= CpuCutoffC)
            _consecutiveCpuCutoff++;
        else
            _consecutiveCpuCutoff = 0;

        if (gpuTemp.HasValue && gpuTemp.Value >= GpuCutoffC)
            _consecutiveGpuCutoff++;
        else
            _consecutiveGpuCutoff = 0;

        int required = Math.Max(1, ConsecutiveSamplesRequired);
        bool cpuCut = cpuSevere || _consecutiveCpuCutoff >= required;
        bool gpuCut = gpuSevere || _consecutiveGpuCutoff >= required;

        if (cpuCut || gpuCut || _cutoffLatched)
        {
            _cutoffLatched = true;
            var reasons = new List<string>();
            if (cpuCut && cpu.HasValue) reasons.Add($"CPU {cpu.Value}°C >= {CpuCutoffC}°C");
            if (gpuCut && gpuTemp.HasValue) reasons.Add($"GPU {gpuTemp.Value}°C >= {GpuCutoffC}°C");
            string detail = reasons.Count > 0
                ? string.Join(" & ", reasons)
                : "Cutoff latched (acknowledge to clear)";
            return (GuardState.Cutoff, $"CUTOFF: {detail} — QUIT GAME / STOP LOAD NOW");
        }

        var warns = new List<string>();
        if (cpu.HasValue && cpu.Value >= CpuWarnC) warns.Add($"CPU {cpu.Value}°C >= {CpuWarnC}°C");
        if (gpuTemp.HasValue && gpuTemp.Value >= GpuWarnC) warns.Add($"GPU {gpuTemp.Value}°C >= {GpuWarnC}°C");
        if (warns.Count > 0)
            return (GuardState.Warning, $"WARNING: {string.Join(" & ", warns)}");

        return (GuardState.Ok, "OK");
    }

    public void ResetCutoff()
    {
        _cutoffLatched = false;
        _consecutiveCpuCutoff = 0;
        _consecutiveGpuCutoff = 0;
    }

    public void ResetPeaks()
    {
        PeakCpuC = null;
        PeakGpuC = null;
        PeakGpuPowerW = null;
        PeakFan1Rpm = null;
        PeakFan2Rpm = null;
    }

    private static int? MaxNullable(int? a, int? b) =>
        a.HasValue && b.HasValue ? Math.Max(a.Value, b.Value) : (a ?? b);
}
