using System.Text.Json.Serialization;
using Heimdall.Core.Hardware;
using Heimdall.Core.Services;

namespace Heimdall.Core.Models;

/// <summary>
/// Power profiles for Heimdall. "Efficiency" replaces the earlier "Eco" name
/// to avoid colliding with Gigabyte Control Center's firmware Eco mode.
/// </summary>
public enum PowerProfileId
{
    Performance,
    Balanced,
    Cool,
    Efficiency
}

/// <summary>
/// Verified EC fan profile modes only. Custom EC curve writes and SetFanModeNotify
/// are intentionally excluded (deferred / unverifiable).
/// </summary>
public enum FanProfileMode
{
    Normal,
    Auto,
    Step,
    Quiet,
    Fixed
}

public sealed record PowerProfileSpec
{
    public PowerProfileId Id { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public CpuFreqCapProfile AcCpuCaps { get; init; } = new(2800, 3600);
    public CpuFreqCapProfile BatteryCpuCaps { get; init; } = new(2200, 2800);
    public int? GpuMaxClockMHz { get; init; }
    public bool AllowDynamicBoostOffToggle { get; init; }
    public bool GpuValuesMeasured { get; init; }
    public bool AcCpuCapsProvisional { get; init; }
    public bool BatteryCapsProvisional { get; init; }
    public string? ProvisionalNote { get; init; }
    public string ThermalSummary { get; init; } = string.Empty;
    public string? BenchmarkReferenceNote { get; init; }
}

public static class ProfileCatalog
{
    public const int MinProfileEcoreCapMHz = WindowsPowerController.MinGovernorClampEcoreMHz; // 1200
    public const int MaxProfileEcoreCapMHz = 6000;
    public const int MinProfilePcoreCapMHz = WindowsPowerController.MinGovernorClampPcoreMHz; // 1600
    public const int MaxProfilePcoreCapMHz = 6500;
    public const int MinProfileGpuClockMHz = GpuClockController.MinGovernorClampMaxMHz; // 900
    public const int MaxProfileGpuClockMHz = GpuClockController.MaxSupportedClockMHz; // 3105

    public static Dictionary<PowerProfileId, PowerProfileSpec> CreateDefaultPowerProfiles()
    {
        return new Dictionary<PowerProfileId, PowerProfileSpec>
        {
            [PowerProfileId.Performance] = new()
            {
                Id = PowerProfileId.Performance,
                DisplayName = "Performance",
                AcCpuCaps = new CpuFreqCapProfile(2800, 3600),
                BatteryCpuCaps = new CpuFreqCapProfile(2200, 2800),
                GpuMaxClockMHz = null,
                AllowDynamicBoostOffToggle = true,
                GpuValuesMeasured = true,
                AcCpuCapsProvisional = false,
                BatteryCapsProvisional = true,
                ProvisionalNote = "Battery CPU caps (2200/2800 MHz) are provisional pending a CPU-bound sweep.",
                ThermalSummary = "GPU Unlocked (~97 W avg / 66-70°C EC, 75°C hotspot peak in Cyberpunk benchmark); AC CPU 2800/3600 MHz",
                BenchmarkReferenceNote = "Cyberpunk benchmark measurement (Fixed 229 fans): 134.6 avg FPS @ 96.7 W avg (DynBoost ON); 134.5 avg FPS @ 91.3 W avg (DynBoost OFF 95 W, optional toggle)."
            },
            [PowerProfileId.Balanced] = new()
            {
                Id = PowerProfileId.Balanced,
                DisplayName = "Balanced",
                AcCpuCaps = new CpuFreqCapProfile(2800, 3600),
                BatteryCpuCaps = new CpuFreqCapProfile(2200, 2800),
                GpuMaxClockMHz = 2100,
                AllowDynamicBoostOffToggle = false,
                GpuValuesMeasured = true,
                AcCpuCapsProvisional = false,
                BatteryCapsProvisional = true,
                ProvisionalNote = "Battery CPU caps (2200/2800 MHz) are provisional pending a CPU-bound sweep.",
                ThermalSummary = "GPU 2100 MHz (~76 W avg, -21 W / 61-64°C EC, 68°C hotspot peak in Cyberpunk benchmark); AC CPU 2800/3600 MHz",
                BenchmarkReferenceNote = "Cyberpunk benchmark measurement (Fixed 229 fans): 127.4 avg FPS @ 75.6 W avg, 60.9/64°C GPU EC."
            },
            [PowerProfileId.Cool] = new()
            {
                Id = PowerProfileId.Cool,
                DisplayName = "Cool",
                AcCpuCaps = new CpuFreqCapProfile(2400, 3000),
                BatteryCpuCaps = new CpuFreqCapProfile(2000, 2400),
                GpuMaxClockMHz = 1800,
                AllowDynamicBoostOffToggle = false,
                GpuValuesMeasured = true,
                AcCpuCapsProvisional = true,
                BatteryCapsProvisional = true,
                ProvisionalNote = "AC CPU caps (2400/3000 MHz) and Battery CPU caps (2000/2400 MHz) are provisional pending a CPU-bound sweep.",
                ThermalSummary = "GPU 1800 MHz (~61 W avg, -36 W / 56-59°C EC, 62°C hotspot peak in Cyberpunk benchmark); CPU caps provisional",
                BenchmarkReferenceNote = "Cyberpunk benchmark measurement (Fixed 229 fans): 115.1 avg FPS @ 60.6 W avg, 56.3/59°C GPU EC."
            },
            [PowerProfileId.Efficiency] = new()
            {
                Id = PowerProfileId.Efficiency,
                DisplayName = "Efficiency",
                AcCpuCaps = new CpuFreqCapProfile(2000, 2400),
                BatteryCpuCaps = new CpuFreqCapProfile(1800, 2200),
                GpuMaxClockMHz = 1500,
                AllowDynamicBoostOffToggle = false,
                GpuValuesMeasured = true,
                AcCpuCapsProvisional = true,
                BatteryCapsProvisional = true,
                ProvisionalNote = "AC CPU caps (2000/2400 MHz) and Battery CPU caps (1800/2200 MHz) are provisional pending a CPU-bound sweep.",
                ThermalSummary = "GPU 1500 MHz (~46 W avg, -50 W / 51-54°C EC, 56°C hotspot peak in Cyberpunk benchmark); CPU caps provisional",
                BenchmarkReferenceNote = "Cyberpunk benchmark measurement (Fixed 229 fans): 101.8 avg FPS @ 46.4 W avg, 51.3/54°C GPU EC."
            }
        };
    }

