using AorusControl.Core.Hardware;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

/// <summary>
/// Data-derived static fan floor rule for a single power profile.
/// Anchored exclusively to measured AORUS 16X ASG telemetry (Session 2, Phase D auto fans,
/// and the 6-run Cyberpunk 2077 GPU sweep — zero guessed percentages).
/// </summary>
public sealed record StaticFanFloorRule(
    PowerProfileId Profile,
    bool AllowQuiet,
    int MinFixedFanDuty,
    int ApproxMinRpm,
    string ExpectedPowerBand,
    string AnchorMeasurement,
    string QuietPolicyRationale,
    string FixedFloorRationale);

public sealed record FanSafetyResolution(
    PowerProfileId Profile,
    FanProfileMode RequestedMode,
    FanProfileMode EffectiveMode,
    int RequestedFixedDuty,
    int EffectiveFixedDuty,
    bool StaticFloorApplied,
    bool DynamicFloorApplied,
    bool DynamicFloorActive,
    string? Reason);

/// <summary>
/// Layer 1 (static) profile-aware fan safety floors.
/// Quiet (NvThermalTarget=1, 0 RPM stop) is blocked on Performance and Balanced, and allowed
/// on Cool and Efficiency with DynamicThermalFloorTracker as a filtered thermal backstop.
/// </summary>
public static class ProfileSafetyFloor
{
    private static readonly IReadOnlyDictionary<PowerProfileId, StaticFanFloorRule> Rules =
        new Dictionary<PowerProfileId, StaticFanFloorRule>
        {
            [PowerProfileId.Performance] = new(
                Profile: PowerProfileId.Performance,
                AllowQuiet: false,
                MinFixedFanDuty: 160, // 69.9% of 229, EC curve [9] 74C:160
                ApproxMinRpm: 4950,
                ExpectedPowerBand: "GPU ~97-120 W | Combined ~126-150 W",
                AnchorMeasurement: "Phase D gap (auto): 91.1 W GPU + 35.3 W CPU hit 82-83C EC at 141/229 until EC stepped to 160/229 (~4934 RPM); Session 1 Turbo 229/229 held 95+53 W at 69/78C EC.",
                QuietPolicyRationale: "Blocked: zero-RPM stop (NvThermalTarget=1) and delayed spin-up are unsafe for unlocked 120 W GPU bursts.",
                FixedFloorRationale: "Phase D measured 91.1 W GPU + 35.3 W CPU (~126 W) climbing to 82-83C EC at 141/229 until EC stepped up to 160/229 (~4934 RPM)."),

            [PowerProfileId.Balanced] = new(
                Profile: PowerProfileId.Balanced,
                AllowQuiet: false,
                MinFixedFanDuty: 141, // 61.6% of 229
                ApproxMinRpm: 4479,
                ExpectedPowerBand: "GPU ~76-83 W (2100 MHz) | Combined ~105-120 W",
                AnchorMeasurement: "Phase D auto plateau: 75.0 W GPU + 35.1 W CPU held 76.7C avg / 82C max EC at 141/229 (~4479 RPM).",
                QuietPolicyRationale: "Blocked: ~105-120 W combined gaming load with baseline 2800/3600 AC CPU caps exceeds safe zero-RPM stop envelopes.",
                FixedFloorRationale: "Phase D measured 141/229 (~4479 RPM) holding 75.0 W GPU + 35.1 W CPU at 76.7C avg EC; Session 2 103/229 at 73.3 W already hit 79C peak."),

            [PowerProfileId.Cool] = new(
                Profile: PowerProfileId.Cool,
                AllowQuiet: true,
                MinFixedFanDuty: 103, // 45.0% of 229, EC curve [4] 59C:103
                ApproxMinRpm: 3331,
                ExpectedPowerBand: "GPU ~61-64 W (1800 MHz) | Combined ~90-95 W (AC CPU provisional)",
                AnchorMeasurement: "Session 2 Eco plateau: 73.3 W GPU + 32.0 W CPU (~105 W) held 75.0C avg / 79C peak EC at 103/229 (~3331 RPM).",
                QuietPolicyRationale: "Allowed with Dynamic Thermal Floor backstop (>= 72C GPU or >= 78C CPU for 5 s promotes Quiet -> Normal). GCC Eco (NvThermalTarget=1) handled 105 W at 75/79C; Cool draws ~61 W GPU, and the dynamic floor guards provisional 2400/3000 AC CPU caps before 80C Warn.",
                FixedFloorRationale: "Session 2 measured 103/229 (~3331 RPM) holding 73.3 W GPU + 32.0 W CPU (~105 W) at 75.0C avg / 79C peak EC; Cool draws ~12 W less GPU power."),

            [PowerProfileId.Efficiency] = new(
                Profile: PowerProfileId.Efficiency,
                AllowQuiet: true,
                MinFixedFanDuty: 89, // 38.9% of 229
                ApproxMinRpm: 2888,
                ExpectedPowerBand: "GPU ~46-54 W (1500 MHz) | Combined ~65-75 W (AC CPU provisional)",
                AnchorMeasurement: "Session 2 Eco step: 62.9 W GPU + 39.0 W CPU (~102 W) held 67.5C avg / 74C peak EC at 89/229 (~2888 RPM).",
                QuietPolicyRationale: "Allowed with Dynamic Thermal Floor backstop (>= 72C GPU or >= 78C CPU for 5 s promotes Quiet -> Normal). GPU is capped at 1500 MHz (46.4 W avg, -50 W vs unlocked), enabling silent 0 RPM idle/light work with automatic ramp-up on sustained load.",
                FixedFloorRationale: "Session 2 measured 89/229 (~2888 RPM) at 62.9 W GPU + 39.0 W CPU (~102 W) holding 67.5/74C EC; conservative floor while Efficiency CPU caps remain provisional pending a CPU-bound sweep.")
        };

