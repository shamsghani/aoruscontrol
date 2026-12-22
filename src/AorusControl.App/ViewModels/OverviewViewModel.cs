using AorusControl.Core.Hardware;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.App.ViewModels;

/// <summary>
/// Pure read-only view-state model for Page 01 (Overview &amp; Telemetry).
/// Holds zero hardware/WMI/NVML/powercfg logic; receives snapshots from ShellViewModel.
/// </summary>
public sealed class OverviewViewModel : ObservableObject
{
    // Top Context Strip
    private string _profilePairText = "--";
    private string _governorStatusText = "Log-Only (No Writes)";
    private string _activePlanText = "--";
    private string _activeOverridesText = "None (Log-Only)";
    private bool _hasActiveOverrides;

    // 01.1A CPU
    private string _cpuTempBigText = "-- °C";
    private string _cpuTempSeverity = "Ok";
    private string _cpuEcPkgText = "-- / --";
    private string _cpuMaxPeakText = "-- / --";
    private string _cpuPkgPowerText = "--";
    private string _cpuLiveClocksText = "-- / -- MHz";
    private string _cpuEcStatusText = "NOADMIN";
    private bool _cpuEcConnected;
    private string _cpuHwinfoFlagsText = "--";

    // 01.1B GPU
    private string _gpuTempBigText = "-- °C";
    private string _gpuTempSeverity = "Ok";
    private string _gpuEcNvmlText = "-- / --";
    private string _gpuHotspotText = "--";
    private string _gpuMemJuncText = "--";
    private bool _gpuMemJuncHot;
    private string _gpuPowerLimitText = "--";
    private string _gpuClocksPstateText = "-- / -- MHz · P--";
    private string _gpuThrottleText = "--";

    // 01.1C Dual Fans
    private string _fanModeBadgeText = "UNKNOWN";
    private string _fan1RpmText = "-- RPM";
    private string _fan2RpmText = "-- RPM";
    private string _fanDutyText = "-- | --";
    private string _fanPeakRpmText = "-- / --";
    private string _fanEcFlagsLine1 = "Auto:-- Fix:-- Step:-- NvTgt:--";
    private string _fanEcFlagsLine2 = "Dyn:-- AI:-- FixSpd:--/229";
    private string _fanFloorBadgeText = "NOMINAL";
    private bool _fanFloorElevated;

    // 01.1D Battery & AC Rail
    private string _batteryPctBigText = "--%";
    private string _powerSourceRateText = "--";
    private string _batteryEnergyText = "--";
    private string _batteryChargeModeText = "--";
    private string _batteryChargeFlagsText = "Policy:-- · Stop:--%";
    private string _acDrainBadgeText = "OK ON AC";
    private string _acDrainSeverity = "Ok";

    // Trend Plotter Toggles & Count
    private bool _showCpuSeries = true;
    private bool _showGpuSeries = true;
    private bool _showPowerSeries = true;
    private bool _showFanSeries = true;
    private string _sampleCountText = "0 / 120 samples";
    private int? _lastCpuCoreMaxC;

    public string ProfilePairText { get => _profilePairText; set => SetProperty(ref _profilePairText, value); }
    public string GovernorStatusText { get => _governorStatusText; set => SetProperty(ref _governorStatusText, value); }
    public string ActivePlanText { get => _activePlanText; set => SetProperty(ref _activePlanText, value); }
    public string ActiveOverridesText { get => _activeOverridesText; set => SetProperty(ref _activeOverridesText, value); }
    public bool HasActiveOverrides { get => _hasActiveOverrides; set => SetProperty(ref _hasActiveOverrides, value); }

    public string CpuTempBigText { get => _cpuTempBigText; set => SetProperty(ref _cpuTempBigText, value); }
    public string CpuTempSeverity { get => _cpuTempSeverity; set => SetProperty(ref _cpuTempSeverity, value); }
    public string CpuEcPkgText { get => _cpuEcPkgText; set => SetProperty(ref _cpuEcPkgText, value); }
    public string CpuMaxPeakText { get => _cpuMaxPeakText; set => SetProperty(ref _cpuMaxPeakText, value); }
    public string CpuPkgPowerText { get => _cpuPkgPowerText; set => SetProperty(ref _cpuPkgPowerText, value); }
    public string CpuLiveClocksText { get => _cpuLiveClocksText; set => SetProperty(ref _cpuLiveClocksText, value); }
    public string CpuEcStatusText { get => _cpuEcStatusText; set => SetProperty(ref _cpuEcStatusText, value); }
    public bool CpuEcConnected { get => _cpuEcConnected; set => SetProperty(ref _cpuEcConnected, value); }
    public string CpuHwinfoFlagsText { get => _cpuHwinfoFlagsText; set => SetProperty(ref _cpuHwinfoFlagsText, value); }

