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