    public static CpuFreqCapProfile SanitizeProfileCpuCaps(CpuFreqCapProfile? caps, CpuFreqCapProfile fallback)
    {
        if (caps == null)
            return fallback;

        int eCore = caps.ProcFreqMaxMHz == 0
            ? 0
            : Math.Clamp(caps.ProcFreqMaxMHz < 0 ? fallback.ProcFreqMaxMHz : caps.ProcFreqMaxMHz, MinProfileEcoreCapMHz, MaxProfileEcoreCapMHz);
        int pCore = caps.ProcFreqMax1MHz == 0
            ? 0
            : Math.Clamp(caps.ProcFreqMax1MHz < 0 ? fallback.ProcFreqMax1MHz : caps.ProcFreqMax1MHz, MinProfilePcoreCapMHz, MaxProfilePcoreCapMHz);
        return new CpuFreqCapProfile(eCore, pCore);
    }

    public static int? SanitizeProfileGpuClockMHz(int? maxMHz)
    {
        if (!maxMHz.HasValue)
            return null;

        return Math.Clamp(maxMHz.Value, MinProfileGpuClockMHz, MaxProfileGpuClockMHz);
    }
}

/// <summary>
/// Two configurable governor clamp tiers within hard safety floors.
/// ModerateCpuCaps are provisional pending a CPU-bound sweep; GPU tiers are measured.
/// </summary>
public sealed record GraduatedClampSettings
{
    public CpuFreqCapProfile ModerateCpuCaps { get; init; } = new(2400, 3000);
    public bool ModerateCpuCapsProvisional { get; init; } = true;
    public int ModerateGpuMaxMHz { get; init; } = 1800;
    public CpuFreqCapProfile HardCpuCaps { get; init; } = new(2000, 2400);
    public int HardGpuMaxMHz { get; init; } = 1500;

