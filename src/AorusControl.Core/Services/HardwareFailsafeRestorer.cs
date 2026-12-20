using AorusControl.Core.Hardware;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public interface IFailsafeHardwareOps
{
    FanWriteResult ReleaseFixedFans();
    EcFlagWriteResult SetStepFanStatus(bool enable);
    EcFlagWriteResult SetAutoFanStatus(bool enable);
    EcFlagWriteResult SetNvThermalTarget(byte value);
    EcFlagWriteResult RestoreDynamicBoostToBaseline(byte baselineGetterValue);
    EcFlagWriteResult SetAIBoostStatus(byte value);
    (bool Success, string Message) RestoreManagedPlanCaps(Guid managedPlanGuid, CpuFreqCapProfile acCaps, CpuFreqCapProfile dcCaps);
    (bool Success, string Message) RestorePowerPlan(Guid originalPlanGuid);
    (bool Success, string Message) ResetGpuClocksAndPowerLimit(WatchdogState? state, string statePath);
    (bool Success, string Message) RelaunchAutoPowerPlan(string exePath);
}

public sealed record FailsafeRestoreResult(bool AllSucceeded, IReadOnlyList<string> Notes);

public sealed class LiveFailsafeHardwareOps : IFailsafeHardwareOps
{
    private readonly GigabyteWmiReader _reader;
    private readonly GigabyteWmiWriter _writer;

    public LiveFailsafeHardwareOps(GigabyteWmiReader reader, GigabyteWmiWriter writer)
    {
        _reader = reader;
        _writer = writer;
    }

    public FanWriteResult ReleaseFixedFans() => _writer.ReleaseFixedFans(_reader);

    public EcFlagWriteResult SetStepFanStatus(bool enable) => _writer.RestoreStepFanToBaseline(enable ? (byte)1 : (byte)0, _reader);

    public EcFlagWriteResult SetAutoFanStatus(bool enable) => _writer.RestoreAutoFanToBaseline(enable ? (byte)1 : (byte)0, _reader);

    public EcFlagWriteResult SetNvThermalTarget(byte value) => _writer.RestoreNvThermalTargetToBaseline(value, _reader);

    public EcFlagWriteResult RestoreDynamicBoostToBaseline(byte baselineGetterValue) => _writer.RestoreDynamicBoostToBaseline(baselineGetterValue, _reader);

    public EcFlagWriteResult SetAIBoostStatus(byte value) => _writer.RestoreAIBoostToBaseline(value, _reader);

    public (bool Success, string Message) RestoreManagedPlanCaps(Guid managedPlanGuid, CpuFreqCapProfile acCaps, CpuFreqCapProfile dcCaps)
    {
        var powerCtrl = new WindowsPowerController();
        var (acRes, dcRes) = powerCtrl.ApplyProfileBothSources(managedPlanGuid, acCaps, dcCaps);
        return (acRes.Success && acRes.Verified && dcRes.Success && dcRes.Verified, $"AC=({acRes.Message}) | DC=({dcRes.Message})");
    }

    public (bool Success, string Message) RestorePowerPlan(Guid originalPlanGuid)
    {
        bool ok = WindowsPowerController.RestorePlan(originalPlanGuid, out string msg);
        return (ok, msg);
    }

