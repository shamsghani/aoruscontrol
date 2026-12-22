using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public enum ThermalGuardTier
{
    Unarmed,
    Armed,
    TestSession
}

public sealed record EffectiveThermalGuardConfig(
    ThermalGuardTier Tier,
    int CpuWarnC,
    int CpuCutoffC,
    int GpuWarnC,
    int GpuCutoffC,
    int? GpuHotspotCutoffC,
    bool HotspotProvisional,
    string TierLabel);

public static class ThermalGuardTierResolver
{
    public static EffectiveThermalGuardConfig Resolve(
        ThermalGuardSettings settings,
        bool armedProtectionActive,
        TestSessionAlarmPreset? activeTestPreset = null)
    {
        ThermalGuardSettings s = (settings ?? new ThermalGuardSettings()).Sanitize();
        if (activeTestPreset != null)
        {
            return new EffectiveThermalGuardConfig(
                ThermalGuardTier.TestSession,
                activeTestPreset.CpuWarnC,
                activeTestPreset.CpuCutoffC,
                activeTestPreset.GpuWarnC,
                activeTestPreset.GpuCutoffC,
                activeTestPreset.GpuHotspotCutoffC,
                HotspotProvisional: false,
                TierLabel: $"TEST-SESSION ({activeTestPreset.CpuCutoffC}/{activeTestPreset.GpuCutoffC}/{activeTestPreset.GpuHotspotCutoffC}°C)");
        }

        if (armedProtectionActive)
        {
            string hsLbl = s.ArmedGpuHotspotCutoffC.HasValue ? $"{s.ArmedGpuHotspotCutoffC}" : "--";
            return new EffectiveThermalGuardConfig(
                ThermalGuardTier.Armed,
                s.ArmedCpuWarnC,
                s.ArmedCpuCutoffC,
                s.ArmedGpuWarnC,
                s.ArmedGpuCutoffC,
                s.ArmedGpuHotspotCutoffC,
                HotspotProvisional: s.ArmedGpuHotspotProvisional,
                TierLabel: $"ARMED ({s.ArmedCpuCutoffC}/{s.ArmedGpuCutoffC}/{hsLbl}°C{(s.ArmedGpuHotspotProvisional ? "*" : "")} · Adv {s.ArmedCpuWarnC}/{s.ArmedGpuWarnC}°C)");
        }

        string uHsLbl = s.GpuHotspotCutoffC.HasValue ? $"{s.GpuHotspotCutoffC}" : "--";
        return new EffectiveThermalGuardConfig(
            ThermalGuardTier.Unarmed,
            s.CpuWarnC,
            s.CpuCutoffC,
            s.GpuWarnC,
            s.GpuCutoffC,
            s.GpuHotspotCutoffC,
            HotspotProvisional: false,
            TierLabel: $"UNARMED ({s.CpuCutoffC}/{s.GpuCutoffC}/{uHsLbl}°C · Adv {s.CpuWarnC}/{s.GpuWarnC}°C)");
    }
}

/// <summary>
/// Evaluates CPU and GPU temperatures against warning and hard-cutoff thresholds,
/// debouncing borderline spikes while tripping immediately on severe overshoots.
/// </summary>
public sealed class ThermalGuard
{
    private int _consecutiveCpuCutoff;
    private int _consecutiveGpuCutoff;
    private int _consecutiveHotspotCutoff;
    private bool _cutoffLatched;

    public ThermalGuardTier ActiveTier { get; private set; } = ThermalGuardTier.Unarmed;
    public int CpuWarnC { get; set; } = 88;
    public int CpuCutoffC { get; set; } = 92;
    public int GpuWarnC { get; set; } = 82;
    public int GpuCutoffC { get; set; } = 85;
    public int? GpuHotspotCutoffC { get; set; }
    public int ConsecutiveSamplesRequired { get; set; } = 2;

    public int? PeakCpuC { get; private set; }
    public int? PeakGpuC { get; private set; }
    public double? PeakGpuPowerW { get; private set; }
    public int? PeakFan1Rpm { get; private set; }
    public int? PeakFan2Rpm { get; private set; }

