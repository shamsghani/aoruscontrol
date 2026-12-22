namespace AorusControl.Core.Models;

public enum GovernorState
{
    Normal,
    Warning,
    Clamp,
    SensorFault
}

public enum GovernorClampTier
{
    None,
    Moderate,
    Hard
}

public enum GovernorAction
{
    None,
    WouldRampFans,
    WouldClampPower,
    WouldEscalateToHardClamp,
    WouldStepDownToModerate,
    WouldStepDownToWarning,
    WouldReleaseToNormal,
    WouldRestoreFirmware
}

public sealed record GovernorConfig
{
    // Hardware-checked starting defaults:
    // i7-14650HX TjMax = 100 C -> Warn 87 C, Clamp 95 C, StepDown < 80 C
    // RTX 4070 Laptop Thermal Limit = 87 C -> Warn 80 C, Clamp 85 C, StepDown < 75 C
    public int CpuWarnC { get; init; } = 87;
    public int CpuClampC { get; init; } = 95;
    public int CpuStepDownC { get; init; } = 80;

    public int GpuWarnC { get; init; } = 80;
    public int GpuClampC { get; init; } = 85;
    public int GpuStepDownC { get; init; } = 75;

    public int TrendWindowSec { get; init; } = 10;
    public int ProjectionHorizonSec { get; init; } = 10;
    public int WarnToClampRiseSec { get; init; } = 10;
    public int ModerateToHardRiseSec { get; init; } = 10;
    public int HardClampSevereOvershootC { get; init; } = 3;
    public int StepDownHoldSec { get; init; } = 30;

    /// <summary>Missing-read fault timeout; actual trigger time is nominal plus up to one poll interval.</summary>
    public int MissingReadFaultSec { get; init; } = 5;
    /// <summary>Stuck-sensor active-load fault timeout; actual trigger time is nominal plus up to one poll interval.</summary>
    public int StuckActiveFaultSec { get; init; } = 30;
    public double StuckIndependentTempDeltaC { get; init; } = 4.0;
    public double StuckIndependentPowerDeltaW { get; init; } = 15.0;
    public int StuckFanDutyRiseDelta { get; init; } = 25;
    public int StuckFanDutyModeCooldownSec { get; init; } = 15;
    public int StuckFanDutyMaxGpuTempC { get; init; } = 65;
    public int StuckIdleFaultSec { get; init; } = 120;
    public int StuckSingleSensorPlateauFaultSec { get; init; } = 180;
    public double HwinfoCpuDivergenceFaultC { get; init; } = 12.0;
    public int HwinfoCpuDivergenceHoldSec { get; init; } = 15;

    public double RisingSlopeThresholdCPerSec { get; init; } = 0.25;
    public int CpuPredictiveArmTempC { get; init; } = 75;
    public int GpuPredictiveArmTempC { get; init; } = 70;
    public int PredictiveConsecutiveSamples { get; init; } = 2;
    public double ActiveLoadPowerWatts { get; init; } = 20.0;
    public int ActiveLoadTempC { get; init; } = 65;

    public bool LogOnly { get; init; } = true;
}

public sealed record ChannelTrend(
    int? RawTempC,
    double? FilteredTempC,
    double? SlopeCPerSec,
    double? ProjectedTempC,
    int SampleCount);

public sealed record GovernorEvaluation
{
    public DateTime TimestampUtc { get; init; }
    public DateTime TimestampLocal { get; init; }
    public GovernorState PreviousState { get; init; }
    public GovernorState State { get; init; }
    public GovernorClampTier PreviousClampTier { get; init; } = GovernorClampTier.None;
    public GovernorClampTier ClampTier { get; init; } = GovernorClampTier.None;
    public string StateDisplayName => State == GovernorState.Clamp && ClampTier != GovernorClampTier.None
        ? $"Clamp({ClampTier})"
        : State.ToString();
    public bool StateChanged { get; init; }
    public GovernorAction IntendedAction { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string ActionSummary { get; init; } = string.Empty;
    public ChannelTrend Cpu { get; init; } = new(null, null, null, null, 0);
    public ChannelTrend Gpu { get; init; } = new(null, null, null, null, 0);
    public double WarnElapsedSec { get; init; }
    public double BelowStepDownElapsedSec { get; init; }
    public bool LogOnly { get; init; } = true;
    public bool? OnAcPower { get; init; }
    public bool GpuAsleep { get; init; }
    public bool PowerOutlierRejected { get; init; }

    public string PowerSourceLabel => OnAcPower.HasValue ? (OnAcPower.Value ? "AC" : "Battery") : "Unknown";
}

public sealed record GovernorThresholdValidationResult(
    bool IsValid,
    string? ErrorMessage,
    int CpuStepDownC,
    int CpuWarnC,
    int CpuClampC,
    int GpuStepDownC,
    int GpuWarnC,
    int GpuClampC);

/// <summary>
/// Atomic whole-set validator for governor temperature thresholds.
/// Rejects the entire update if any field is non-numeric, out of bounds, or violates
/// StepDown &lt; Warn &lt; Clamp. Never partially applies or auto-snaps mid-edit.
/// </summary>
public static class GovernorThresholdValidator
{
    public const int MinCpuC = 50;
    public const int MaxCpuC = 105;
    public const int MinGpuC = 45;
    public const int MaxGpuC = 95;

    public static GovernorThresholdValidationResult TryValidateSet(
        string? cpuStepText,
        string? cpuWarnText,
        string? cpuClampText,
        string? gpuStepText,
        string? gpuWarnText,
        string? gpuClampText)
    {
        if (!int.TryParse(cpuStepText?.Trim(), out int cpuStep) ||
            !int.TryParse(cpuWarnText?.Trim(), out int cpuWarn) ||
            !int.TryParse(cpuClampText?.Trim(), out int cpuClamp) ||
            !int.TryParse(gpuStepText?.Trim(), out int gpuStep) ||
            !int.TryParse(gpuWarnText?.Trim(), out int gpuWarn) ||
            !int.TryParse(gpuClampText?.Trim(), out int gpuClamp))
        {
            return Invalid("All 6 threshold values must be whole integers (°C). No changes applied.");
        }

        if (cpuStep < MinCpuC || cpuClamp > MaxCpuC || cpuWarn < MinCpuC || cpuWarn > MaxCpuC)
            return Invalid($"CPU thresholds must be within {MinCpuC}..{MaxCpuC}°C. No changes applied.");
        if (gpuStep < MinGpuC || gpuClamp > MaxGpuC || gpuWarn < MinGpuC || gpuWarn > MaxGpuC)
            return Invalid($"GPU thresholds must be within {MinGpuC}..{MaxGpuC}°C. No changes applied.");

        if (!(cpuStep < cpuWarn && cpuWarn < cpuClamp))
            return Invalid($"CPU ordering invalid ({cpuStep}/{cpuWarn}/{cpuClamp}): require StepDown < Warn < Clamp. No changes applied.");
        if (!(gpuStep < gpuWarn && gpuWarn < gpuClamp))
            return Invalid($"GPU ordering invalid ({gpuStep}/{gpuWarn}/{gpuClamp}): require StepDown < Warn < Clamp. No changes applied.");

        return new GovernorThresholdValidationResult(true, null, cpuStep, cpuWarn, cpuClamp, gpuStep, gpuWarn, gpuClamp);
    }

    private static GovernorThresholdValidationResult Invalid(string msg) =>
        new(false, msg, 0, 0, 0, 0, 0, 0);
}