    public string GpuTempBigText { get => _gpuTempBigText; set => SetProperty(ref _gpuTempBigText, value); }
    public string GpuTempSeverity { get => _gpuTempSeverity; set => SetProperty(ref _gpuTempSeverity, value); }
    public string GpuEcNvmlText { get => _gpuEcNvmlText; set => SetProperty(ref _gpuEcNvmlText, value); }
    public string GpuHotspotText { get => _gpuHotspotText; set => SetProperty(ref _gpuHotspotText, value); }
    public string GpuMemJuncText { get => _gpuMemJuncText; set => SetProperty(ref _gpuMemJuncText, value); }
    public bool GpuMemJuncHot { get => _gpuMemJuncHot; set => SetProperty(ref _gpuMemJuncHot, value); }
    public string GpuPowerLimitText { get => _gpuPowerLimitText; set => SetProperty(ref _gpuPowerLimitText, value); }
    public string GpuClocksPstateText { get => _gpuClocksPstateText; set => SetProperty(ref _gpuClocksPstateText, value); }
    public string GpuThrottleText { get => _gpuThrottleText; set => SetProperty(ref _gpuThrottleText, value); }

    public string FanModeBadgeText { get => _fanModeBadgeText; set => SetProperty(ref _fanModeBadgeText, value); }
    public string Fan1RpmText { get => _fan1RpmText; set => SetProperty(ref _fan1RpmText, value); }
    public string Fan2RpmText { get => _fan2RpmText; set => SetProperty(ref _fan2RpmText, value); }
    public string FanDutyText { get => _fanDutyText; set => SetProperty(ref _fanDutyText, value); }
    public string FanPeakRpmText { get => _fanPeakRpmText; set => SetProperty(ref _fanPeakRpmText, value); }
    public string FanEcFlagsLine1 { get => _fanEcFlagsLine1; set => SetProperty(ref _fanEcFlagsLine1, value); }
    public string FanEcFlagsLine2 { get => _fanEcFlagsLine2; set => SetProperty(ref _fanEcFlagsLine2, value); }
    public string FanFloorBadgeText { get => _fanFloorBadgeText; set => SetProperty(ref _fanFloorBadgeText, value); }
    public bool FanFloorElevated { get => _fanFloorElevated; set => SetProperty(ref _fanFloorElevated, value); }

    public string BatteryPctBigText { get => _batteryPctBigText; set => SetProperty(ref _batteryPctBigText, value); }
    public string PowerSourceRateText { get => _powerSourceRateText; set => SetProperty(ref _powerSourceRateText, value); }
    public string BatteryEnergyText { get => _batteryEnergyText; set => SetProperty(ref _batteryEnergyText, value); }
    public string BatteryChargeModeText { get => _batteryChargeModeText; set => SetProperty(ref _batteryChargeModeText, value); }
    public string BatteryChargeFlagsText { get => _batteryChargeFlagsText; set => SetProperty(ref _batteryChargeFlagsText, value); }
    public string AcDrainBadgeText { get => _acDrainBadgeText; set => SetProperty(ref _acDrainBadgeText, value); }
    public string AcDrainSeverity { get => _acDrainSeverity; set => SetProperty(ref _acDrainSeverity, value); }

    public bool ShowCpuSeries { get => _showCpuSeries; set => SetProperty(ref _showCpuSeries, value); }
    public bool ShowGpuSeries { get => _showGpuSeries; set => SetProperty(ref _showGpuSeries, value); }
    public bool ShowPowerSeries { get => _showPowerSeries; set => SetProperty(ref _showPowerSeries, value); }
    public bool ShowFanSeries { get => _showFanSeries; set => SetProperty(ref _showFanSeries, value); }
    public string SampleCountText { get => _sampleCountText; set => SetProperty(ref _sampleCountText, value); }