    public (bool Success, string Message) ResetGpuClocksAndPowerLimit(WatchdogState? state, string statePath)
    {
        string? stateDir = Path.GetDirectoryName(statePath);
        string stateDirMarker = !string.IsNullOrEmpty(stateDir)
            ? Path.Combine(stateDir, "gpu-clock-lock.marker")
            : GpuClockController.GetDefaultMarkerPath();
        string defaultMarker = GpuClockController.GetDefaultMarkerPath();

        string? markerToClear = File.Exists(stateDirMarker)
            ? stateDirMarker
            : (File.Exists(defaultMarker) ? defaultMarker : null);
        GpuLockMarker? markerData = markerToClear != null ? GpuClockController.LoadMarker(markerToClear) : null;
        int? origPowerLimit = state?.OriginalGpuPowerLimitWatts ?? markerData?.OriginalPowerLimitWatts;

        if (state is not { GpuClocksLocked: true } && markerToClear == null && !origPowerLimit.HasValue)
            return (true, "No GPU override active");

        var parts = new List<string>();
        bool overallOk = true;
        if (state is { GpuClocksLocked: true } || markerData is { MaxMHz: > 0 })
        {
            GpuClockActionResult reset = GpuClockController.ResetGpuClocks(markerToClear ?? stateDirMarker);
            parts.Add($"ResetGpuClocks(Success={reset.Success}, Verified={reset.Verified}): {reset.Message}");
            overallOk &= reset.Success;
        }

        if (origPowerLimit.HasValue)
        {
            GpuClockActionResult plRestore = GpuClockController.RestoreGpuPowerLimit(origPowerLimit.Value, markerToClear ?? stateDirMarker);
            parts.Add($"RestoreGpuPowerLimit(Success={plRestore.Success}, Verified={plRestore.Verified}): {plRestore.Message}");
            overallOk &= plRestore.Success;
        }

        if (markerToClear != null)
            GpuClockController.DeleteMarker(markerToClear);
        if (File.Exists(defaultMarker))
            GpuClockController.DeleteMarker(defaultMarker);

        return (overallOk, string.Join(" | ", parts));
    }

    public (bool Success, string Message) RelaunchAutoPowerPlan(string exePath)
    {
        bool ok = CompanionProcessDetector.TryRelaunchAutoPowerPlan(exePath, out string msg);
        return (ok, msg);
    }
}

