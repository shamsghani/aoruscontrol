using AorusControl.Core.Hardware;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

/// <summary>
/// Pure desired hardware state computed from the user's profile, fan safety floor,
/// governor evaluation, AC/battery power source, and pre-existing Turbo state.
/// </summary>
public sealed record HardwareDesiredState
{
    public PowerProfileId PowerProfile { get; init; }
    public FanProfileMode DesiredFanMode { get; init; }
    public int? DesiredFixedFanDuty { get; init; }
    public bool ClaimFixedFanOwnership { get; init; }
    public bool PreserveExternalTurbo { get; init; }
    public bool ForceFailsafeRelease { get; init; }
    public bool NeedsManagedPowerPlan { get; init; }
    public bool CpuClampActive { get; init; }
    public GovernorClampTier ActiveClampTier { get; init; }
    public CpuFreqCapProfile EffectiveAcCpuCaps { get; init; } = new(2800, 3600);
    public CpuFreqCapProfile EffectiveDcCpuCaps { get; init; } = new(2200, 2800);
    public CpuFreqCapProfile NormalAcCpuCaps { get; init; } = new(2800, 3600);
    public CpuFreqCapProfile NormalDcCpuCaps { get; init; } = new(2200, 2800);
    public CpuFreqCapProfile ActiveSourceCpuCaps { get; init; } = new(2800, 3600);
    public int? DesiredGpuMaxClockMHz { get; init; }
    public bool DesiredDisableDynamicBoost { get; init; }
    public bool NeedsWatchdog { get; init; }
    public string Summary { get; init; } = string.Empty;
}

/// <summary>
/// Stateless resolver mapping Stage 6 settings, safety floors, and governor outputs
/// to a single authoritative HardwareDesiredState for HardwareReconciler.
///
/// Full Fan Precedence Order (highest to lowest):
///   1. Governor SensorFault (armed): unconditional failsafe release (Normal / release all overrides).
///   2. Pre-existing external Turbo (Fixed=1, Speed=229) during Governor Warning/Clamp:
///      preserved without claiming fan ownership (never released on step-down).
///   3. Governor Warning / Clamp(Moderate) / Clamp(Hard) (armed): Fixed 229/229 (max duty).
///   4. Normal state — Fixed-duty arbitration (higher duty ALWAYS wins):
///      effectiveDuty = max(userFixedDuty [if Fixed], staticProfileFloor [if Fixed],
///                          dynamicThermalFloorDuty [160 if Fixed &amp; active],
///                          activeLadderDuty [if armed &amp; ladder active]).
///      - If user profile is Fixed: stays Fixed at effectiveDuty (ladder NEVER lowers fans below user setting or safety floor).
///      - If user profile is Normal / Auto / Step / Quiet:
///          * If ladder is active (e.g. 183 or 160) -> Fixed(ladderDuty).
///          * Else if Quiet is blocked by static floor (Performance/Balanced) or overridden by dynamic thermal floor (>= 78/72C for 5 s) -> Normal.
///          * Else -> user's requested mode (Normal / Auto / Step / Quiet).
/// </summary>
public static class HardwareDesiredStateResolver
{
    public const int GovernorWarningFanDuty = GigabyteWmiWriter.MaxOverrideFanDuty; // 229