    public GraduatedClampSettings Sanitize()
    {
        CpuFreqCapProfile safeHardCpu = WindowsPowerController.SanitizeGovernorClampCaps(
            HardCpuCaps ?? new CpuFreqCapProfile(2000, 2400));
        CpuFreqCapProfile safeModCpu = WindowsPowerController.SanitizeGovernorClampCaps(
            ModerateCpuCaps ?? new CpuFreqCapProfile(2400, 3000));
        safeModCpu = new CpuFreqCapProfile(
            Math.Max(safeModCpu.ProcFreqMaxMHz, safeHardCpu.ProcFreqMaxMHz),
            Math.Max(safeModCpu.ProcFreqMax1MHz, safeHardCpu.ProcFreqMax1MHz));

        int safeHardGpu = GpuClockController.SanitizeGovernorClampMaxMHz(
            HardGpuMaxMHz > 0 ? HardGpuMaxMHz : 1500);
        int safeModGpu = GpuClockController.SanitizeGovernorClampMaxMHz(
            ModerateGpuMaxMHz > 0 ? ModerateGpuMaxMHz : 1800);
        safeModGpu = Math.Max(safeModGpu, safeHardGpu);

        return this with
        {
            HardCpuCaps = safeHardCpu,
            ModerateCpuCaps = safeModCpu,
            HardGpuMaxMHz = safeHardGpu,
            ModerateGpuMaxMHz = safeModGpu
        };
    }
}

/// <summary>
/// ThermalGuard cutoff settings.
/// Stage 6/7 backlog: The 88/82°C cutoffs are test-session values only; product alerts need
/// separate, higher thresholds (RTX 4070 Laptop throttles at 87°C, and 82°C EC is normal gaming
/// on firmware auto fans). Test cutoffs must only be active in an explicit test-session mode.
/// </summary>
public sealed record ThermalGuardSettings
{
    // Unarmed / Log-Only / SensorFault fallback thresholds
    public int CpuWarnC { get; init; } = 88;
    public int CpuCutoffC { get; init; } = 92;
    public int GpuWarnC { get; init; } = 82;
    public int GpuCutoffC { get; init; } = 85;
    public int? GpuHotspotCutoffC { get; init; } = 98;

    // Armed governor-protected thresholds (user locked: keep advisory at 88/82°C; Armed hotspot provisional)
    public int ArmedCpuWarnC { get; init; } = 88;
    public int ArmedCpuCutoffC { get; init; } = 97;
    public int ArmedGpuWarnC { get; init; } = 82;
    public int ArmedGpuCutoffC { get; init; } = 89;
    public int? ArmedGpuHotspotCutoffC { get; init; } = 100;
    public bool ArmedGpuHotspotProvisional { get; init; } = true;

    public ThermalGuardSettings Sanitize()
    {
        int cpuCut = Math.Clamp(CpuCutoffC, 50, 110);
        int cpuWarn = Math.Clamp(CpuWarnC, 40, cpuCut - 1);
        int gpuCut = Math.Clamp(GpuCutoffC, 50, 100);
        int gpuWarn = Math.Clamp(GpuWarnC, 40, gpuCut - 1);
        int? hotspot = GpuHotspotCutoffC.HasValue
            ? Math.Clamp(GpuHotspotCutoffC.Value, 70, 115)
            : null;

        int armedCpuCut = Math.Clamp(Math.Max(ArmedCpuCutoffC, cpuCut), 50, 105);
        int armedCpuWarn = Math.Clamp(ArmedCpuWarnC, 40, armedCpuCut - 1);
        int armedGpuCut = Math.Clamp(Math.Max(ArmedGpuCutoffC, gpuCut), 50, 95);
        int armedGpuWarn = Math.Clamp(ArmedGpuWarnC, 40, armedGpuCut - 1);
        int? armedHotspot = ArmedGpuHotspotCutoffC.HasValue
            ? Math.Clamp(ArmedGpuHotspotCutoffC.Value, 70, 115)
            : null;

        return this with
        {
            CpuWarnC = cpuWarn,
            CpuCutoffC = cpuCut,
            GpuWarnC = gpuWarn,
            GpuCutoffC = gpuCut,
            GpuHotspotCutoffC = hotspot,
            ArmedCpuWarnC = armedCpuWarn,
            ArmedCpuCutoffC = armedCpuCut,
            ArmedGpuWarnC = armedGpuWarn,
            ArmedGpuCutoffC = armedGpuCut,
            ArmedGpuHotspotCutoffC = armedHotspot,
            ArmedGpuHotspotProvisional = ArmedGpuHotspotProvisional
        };
    }
}

public sealed record HotkeyBindingSettings
{
    public const uint ModAlt = 0x0001;
    public const uint ModControl = 0x0002;
    public const uint ModShift = 0x0004;
    public const uint ModWin = 0x0008;
    public const uint ModNoRepeat = 0x4000;
    public const uint DefaultVirtualKey = 0x4D; // VK_M

    public bool Enabled { get; init; } = true;
    public bool Ctrl { get; init; } = true;
    public bool Shift { get; init; } = true;
    public bool Alt { get; init; } = false;
    public bool Win { get; init; } = false;
    public uint VirtualKey { get; init; } = DefaultVirtualKey;

    [JsonIgnore]
    public uint Win32Modifiers =>
        (Ctrl ? ModControl : 0u) |
        (Shift ? ModShift : 0u) |
        (Alt ? ModAlt : 0u) |
        (Win ? ModWin : 0u) |
        ModNoRepeat;