    public static StaticFanFloorRule GetRule(PowerProfileId profile) =>
        Rules.TryGetValue(profile, out StaticFanFloorRule? rule) ? rule : Rules[PowerProfileId.Performance];

    public static IReadOnlyList<StaticFanFloorRule> GetAllRules() =>
    [
        Rules[PowerProfileId.Performance],
        Rules[PowerProfileId.Balanced],
        Rules[PowerProfileId.Cool],
        Rules[PowerProfileId.Efficiency]
    ];

    public static FanSafetyResolution ResolveStatic(
        PowerProfileId profile,
        FanProfileMode requestedMode,
        int requestedFixedDuty)
    {
        StaticFanFloorRule rule = GetRule(profile);
        int safeDuty = Math.Clamp(requestedFixedDuty, AppSettingsV2.MinFixedFanDuty, AppSettingsV2.MaxFixedFanDuty);

        if (requestedMode == FanProfileMode.Quiet && !rule.AllowQuiet)
        {
            return new FanSafetyResolution(
                Profile: profile,
                RequestedMode: requestedMode,
                EffectiveMode: FanProfileMode.Normal,
                RequestedFixedDuty: safeDuty,
                EffectiveFixedDuty: safeDuty,
                StaticFloorApplied: true,
                DynamicFloorApplied: false,
                DynamicFloorActive: false,
                Reason: $"Static floor: Quiet blocked on {profile} -> Normal ({rule.QuietPolicyRationale})");
        }

        if (requestedMode == FanProfileMode.Fixed && safeDuty < rule.MinFixedFanDuty)
        {
            return new FanSafetyResolution(
                Profile: profile,
                RequestedMode: requestedMode,
                EffectiveMode: FanProfileMode.Fixed,
                RequestedFixedDuty: safeDuty,
                EffectiveFixedDuty: rule.MinFixedFanDuty,
                StaticFloorApplied: true,
                DynamicFloorApplied: false,
                DynamicFloorActive: false,
                Reason: $"Static floor: Fixed duty {safeDuty} < {rule.MinFixedFanDuty} (~{rule.ApproxMinRpm} RPM) on {profile} -> lifted to {rule.MinFixedFanDuty}");
        }

        return new FanSafetyResolution(
            Profile: profile,
            RequestedMode: requestedMode,
            EffectiveMode: requestedMode,
            RequestedFixedDuty: safeDuty,
            EffectiveFixedDuty: safeDuty,
            StaticFloorApplied: false,
            DynamicFloorApplied: false,
            DynamicFloorActive: false,
            Reason: null);
    }
}