/// <summary>
/// Shared crash/watchdog/startup recovery orchestrator ensuring safe EC restore order
/// and strict per-subsystem ownership isolation.
/// </summary>
public static class HardwareFailsafeRestorer
{
    public static FailsafeRestoreResult Restore(
        WatchdogState? state,
        string statePath,
        IFailsafeHardwareOps ops,
        Action<string> log)
    {
        var notes = new List<string>();
        bool allOk = true;

        void RunStep(string label, Func<(bool Ok, string Message)> step)
        {
            try
            {
                var (ok, msg) = step();
                string line = $"{label}: Success={ok} Msg={msg}";
                notes.Add(line);
                log(line);
                if (!ok) allOk = false;
            }
            catch (Exception ex)
            {
                string line = $"{label}: EXCEPTION {ex.Message}";
                notes.Add(line);
                log(line);
                allOk = false;
            }
        }

        // Order 1: Safe fan release first
        if (state == null)
        {
            log("WatchdogState unavailable/corrupt; executing failsafe ReleaseFixedFans + SetStepFanStatus(false).");
            RunStep("ReleaseFixedFans", () =>
            {
                FanWriteResult res = ops.ReleaseFixedFans();
                return (res.Success && res.Verified, res.Message);
            });
            RunStep("SetStepFanStatus(false)", () =>
            {
                EcFlagWriteResult res = ops.SetStepFanStatus(false);
                return (res.Success && res.Verified, res.Message);
            });
        }
        else
        {
            bool hasAnySpecificEcOwnership =
                state.FixedFanOverrideOwned ||
                state.StepFanOverrideOwned ||
                state.AutoFanOverrideOwned ||
                state.NvThermalTargetOverrideOwned ||
                state.DynamicBoostOverrideOwned ||
                state.AiBoostOverrideOwned;

            if (state.FixedFanOverrideOwned || (!hasAnySpecificEcOwnership && state.BaselineFixedFanStatus == 0))
            {
                RunStep("ReleaseFixedFans", () =>
                {
                    FanWriteResult res = ops.ReleaseFixedFans();
                    return (res.Success && res.Verified, res.Message);
                });
            }
            else if (state is { BaselineFixedFanStatus: 1, FixedFanOverrideOwned: false })
            {
                string skipMsg = "ReleaseFixedFans: Skipped (BaselineFixedFanStatus=1 was active before ownership).";
                notes.Add(skipMsg);
                log(skipMsg);
            }
            else
            {
                string skipMsg = "ReleaseFixedFans: Skipped (FixedFanOverrideOwned=false; preserving single-flag EC isolation).";
                notes.Add(skipMsg);
                log(skipMsg);
            }

            if (state.StepFanOverrideOwned && state.BaselineStepFanStatus == 0)
            {
                RunStep("SetStepFanStatus(false)", () =>
                {
                    EcFlagWriteResult res = ops.SetStepFanStatus(false);
                    return (res.Success && res.Verified, res.Message);
                });
            }

            // Order 2: Owned EC mode flags only
            if (state.AutoFanOverrideOwned)
            {
                bool target = state.BaselineAutoFanStatus != 0;
                RunStep($"SetAutoFanStatus({target})", () =>
                {
                    EcFlagWriteResult res = ops.SetAutoFanStatus(target);
                    return (res.Success && res.Verified, res.Message);
                });
            }

            if (state.NvThermalTargetOverrideOwned)
            {
                byte target = (byte)Math.Clamp(state.BaselineNvThermalTarget, 0, 1);
                RunStep($"SetNvThermalTarget({target})", () =>
                {
                    EcFlagWriteResult res = ops.SetNvThermalTarget(target);
                    return (res.Success && res.Verified, res.Message);
                });
            }

            if (state.DynamicBoostOverrideOwned)
            {
                byte targetGetter = (byte)Math.Clamp(state.BaselineDynamicBoostStatus, 0, 1);
                RunStep($"RestoreDynamicBoostToBaseline(getter={targetGetter})", () =>
                {
                    EcFlagWriteResult res = ops.RestoreDynamicBoostToBaseline(targetGetter);
                    return (res.Success && res.Verified, res.Message);
                });
            }

            if (state.AiBoostOverrideOwned)
            {
                byte target = (byte)Math.Clamp(state.BaselineAiBoostStatus, 0, 1);
                RunStep($"SetAIBoostStatus({target})", () =>
                {
                    EcFlagWriteResult res = ops.SetAIBoostStatus(target);
                    return (res.Success && res.Verified, res.Message);
                });
            }

            if (state.StepFanOverrideOwned && state.BaselineStepFanStatus == 1)
            {
                RunStep("SetStepFanStatus(true)", () =>
                {
                    EcFlagWriteResult res = ops.SetStepFanStatus(true);
                    return (res.Success && res.Verified, res.Message);
                });
            }
        }

        // Order 3: Restore normal AC+DC caps on managed plan before switching back to original plan
        if (state is { CpuClampActive: true } &&
            !string.IsNullOrWhiteSpace(state.ManagedPlanGuid) &&
            state.NormalAcCaps != null &&
            state.NormalDcCaps != null)
        {
            if (Guid.TryParse(state.ManagedPlanGuid, out Guid managedPlan) && managedPlan != Guid.Empty)
            {
                RunStep("RestoreManagedPlanCaps", () => ops.RestoreManagedPlanCaps(managedPlan, state.NormalAcCaps, state.NormalDcCaps));
            }
            else
            {
                string badManagedMsg = $"RestoreManagedPlanCaps: invalid GUID '{state.ManagedPlanGuid}'";
                notes.Add(badManagedMsg);
                log(badManagedMsg);
                allOk = false;
            }
        }

        // Order 4: Power plan
        if (!string.IsNullOrWhiteSpace(state?.OriginalPowerPlanGuid))
        {
            if (Guid.TryParse(state.OriginalPowerPlanGuid, out Guid origPlan) && origPlan != Guid.Empty)
            {
                RunStep("RestorePowerPlan", () => ops.RestorePowerPlan(origPlan));
            }
            else
            {
                string badGuidMsg = $"RestorePowerPlan: invalid GUID '{state.OriginalPowerPlanGuid}'";
                notes.Add(badGuidMsg);
                log(badGuidMsg);
                allOk = false;
            }
        }

        // Order 5: GPU clocks & power limit
        RunStep("ResetGpuClocksAndPowerLimit", () => ops.ResetGpuClocksAndPowerLimit(state, statePath));

        // Order 6: AutoPowerPlan relaunch
        if (!string.IsNullOrWhiteSpace(state?.PausedAutoPowerPlanPath))
        {
            RunStep("RelaunchAutoPowerPlan", () => ops.RelaunchAutoPowerPlan(state.PausedAutoPowerPlanPath));
        }

        return new FailsafeRestoreResult(allOk, notes);
    }
}
