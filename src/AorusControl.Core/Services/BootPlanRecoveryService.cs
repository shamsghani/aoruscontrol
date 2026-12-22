using AorusControl.Core.Hardware;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public interface IBootPlanRecoveryOps
{
    bool GetActivePlan(out Guid activeGuid, out string activeName);
    Guid? FindManagedPlanGuid(string? persistedGuid);
    CpuFreqCapProfile? ReadFrequencyCaps(Guid planGuid, bool onAc);
    CpuCapApplyResult WriteFrequencyCapsWithoutActivating(Guid planGuid, bool onAc, CpuFreqCapProfile caps);
    Guid ResolveFallbackPlanGuid(string? basePlanName);
    bool RestoreActivePlan(Guid targetGuid, out string message);
}

public sealed class LiveBootPlanRecoveryOps : IBootPlanRecoveryOps
{
    private readonly WindowsPowerController _powerCtrl;

    public LiveBootPlanRecoveryOps(WindowsPowerController powerCtrl)
    {
        _powerCtrl = powerCtrl ?? throw new ArgumentNullException(nameof(powerCtrl));
    }

    public bool GetActivePlan(out Guid activeGuid, out string activeName) =>
        _powerCtrl.GetActivePlan(out activeGuid, out activeName);

    public Guid? FindManagedPlanGuid(string? persistedGuid)
    {
        if (!string.IsNullOrWhiteSpace(persistedGuid) && Guid.TryParse(persistedGuid.Trim(), out Guid parsed))
        {
            Guid? match = _powerCtrl.ResolveScheme(parsed.ToString());
            if (match.HasValue)
                return match.Value;
        }
        return _powerCtrl.FindSchemeByName(WindowsPowerController.ManagedPlanName);
    }

    public CpuFreqCapProfile? ReadFrequencyCaps(Guid planGuid, bool onAc) =>
        _powerCtrl.ReadFrequencyCaps(planGuid, onAc);

    public CpuCapApplyResult WriteFrequencyCapsWithoutActivating(Guid planGuid, bool onAc, CpuFreqCapProfile caps) =>
        _powerCtrl.WriteFrequencyCapsWithoutActivating(planGuid, onAc, caps);

    public Guid ResolveFallbackPlanGuid(string? basePlanName)
    {
        Guid? resolved = _powerCtrl.ResolveScheme(basePlanName);
        if (resolved.HasValue)
        {
            Guid? managed = _powerCtrl.FindSchemeByName(WindowsPowerController.ManagedPlanName);
            if (!managed.HasValue || resolved.Value != managed.Value)
                return resolved.Value;
        }
        return WindowsPowerController.BalancedPlanGuid;
    }

    public bool RestoreActivePlan(Guid targetGuid, out string message) =>
        WindowsPowerController.RestorePlan(targetGuid, out message);
}

public sealed record BootPlanRecoveryResult(
    bool Ran,
    bool RecoveredCaps,
    bool RestoredActivePlan,
    bool HadFailure,
    string Summary,
    IReadOnlyList<string> Notes);