    [JsonIgnore]
    public string ChordLabel
    {
        get
        {
            var parts = new List<string>(5);
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            if (Win) parts.Add("Win");
            parts.Add(HotkeyValidator.FormatKeyName(VirtualKey));
            return string.Join("+", parts);
        }
    }

    [JsonIgnore]
    public string DisplayLabel => Enabled ? ChordLabel : "Disabled";

    public static HotkeyBindingSettings CreateDefault() => new();
}

/// <summary>
/// Configurable staged fan release ladder after Governor Warning/Clamp clears.
/// Rung1FixedDuty and Rung2FixedDuty are plain fixed fan duties (not tied to EC curve entries).
/// NOTE: Enabled = true is provisional/unproven until validated by the real-sensor armed game run;
/// remains fully user-configurable.
/// </summary>
public sealed record FanReleaseLadderSettings
{
    public bool Enabled { get; init; } = true;
    public int Rung1FixedDuty { get; init; } = 183;
    public int Rung2FixedDuty { get; init; } = 160;
    public double RungHoldSec { get; init; } = 45.0;
    public double MaxStepDownSlopeCPerSec { get; init; } = 0.05;
    public double RetriggerWindowSec { get; init; } = 180.0;
    public double RetriggerClearHoldSec { get; init; } = 60.0;
    public double RetriggerClearCpuC { get; init; } = 74.0;
    public double RetriggerClearGpuC { get; init; } = 68.0;
    public double RetriggerClearGpuPowerW { get; init; } = 40.0;

    public FanReleaseLadderSettings Sanitize()
    {
        int r1 = Math.Clamp(Rung1FixedDuty, 100, 228);
        int r2 = Math.Clamp(Rung2FixedDuty, AppSettingsV2.MinFixedFanDuty, r1);
        return this with
        {
            Rung1FixedDuty = r1,
            Rung2FixedDuty = r2,
            RungHoldSec = Math.Clamp(RungHoldSec, 15.0, 180.0),
            MaxStepDownSlopeCPerSec = Math.Clamp(MaxStepDownSlopeCPerSec, 0.0, 0.5),
            RetriggerWindowSec = Math.Clamp(RetriggerWindowSec, 30.0, 600.0),
            RetriggerClearHoldSec = Math.Clamp(RetriggerClearHoldSec, 15.0, 300.0),
            RetriggerClearCpuC = Math.Clamp(RetriggerClearCpuC, 50.0, 90.0),
            RetriggerClearGpuC = Math.Clamp(RetriggerClearGpuC, 45.0, 85.0),
            RetriggerClearGpuPowerW = Math.Clamp(RetriggerClearGpuPowerW, 10.0, 100.0)
        };
    }
}

public sealed record Stage7BootRecoverySettings
{
    public string? ManagedPlanGuid { get; init; }
    public CpuFreqCapProfile? LastKnownNormalAcCaps { get; init; }
    public CpuFreqCapProfile? LastKnownNormalDcCaps { get; init; }
    public bool AutostartDecisionPending { get; init; } = true;
    public bool AutostartEnabled { get; init; } = false;
    public bool StartMinimizedToTray { get; init; } = true;
    public bool AutoArmGovernorOnLaunch { get; init; } = false;
    public int ConsecutiveUncleanAutoArmBoots { get; init; } = 0;
    public bool BootLoopBreakerTripped { get; init; } = false;
    public string? LastBootRecoverySummary { get; init; }
    public string? AcceptedBiosVersion { get; init; }

    public Stage7BootRecoverySettings Sanitize()
    {
        CpuFreqCapProfile? safeAc = LastKnownNormalAcCaps != null
            ? ProfileCatalog.SanitizeProfileCpuCaps(LastKnownNormalAcCaps, new CpuFreqCapProfile(2800, 3600))
            : null;
        CpuFreqCapProfile? safeDc = LastKnownNormalDcCaps != null
            ? ProfileCatalog.SanitizeProfileCpuCaps(LastKnownNormalDcCaps, new CpuFreqCapProfile(2200, 2800))
            : null;
        string? safeBios = string.IsNullOrWhiteSpace(AcceptedBiosVersion) ? null : AcceptedBiosVersion.Trim();
        return this with
        {
            LastKnownNormalAcCaps = safeAc,
            LastKnownNormalDcCaps = safeDc,
            ConsecutiveUncleanAutoArmBoots = Math.Max(0, ConsecutiveUncleanAutoArmBoots),
            AcceptedBiosVersion = safeBios
        };
    }
}

public sealed record SetupPreset
{
    public const int MaxNameLength = 24;

    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public PowerProfileId PowerProfile { get; init; } = PowerProfileId.Performance;
    public FanProfileMode FanProfile { get; init; } = FanProfileMode.Normal;
    public int FixedFanDuty { get; init; } = AppSettingsV2.DefaultFixedFanDuty;
    public bool PerformanceDisableDynamicBoost { get; init; } = false;
    public bool ArmGovernor { get; init; } = false;
    public bool FanReleaseLadderEnabled { get; init; } = true;
    public bool EnableCsvLogging { get; init; } = false;
    public bool EnableGovernorLogging { get; init; } = false;
    public bool IsBuiltIn { get; init; } = false;

