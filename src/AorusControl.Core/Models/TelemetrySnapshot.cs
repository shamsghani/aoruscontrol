namespace AorusControl.Core.Models;

using AorusControl.Core.Services;

public enum GuardState
{
    Ok,
    Warning,
    Cutoff
}

public sealed record EcTelemetry
{
    public bool IsAvailable { get; init; }
    public string? Error { get; init; }
    public int? CpuTempC { get; init; }
    public int? GpuTempC { get; init; }
    public bool GpuTempSleeping { get; init; }
    public int? Thermal1C { get; init; }
    public int? Thermal2C { get; init; }
    public int? Thermal3C { get; init; }
    public int? Fan1Rpm { get; init; }
    public int? Fan2Rpm { get; init; }
    public int? CpuFanDutyRaw { get; init; }
    public int? GpuFanDutyRaw { get; init; }
    public int? AutoFanStatus { get; init; }
    public int? FixedFanStatus { get; init; }
    public int? StepFanStatus { get; init; }
    public int? NvThermalTarget { get; init; }
    public int? DynamicBoostStatus { get; init; }
    public int? WhisperMode { get; init; }
    public int? AiBoostStatus { get; init; }
    public int? TurboMode { get; init; }
    public int? FixedFanSpeed { get; init; }
    public int? ChargeStop { get; init; }
    public int? ChargePolicy { get; init; }
    public int? BatteryHealth { get; init; }
    public int? BatteryRsoc { get; init; }
    public int? BatteryTempRaw { get; init; }
    public int? PdChargeIn { get; init; }
    public int? Peg2OrSg2 { get; init; }
    public int? FanHealth { get; init; }

    public double? CpuFanDutyPct => CpuFanDutyRaw.HasValue
        ? Math.Round(Math.Clamp(CpuFanDutyRaw.Value, 0, 229) / 229.0 * 100.0, 1)
        : null;

    public double? GpuFanDutyPct => GpuFanDutyRaw.HasValue
        ? Math.Round(Math.Clamp(GpuFanDutyRaw.Value, 0, 229) / 229.0 * 100.0, 1)
        : null;

    public string InferredFanMode { get; init; } = "Unknown";
}

public sealed record GpuTelemetry
{
    public bool IsAvailable { get; init; }
    public string? Error { get; init; }
    public string? Name { get; init; }
    public int? TempC { get; init; }
    public double? PowerWatts { get; init; }
    public double? RejectedPowerWatts { get; init; }
    public long FilteredPowerOutlierCount { get; init; }
    public double? EnforcedPowerLimitWatts { get; init; }
    public int? GraphicsClockMHz { get; init; }
    public int? MemoryClockMHz { get; init; }
    public int? PState { get; init; }
    public int? GpuUtilPct { get; init; }
    public int? MemUtilPct { get; init; }
    public string? ThrottleReasonsHex { get; init; }
    public string? ThrottleReasonsSummary { get; init; }
}

public sealed record PowerPlanTelemetry
{
    public bool? OnAcPower { get; init; }
    public int? BatteryPercent { get; init; }
    public bool? BatteryCharging { get; init; }
    public bool? BatteryDischarging { get; init; }
    public double? BatteryRateWatts { get; init; }
    public int? BatteryRemainingMWh { get; init; }
    public int? BatteryFullChargeMWh { get; init; }
    public bool IsDrainingOnAc { get; init; }
    public bool IsBatterySignFlipSuspected { get; init; }
    public Guid? ActivePlanGuid { get; init; }
    public string? ActivePlanName { get; init; }
    public int? PcoreMaxFreqMHz { get; init; }
    public int? EcoreMaxFreqMHz { get; init; }
}

public sealed record CpuClockTelemetry
{
    public bool IsAvailable { get; init; }
    public string? Error { get; init; }
    public int? PcoreMaxMHz { get; init; }
    public int? PcoreAvgMHz { get; init; }
    public int? EcoreMaxMHz { get; init; }
    public int? EcoreAvgMHz { get; init; }
    public int[] PerCoreMHz { get; init; } = [];
}

public sealed record HwinfoTelemetry
{
    public bool IsAvailable { get; init; }
    public string? Error { get; init; }
    public double? CpuPackageTempC { get; init; }
    public double? CoreMaxTempC { get; init; }
    public double? CpuPackagePowerW { get; init; }
    public double? GpuHotspotTempC { get; init; }
    public double? GpuMemoryJunctionTempC { get; init; }
    public double? BatteryChargeRateW { get; init; }
    public bool? CoreThermalThrottling { get; init; }
    public bool? PackageThermalThrottling { get; init; }
    public bool? ProchotActive { get; init; }
    public bool? PowerLimitExceeded { get; init; }
    public string ThrottleSummary { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, double> AuxTempsC { get; init; } = new Dictionary<string, double>();
    public string AuxTempsSummary { get; init; } = string.Empty;
}

public sealed record TelemetrySnapshot
{
    public DateTime TimestampUtc { get; init; }
    public DateTime TimestampLocal { get; init; }
    public EcTelemetry Ec { get; init; } = new();
    public GpuTelemetry Gpu { get; init; } = new();
    public PowerPlanTelemetry Power { get; init; } = new();
    public CpuClockTelemetry CpuClocks { get; init; } = new();
    public HwinfoTelemetry Hwinfo { get; init; } = new();
    public CompanionAppsStatus? CompanionApps { get; init; }
    public string? EventMark { get; init; }
    public GuardState GuardState { get; init; } = GuardState.Ok;
    public string GuardMessage { get; init; } = "OK";
    public bool GovernorArmed { get; init; }
    public string GuardTier { get; init; } = "Unarmed";
    public GovernorEvaluation? Governor { get; init; }
}