/// <summary>
/// Unconditionally inspects the managed AorusControl power plan on elevated startup
/// and scrubs any stranded clamp CPU caps WITHOUT activating the plan. If the managed
/// plan itself is still stranded as the active Windows scheme, restores the fallback base plan.
/// </summary>
public static class BootPlanRecoveryService
{
    public static BootPlanRecoveryResult RecoverIfNeeded(
        AppSettingsV2 settings,
        bool isAdmin,
        IBootPlanRecoveryOps ops)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ops);

        if (!isAdmin)
        {
            return new BootPlanRecoveryResult(
                Ran: false,
                RecoveredCaps: false,
                RestoredActivePlan: false,
                HadFailure: false,
                Summary: "Boot plan recovery skipped (non-admin).",
                Notes: []);
        }

        var notes = new List<string>();
        Guid? managedGuid = ops.FindManagedPlanGuid(settings.Stage7?.ManagedPlanGuid);
        if (!managedGuid.HasValue)
        {
            return new BootPlanRecoveryResult(
                Ran: true,
                RecoveredCaps: false,
                RestoredActivePlan: false,
                HadFailure: false,
                Summary: "No stranded AorusControl power plan found.",
                Notes: notes);
        }

        PowerProfileSpec selected = settings.GetSelectedProfile();
        GraduatedClampSettings clamp = (settings.GovernorClamp ?? new GraduatedClampSettings()).Sanitize();
        CpuFreqCapProfile expectedAc = settings.Stage7?.LastKnownNormalAcCaps ?? selected.AcCpuCaps;
        CpuFreqCapProfile expectedDc = settings.Stage7?.LastKnownNormalDcCaps ?? selected.BatteryCpuCaps;

        bool recoveredCaps = false;
        bool hadFailure = false;

        void ScrubSource(bool onAc, CpuFreqCapProfile expected)
        {
            string label = onAc ? "AC" : "DC";
            CpuFreqCapProfile? actual = ops.ReadFrequencyCaps(managedGuid.Value, onAc);
            if (actual == null)
            {
                notes.Add($"{label}: Could not read frequency caps on {managedGuid.Value}.");
                return;
            }

            if (!IsStrandedClamp(actual, expected, clamp.ModerateCpuCaps, clamp.HardCpuCaps))
                return;

            CpuCapApplyResult wr = ops.WriteFrequencyCapsWithoutActivating(managedGuid.Value, onAc, expected);
            notes.Add($"{label} scrub ({actual.ProcFreqMaxMHz}/{actual.ProcFreqMax1MHz} -> {expected.ProcFreqMaxMHz}/{expected.ProcFreqMax1MHz} MHz): {wr.Message}");
            if (wr.Success && wr.Verified)
                recoveredCaps = true;
            else
                hadFailure = true;
        }

        ScrubSource(onAc: true, expectedAc);
        ScrubSource(onAc: false, expectedDc);

        bool restoredActive = false;
        if (ops.GetActivePlan(out Guid activeGuid, out string activeName) && activeGuid == managedGuid.Value)
        {
            Guid fallback = ops.ResolveFallbackPlanGuid(settings.BasePlanName);
            bool ok = ops.RestoreActivePlan(fallback, out string msg);
            notes.Add($"Active plan restore from stranded '{activeName}' ({activeGuid}) -> {fallback}: {msg}");
            if (ok)
                restoredActive = true;
            else
                hadFailure = true;
        }

        string summary;
        if (hadFailure)
            summary = "Boot plan recovery encountered an error — inspect notes.";
        else if (recoveredCaps && restoredActive)
            summary = "Boot plan recovery scrubbed stranded clamp caps and restored active Windows plan.";
        else if (recoveredCaps)
            summary = "Boot plan recovery scrubbed stranded clamp caps on inactive managed plan.";
        else if (restoredActive)
            summary = "Boot plan recovery restored active Windows plan from stranded AorusControl scheme.";
        else
            summary = "Boot plan recovery checked managed plan: caps normal, plan inactive.";

        return new BootPlanRecoveryResult(
            Ran: true,
            RecoveredCaps: recoveredCaps,
            RestoredActivePlan: restoredActive,
            HadFailure: hadFailure,
            Summary: summary,
            Notes: notes);
    }

    private static bool IsStrandedClamp(
        CpuFreqCapProfile actual,
        CpuFreqCapProfile expectedNormal,
        CpuFreqCapProfile modClamp,
        CpuFreqCapProfile hardClamp)
    {
        bool eStranded = expectedNormal.ProcFreqMaxMHz > 0 && actual.ProcFreqMaxMHz > 0 &&
                         actual.ProcFreqMaxMHz < expectedNormal.ProcFreqMaxMHz;
        bool pStranded = expectedNormal.ProcFreqMax1MHz > 0 && actual.ProcFreqMax1MHz > 0 &&
                         actual.ProcFreqMax1MHz < expectedNormal.ProcFreqMax1MHz;
        if (eStranded || pStranded)
            return true;

        bool matchesHard = actual == hardClamp && expectedNormal != hardClamp;
        bool matchesMod = actual == modClamp && expectedNormal != modClamp;
        return matchesHard || matchesMod;
    }
}