/// <summary>
/// Layer 2 (dynamic) thermal fan floor with 3-point median spike rejection and hysteresis.
/// Overrides Quiet -> Normal and lifts Fixed duty below 160/229 when sustained temperatures
/// cross engage thresholds, releasing only after sustained cooling below release thresholds.
/// </summary>
public sealed class DynamicThermalFloorTracker
{
    public double CpuEngageC { get; init; } = 78.0;
    public double GpuEngageC { get; init; } = 72.0;
    public double EngageHoldSec { get; init; } = 5.0;
    public double CpuReleaseC { get; init; } = 70.0;
    public double GpuReleaseC { get; init; } = 65.0;
    public double ReleaseHoldSec { get; init; } = 30.0;
    public int DynamicMinFixedFanDuty { get; init; } = 160; // Phase D measured high-load EC step (69.9% of 229)

    private readonly List<int> _cpuWindow = new(3);
    private readonly List<int> _gpuWindow = new(3);
    private DateTime? _engageSinceUtc;
    private DateTime? _releaseSinceUtc;

    public bool IsActive { get; private set; }

    public void Reset()
    {
        _cpuWindow.Clear();
        _gpuWindow.Clear();
        _engageSinceUtc = null;
        _releaseSinceUtc = null;
        IsActive = false;
    }

    public FanSafetyResolution Evaluate(
        DateTime nowUtc,
        EcTelemetry ec,
        GpuTelemetry gpu,
        HwinfoTelemetry? hwinfo,
        PowerProfileId profile,
        FanProfileMode requestedMode,
        int requestedFixedDuty)
    {
        FanSafetyResolution res = ProfileSafetyFloor.ResolveStatic(profile, requestedMode, requestedFixedDuty);

        int? ecCpu = TelemetrySanity.SanitizeTempC(ec.CpuTempC);
        int? hwPkg = hwinfo is { IsAvailable: true, CpuPackageTempC: double pkgC }
            ? TelemetrySanity.SanitizeTempC((int)Math.Round(pkgC))
            : null;
        int? hwCoreMax = hwinfo is { IsAvailable: true, CoreMaxTempC: double coreC }
            ? TelemetrySanity.SanitizeTempC((int)Math.Round(coreC))
            : null;
        int? rawCpu = MaxNullable(ecCpu, MaxNullable(hwPkg, hwCoreMax));

        int? ecGpu = TelemetrySanity.SanitizeEcGpuTempC(ec.GpuTempC, out _);
        int? nvmlGpu = TelemetrySanity.SanitizeTempC(gpu.TempC);
        int? rawGpu = MaxNullable(ecGpu, nvmlGpu);

        double? filtCpu = PushAndFilter(_cpuWindow, rawCpu);
        double? filtGpu = PushAndFilter(_gpuWindow, rawGpu);

        bool aboveEngage = (filtCpu.HasValue && filtCpu.Value >= CpuEngageC) ||
                           (filtGpu.HasValue && filtGpu.Value >= GpuEngageC);
        bool belowRelease = (!filtCpu.HasValue || filtCpu.Value <= CpuReleaseC) &&
                            (!filtGpu.HasValue || filtGpu.Value <= GpuReleaseC);

        if (!IsActive)
        {
            _releaseSinceUtc = null;
            if (aboveEngage)
            {
                _engageSinceUtc ??= nowUtc;
                if ((nowUtc - _engageSinceUtc.Value).TotalSeconds >= EngageHoldSec)
                {
                    IsActive = true;
                    _engageSinceUtc = null;
                }
            }
            else
            {
                _engageSinceUtc = null;
            }
        }
        else
        {
            _engageSinceUtc = null;
            if (belowRelease)
            {
                _releaseSinceUtc ??= nowUtc;
                if ((nowUtc - _releaseSinceUtc.Value).TotalSeconds >= ReleaseHoldSec)
                {
                    IsActive = false;
                    _releaseSinceUtc = null;
                }
            }
            else
            {
                _releaseSinceUtc = null;
            }
        }

        if (!IsActive)
            return res with { DynamicFloorActive = false };

        string tempDesc = $"CPU {FmtTemp(filtCpu)} / GPU {FmtTemp(filtGpu)}";
        return ApplyDynamicFloor(res, tempDesc);
    }