    public void ClearPeaksDisplay()
    {
        CpuMaxPeakText = $"{(_lastCpuCoreMaxC.HasValue ? $"{_lastCpuCoreMaxC}°C" : "--")} / --";
        FanPeakRpmText = "-- / --";
    }

    public void UpdateFromSnapshot(TelemetrySnapshot snap, ThermalGuard guard, AppCoordinator coordinator, int historyCount, int maxHistory)
    {
        UpdateFromPureState(
            snap,
            guard,
            coordinator.Settings.SelectedPowerProfile,
            coordinator.Settings.SelectedFanProfile,
            coordinator.IsGovernorArmed,
            coordinator.Governor.State,
            coordinator.ActiveOverridesSummary,
            coordinator.Reconciler.HasAnyOwnedOverride,
            coordinator.FanLadder.ActiveFixedDuty,
            coordinator.LastFanSafety?.DynamicFloorActive == true,
            historyCount,
            maxHistory);
    }

    public void UpdateFromPureState(
        TelemetrySnapshot snap,
        ThermalGuard guard,
        PowerProfileId selectedPower,
        FanProfileMode selectedFan,
        bool isGovernorArmed,
        GovernorState governorState,
        string activeOverridesSummary,
        bool hasOwnedOverride,
        int? activeLadderDuty,
        bool dynamicFloorActive,
        int historyCount,
        int maxHistory)
    {
        // Top Context Strip
        ProfilePairText = $"{selectedPower} × {selectedFan}";
        GovernorStatusText = isGovernorArmed
            ? $"Armed ({snap.Governor?.StateDisplayName ?? governorState.ToString()})"
            : "Log-Only (No Writes)";

        string acLabel = snap.Power.OnAcPower.HasValue ? (snap.Power.OnAcPower.Value ? "AC" : "DC") : "?";
        string capLabel = snap.Power.PcoreMaxFreqMHz.HasValue || snap.Power.EcoreMaxFreqMHz.HasValue
            ? $" (P:{snap.Power.PcoreMaxFreqMHz ?? 0} / E:{snap.Power.EcoreMaxFreqMHz ?? 0})"
            : string.Empty;
        ActivePlanText = $"{snap.Power.ActivePlanName ?? "--"} [{acLabel}]{capLabel}";

        ActiveOverridesText = activeOverridesSummary;
        HasActiveOverrides = hasOwnedOverride ||
                             (!activeOverridesSummary.StartsWith("None", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(activeOverridesSummary));

        // 01.1A CPU
        int? ecCpu = snap.Ec.CpuTempC;
        int? hwPkg = snap.Hwinfo.IsAvailable && snap.Hwinfo.CpuPackageTempC.HasValue
            ? (int)Math.Round(snap.Hwinfo.CpuPackageTempC.Value)
            : null;
        int? hwCoreMax = snap.Hwinfo.IsAvailable && snap.Hwinfo.CoreMaxTempC.HasValue
            ? (int)Math.Round(snap.Hwinfo.CoreMaxTempC.Value)
            : null;
        _lastCpuCoreMaxC = hwCoreMax;
        int? cpuDisplay = ecCpu ?? hwPkg;
        CpuTempBigText = cpuDisplay.HasValue ? $"{cpuDisplay} °C" : "-- °C";
        CpuTempSeverity = ResolveTempSeverity(MaxNullable(ecCpu, MaxNullable(hwPkg, hwCoreMax)), guard.CpuWarnC, guard.CpuCutoffC);
        CpuEcPkgText = $"{FmtC(ecCpu)} / {FmtC(hwPkg)}";
        CpuMaxPeakText = $"{FmtC(hwCoreMax)} / {FmtC(guard.PeakCpuC)}";
        CpuPkgPowerText = snap.Hwinfo.IsAvailable && snap.Hwinfo.CpuPackagePowerW.HasValue
            ? $"{snap.Hwinfo.CpuPackagePowerW:F1} W"
            : "--";
        CpuLiveClocksText = snap.CpuClocks.IsAvailable
            ? $"{snap.CpuClocks.PcoreMaxMHz?.ToString() ?? "--"} / {snap.CpuClocks.EcoreMaxMHz?.ToString() ?? "--"} MHz"
            : "-- / -- MHz";
        CpuEcConnected = snap.Ec.IsAvailable;
        CpuEcStatusText = snap.Ec.IsAvailable ? "CONNECTED" : "NOADMIN";
        CpuHwinfoFlagsText = snap.Hwinfo.IsAvailable
            ? (string.IsNullOrWhiteSpace(snap.Hwinfo.ThrottleSummary) ? "None" : snap.Hwinfo.ThrottleSummary)
            : "HWiNFO Off";

        // 01.1B GPU
        int? gpuMaxTemp = MaxNullable(snap.Ec.GpuTempC, snap.Gpu.TempC);
        if (snap.Ec.GpuTempSleeping && !snap.Gpu.TempC.HasValue)
        {
            GpuTempBigText = "SLEEP";
            GpuTempSeverity = "Sleep";
        }
        else if (gpuMaxTemp.HasValue)
        {
            GpuTempBigText = $"{gpuMaxTemp} °C";
            GpuTempSeverity = ResolveTempSeverity(gpuMaxTemp, guard.GpuWarnC, guard.GpuCutoffC);
        }
        else
        {
            GpuTempBigText = "-- °C";
            GpuTempSeverity = "Ok";
        }

        GpuEcNvmlText = snap.Ec.GpuTempSleeping && !snap.Gpu.TempC.HasValue
            ? "Sleep / Sleep"
            : $"{FmtC(snap.Ec.GpuTempC)} / {FmtC(snap.Gpu.TempC)}";
        GpuHotspotText = snap.Hwinfo.IsAvailable && snap.Hwinfo.GpuHotspotTempC.HasValue
            ? $"{snap.Hwinfo.GpuHotspotTempC:F1}°C"
            : "--";
        if (snap.Hwinfo.IsAvailable && snap.Hwinfo.GpuMemoryJunctionTempC.HasValue)
        {
            double mj = snap.Hwinfo.GpuMemoryJunctionTempC.Value;
            GpuMemJuncHot = mj >= 92.0;
            GpuMemJuncText = GpuMemJuncHot ? $"{mj:F1}°C [>=92C]" : $"{mj:F1}°C (adv only)";
        }
        else
        {
            GpuMemJuncHot = false;
            GpuMemJuncText = "--";
        }

        if (snap.Gpu.PowerWatts.HasValue)
        {
            string lim = snap.Gpu.EnforcedPowerLimitWatts.HasValue ? $"{snap.Gpu.EnforcedPowerLimitWatts:F1}" : "--";
            GpuPowerLimitText = $"{snap.Gpu.PowerWatts:F1} / {lim} W";
        }
        else if (snap.Gpu.RejectedPowerWatts.HasValue)
        {
            GpuPowerLimitText = $"-- (filtered {snap.Gpu.RejectedPowerWatts:F0}W)";
        }
        else
        {
            GpuPowerLimitText = snap.Ec.GpuTempSleeping ? "Sleeping (D3cold)" : "--";
        }

        GpuClocksPstateText = snap.Gpu.GraphicsClockMHz.HasValue
            ? $"{snap.Gpu.GraphicsClockMHz}/{snap.Gpu.MemoryClockMHz ?? 0} MHz · P{snap.Gpu.PState?.ToString() ?? "-"}"
            : (snap.Ec.GpuTempSleeping ? "0 / 0 MHz · D3cold" : "-- / -- MHz · P--");
        GpuThrottleText = snap.Gpu.IsAvailable
            ? (string.IsNullOrWhiteSpace(snap.Gpu.ThrottleReasonsSummary) ? "None" : snap.Gpu.ThrottleReasonsSummary!)
            : (snap.Ec.GpuTempSleeping ? "IDLE / D3COLD" : (snap.Gpu.Error ?? "Unavailable"));

        // 01.1C Dual Fans
        FanModeBadgeText = (snap.Ec.InferredFanMode ?? "Unknown").ToUpperInvariant();
        Fan1RpmText = snap.Ec.Fan1Rpm.HasValue ? $"{snap.Ec.Fan1Rpm:N0} RPM" : "-- RPM";
        Fan2RpmText = snap.Ec.Fan2Rpm.HasValue ? $"{snap.Ec.Fan2Rpm:N0} RPM" : "-- RPM";
        string d1 = $"{FmtOpt(snap.Ec.CpuFanDutyRaw)} ({snap.Ec.CpuFanDutyPct?.ToString("F0") ?? "--"}%)";
        string d2 = $"{FmtOpt(snap.Ec.GpuFanDutyRaw)} ({snap.Ec.GpuFanDutyPct?.ToString("F0") ?? "--"}%)";
        FanDutyText = $"{d1} | {d2}";
        FanPeakRpmText = $"{(guard.PeakFan1Rpm.HasValue ? $"{guard.PeakFan1Rpm:N0}" : "--")} / {(guard.PeakFan2Rpm.HasValue ? $"{guard.PeakFan2Rpm:N0}" : "--")}";
        FanEcFlagsLine1 = $"Auto:{FmtOpt(snap.Ec.AutoFanStatus)} Fix:{FmtOpt(snap.Ec.FixedFanStatus)} Step:{FmtOpt(snap.Ec.StepFanStatus)} NvTgt:{FmtOpt(snap.Ec.NvThermalTarget)}";
        FanEcFlagsLine2 = $"Dyn:{FmtOpt(snap.Ec.DynamicBoostStatus)} AI:{FmtOpt(snap.Ec.AiBoostStatus)} FixSpd:{FmtOpt(snap.Ec.FixedFanSpeed)}/229";

        if (activeLadderDuty is int ladderDuty)
        {
            FanFloorElevated = true;
            FanFloorBadgeText = $"LADDER {ladderDuty}";
        }
        else if (dynamicFloorActive)
        {
            FanFloorElevated = true;
            FanFloorBadgeText = "FLOOR LIFT";
        }
        else
        {
            FanFloorElevated = false;
            FanFloorBadgeText = "NOMINAL";
        }

        // 01.1D Battery & AC Rail
        string battStr = snap.Power.BatteryPercent.HasValue
            ? $"{snap.Power.BatteryPercent}%"
            : (snap.Ec.BatteryRsoc.HasValue ? $"{snap.Ec.BatteryRsoc}%" : "--%");
        BatteryPctBigText = battStr;
        string rateStr = snap.Power.BatteryRateWatts.HasValue ? $"{snap.Power.BatteryRateWatts:+0.0;-0.0;0.0} W" : "-- W";
        PowerSourceRateText = $"{acLabel} · {rateStr}";
        BatteryEnergyText = snap.Power.BatteryRemainingMWh.HasValue && snap.Power.BatteryFullChargeMWh.HasValue
            ? $"{snap.Power.BatteryRemainingMWh:N0} / {snap.Power.BatteryFullChargeMWh:N0} mWh"
            : "--";
        BatteryChargeModeText = GigabyteWmiWriter.FormatChargeMode(snap.Ec.ChargePolicy, snap.Ec.ChargeStop);
        BatteryChargeFlagsText = $"Policy={FmtOpt(snap.Ec.ChargePolicy)} · Stop={FmtOpt(snap.Ec.ChargeStop)}%";

        if (snap.Power.IsDrainingOnAc)
        {
            AcDrainBadgeText = "DRAIN ON AC!";
            AcDrainSeverity = "Fault";
        }
        else if (snap.Power.IsBatterySignFlipSuspected)
        {
            AcDrainBadgeText = "EC SIGN-FLIP";
            AcDrainSeverity = "Warn";
        }
        else if (snap.Power.OnAcPower == false)
        {
            AcDrainBadgeText = "ON DC";
            AcDrainSeverity = "Dc";
        }
        else
        {
            AcDrainBadgeText = "OK ON AC";
            AcDrainSeverity = "Ok";
        }

        SampleCountText = $"{historyCount} / {maxHistory} samples";
    }

    private static string ResolveTempSeverity(int? tempC, int warnC, int cutoffC)
    {
        if (!tempC.HasValue) return "Ok";
        if (tempC.Value >= cutoffC) return "Cutoff";
        if (tempC.Value >= warnC) return "Warn";
        return "Ok";
    }

    private static int? MaxNullable(int? a, int? b) => (a, b) switch
    {
        (int x, int y) => Math.Max(x, y),
        (int x, null) => x,
        (null, int y) => y,
        _ => null
    };

    private static string FmtC(int? v) => v.HasValue ? $"{v}°C" : "--";
    private static string FmtOpt(int? v) => v.HasValue ? v.Value.ToString() : "--";
}
