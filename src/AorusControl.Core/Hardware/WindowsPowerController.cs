using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace AorusControl.Core.Hardware;

public sealed record CpuFreqCapProfile(int ProcFreqMaxMHz, int ProcFreqMax1MHz);

public sealed record CpuCapConfig
{
    public string BasePlanName { get; init; } = WindowsPowerController.DefaultBasePlanName;
    public CpuFreqCapProfile AcProfile { get; init; } = new(2800, 3600);
    public CpuFreqCapProfile BatteryProfile { get; init; } = new(2200, 2800);
    public CpuFreqCapProfile GovernorClamp { get; init; } = new(2000, 2400);
    public int GpuClampMaxMHz { get; init; } = GpuClockController.DefaultGovernorClampMaxMHz;
    public bool AutoReclaimExternalPlan { get; init; }
}

public sealed record CpuCapApplyResult(
    bool Success,
    bool Verified,
    bool OnAc,
    int RequestedFreqMaxMHz,
    int RequestedFreqMax1MHz,
    int? ActualFreqMaxMHz,
    int? ActualFreqMax1MHz,
    Guid ActivePlanGuid,
    string Message);

public sealed record PowerSchemeInfo(Guid Guid, string Name);

public sealed record PowerSettingDiff(
    string SubgroupName,
    Guid SettingGuid,
    string SettingName,
    string PowerSource,
    string BaseValueHex,
    string CloneValueHex);

public sealed record PlanEnsureResult(
    bool Success,
    Guid OriginalPlanGuid,
    string OriginalPlanName,
    Guid ManagedPlanGuid,
    bool CreatedNew,
    string Message,
    Guid BasePlanGuid = default,
    string BasePlanName = "");

/// <summary>
/// Manages the dedicated "AorusControl" Windows power scheme and ONLY its
/// PROCFREQMAX / PROCFREQMAX1 frequency caps (never touches 99% max processor state).
/// </summary>
public sealed class WindowsPowerController
{
    public const string ManagedPlanName = "AorusControl";
    public const string DefaultBasePlanName = "Gaming (3.6GHz Cap)";
    public const int MinGovernorClampEcoreMHz = 1200;
    public const int MinGovernorClampPcoreMHz = 1600;