    public FanSafetyResolution ResolveWithCurrentState(
        PowerProfileId profile,
        FanProfileMode requestedMode,
        int requestedFixedDuty)
    {
        FanSafetyResolution res = ProfileSafetyFloor.ResolveStatic(profile, requestedMode, requestedFixedDuty);
        if (!IsActive)
            return res with { DynamicFloorActive = false };

        return ApplyDynamicFloor(res, $"active ({CpuEngageC:F0}/{GpuEngageC:F0}C threshold)");
    }

    private FanSafetyResolution ApplyDynamicFloor(FanSafetyResolution res, string tempDesc)
    {
        if (res.EffectiveMode == FanProfileMode.Quiet)
        {
            return res with
            {
                EffectiveMode = FanProfileMode.Normal,
                DynamicFloorApplied = true,
                DynamicFloorActive = true,
                Reason = CombineReason(res.Reason, $"Dynamic floor: Quiet -> Normal ({tempDesc} >= {CpuEngageC:F0}/{GpuEngageC:F0}C for {EngageHoldSec:F0}s)")
            };
        }

        if (res.EffectiveMode == FanProfileMode.Fixed && res.EffectiveFixedDuty < DynamicMinFixedFanDuty)
        {
            return res with
            {
                EffectiveFixedDuty = DynamicMinFixedFanDuty,
                DynamicFloorApplied = true,
                DynamicFloorActive = true,
                Reason = CombineReason(res.Reason, $"Dynamic floor: Fixed duty {res.EffectiveFixedDuty} -> {DynamicMinFixedFanDuty} ({tempDesc} >= {CpuEngageC:F0}/{GpuEngageC:F0}C for {EngageHoldSec:F0}s)")
            };
        }

        return res with { DynamicFloorActive = true };
    }

    private static double? PushAndFilter(List<int> window, int? sample)
    {
        if (!sample.HasValue)
            return window.Count > 0 ? window[0] : null;

        window.Add(sample.Value);
        if (window.Count > 3)
            window.RemoveAt(0);

        if (window.Count < 3)
            return window[0];

        return Median3(window[0], window[1], window[2]);
    }

    private static int Median3(int a, int b, int c)
    {
        if ((a <= b && b <= c) || (c <= b && b <= a)) return b;
        if ((b <= a && a <= c) || (c <= a && a <= b)) return a;
        return c;
    }

    private static int? MaxNullable(int? a, int? b) =>
        a.HasValue && b.HasValue ? Math.Max(a.Value, b.Value) : (a ?? b);

    private static string FmtTemp(double? v) => v.HasValue ? $"{v.Value:F0}C" : "--";

    private static string CombineReason(string? first, string second) =>
        string.IsNullOrWhiteSpace(first) ? second : $"{first}; {second}";
}

/// <summary>
/// Stateless "stricter of profile cap and governor clamp" power/clock calculator.
/// Never caches previous values and never loosens a stricter profile or battery cap.
/// </summary>
public static class ProfileClampCalculator
{
    public static CpuFreqCapProfile ComputeEffectiveCpuCaps(
        PowerProfileSpec profile,
        bool onAc,
        GovernorClampTier clampTier,
        GraduatedClampSettings clampSettings)
    {
        ArgumentNullException.ThrowIfNull(profile);
        PowerProfileSpec def = ProfileCatalog.CreateDefaultPowerProfiles()[profile.Id];
        CpuFreqCapProfile baseCaps = ProfileCatalog.SanitizeProfileCpuCaps(
            onAc ? profile.AcCpuCaps : profile.BatteryCpuCaps,
            onAc ? def.AcCpuCaps : def.BatteryCpuCaps);

        if (clampTier == GovernorClampTier.None)
            return baseCaps;

        GraduatedClampSettings safeClamp = (clampSettings ?? new GraduatedClampSettings()).Sanitize();
        CpuFreqCapProfile clampCaps = clampTier == GovernorClampTier.Hard
            ? safeClamp.HardCpuCaps
            : safeClamp.ModerateCpuCaps;

        return new CpuFreqCapProfile(
            CombineCap(baseCaps.ProcFreqMaxMHz, clampCaps.ProcFreqMaxMHz),
            CombineCap(baseCaps.ProcFreqMax1MHz, clampCaps.ProcFreqMax1MHz));
    }