    [JsonIgnore]
    public string SummaryTag
    {
        get
        {
            string pTag = PowerProfile switch
            {
                PowerProfileId.Performance => "PRF",
                PowerProfileId.Balanced => "BAL",
                PowerProfileId.Cool => "COL",
                PowerProfileId.Efficiency => "EFF",
                _ => "PRF"
            };
            string fTag = FanProfile switch
            {
                FanProfileMode.Normal => "NRM",
                FanProfileMode.Auto => "AUT",
                FanProfileMode.Step => "STP",
                FanProfileMode.Quiet => "QIT",
                FanProfileMode.Fixed => $"F{FixedFanDuty}",
                _ => "NRM"
            };
            string baseTag;
            if (PowerProfile == PowerProfileId.Performance && FanProfile == FanProfileMode.Normal && !ArmGovernor && !PerformanceDisableDynamicBoost)
                baseTag = "IDLE";
            else if (ArmGovernor)
                baseTag = $"{pTag}·ARM";
            else
                baseTag = $"{pTag}·{fTag}";

            if (EnableCsvLogging || EnableGovernorLogging)
                baseTag += "·REC";
            return baseTag;
        }
    }

    [JsonIgnore]
    public string TooltipSummary
    {
        get
        {
            string fanDesc = FanProfile == FanProfileMode.Fixed ? $"Fixed {FixedFanDuty}/229" : FanProfile.ToString();
            string dynDesc = PowerProfile == PowerProfileId.Performance && PerformanceDisableDynamicBoost ? " · DynBoost OFF (95W)" : string.Empty;
            string govDesc = ArmGovernor ? (FanReleaseLadderEnabled ? "Gov ARMED (Ladder ON)" : "Gov ARMED (Ladder OFF)") : "Gov Log-Only";
            string logDesc = (EnableCsvLogging, EnableGovernorLogging) switch
            {
                (true, true) => " · Logs: CSV+Gov",
                (true, false) => " · Logs: CSV",
                (false, true) => " · Logs: Gov",
                _ => string.Empty
            };
            return $"{Name}: {PowerProfile} × {fanDesc}{dynDesc} · {govDesc}{logDesc}";
        }
    }

    public SetupPreset Sanitize()
    {
        string safeName = string.IsNullOrWhiteSpace(Name) ? "Custom" : Name.Trim();
        if (safeName.Length > MaxNameLength)
            safeName = safeName[..MaxNameLength].Trim();

        PowerProfileId safePower = Enum.IsDefined(PowerProfile) ? PowerProfile : PowerProfileId.Performance;
        FanProfileMode safeFan = Enum.IsDefined(FanProfile) ? FanProfile : FanProfileMode.Normal;
        int safeDuty = Math.Clamp(FixedFanDuty, AppSettingsV2.MinFixedFanDuty, AppSettingsV2.MaxFixedFanDuty);
        bool safeDynOff = safePower == PowerProfileId.Performance && PerformanceDisableDynamicBoost;
        string safeId = string.IsNullOrWhiteSpace(Id) ? SetupPresetCatalog.Slugify(safeName) : Id.Trim();

        return this with
        {
            Id = safeId,
            Name = safeName,
            PowerProfile = safePower,
            FanProfile = safeFan,
            FixedFanDuty = safeDuty,
            PerformanceDisableDynamicBoost = safeDynOff
        };
    }
}

public static class SetupPresetCatalog
{
    public const int MaxSetups = 12;