    public static readonly Guid SubProcessor = new("54533251-82be-4824-96c1-47b60b740d00");
    public static readonly Guid ProcFreqMaxGuid = new("75b0ae3f-bce0-45a7-8c89-c9611c25e100");
    public static readonly Guid ProcFreqMax1Guid = new("75b0ae3f-bce0-45a7-8c89-c9611c25e101");
    public static readonly Guid GuidAcDcPowerSource = new("5d3e9a59-e9d5-4b00-a6bd-ff34ff516548");
    public static readonly Guid BalancedPlanGuid = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    private const uint AccessScheme = 16;
    private const uint ErrorNoMoreItems = 259;

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus sps);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerDuplicateScheme(IntPtr rootPowerKey, ref Guid sourceSchemeGuid, out IntPtr destinationSchemeGuid);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerDeleteScheme(IntPtr rootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerEnumerate(
        IntPtr rootPowerKey,
        IntPtr schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        uint accessFlags,
        uint index,
        byte[]? buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint PowerReadFriendlyName(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        IntPtr powerSettingGuid,
        byte[]? buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint PowerWriteFriendlyName(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        IntPtr powerSettingGuid,
        byte[] buffer,
        uint bufferSize);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerReadACValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        out uint acValueIndex);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerReadDCValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        out uint dcValueIndex);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerWriteACValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        uint acValueIndex);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerWriteDCValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        uint dcValueIndex);

    /// <summary>
    /// Combines a profile frequency cap and governor clamp cap statelessly.
    /// 0 means uncapped; otherwise returns the stricter (smaller) positive cap.
    /// </summary>
    public static int CombineCap(int profileMHz, int clampMHz)
    {
        int p = Math.Max(0, profileMHz);
        int c = Math.Max(0, clampMHz);

        if (p == 0 && c == 0) return 0;
        if (p == 0) return c;
        if (c == 0) return p;
        return Math.Min(p, c);
    }

    public static CpuFreqCapProfile SanitizeGovernorClampCaps(CpuFreqCapProfile clamp)
    {
        int eCore = clamp.ProcFreqMaxMHz <= 0
            ? 2000
            : Math.Max(MinGovernorClampEcoreMHz, clamp.ProcFreqMaxMHz);
        int pCore = clamp.ProcFreqMax1MHz <= 0
            ? 2400
            : Math.Max(MinGovernorClampPcoreMHz, clamp.ProcFreqMax1MHz);
        return new CpuFreqCapProfile(eCore, pCore);
    }

    public static CpuFreqCapProfile ComputeEffectiveCaps(CpuCapConfig config, bool onAc, bool governorClampActive)
    {
        CpuFreqCapProfile baseProfile = onAc ? config.AcProfile : config.BatteryProfile;
        if (!governorClampActive)
            return new CpuFreqCapProfile(Math.Max(0, baseProfile.ProcFreqMaxMHz), Math.Max(0, baseProfile.ProcFreqMax1MHz));

        CpuFreqCapProfile safeClamp = SanitizeGovernorClampCaps(config.GovernorClamp);
        return new CpuFreqCapProfile(
            CombineCap(baseProfile.ProcFreqMaxMHz, safeClamp.ProcFreqMaxMHz),
            CombineCap(baseProfile.ProcFreqMax1MHz, safeClamp.ProcFreqMax1MHz));
    }

    public bool? IsOnAcPower()
    {
        if (!GetSystemPowerStatus(out SystemPowerStatus sps))
            return null;

        return sps.ACLineStatus switch
        {
            1 => true,
            0 => false,
            _ => null
        };
    }

    public bool GetActivePlan(out Guid guid, out string name)
    {
        guid = Guid.Empty;
        name = "Unknown";

        if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr) != 0 || ptr == IntPtr.Zero)
            return false;

        try
        {
            guid = Marshal.PtrToStructure<Guid>(ptr);
            name = ReadSchemeFriendlyName(guid) ?? guid.ToString();
            return true;
        }
        finally
        {
            LocalFree(ptr);
        }
    }

    public IReadOnlyList<PowerSchemeInfo> ListSchemes()
    {
        var result = new List<PowerSchemeInfo>();
        uint index = 0;
        var buf = new byte[16];
        while (true)
        {
            uint size = (uint)buf.Length;
            uint rc = PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, AccessScheme, index, buf, ref size);
            if (rc == ErrorNoMoreItems || rc != 0)
                break;

            var g = new Guid(buf);
            string name = ReadSchemeFriendlyName(g) ?? g.ToString();
            result.Add(new PowerSchemeInfo(g, name));
            index++;
        }

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    public Guid? FindSchemeByName(string friendlyName)
    {
        foreach (PowerSchemeInfo s in ListSchemes())
        {
            if (string.Equals(s.Name, friendlyName, StringComparison.OrdinalIgnoreCase))
                return s.Guid;
        }
        return null;
    }

    public Guid? ResolveScheme(string? nameOrGuid)
    {
        if (string.IsNullOrWhiteSpace(nameOrGuid))
            return null;

        IReadOnlyList<PowerSchemeInfo> schemes = ListSchemes();
        if (Guid.TryParse(nameOrGuid.Trim(), out Guid parsed))
        {
            foreach (PowerSchemeInfo s in schemes)
            {
                if (s.Guid == parsed)
                    return s.Guid;
            }
        }

        foreach (PowerSchemeInfo s in schemes)
        {
            if (string.Equals(s.Name, nameOrGuid.Trim(), StringComparison.OrdinalIgnoreCase))
                return s.Guid;
        }

        return null;
    }

    public PlanEnsureResult EnsureAndActivateAorusPlan(
        string? basePlanName = null,
        bool forceReclone = false,
        string? fallbackOriginalGuid = null)
    {
        if (!GetActivePlan(out Guid currentGuid, out string currentName))
        {
            return new PlanEnsureResult(false, Guid.Empty, "Unknown", Guid.Empty, false, "PowerGetActiveScheme failed");
        }

        Guid origGuid = currentGuid;
        string origName = currentName;
        if (string.Equals(currentName, ManagedPlanName, StringComparison.OrdinalIgnoreCase))
        {
            origGuid = !string.IsNullOrWhiteSpace(fallbackOriginalGuid) && Guid.TryParse(fallbackOriginalGuid, out Guid parsed)
                ? parsed
                : BalancedPlanGuid;
            origName = ReadSchemeFriendlyName(origGuid) ?? origGuid.ToString();
        }

        string requestedBase = string.IsNullOrWhiteSpace(basePlanName) ? DefaultBasePlanName : basePlanName.Trim();
        Guid? resolvedBase = ResolveScheme(requestedBase);
        bool baseFallbackUsed = !resolvedBase.HasValue;
        Guid baseGuid = resolvedBase ?? origGuid;
        if (baseGuid == Guid.Empty || string.Equals(ReadSchemeFriendlyName(baseGuid), ManagedPlanName, StringComparison.OrdinalIgnoreCase))
        {
            baseGuid = BalancedPlanGuid;
            baseFallbackUsed = true;
        }
        string baseName = ReadSchemeFriendlyName(baseGuid) ?? baseGuid.ToString();

        Guid? existingManaged = FindSchemeByName(ManagedPlanName);
        Guid managedGuid;
        bool createdNew = false;

        if (existingManaged.HasValue && forceReclone)
        {
            Guid delGuid = existingManaged.Value;
            if (currentGuid == delGuid)
            {
                Guid tempScheme = origGuid != delGuid && origGuid != Guid.Empty ? origGuid : baseGuid;
                _ = PowerSetActiveScheme(IntPtr.Zero, ref tempScheme);
            }

            uint delRc = PowerDeleteScheme(IntPtr.Zero, ref delGuid);
            if (delRc != 0)
            {
                return new PlanEnsureResult(
                    false, origGuid, origName, delGuid, false,
                    $"PowerDeleteScheme('{ManagedPlanName}') failed (rc={delRc})",
                    baseGuid, baseName);
            }

            existingManaged = null;
        }

        if (existingManaged.HasValue)
        {
            managedGuid = existingManaged.Value;
        }
        else
        {
            Guid source = baseGuid;
            uint dupRc = PowerDuplicateScheme(IntPtr.Zero, ref source, out IntPtr destPtr);
            if (dupRc != 0 || destPtr == IntPtr.Zero)
            {
                return new PlanEnsureResult(
                    false, origGuid, origName, Guid.Empty, false,
                    $"PowerDuplicateScheme failed (rc={dupRc})",
                    baseGuid, baseName);
            }

            try
            {
                managedGuid = Marshal.PtrToStructure<Guid>(destPtr);
            }
            finally
            {
                LocalFree(destPtr);
            }

            byte[] nameBytes = Encoding.Unicode.GetBytes(ManagedPlanName + "\0");
            uint renameRc = PowerWriteFriendlyName(IntPtr.Zero, ref managedGuid, IntPtr.Zero, IntPtr.Zero, nameBytes, (uint)nameBytes.Length);
            if (renameRc != 0)
            {
                return new PlanEnsureResult(
                    false, origGuid, origName, managedGuid, true,
                    $"PowerWriteFriendlyName failed (rc={renameRc})",
                    baseGuid, baseName);
            }

            createdNew = true;
        }

        uint actRc = PowerSetActiveScheme(IntPtr.Zero, ref managedGuid);
        if (actRc != 0)
        {
            return new PlanEnsureResult(
                false, origGuid, origName, managedGuid, createdNew,
                $"PowerSetActiveScheme failed (rc={actRc})",
                baseGuid, baseName);
        }

        GetActivePlan(out Guid verifyGuid, out string verifyName);
        bool ok = verifyGuid == managedGuid;
        string fallbackNote = baseFallbackUsed ? $" [fallback from '{requestedBase}']" : "";
        string msg = ok
            ? (createdNew
                ? $"Cloned '{ManagedPlanName}' ({managedGuid}) from '{baseName}' ({baseGuid}){fallbackNote}"
                : $"Reused '{ManagedPlanName}' ({managedGuid}) (base setting: '{baseName}'{fallbackNote}; orig active: '{origName}')")
            : $"Failed to activate '{ManagedPlanName}'; active is '{verifyName}' ({verifyGuid})";

        return new PlanEnsureResult(ok, origGuid, origName, managedGuid, createdNew, msg, baseGuid, baseName);
    }

    public CpuFreqCapProfile? ReadFrequencyCaps(Guid planGuid, bool onAc)
    {
        int? f0 = ReadCapValue(planGuid, ProcFreqMaxGuid, onAc);
        int? f1 = ReadCapValue(planGuid, ProcFreqMax1Guid, onAc);
        if (!f0.HasValue || !f1.HasValue)
            return null;
        return new CpuFreqCapProfile(f0.Value, f1.Value);
    }

    public CpuCapApplyResult ApplyFrequencyCaps(Guid planGuid, bool onAc, CpuFreqCapProfile effectiveCaps)
    {
        uint req0 = (uint)Math.Max(0, effectiveCaps.ProcFreqMaxMHz);
        uint req1 = (uint)Math.Max(0, effectiveCaps.ProcFreqMax1MHz);

        Guid sub = SubProcessor;
        Guid g0 = ProcFreqMaxGuid;
        Guid g1 = ProcFreqMax1Guid;

        uint w0 = onAc
            ? PowerWriteACValueIndex(IntPtr.Zero, ref planGuid, ref sub, ref g0, req0)
            : PowerWriteDCValueIndex(IntPtr.Zero, ref planGuid, ref sub, ref g0, req0);
        uint w1 = onAc
            ? PowerWriteACValueIndex(IntPtr.Zero, ref planGuid, ref sub, ref g1, req1)
            : PowerWriteDCValueIndex(IntPtr.Zero, ref planGuid, ref sub, ref g1, req1);

        if (w0 != 0 || w1 != 0)
        {
            return new CpuCapApplyResult(
                false, false, onAc, (int)req0, (int)req1, null, null, planGuid,
                $"PowerWrite failed (PROCFREQMAX rc={w0}, PROCFREQMAX1 rc={w1})");
        }

        // Re-apply active scheme so kernel power manager picks up updated values immediately
        uint actRc = PowerSetActiveScheme(IntPtr.Zero, ref planGuid);
        if (actRc != 0)
        {
            return new CpuCapApplyResult(
                false, false, onAc, (int)req0, (int)req1, null, null, planGuid,
                $"PowerSetActiveScheme failed (rc={actRc})");
        }

        int? act0 = ReadCapValue(planGuid, ProcFreqMaxGuid, onAc);
        int? act1 = ReadCapValue(planGuid, ProcFreqMax1Guid, onAc);
        bool activeOk = GetActivePlan(out Guid activeGuid, out string activeName) && activeGuid == planGuid;
        bool capsOk = act0 == (int)req0 && act1 == (int)req1;
        bool verified = activeOk && capsOk;
        string src = onAc ? "AC" : "DC";
        string msg = !activeOk
            ? $"Active plan mismatch ({src}): expected AorusControl ({planGuid}), active is '{activeName}' ({activeGuid})"
            : (verified
                ? $"Verified {src} caps on ACTIVE '{ManagedPlanName}': PROCFREQMAX={act0} MHz, PROCFREQMAX1={act1} MHz"
                : $"Read-back mismatch ({src}): requested {req0}/{req1}, got {act0?.ToString() ?? "--"}/{act1?.ToString() ?? "--"}");

        return new CpuCapApplyResult(true, verified, onAc, (int)req0, (int)req1, act0, act1, planGuid, msg);
    }

    public (CpuCapApplyResult AcResult, CpuCapApplyResult DcResult) ApplyProfileBothSources(
        Guid planGuid,
        CpuFreqCapProfile acCaps,
        CpuFreqCapProfile dcCaps)
    {
        CpuCapApplyResult acRes = ApplyFrequencyCaps(planGuid, onAc: true, acCaps);
        CpuCapApplyResult dcRes = ApplyFrequencyCaps(planGuid, onAc: false, dcCaps);
        return (acRes, dcRes);
    }

    /// <summary>
    /// Writes PROCFREQMAX / PROCFREQMAX1 values to a power scheme and verifies read-back
    /// WITHOUT activating the scheme. Used by BootPlanRecoveryService to scrub stranded
    /// clamp caps even when another plan is currently active.
    /// </summary>
    public CpuCapApplyResult WriteFrequencyCapsWithoutActivating(Guid planGuid, bool onAc, CpuFreqCapProfile caps)
    {
        uint req0 = (uint)Math.Max(0, caps.ProcFreqMaxMHz);
        uint req1 = (uint)Math.Max(0, caps.ProcFreqMax1MHz);

        Guid sub = SubProcessor;
        Guid g0 = ProcFreqMaxGuid;
        Guid g1 = ProcFreqMax1Guid;

        uint w0 = onAc
            ? PowerWriteACValueIndex(IntPtr.Zero, ref planGuid, ref sub, ref g0, req0)
            : PowerWriteDCValueIndex(IntPtr.Zero, ref planGuid, ref sub, ref g0, req0);
        uint w1 = onAc
            ? PowerWriteACValueIndex(IntPtr.Zero, ref planGuid, ref sub, ref g1, req1)
            : PowerWriteDCValueIndex(IntPtr.Zero, ref planGuid, ref sub, ref g1, req1);

        if (w0 != 0 || w1 != 0)
        {
            return new CpuCapApplyResult(
                false, false, onAc, (int)req0, (int)req1, null, null, planGuid,
                $"PowerWrite (non-activating) failed (PROCFREQMAX rc={w0}, PROCFREQMAX1 rc={w1})");
        }

        int? act0 = ReadCapValue(planGuid, ProcFreqMaxGuid, onAc);
        int? act1 = ReadCapValue(planGuid, ProcFreqMax1Guid, onAc);
        bool verified = act0 == (int)req0 && act1 == (int)req1;
        string src = onAc ? "AC" : "DC";
        string msg = verified
            ? $"Verified {src} caps (non-activating) on {planGuid}: PROCFREQMAX={act0} MHz, PROCFREQMAX1={act1} MHz"
            : $"Read-back mismatch ({src}, non-activating): requested {req0}/{req1}, got {act0?.ToString() ?? "--"}/{act1?.ToString() ?? "--"}";

        return new CpuCapApplyResult(true, verified, onAc, (int)req0, (int)req1, act0, act1, planGuid, msg);
    }

    public static bool RestorePlan(Guid originalPlanGuid, out string message)
    {
        if (originalPlanGuid == Guid.Empty)
        {
            message = "OriginalPlanGuid is empty";
            return false;
        }

        uint rc = PowerSetActiveScheme(IntPtr.Zero, ref originalPlanGuid);
        if (rc != 0)
        {
            message = $"PowerSetActiveScheme({originalPlanGuid}) failed (rc={rc})";
            return false;
        }

        if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr) == 0 && ptr != IntPtr.Zero)
        {
            try
            {
                Guid active = Marshal.PtrToStructure<Guid>(ptr);
                string name = ReadSchemeFriendlyName(active) ?? active.ToString();
                bool verified = active == originalPlanGuid;
                message = verified
                    ? $"Verified restore to '{name}' ({active})"
                    : $"Restore mismatch: expected {originalPlanGuid}, active is '{name}' ({active})";
                return verified;
            }
            finally
            {
                LocalFree(ptr);
            }
        }

        message = $"Called PowerSetActiveScheme({originalPlanGuid}), read-back failed";
        return false;
    }

    public bool CheckExternalPlanChange(Guid expectedPlanGuid, out Guid actualGuid, out string actualName)
    {
        if (!GetActivePlan(out actualGuid, out actualName))
            return false;
        return actualGuid != expectedPlanGuid;
    }

    private static readonly Regex SubgroupRegex = new(@"Subgroup GUID:\s+[0-9a-f-]+\s+\((.+)\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SettingRegex = new(@"Power Setting GUID:\s+([0-9a-f-]+)\s+\((.+)\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AcValueRegex = new(@"Current AC Power Setting Index:\s+(0x[0-9a-f]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DcValueRegex = new(@"Current DC Power Setting Index:\s+(0x[0-9a-f]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static IReadOnlyDictionary<(Guid SettingGuid, string PowerSource), (string Subgroup, string SettingName, string ValueHex)> ParsePowerCfgQhOutput(string output)
    {
        var map = new Dictionary<(Guid, string), (string, string, string)>();
        string subgroup = "Unknown";
        Guid settingGuid = Guid.Empty;
        string settingName = "Unknown";

        foreach (string rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            Match mSub = SubgroupRegex.Match(line);
            if (mSub.Success)
            {
                subgroup = mSub.Groups[1].Value.Trim();
                continue;
            }

            Match mSet = SettingRegex.Match(line);
            if (mSet.Success && Guid.TryParse(mSet.Groups[1].Value, out Guid parsedSetting))
            {
                settingGuid = parsedSetting;
                settingName = mSet.Groups[2].Value.Trim();
                continue;
            }

            if (settingGuid == Guid.Empty) continue;

            Match mAc = AcValueRegex.Match(line);
            if (mAc.Success)
            {
                map[(settingGuid, "AC")] = (subgroup, settingName, mAc.Groups[1].Value.ToLowerInvariant());
                continue;
            }

            Match mDc = DcValueRegex.Match(line);
            if (mDc.Success)
            {
                map[(settingGuid, "DC")] = (subgroup, settingName, mDc.Groups[1].Value.ToLowerInvariant());
            }
        }

        return map;
    }

    public static IReadOnlyList<PowerSettingDiff> DiffParsedPlans(
        IReadOnlyDictionary<(Guid SettingGuid, string PowerSource), (string Subgroup, string SettingName, string ValueHex)> baseMap,
        IReadOnlyDictionary<(Guid SettingGuid, string PowerSource), (string Subgroup, string SettingName, string ValueHex)> cloneMap,
        bool excludeFrequencyCaps = true)
    {
        var keys = new HashSet<(Guid SettingGuid, string PowerSource)>(baseMap.Keys);
        keys.UnionWith(cloneMap.Keys);

        var diffs = new List<PowerSettingDiff>();
        foreach ((Guid settingGuid, string powerSource) in keys)
        {
            if (excludeFrequencyCaps && (settingGuid == ProcFreqMaxGuid || settingGuid == ProcFreqMax1Guid))
                continue;

            bool hasBase = baseMap.TryGetValue((settingGuid, powerSource), out var bVal);
            bool hasClone = cloneMap.TryGetValue((settingGuid, powerSource), out var cVal);
            string baseHex = hasBase ? bVal.ValueHex : "<missing>";
            string cloneHex = hasClone ? cVal.ValueHex : "<missing>";

            if (!string.Equals(baseHex, cloneHex, StringComparison.OrdinalIgnoreCase))
            {
                string sub = hasBase ? bVal.Subgroup : cVal.Subgroup;
                string name = hasBase ? bVal.SettingName : cVal.SettingName;
                diffs.Add(new PowerSettingDiff(sub, settingGuid, name, powerSource, baseHex, cloneHex));
            }
        }

        diffs.Sort((a, b) =>
        {
            int c = string.Compare(a.SubgroupName, b.SubgroupName, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            c = string.Compare(a.SettingName, b.SettingName, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            return string.Compare(a.PowerSource, b.PowerSource, StringComparison.Ordinal);
        });
        return diffs;
    }

    public static IReadOnlyList<PowerSettingDiff> DiffNonFrequencySettings(Guid basePlanGuid, Guid clonePlanGuid, out string? error)
    {
        error = null;
        if (!RunPowerCfgQh(basePlanGuid, out string baseOut, out string? baseErr))
        {
            error = $"powercfg /qh {basePlanGuid} failed: {baseErr}";
            return [];
        }
        if (!RunPowerCfgQh(clonePlanGuid, out string cloneOut, out string? cloneErr))
        {
            error = $"powercfg /qh {clonePlanGuid} failed: {cloneErr}";
            return [];
        }

        var baseMap = ParsePowerCfgQhOutput(baseOut);
        var cloneMap = ParsePowerCfgQhOutput(cloneOut);
        return DiffParsedPlans(baseMap, cloneMap, excludeFrequencyCaps: true);
    }

    private static bool RunPowerCfgQh(Guid schemeGuid, out string stdout, out string? error)
    {
        stdout = "";
        error = null;
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("powercfg", $"/qh {schemeGuid}")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc == null)
            {
                error = "Process.Start returned null";
                return false;
            }
            Task<string> outTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> errTask = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(10000))
            {
                try { proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
                try { Task.WhenAll(outTask, errTask).Wait(500); } catch { /* ignore */ }
                error = "powercfg /qh timed out";
                return false;
            }
            try { Task.WhenAll(outTask, errTask).Wait(2000); } catch { /* ignore */ }
            stdout = outTask.IsCompletedSuccessfully ? outTask.Result : string.Empty;
            string err = errTask.IsCompletedSuccessfully ? errTask.Result : string.Empty;
            if (proc.ExitCode != 0)
            {
                error = string.IsNullOrWhiteSpace(err) ? $"ExitCode={proc.ExitCode}" : err.Trim();
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static int? ReadCapValue(Guid schemeGuid, Guid settingGuid, bool onAc)
    {
        Guid sub = SubProcessor;
        uint rc = onAc
            ? PowerReadACValueIndex(IntPtr.Zero, ref schemeGuid, ref sub, ref settingGuid, out uint val)
            : PowerReadDCValueIndex(IntPtr.Zero, ref schemeGuid, ref sub, ref settingGuid, out val);
        return rc == 0 ? (int)val : null;
    }

    private static string? ReadSchemeFriendlyName(Guid schemeGuid)
    {
        uint size = 0;
        _ = PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, null, ref size);
        if (size == 0)
            return null;

        var buf = new byte[size];
        if (PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, buf, ref size) != 0)
            return null;

        return Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0');
    }
}