    public static int? ComputeEffectiveGpuMaxClockMHz(
        PowerProfileSpec profile,
        GovernorClampTier clampTier,
        GraduatedClampSettings clampSettings)
    {
        ArgumentNullException.ThrowIfNull(profile);
        int? baseMax = ProfileCatalog.SanitizeProfileGpuClockMHz(profile.GpuMaxClockMHz);
        if (clampTier == GovernorClampTier.None)
            return baseMax;

        GraduatedClampSettings safeClamp = (clampSettings ?? new GraduatedClampSettings()).Sanitize();
        int clampMax = clampTier == GovernorClampTier.Hard
            ? safeClamp.HardGpuMaxMHz
            : safeClamp.ModerateGpuMaxMHz;

        return baseMax.HasValue ? Math.Min(baseMax.Value, clampMax) : clampMax;
    }

    public static bool ComputeEffectiveDisableDynamicBoost(
        PowerProfileSpec profile,
        bool performanceDisableDynamicBoost)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile.Id == PowerProfileId.Performance &&
               profile.AllowDynamicBoostOffToggle &&
               performanceDisableDynamicBoost;
    }

    private static int CombineCap(int baseMHz, int clampMHz) =>
        baseMHz <= 0 ? clampMHz : Math.Min(baseMHz, clampMHz);
}

public sealed record ProfileSafetyMatrixCell(
    PowerProfileId PowerProfile,
    FanProfileMode FanMode,
    bool IsSelected,
    bool IsBlocked,
    bool IsStaticFloorApplied,
    bool IsDynamicFloorApplied,
    FanProfileMode EffectiveMode,
    int EffectiveDuty,
    string StatusLabel,
    string DetailLabel,
    string TooltipReason);

public sealed record ProfileSafetyMatrixSnapshot(
    bool DynamicFloorActive,
    int RequestedFixedDuty,
    IReadOnlyList<ProfileSafetyMatrixCell> Cells);

/// <summary>
/// Single Core projection of the 4×5 Power×Fan safety matrix straight from
/// ProfileSafetyFloor and DynamicThermalFloorTracker. ViewModels must consume
/// this output directly without re-implementing floor rules.
/// </summary>
public static class ProfileSafetyMatrixMapper
{
    public static readonly IReadOnlyList<PowerProfileId> PowerOrder =
    [
        PowerProfileId.Performance,
        PowerProfileId.Balanced,
        PowerProfileId.Cool,
        PowerProfileId.Efficiency
    ];

    public static readonly IReadOnlyList<FanProfileMode> FanOrder =
    [
        FanProfileMode.Normal,
        FanProfileMode.Auto,
        FanProfileMode.Step,
        FanProfileMode.Quiet,
        FanProfileMode.Fixed
    ];

    public static ProfileSafetyMatrixSnapshot Build(
        DynamicThermalFloorTracker tracker,
        int requestedFixedDuty,
        PowerProfileId selectedPower,
        FanProfileMode selectedFan)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        int safeDuty = Math.Clamp(requestedFixedDuty, AppSettingsV2.MinFixedFanDuty, AppSettingsV2.MaxFixedFanDuty);
        var cells = new List<ProfileSafetyMatrixCell>(PowerOrder.Count * FanOrder.Count);