    public static HardwareDesiredState Resolve(
        AppSettingsV2 settings,
        bool onAc,
        FanSafetyResolution fanSafety,
        GovernorEvaluation? governorEval,
        bool governorActionsArmed,
        bool managePowerPlan,
        bool externalTurboPreExisting,
        int? activeLadderFixedDuty = null)
    {
        AppSettingsV2 safe = (settings ?? AppSettingsV2.CreateDefault()).Sanitize();
        PowerProfileSpec profile = safe.GetSelectedProfile();

        // 1. SensorFault while governor actions are armed -> unconditional failsafe release
        if (governorActionsArmed && governorEval?.State == GovernorState.SensorFault)
        {
            CpuFreqCapProfile baseAc = ProfileClampCalculator.ComputeEffectiveCpuCaps(profile, onAc: true, GovernorClampTier.None, safe.GovernorClamp);
            CpuFreqCapProfile baseDc = ProfileClampCalculator.ComputeEffectiveCpuCaps(profile, onAc: false, GovernorClampTier.None, safe.GovernorClamp);
            return new HardwareDesiredState
            {
                PowerProfile = profile.Id,
                DesiredFanMode = FanProfileMode.Normal,
                DesiredFixedFanDuty = null,
                ClaimFixedFanOwnership = false,
                PreserveExternalTurbo = externalTurboPreExisting,
                ForceFailsafeRelease = true,
                NeedsManagedPowerPlan = managePowerPlan,
                CpuClampActive = false,
                ActiveClampTier = GovernorClampTier.None,
                EffectiveAcCpuCaps = baseAc,
                EffectiveDcCpuCaps = baseDc,
                NormalAcCpuCaps = baseAc,
                NormalDcCpuCaps = baseDc,
                ActiveSourceCpuCaps = onAc ? baseAc : baseDc,
                DesiredGpuMaxClockMHz = null,
                DesiredDisableDynamicBoost = false,
                NeedsWatchdog = true, // keep watchdog alive until release finishes
                Summary = "FailsafeRelease (SensorFault)"
            };
        }

        // 2. Active Governor Warning / Clamp(Moderate) / Clamp(Hard)
        bool govElevated = governorActionsArmed && governorEval?.State is GovernorState.Warning or GovernorState.Clamp;
        if (govElevated)
        {
            GovernorClampTier tier = governorEval!.State == GovernorState.Clamp
                ? (governorEval.ClampTier == GovernorClampTier.None ? GovernorClampTier.Moderate : governorEval.ClampTier)
                : GovernorClampTier.None;
            bool clampActive = tier != GovernorClampTier.None;

            CpuFreqCapProfile effAc = ProfileClampCalculator.ComputeEffectiveCpuCaps(profile, onAc: true, tier, safe.GovernorClamp);
            CpuFreqCapProfile effDc = ProfileClampCalculator.ComputeEffectiveCpuCaps(profile, onAc: false, tier, safe.GovernorClamp);
            CpuFreqCapProfile normAc = ProfileClampCalculator.ComputeEffectiveCpuCaps(profile, onAc: true, GovernorClampTier.None, safe.GovernorClamp);
            CpuFreqCapProfile normDc = ProfileClampCalculator.ComputeEffectiveCpuCaps(profile, onAc: false, GovernorClampTier.None, safe.GovernorClamp);
            int? effGpu = ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(profile, tier, safe.GovernorClamp);
            bool effDynOff = ProfileClampCalculator.ComputeEffectiveDisableDynamicBoost(profile, safe.PerformanceDisableDynamicBoost);
            bool needsPlan = managePowerPlan || clampActive;

            bool claimFan = !externalTurboPreExisting;
            string fanLabel = externalTurboPreExisting ? "Fans=ExtTurbo(229)" : $"Fans=Fixed({GovernorWarningFanDuty})";
            string tierLabel = clampActive ? $"Clamp({tier})" : "Warning";
            string gpuLabel = effGpu.HasValue ? $"GPU<={effGpu.Value}" : "GPU=Unlocked";
            return new HardwareDesiredState
            {
                PowerProfile = profile.Id,
                DesiredFanMode = FanProfileMode.Fixed,
                DesiredFixedFanDuty = GovernorWarningFanDuty,
                ClaimFixedFanOwnership = claimFan,
                PreserveExternalTurbo = externalTurboPreExisting,
                ForceFailsafeRelease = false,
                NeedsManagedPowerPlan = needsPlan,
                CpuClampActive = clampActive,
                ActiveClampTier = tier,
                EffectiveAcCpuCaps = effAc,
                EffectiveDcCpuCaps = effDc,
                NormalAcCpuCaps = normAc,
                NormalDcCpuCaps = normDc,
                ActiveSourceCpuCaps = onAc ? effAc : effDc,
                DesiredGpuMaxClockMHz = effGpu,
                DesiredDisableDynamicBoost = effDynOff,
                NeedsWatchdog = true,
                Summary = $"{profile.DisplayName} [{tierLabel}] | {fanLabel} | CPU E{(onAc ? effAc : effDc).ProcFreqMaxMHz}/P{(onAc ? effAc : effDc).ProcFreqMax1MHz} | {gpuLabel}"
            };
        }

        // 3. Normal (or Governor disarmed): apply profile + safety-floored fan mode
        FanSafetyResolution safeFan = fanSafety ?? ProfileSafetyFloor.ResolveStatic(profile.Id, safe.SelectedFanProfile, safe.FixedFanDuty);
        FanProfileMode fanMode = safeFan.EffectiveMode;
        int? fixedDuty = fanMode == FanProfileMode.Fixed ? safeFan.EffectiveFixedDuty : null;
        bool ladderApplied = false;
        if (governorActionsArmed && activeLadderFixedDuty.HasValue && !externalTurboPreExisting)
        {
            int ladderDuty = Math.Clamp(activeLadderFixedDuty.Value, AppSettingsV2.MinFixedFanDuty, AppSettingsV2.MaxFixedFanDuty);
            int effDuty = fanMode == FanProfileMode.Fixed && fixedDuty.HasValue ? Math.Max(ladderDuty, fixedDuty.Value) : ladderDuty;
            fanMode = FanProfileMode.Fixed;
            fixedDuty = effDuty;
            ladderApplied = true;
        }

        CpuFreqCapProfile profAc = ProfileClampCalculator.ComputeEffectiveCpuCaps(profile, onAc: true, GovernorClampTier.None, safe.GovernorClamp);
        CpuFreqCapProfile profDc = ProfileClampCalculator.ComputeEffectiveCpuCaps(profile, onAc: false, GovernorClampTier.None, safe.GovernorClamp);
        int? profGpu = ProfileClampCalculator.ComputeEffectiveGpuMaxClockMHz(profile, GovernorClampTier.None, safe.GovernorClamp);
        bool profDynOff = ProfileClampCalculator.ComputeEffectiveDisableDynamicBoost(profile, safe.PerformanceDisableDynamicBoost);
        bool needsWatchdog = governorActionsArmed ||
                             ladderApplied ||
                             fanMode != FanProfileMode.Normal ||
                             profGpu.HasValue ||
                             profDynOff ||
                             managePowerPlan;

        string normalFanLabel = ladderApplied
            ? $"Ladder({fixedDuty!.Value})"
            : (fixedDuty.HasValue ? $"Fixed({fixedDuty.Value})" : fanMode.ToString());
        string normalGpuLabel = profGpu.HasValue ? $"GPU<={profGpu.Value}" : "GPU=Unlocked";
        return new HardwareDesiredState
        {
            PowerProfile = profile.Id,
            DesiredFanMode = fanMode,
            DesiredFixedFanDuty = fixedDuty,
            ClaimFixedFanOwnership = fixedDuty.HasValue,
            PreserveExternalTurbo = false,
            ForceFailsafeRelease = false,
            NeedsManagedPowerPlan = managePowerPlan,
            CpuClampActive = false,
            ActiveClampTier = GovernorClampTier.None,
            EffectiveAcCpuCaps = profAc,
            EffectiveDcCpuCaps = profDc,
            NormalAcCpuCaps = profAc,
            NormalDcCpuCaps = profDc,
            ActiveSourceCpuCaps = onAc ? profAc : profDc,
            DesiredGpuMaxClockMHz = profGpu,
            DesiredDisableDynamicBoost = profDynOff,
            NeedsWatchdog = needsWatchdog,
            Summary = $"{profile.DisplayName} [Normal] | Fans={normalFanLabel} | {normalGpuLabel}{(profDynOff ? " | DynBoost=OFF" : "")}"
        };
    }
}