    public (GuardState State, string Message) Evaluate(EcTelemetry ec, GpuTelemetry gpu, HwinfoTelemetry? hwinfo = null)
    {
        int? ecCpu = TelemetrySanity.SanitizeTempC(ec.CpuTempC);
        int? hwPkg = hwinfo is { IsAvailable: true, CpuPackageTempC: double pkgC }
            ? TelemetrySanity.SanitizeTempC((int)Math.Round(pkgC))
            : null;
        int? hwCoreMax = hwinfo is { IsAvailable: true, CoreMaxTempC: double coreMaxC }
            ? TelemetrySanity.SanitizeTempC((int)Math.Round(coreMaxC))
            : null;
        int? cpu = MaxNullable(ecCpu, MaxNullable(hwPkg, hwCoreMax));
        int? ecGpu = TelemetrySanity.SanitizeEcGpuTempC(ec.GpuTempC, out _);
        int? nvmlGpu = TelemetrySanity.SanitizeTempC(gpu.TempC);
        int? gpuTemp = MaxNullable(ecGpu, nvmlGpu);
        double? hotspotC = hwinfo is { IsAvailable: true, GpuHotspotTempC: double hot } && !double.IsNaN(hot) && !double.IsInfinity(hot) && hot > 0 && hot <= 130
            ? hot
            : null;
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
        bool hotspotSevere = GpuHotspotCutoffC.HasValue && hotspotC.HasValue && hotspotC.Value >= GpuHotspotCutoffC.Value + 3.0;

        if (cpu.HasValue && cpu.Value >= CpuCutoffC)
            _consecutiveCpuCutoff++;
        else
            _consecutiveCpuCutoff = 0;

        if (gpuTemp.HasValue && gpuTemp.Value >= GpuCutoffC)
            _consecutiveGpuCutoff++;
        else
            _consecutiveGpuCutoff = 0;

        if (GpuHotspotCutoffC.HasValue && hotspotC.HasValue && hotspotC.Value >= GpuHotspotCutoffC.Value)
            _consecutiveHotspotCutoff++;
        else
            _consecutiveHotspotCutoff = 0;

        int required = Math.Max(1, ConsecutiveSamplesRequired);
        bool cpuCut = cpuSevere || _consecutiveCpuCutoff >= required;
        bool gpuCut = gpuSevere || _consecutiveGpuCutoff >= required;
        bool hotspotCut = hotspotSevere || _consecutiveHotspotCutoff >= required;

        if (cpuCut || gpuCut || hotspotCut || _cutoffLatched)
        {
            _cutoffLatched = true;
            var reasons = new List<string>();
            if (cpuCut && cpu.HasValue) reasons.Add($"CPU {cpu.Value}°C >= {CpuCutoffC}°C");
            if (gpuCut && gpuTemp.HasValue) reasons.Add($"GPU {gpuTemp.Value}°C >= {GpuCutoffC}°C");
            if (hotspotCut && GpuHotspotCutoffC.HasValue && hotspotC.HasValue) reasons.Add($"GPU Hotspot {hotspotC.Value:F1}°C >= {GpuHotspotCutoffC.Value}°C");
            string detail = reasons.Count > 0
                ? string.Join(" & ", reasons)
                : "Cutoff latched (acknowledge to clear)";
            string tierTag = ActiveTier switch
            {
                ThermalGuardTier.Armed => " [ARMED]",
                ThermalGuardTier.TestSession => " [TEST-SESSION]",
                _ => string.Empty
            };
            return (GuardState.Cutoff, $"CUTOFF{tierTag}: {detail} — QUIT GAME / STOP LOAD NOW");
        }

        var warns = new List<string>();
        if (cpu.HasValue && cpu.Value >= CpuWarnC) warns.Add($"CPU {cpu.Value}°C >= {CpuWarnC}°C");
        if (gpuTemp.HasValue && gpuTemp.Value >= GpuWarnC) warns.Add($"GPU {gpuTemp.Value}°C >= {GpuWarnC}°C");
        if (warns.Count > 0)
            return (GuardState.Warning, $"WARNING: {string.Join(" & ", warns)}");

        return (GuardState.Ok, "OK");
    }