        foreach (PowerProfileId power in PowerOrder)
        {
            StaticFanFloorRule rule = ProfileSafetyFloor.GetRule(power);
            foreach (FanProfileMode fan in FanOrder)
            {
                FanSafetyResolution res = tracker.ResolveWithCurrentState(power, fan, safeDuty);
                bool isBlocked = fan == FanProfileMode.Quiet && !rule.AllowQuiet;
                bool isSelected = power == selectedPower && fan == selectedFan;

                string status;
                string detail;
                if (isBlocked)
                {
                    status = "BLOCKED";
                    detail = $"→ {res.EffectiveMode}";
                }
                else if (res.DynamicFloorApplied)
                {
                    status = "LIFTED (DYN)";
                    detail = res.EffectiveMode == FanProfileMode.Fixed
                        ? $"Duty {res.EffectiveFixedDuty}"
                        : $"→ {res.EffectiveMode}";
                }
                else if (res.StaticFloorApplied)
                {
                    status = "FLOOR";
                    detail = $"Min {res.EffectiveFixedDuty}/229";
                }
                else if (fan == FanProfileMode.Fixed)
                {
                    status = "ALLOWED";
                    detail = $"{res.EffectiveFixedDuty}/229 (≥{rule.MinFixedFanDuty})";
                }
                else if (fan == FanProfileMode.Quiet)
                {
                    status = "SAFE+DYN";
                    detail = "0 RPM idle";
                }
                else
                {
                    status = "ALLOWED";
                    detail = fan == FanProfileMode.Normal ? "Firmware" : $"EC {fan}";
                }

                string tooltip = !string.IsNullOrWhiteSpace(res.Reason)
                    ? res.Reason!
                    : (fan == FanProfileMode.Fixed
                        ? $"{power} static Fixed floor: {rule.MinFixedFanDuty}/229 (~{rule.ApproxMinRpm} RPM). {rule.FixedFloorRationale}"
                        : (fan == FanProfileMode.Quiet
                            ? rule.QuietPolicyRationale
                            : $"{power} × {fan}: allowed. {rule.AnchorMeasurement}"));

                cells.Add(new ProfileSafetyMatrixCell(
                    PowerProfile: power,
                    FanMode: fan,
                    IsSelected: isSelected,
                    IsBlocked: isBlocked,
                    IsStaticFloorApplied: res.StaticFloorApplied,
                    IsDynamicFloorApplied: res.DynamicFloorApplied,
                    EffectiveMode: res.EffectiveMode,
                    EffectiveDuty: res.EffectiveFixedDuty,
                    StatusLabel: status,
                    DetailLabel: detail,
                    TooltipReason: tooltip));
            }
        }

        return new ProfileSafetyMatrixSnapshot(tracker.IsActive, safeDuty, cells);
    }
}

public sealed record ProfileReadbackItem(
    string Channel,
    string RequestedText,
    string VerifiedText,
    bool IsMatch,
    bool IsUnavailable,
    string Detail);

public sealed record ProfileReadbackReport(
    IReadOnlyList<ProfileReadbackItem> Items,
    bool HasAnyMismatch,
    string SummaryBannerText);