    public static List<SetupPreset> CreateDefaults() =>
    [
        new SetupPreset
        {
            Id = "daily",
            Name = "Daily",
            PowerProfile = PowerProfileId.Performance,
            FanProfile = FanProfileMode.Normal,
            FixedFanDuty = AppSettingsV2.DefaultFixedFanDuty,
            PerformanceDisableDynamicBoost = false,
            ArmGovernor = false,
            FanReleaseLadderEnabled = true,
            EnableCsvLogging = false,
            EnableGovernorLogging = false,
            IsBuiltIn = true
        },
        new SetupPreset
        {
            Id = "silent",
            Name = "Silent",
            PowerProfile = PowerProfileId.Efficiency,
            FanProfile = FanProfileMode.Quiet,
            FixedFanDuty = AppSettingsV2.DefaultFixedFanDuty,
            PerformanceDisableDynamicBoost = false,
            ArmGovernor = false,
            FanReleaseLadderEnabled = true,
            EnableCsvLogging = false,
            EnableGovernorLogging = false,
            IsBuiltIn = true
        },
        new SetupPreset
        {
            Id = "gaming-balanced",
            Name = "Gaming",
            PowerProfile = PowerProfileId.Balanced,
            FanProfile = FanProfileMode.Normal,
            FixedFanDuty = AppSettingsV2.DefaultFixedFanDuty,
            PerformanceDisableDynamicBoost = false,
            ArmGovernor = true,
            FanReleaseLadderEnabled = true,
            EnableCsvLogging = false,
            EnableGovernorLogging = false,
            IsBuiltIn = true
        },
        new SetupPreset
        {
            Id = "gaming-max",
            Name = "Gaming Max",
            PowerProfile = PowerProfileId.Performance,
            FanProfile = FanProfileMode.Normal,
            FixedFanDuty = AppSettingsV2.DefaultFixedFanDuty,
            PerformanceDisableDynamicBoost = false,
            ArmGovernor = true,
            FanReleaseLadderEnabled = true,
            EnableCsvLogging = false,
            EnableGovernorLogging = false,
            IsBuiltIn = true
        }
    ];

    public static List<SetupPreset> SanitizeList(IEnumerable<SetupPreset>? items)
    {
        if (items == null)
            return CreateDefaults();

        var result = new List<SetupPreset>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (SetupPreset? raw in items)
        {
            if (raw == null) continue;
            SetupPreset clean = raw.Sanitize();
            if (!seenIds.Add(clean.Id))
                continue;
            result.Add(clean);
            if (result.Count >= MaxSetups)
                break;
        }

        return result.Count == 0 ? CreateDefaults() : result;
    }

    public static string Slugify(string name)
    {
        var chars = new List<char>(name.Length);
        bool prevDash = false;
        foreach (char c in name.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c))
            {
                chars.Add(c);
                prevDash = false;
            }
            else if (!prevDash && chars.Count > 0)
            {
                chars.Add('-');
                prevDash = true;
            }
        }
        string slug = new string(chars.ToArray()).Trim('-');
        return string.IsNullOrEmpty(slug) ? "custom" : slug;
    }

    public static string CreateCustomId(string name, IEnumerable<SetupPreset> existing)
    {
        var used = new HashSet<string>(existing.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
        string baseSlug = Slugify(name);
        if (!used.Contains(baseSlug))
            return baseSlug;
        for (int i = 2; i < 1000; i++)
        {
            string candidate = $"{baseSlug}-{i}";
            if (!used.Contains(candidate))
                return candidate;
        }
        return $"{baseSlug}-{Guid.NewGuid():N}"[..Math.Min(32, baseSlug.Length + 9)];
    }

    public static string? FindMatchingSetupId(
        IEnumerable<SetupPreset>? setups,
        PowerProfileId power,
        FanProfileMode fan,
        int fixedDuty,
        bool perfDisableDynBoost,
        bool isGovernorArmed,
        bool ladderEnabled,
        bool csvLogging,
        bool govLogging)
    {
        if (setups == null) return null;

        bool effDynOff = power == PowerProfileId.Performance && perfDisableDynBoost;
        foreach (SetupPreset s in setups)
        {
            if (s.PowerProfile != power || s.FanProfile != fan)
                continue;
            if (fan == FanProfileMode.Fixed && s.FixedFanDuty != fixedDuty)
                continue;
            if (power == PowerProfileId.Performance && s.PerformanceDisableDynamicBoost != effDynOff)
                continue;
            if (s.ArmGovernor != isGovernorArmed)
                continue;
            if (s.ArmGovernor && s.FanReleaseLadderEnabled != ladderEnabled)
                continue;
            if (s.EnableCsvLogging != csvLogging || s.EnableGovernorLogging != govLogging)
                continue;
            return s.Id;
        }

        return null;
    }
}

