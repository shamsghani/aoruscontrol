namespace AorusControl.Core.Models;

public enum GovernorState
{
    Normal,
    Warning,
    Clamp,
    SensorFault
}

public enum GovernorAction
{
    None,
    WouldRampFans,
    WouldClampPower,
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
    public int StepDownHoldSec { get; init; } = 30;

    public int MissingReadFaultSec { get; init; } = 5;
    public int StuckActiveFaultSec { get; init; } = 30;
    public int StuckIdleFaultSec { get; init; } = 120;
    public int StuckSingleSensorPlateauFaultSec { get; init; } = 180;
    public double HwinfoCpuDivergenceFaultC { get; init; } = 8.0;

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