/// <summary>
/// Compares requested/desired profile state against live EC, NVML/marker, Dynamic Boost
/// (inverted getter polarity: getter=1 means OFF, getter=0 means ON), and powercfg read-backs.
/// </summary>
public static class ProfileReadbackVerifier
{
    public static ProfileReadbackReport Verify(
        AppSettingsV2 settings,
        HardwareDesiredState? desired,
        TelemetrySnapshot snap,
        HardwareReconciler reconciler,
        bool managingPlan,
        ReconcileResult? lastReconcile = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(snap);
        ArgumentNullException.ThrowIfNull(reconciler);

        var items = new List<ProfileReadbackItem>(4);
        bool onAc = snap.Power.OnAcPower ?? true;
        HardwareDesiredState eff = desired ?? HardwareDesiredStateResolver.Resolve(
            settings,
            onAc,
            ProfileSafetyFloor.ResolveStatic(settings.SelectedPowerProfile, settings.SelectedFanProfile, settings.FixedFanDuty),
            snap.Governor,
            governorActionsArmed: false,
            managePowerPlan: managingPlan,
            externalTurboPreExisting: reconciler.PreservedExternalTurbo);

        // 1. Fan mode / duty
        string reqFan = eff.PreserveExternalTurbo
            ? "Ext-Turbo (229)"
            : (eff.DesiredFanMode == FanProfileMode.Fixed && eff.DesiredFixedFanDuty.HasValue
                ? $"Fixed {eff.DesiredFixedFanDuty.Value}/229"
                : eff.DesiredFanMode.ToString());

        if (!snap.Ec.IsAvailable)
        {
            items.Add(new ProfileReadbackItem("Fans (EC)", reqFan, "EC Unavailable", IsMatch: false, IsUnavailable: true, "Run as Administrator to verify EC fan getters."));
        }
        else
        {
            string verFan = FormatVerifiedEcFan(snap.Ec);
            bool fanMatch = IsEcFanMatching(snap.Ec, eff) && string.IsNullOrWhiteSpace(lastReconcile?.ExternalFanWarning);
            string detail = !string.IsNullOrWhiteSpace(lastReconcile?.ExternalFanWarning)
                ? lastReconcile!.ExternalFanWarning!
                : (fanMatch ? "EC getter matches desired state." : $"EC flags: Fix={snap.Ec.FixedFanStatus}, Auto={snap.Ec.AutoFanStatus}, Step={snap.Ec.StepFanStatus}, NvTgt={snap.Ec.NvThermalTarget}, Spd={snap.Ec.FixedFanSpeed}");
            items.Add(new ProfileReadbackItem("Fans (EC)", reqFan, verFan, fanMatch, IsUnavailable: false, detail));
        }

        // 2. GPU clock ceiling
        string reqGpu = eff.DesiredGpuMaxClockMHz.HasValue ? $"210..{eff.DesiredGpuMaxClockMHz.Value} MHz" : "Unlocked";
        bool gpuLocked = reconciler.GpuLockApplied && reconciler.AppliedGpuMaxMHz.HasValue;
        string verGpu = gpuLocked ? $"210..{reconciler.AppliedGpuMaxMHz!.Value} MHz" : "Unlocked";
        bool gpuMatch = (eff.DesiredGpuMaxClockMHz.HasValue
            ? (gpuLocked && reconciler.AppliedGpuMaxMHz == eff.DesiredGpuMaxClockMHz)
            : !gpuLocked) && string.IsNullOrWhiteSpace(lastReconcile?.GpuLockWarning);
        string gpuDetail = !string.IsNullOrWhiteSpace(lastReconcile?.GpuLockWarning)
            ? lastReconcile!.GpuLockWarning!
            : (gpuMatch ? "GPU lock/marker matches desired state." : "GPU clock lock state differs from profile target.");
        items.Add(new ProfileReadbackItem("GPU Clock", reqGpu, verGpu, gpuMatch, IsUnavailable: false, gpuDetail));

        // 3. Dynamic Boost (inverted EC getter: 1=OFF/95W, 0=ON/Default)
        string reqDyn = eff.DesiredDisableDynamicBoost ? "OFF (95 W)" : "ON (Default)";
        if (!snap.Ec.IsAvailable || !snap.Ec.DynamicBoostStatus.HasValue)
        {
            items.Add(new ProfileReadbackItem("Dynamic Boost", reqDyn, "EC Unavailable", IsMatch: false, IsUnavailable: true, "EC getter required to verify Dynamic Boost (inverted polarity)."));
        }
        else
        {
            int getter = snap.Ec.DynamicBoostStatus.Value;
            string verDyn = getter == 1 ? "OFF (getter=1)" : "ON (getter=0)";
            int expectedGetter = eff.DesiredDisableDynamicBoost ? 1 : 0;
            bool dynMatch = getter == expectedGetter && string.IsNullOrWhiteSpace(lastReconcile?.DynamicBoostWarning);
            string dynDetail = !string.IsNullOrWhiteSpace(lastReconcile?.DynamicBoostWarning)
                ? lastReconcile!.DynamicBoostWarning!
                : (dynMatch ? "Inverted EC getter matches desired polarity." : $"Expected getter={expectedGetter}, read getter={getter}.");
            items.Add(new ProfileReadbackItem("Dynamic Boost", reqDyn, verDyn, dynMatch, IsUnavailable: false, dynDetail));
        }

        // 4. CPU Caps (active power source)
        string srcLabel = onAc ? "AC" : "DC";
        string reqCpu = $"E{eff.ActiveSourceCpuCaps.ProcFreqMaxMHz}/P{eff.ActiveSourceCpuCaps.ProcFreqMax1MHz} ({srcLabel})";
        if (!managingPlan)
        {
            items.Add(new ProfileReadbackItem("CPU Caps", reqCpu, "Unmanaged Plan", IsMatch: true, IsUnavailable: true, "Managed AorusControl plan inactive — profile CPU caps are not written."));
        }
        else if (!snap.Power.EcoreMaxFreqMHz.HasValue || !snap.Power.PcoreMaxFreqMHz.HasValue)
        {
            items.Add(new ProfileReadbackItem("CPU Caps", reqCpu, "Read Unavailable", IsMatch: false, IsUnavailable: true, "powercfg cap read-back unavailable."));
        }
        else
        {
            string verCpu = $"E{snap.Power.EcoreMaxFreqMHz.Value}/P{snap.Power.PcoreMaxFreqMHz.Value} ({srcLabel})";
            bool cpuMatch = snap.Power.EcoreMaxFreqMHz.Value == eff.ActiveSourceCpuCaps.ProcFreqMaxMHz &&
                            snap.Power.PcoreMaxFreqMHz.Value == eff.ActiveSourceCpuCaps.ProcFreqMax1MHz &&
                            string.IsNullOrWhiteSpace(lastReconcile?.CpuCapWarning);
            string cpuDetail = !string.IsNullOrWhiteSpace(lastReconcile?.CpuCapWarning)
                ? lastReconcile!.CpuCapWarning!
                : (cpuMatch ? "Active plan read-back matches desired caps." : "Active plan frequency caps differ from requested profile.");
            items.Add(new ProfileReadbackItem("CPU Caps", reqCpu, verCpu, cpuMatch, IsUnavailable: false, cpuDetail));
        }

        bool anyMismatch = items.Any(i => !i.IsMatch && !i.IsUnavailable);
        int unavailableCount = items.Count(i => i.IsUnavailable && !i.IsMatch);
        string summary = anyMismatch
            ? "MISMATCH: One or more hardware read-backs differ from requested profile state."
            : (unavailableCount > 0
                ? $"PARTIAL ({unavailableCount} read-back unavailable — run as Admin for full EC verification)"
                : "VERIFIED: All live hardware read-backs match requested profile state.");

        return new ProfileReadbackReport(items, anyMismatch, summary);
    }