    public void ApplyEffectiveConfig(EffectiveThermalGuardConfig cfg)
    {
        ArgumentNullException.ThrowIfNull(cfg);
        bool changed = ActiveTier != cfg.Tier ||
                       CpuCutoffC != cfg.CpuCutoffC ||
                       GpuCutoffC != cfg.GpuCutoffC ||
                       GpuHotspotCutoffC != cfg.GpuHotspotCutoffC;

        ActiveTier = cfg.Tier;
        CpuWarnC = cfg.CpuWarnC;
        CpuCutoffC = cfg.CpuCutoffC;
        GpuWarnC = cfg.GpuWarnC;
        GpuCutoffC = cfg.GpuCutoffC;
        GpuHotspotCutoffC = cfg.GpuHotspotCutoffC;

        if (changed)
        {
            // Reset consecutive counters on tier transition so samples from two tiers never combine;
            // NEVER clear _cutoffLatched automatically (requires explicit Acknowledge/ResetCutoff).
            _consecutiveCpuCutoff = 0;
            _consecutiveGpuCutoff = 0;
            _consecutiveHotspotCutoff = 0;
        }
    }

    public void ResetCutoff()
    {
        _cutoffLatched = false;
        _consecutiveCpuCutoff = 0;
        _consecutiveGpuCutoff = 0;
        _consecutiveHotspotCutoff = 0;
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

public sealed record TestSessionAlarmPreset(
    string Name,
    int CpuWarnC,
    int CpuCutoffC,
    int GpuWarnC,
    int GpuCutoffC,
    int GpuHotspotCutoffC)
{
    public static readonly TestSessionAlarmPreset Preset88_85_98 = new(
        "Test-Session 88/85/98°C",
        CpuWarnC: 84, CpuCutoffC: 88,
        GpuWarnC: 81, GpuCutoffC: 85,
        GpuHotspotCutoffC: 98);

    public static readonly TestSessionAlarmPreset Preset88_82_98 = new(
        "Test-Session 88/82/98°C",
        CpuWarnC: 84, CpuCutoffC: 88,
        GpuWarnC: 78, GpuCutoffC: 82,
        GpuHotspotCutoffC: 98);
}

/// <summary>
/// Runtime-only, non-persisted Test-Session Mode controller for ThermalGuard.
/// Never writes AppSettingsV2 or disk; always expires and restores baseline cutoffs on exit.
/// </summary>
public sealed class TestSessionGuardController
{
    private ThermalGuardSettings? _baseline;

    public bool IsActive { get; private set; }
    public TestSessionAlarmPreset? ActivePreset { get; private set; }
    public ThermalGuardSettings? BaselineSettings => _baseline;

    public void Activate(ThermalGuard guard, ThermalGuardSettings persistedBaseline, TestSessionAlarmPreset preset)
    {
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(persistedBaseline);
        ArgumentNullException.ThrowIfNull(preset);

        _baseline ??= persistedBaseline;
        IsActive = true;
        ActivePreset = preset;

        guard.CpuWarnC = preset.CpuWarnC;
        guard.CpuCutoffC = preset.CpuCutoffC;
        guard.GpuWarnC = preset.GpuWarnC;
        guard.GpuCutoffC = preset.GpuCutoffC;
        guard.GpuHotspotCutoffC = preset.GpuHotspotCutoffC;
    }

    public void Deactivate(ThermalGuard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        if (_baseline != null)
        {
            guard.CpuWarnC = _baseline.CpuWarnC;
            guard.CpuCutoffC = _baseline.CpuCutoffC;
            guard.GpuWarnC = _baseline.GpuWarnC;
            guard.GpuCutoffC = _baseline.GpuCutoffC;
            guard.GpuHotspotCutoffC = _baseline.GpuHotspotCutoffC ?? 98;
        }
        _baseline = null;
        IsActive = false;
        ActivePreset = null;
    }
}