public sealed record AppSettingsV2
{
    public const int CurrentSchemaVersion = 2;
    public const int MinFixedFanDuty = 57;
    public const int MaxFixedFanDuty = 229;
    public const int DefaultFixedFanDuty = 180;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public PowerProfileId SelectedPowerProfile { get; init; } = PowerProfileId.Performance;
    public FanProfileMode SelectedFanProfile { get; init; } = FanProfileMode.Normal;
    public int FixedFanDuty { get; init; } = DefaultFixedFanDuty;
    public bool PerformanceDisableDynamicBoost { get; init; } = false;
    public string BasePlanName { get; init; } = WindowsPowerController.DefaultBasePlanName;
    public bool AutoReclaimExternalPlan { get; init; } = false;
    public Dictionary<PowerProfileId, PowerProfileSpec> PowerProfiles { get; init; } = ProfileCatalog.CreateDefaultPowerProfiles();
    public GraduatedClampSettings GovernorClamp { get; init; } = new();
    public GovernorConfig GovernorThresholds { get; init; } = new();
    public FanReleaseLadderSettings FanReleaseLadder { get; init; } = new();
    public ThermalGuardSettings ThermalGuard { get; init; } = new();
    public HotkeyBindingSettings MarkEventHotkey { get; init; } = HotkeyBindingSettings.CreateDefault();
    public Stage7BootRecoverySettings Stage7 { get; init; } = new();
    public List<SetupPreset> Setups { get; init; } = SetupPresetCatalog.CreateDefaults();

    /// <summary>
    /// Governor actions must NEVER persist as armed across launches.
    /// </summary>
    [JsonIgnore]
    public bool GovernorActionsArmed => false;

    public static AppSettingsV2 CreateDefault() => new();

    public AppSettingsV2 Sanitize()
    {
        Dictionary<PowerProfileId, PowerProfileSpec> defaults = ProfileCatalog.CreateDefaultPowerProfiles();
        var mergedProfiles = new Dictionary<PowerProfileId, PowerProfileSpec>(defaults.Count);

        foreach ((PowerProfileId id, PowerProfileSpec def) in defaults)
        {
            if (PowerProfiles != null && PowerProfiles.TryGetValue(id, out PowerProfileSpec? candidate) && candidate != null)
            {
                mergedProfiles[id] = candidate with
                {
                    Id = id,
                    DisplayName = string.IsNullOrWhiteSpace(candidate.DisplayName) ? def.DisplayName : candidate.DisplayName,
                    AcCpuCaps = ProfileCatalog.SanitizeProfileCpuCaps(candidate.AcCpuCaps, def.AcCpuCaps),
                    BatteryCpuCaps = ProfileCatalog.SanitizeProfileCpuCaps(candidate.BatteryCpuCaps, def.BatteryCpuCaps),
                    GpuMaxClockMHz = ProfileCatalog.SanitizeProfileGpuClockMHz(candidate.GpuMaxClockMHz),
                    AllowDynamicBoostOffToggle = id == PowerProfileId.Performance,
                    GpuValuesMeasured = candidate.GpuValuesMeasured || def.GpuValuesMeasured,
                    AcCpuCapsProvisional = candidate.AcCpuCapsProvisional || def.AcCpuCapsProvisional,
                    BatteryCapsProvisional = candidate.BatteryCapsProvisional || def.BatteryCapsProvisional,
                    ProvisionalNote = string.IsNullOrWhiteSpace(candidate.ProvisionalNote) ? def.ProvisionalNote : candidate.ProvisionalNote,
                    ThermalSummary = string.IsNullOrWhiteSpace(candidate.ThermalSummary) ? def.ThermalSummary : candidate.ThermalSummary,
                    BenchmarkReferenceNote = string.IsNullOrWhiteSpace(candidate.BenchmarkReferenceNote) ? def.BenchmarkReferenceNote : candidate.BenchmarkReferenceNote
                };
            }
            else
            {
                mergedProfiles[id] = def;
            }
        }

        PowerProfileId selectedPower = Enum.IsDefined(SelectedPowerProfile)
            ? SelectedPowerProfile
            : PowerProfileId.Performance;
        FanProfileMode selectedFan = Enum.IsDefined(SelectedFanProfile)
            ? SelectedFanProfile
            : FanProfileMode.Normal;

        int safeDuty = Math.Clamp(FixedFanDuty, MinFixedFanDuty, MaxFixedFanDuty);
        string safeBasePlan = string.IsNullOrWhiteSpace(BasePlanName)
            ? WindowsPowerController.DefaultBasePlanName
            : BasePlanName;

        GovernorConfig safeGov = (GovernorThresholds ?? new GovernorConfig()) with { LogOnly = true };
        GraduatedClampSettings safeClamp = (GovernorClamp ?? new GraduatedClampSettings()).Sanitize();
        FanReleaseLadderSettings safeLadder = (FanReleaseLadder ?? new FanReleaseLadderSettings()).Sanitize();
        ThermalGuardSettings safeGuard = (ThermalGuard ?? new ThermalGuardSettings()).Sanitize();
        HotkeyBindingSettings safeHotkey = MarkEventHotkey != null && HotkeyValidator.Validate(MarkEventHotkey).IsValid
            ? MarkEventHotkey
            : HotkeyBindingSettings.CreateDefault();
        Stage7BootRecoverySettings safeStage7 = (Stage7 ?? new Stage7BootRecoverySettings()).Sanitize();
        List<SetupPreset> safeSetups = SetupPresetCatalog.SanitizeList(Setups);

        return this with
        {
            SchemaVersion = CurrentSchemaVersion,
            SelectedPowerProfile = selectedPower,
            SelectedFanProfile = selectedFan,
            FixedFanDuty = safeDuty,
            BasePlanName = safeBasePlan,
            PowerProfiles = mergedProfiles,
            GovernorClamp = safeClamp,
            GovernorThresholds = safeGov,
            FanReleaseLadder = safeLadder,
            ThermalGuard = safeGuard,
            MarkEventHotkey = safeHotkey,
            Stage7 = safeStage7,
            Setups = safeSetups
        };
    }