    private static string FormatVerifiedEcFan(EcTelemetry ec)
    {
        if (ec.FixedFanStatus == 1)
            return $"Fixed {ec.FixedFanSpeed?.ToString() ?? "--"}/229";
        if (ec.AutoFanStatus == 1) return "Auto";
        if (ec.StepFanStatus == 1) return "Step";
        if (ec.NvThermalTarget == 1) return "Quiet";
        return "Normal";
    }

    private static bool IsEcFanMatching(EcTelemetry ec, HardwareDesiredState desired)
    {
        if (desired.DesiredFanMode == FanProfileMode.Fixed && desired.DesiredFixedFanDuty.HasValue)
            return ec.FixedFanStatus == 1 && ec.FixedFanSpeed == desired.DesiredFixedFanDuty.Value;
        if (desired.DesiredFanMode == FanProfileMode.Auto)
            return ec.AutoFanStatus == 1 && ec.FixedFanStatus == 0;
        if (desired.DesiredFanMode == FanProfileMode.Step)
            return ec.StepFanStatus == 1 && ec.FixedFanStatus == 0;
        if (desired.DesiredFanMode == FanProfileMode.Quiet)
            return ec.NvThermalTarget == 1 && ec.FixedFanStatus == 0 && ec.AutoFanStatus == 0 && ec.StepFanStatus == 0;
        return ec.FixedFanStatus == 0 && ec.AutoFanStatus == 0 && ec.StepFanStatus == 0 && ec.NvThermalTarget == 0;
    }
}