    public PowerProfileSpec GetProfile(PowerProfileId id)
    {
        if (PowerProfiles != null && PowerProfiles.TryGetValue(id, out PowerProfileSpec? spec) && spec != null)
            return spec;

        return ProfileCatalog.CreateDefaultPowerProfiles()[id];
    }

    public PowerProfileSpec GetSelectedProfile() => GetProfile(SelectedPowerProfile);

    public CpuCapConfig ToLegacyCpuCapConfig()
    {
        PowerProfileSpec selected = GetSelectedProfile();
        GraduatedClampSettings safeClamp = (GovernorClamp ?? new GraduatedClampSettings()).Sanitize();
        return new CpuCapConfig
        {
            BasePlanName = string.IsNullOrWhiteSpace(BasePlanName)
                ? WindowsPowerController.DefaultBasePlanName
                : BasePlanName,
            AcProfile = selected.AcCpuCaps,
            BatteryProfile = selected.BatteryCpuCaps,
            GovernorClamp = safeClamp.HardCpuCaps,
            GpuClampMaxMHz = safeClamp.HardGpuMaxMHz,
            AutoReclaimExternalPlan = AutoReclaimExternalPlan
        };
    }

    public AppSettingsV2 WithMergedLegacyCpuCapConfig(CpuCapConfig legacy)
    {
        ArgumentNullException.ThrowIfNull(legacy);

        AppSettingsV2 current = Sanitize();
        PowerProfileId targetId = current.SelectedPowerProfile;
        PowerProfileSpec targetProfile = current.GetProfile(targetId);
        PowerProfileSpec defProfile = ProfileCatalog.CreateDefaultPowerProfiles()[targetId];

        var updatedProfiles = new Dictionary<PowerProfileId, PowerProfileSpec>(current.PowerProfiles)
        {
            [targetId] = targetProfile with
            {
                AcCpuCaps = ProfileCatalog.SanitizeProfileCpuCaps(legacy.AcProfile, defProfile.AcCpuCaps),
                BatteryCpuCaps = ProfileCatalog.SanitizeProfileCpuCaps(legacy.BatteryProfile, defProfile.BatteryCpuCaps)
            }
        };

        CpuFreqCapProfile safeHardCpu = WindowsPowerController.SanitizeGovernorClampCaps(
            legacy.GovernorClamp ?? current.GovernorClamp.HardCpuCaps);
        int safeHardGpu = GpuClockController.SanitizeGovernorClampMaxMHz(
            legacy.GpuClampMaxMHz > 0 ? legacy.GpuClampMaxMHz : current.GovernorClamp.HardGpuMaxMHz);

        GraduatedClampSettings updatedClamp = (current.GovernorClamp with
        {
            HardCpuCaps = safeHardCpu,
            ModerateCpuCaps = new CpuFreqCapProfile(
                Math.Max(current.GovernorClamp.ModerateCpuCaps.ProcFreqMaxMHz, safeHardCpu.ProcFreqMaxMHz),
                Math.Max(current.GovernorClamp.ModerateCpuCaps.ProcFreqMax1MHz, safeHardCpu.ProcFreqMax1MHz)),
            HardGpuMaxMHz = safeHardGpu,
            ModerateGpuMaxMHz = Math.Max(current.GovernorClamp.ModerateGpuMaxMHz, safeHardGpu)
        }).Sanitize();

        return (current with
        {
            BasePlanName = string.IsNullOrWhiteSpace(legacy.BasePlanName)
                ? WindowsPowerController.DefaultBasePlanName
                : legacy.BasePlanName,
            AutoReclaimExternalPlan = legacy.AutoReclaimExternalPlan,
            PowerProfiles = updatedProfiles,
            GovernorClamp = updatedClamp
        }).Sanitize();
    }
}
