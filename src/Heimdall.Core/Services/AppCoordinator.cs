using Heimdall.Core.Hardware;
using Heimdall.Core.Models;

namespace Heimdall.Core.Services;

public sealed record CoordinatorTickResult
{
    public GovernorEvaluation GovernorEval { get; init; } = new();
    public FanSafetyResolution FanSafety { get; init; } = new(PowerProfileId.Performance, FanProfileMode.Normal, FanProfileMode.Normal, 180, 180, false, false, false, null);
    public HardwareDesiredState DesiredState { get; init; } = new();
    public ReconcileResult ReconcileResult { get; init; } = new();
    public ReconcileResult? ResumeResult { get; init; }
    public bool WatchdogDiedUnexpectedly { get; init; }
    public string? WatchdogStartError { get; init; }
    public int? ActiveLadderFixedDuty { get; init; }
}

/// <summary>
/// Headless Stage 6d application coordinator owning the single unified writer stack:
/// AppSettingsV2 + TemperatureGovernor + DynamicThermalFloorTracker + FanReleaseLadderTracker
/// + HardwareDesiredStateResolver + HardwareReconciler + WatchdogSupervisor.
/// </summary>
public sealed class AppCoordinator : IDisposable
{
    private readonly string? _watchdogStatePath;

    public AppSettingsV2 Settings { get; private set; }
    public TemperatureGovernor Governor { get; }
    public DynamicThermalFloorTracker DynamicFloor { get; }
    public FanReleaseLadderTracker FanLadder { get; }
    public HardwareReconciler Reconciler { get; }
    public WatchdogSupervisor Watchdog { get; }

    public bool HardwareWritesAllowed { get; private set; }
    public HardwareCompatibilityResult? HardwareCompatibility { get; private set; }
    private string WriteRefusalReason => HardwareCompatibility?.StatusReason
        ?? "UNVERIFIED MODEL (READ-ONLY): All EC/GPU/power writes are refused.";

    public void UpdateHardwareCompatibility(HardwareCompatibilityResult compatibility)
    {
        ArgumentNullException.ThrowIfNull(compatibility);
        HardwareCompatibility = compatibility;
        HardwareWritesAllowed = compatibility.IsVerified;
    }

    public bool IsGovernorArmed { get; private set; }
    public bool ManagePowerPlan { get; set; }
    public string? OriginalPowerPlanGuid { get; set; }
    public string? PausedAutoPowerPlanPath { get; set; }
    public HardwareDesiredState? LastDesiredState { get; private set; }
    public FanSafetyResolution? LastFanSafety { get; private set; }

    public string ActiveOverridesSummary
    {
        get
        {
            var parts = new List<string>();
            if (Reconciler.FixedFanOverrideOwned && Reconciler.AppliedFixedFanDuty.HasValue)
            {
                int duty = Reconciler.AppliedFixedFanDuty.Value;
                if (FanLadder.ActiveFixedDuty.HasValue && FanLadder.ActiveFixedDuty.Value == duty &&
                    Governor.State == GovernorState.Normal)
                    parts.Add($"Fans Ladder({duty})");
                else
                    parts.Add($"Fans {duty}/229");
            }
            else if (Reconciler.PreservedExternalTurbo)
            {
                parts.Add("Fans Ext-Turbo(229)");
            }
            else if (Reconciler.AutoFanOverrideOwned) parts.Add("Fans Auto");
            else if (Reconciler.StepFanOverrideOwned) parts.Add("Fans Step");
            else if (Reconciler.NvThermalTargetOverrideOwned) parts.Add("Fans Quiet");

            if (Reconciler.CpuClampApplied && Reconciler.AppliedCpuCaps != null)
                parts.Add($"CPU E{Reconciler.AppliedCpuCaps.ProcFreqMaxMHz}/P{Reconciler.AppliedCpuCaps.ProcFreqMax1MHz}");

            if (Reconciler.GpuLockApplied && Reconciler.AppliedGpuMaxMHz.HasValue)
                parts.Add($"GPU 210..{Reconciler.AppliedGpuMaxMHz.Value}");

            if (Reconciler.DynamicBoostOverrideOwned)
                parts.Add("DynBoost OFF");

            if (parts.Count > 0)
                return string.Join(" | ", parts);

            return IsGovernorArmed ? "None" : "None (Log-Only)";
        }
    }

    public AppCoordinator(
        AppSettingsV2 initialSettings,
        HardwareReconciler reconciler,
        WatchdogSupervisor watchdog,
        string? watchdogStatePath = null,
        bool hardwareWritesAllowed = true,
        HardwareCompatibilityResult? hardwareCompatibility = null)
    {
        Settings = (initialSettings ?? AppSettingsV2.CreateDefault()).Sanitize();
        Reconciler = reconciler ?? throw new ArgumentNullException(nameof(reconciler));
        Watchdog = watchdog ?? throw new ArgumentNullException(nameof(watchdog));
        _watchdogStatePath = watchdogStatePath;
        HardwareWritesAllowed = hardwareWritesAllowed;
        HardwareCompatibility = hardwareCompatibility;
        Governor = new TemperatureGovernor(Settings.GovernorThresholds with { LogOnly = true });
        DynamicFloor = new DynamicThermalFloorTracker();
        FanLadder = new FanReleaseLadderTracker();
    }

    public bool ArmGovernor(
        Guid managedPlanGuid,
        Guid originalPlanGuid,
        EcTelemetry realEc,
        DateTime nowUtc,
        out string? error)
    {
        if (!HardwareWritesAllowed)
        {
            error = WriteRefusalReason;
            IsGovernorArmed = false;
            return false;
        }
        error = null;
        Reconciler.CaptureBaselinesIfNeeded(realEc);
        Reconciler.ManagedPlanGuid = managedPlanGuid;
        Reconciler.OriginalPlanGuid = originalPlanGuid;
        if (originalPlanGuid != Guid.Empty)
            OriginalPowerPlanGuid = originalPlanGuid.ToString();

        PowerProfileSpec prof = Settings.GetSelectedProfile();
        WatchdogOwnershipSnapshot own = Reconciler.BuildOwnershipSnapshot(prof.AcCpuCaps, prof.BatteryCpuCaps);
        if (!Watchdog.EnsureRunningForOverrides(true, own, OriginalPowerPlanGuid, PausedAutoPowerPlanPath, nowUtc, out error))
        {
            IsGovernorArmed = false;
            return false;
        }

        IsGovernorArmed = true;
        FanLadder.Reset();
        Governor.UpdateConfig(Governor.Config with { LogOnly = false });
        return true;
    }

    public ReconcileResult DisarmGovernor(bool onAc, bool skipPlanReclaim, DateTime nowUtc)
    {
        IsGovernorArmed = false;
        Governor.UpdateConfig(Governor.Config with { LogOnly = true });
        FanLadder.Reset();

        PowerProfileSpec prof = Settings.GetSelectedProfile();
        ReconcileResult res = Reconciler.ReleaseAllOverrides(
            prof.AcCpuCaps,
            prof.BatteryCpuCaps,
            Settings.BasePlanName,
            skipPlanReclaim);

        bool stillNeedWatchdog = ManagePowerPlan || Reconciler.HasAnyOwnedOverride;
        Watchdog.EnsureRunningForOverrides(
            stillNeedWatchdog,
            Reconciler.BuildOwnershipSnapshot(prof.AcCpuCaps, prof.BatteryCpuCaps),
            OriginalPowerPlanGuid,
            PausedAutoPowerPlanPath,
            nowUtc,
            out _);

        return res;
    }

    public void UpdateSettings(AppSettingsV2 newSettings, bool persist = true, string? settingsPath = null)
    {
        Settings = (newSettings ?? AppSettingsV2.CreateDefault()).Sanitize();
        Governor.UpdateConfig(Settings.GovernorThresholds with { LogOnly = !IsGovernorArmed });
        if (!Settings.FanReleaseLadder.Enabled)
            FanLadder.Reset();
        if (persist)
            AppSettingsStore.SaveV2(Settings, settingsPath);
    }

    public void UpdateGovernorThresholds(GovernorConfig updatedThresholds)
    {
        GovernorConfig sanitized = updatedThresholds with { LogOnly = !IsGovernorArmed };
        Settings = Settings with { GovernorThresholds = updatedThresholds with { LogOnly = true } };
        Governor.UpdateConfig(sanitized);
    }

    public bool ApplySetupBundle(SetupPreset preset, out string? error)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (!HardwareWritesAllowed)
        {
            error = WriteRefusalReason;
            return false;
        }

        SetupPreset safe = preset.Sanitize();
        UpdateSettings(Settings with
        {
            SelectedPowerProfile = safe.PowerProfile,
            SelectedFanProfile = safe.FanProfile,
            FixedFanDuty = safe.FixedFanDuty,
            PerformanceDisableDynamicBoost = safe.PowerProfile == PowerProfileId.Performance && safe.PerformanceDisableDynamicBoost,
            FanReleaseLadder = Settings.FanReleaseLadder with { Enabled = safe.FanReleaseLadderEnabled }
        }, persist: false);

        error = null;
        return true;
    }

    public PlanEnsureResult EnableManagedPlan(string basePlanName, bool onAc, DateTime nowUtc, out ReconcileResult capResult)
    {
        if (!HardwareWritesAllowed)
        {
            capResult = new ReconcileResult { CpuCapWarning = WriteRefusalReason, AuditNotes = [WriteRefusalReason] };
            return new PlanEnsureResult(false, Guid.Empty, "Unknown", Guid.Empty, false, WriteRefusalReason);
        }

        string? fallbackOrig = !string.IsNullOrWhiteSpace(OriginalPowerPlanGuid)
            ? OriginalPowerPlanGuid
            : (Reconciler.OriginalPlanGuid != Guid.Empty ? Reconciler.OriginalPlanGuid.ToString() : null);

        PlanEnsureResult ensure = Reconciler.EnsureAndActivateManagedPlan(basePlanName, fallbackOrig);
        if (!ensure.Success || ensure.ManagedPlanGuid == Guid.Empty)
        {
            capResult = new ReconcileResult { AuditNotes = [$"EnableManagedPlan failed: {ensure.Message}"] };
            return ensure;
        }

        ManagePowerPlan = true;
        if (ensure.OriginalPlanGuid != Guid.Empty && string.IsNullOrWhiteSpace(OriginalPowerPlanGuid))
            OriginalPowerPlanGuid = ensure.OriginalPlanGuid.ToString();

        PowerProfileSpec prof = Settings.GetSelectedProfile();
        Watchdog.EnsureRunningForOverrides(
            true,
            Reconciler.BuildOwnershipSnapshot(prof.AcCpuCaps, prof.BatteryCpuCaps),
            OriginalPowerPlanGuid,
            PausedAutoPowerPlanPath,
            nowUtc,
            out _);

        capResult = ApplyProfileCpuCaps(onAc, nowUtc, bothSources: true);
        return ensure;
    }

    public bool DisableManagedPlan(bool onAc, DateTime nowUtc, out string message)
    {
        if (IsGovernorArmed)
            _ = DisarmGovernor(onAc, skipPlanReclaim: true, nowUtc);

        ManagePowerPlan = false;
        PowerProfileSpec prof = Settings.GetSelectedProfile();
        Guid origGuid = Guid.TryParse(OriginalPowerPlanGuid, out Guid parsed) && parsed != Guid.Empty
            ? parsed
            : Reconciler.OriginalPlanGuid;

        bool ok = Reconciler.RestoreOriginalPlan(origGuid, prof.AcCpuCaps, prof.BatteryCpuCaps, out message);
        if (!Reconciler.HasAnyOwnedOverride)
            Watchdog.StopCleanly();
        else
            Watchdog.EnsureRunningForOverrides(
                true,
                Reconciler.BuildOwnershipSnapshot(prof.AcCpuCaps, prof.BatteryCpuCaps),
                OriginalPowerPlanGuid,
                PausedAutoPowerPlanPath,
                nowUtc,
                out _);

        return ok;
    }

    public PlanEnsureResult RecloneManagedPlan(string basePlanName, bool onAc, DateTime nowUtc, out ReconcileResult? capResult)
    {
        if (!HardwareWritesAllowed)
        {
            capResult = null;
            return new PlanEnsureResult(false, Guid.Empty, "Unknown", Guid.Empty, false, WriteRefusalReason);
        }

        string? fallbackOrig = !string.IsNullOrWhiteSpace(OriginalPowerPlanGuid)
            ? OriginalPowerPlanGuid
            : (Reconciler.OriginalPlanGuid != Guid.Empty ? Reconciler.OriginalPlanGuid.ToString() : null);

        PlanEnsureResult ensure = Reconciler.RecloneManagedPlan(basePlanName, fallbackOrig);
        if (!ensure.Success || ensure.ManagedPlanGuid == Guid.Empty)
        {
            capResult = null;
            return ensure;
        }

        if (ManagePowerPlan)
        {
            capResult = ApplyProfileCpuCaps(onAc, nowUtc, bothSources: true);
        }
        else
        {
            PowerProfileSpec prof = Settings.GetSelectedProfile();
            capResult = ApplyProfileCpuCaps(onAc, nowUtc, bothSources: true);
            Guid origGuid = ensure.OriginalPlanGuid != Guid.Empty
                ? ensure.OriginalPlanGuid
                : Reconciler.OriginalPlanGuid;
            if (origGuid != Guid.Empty)
                _ = Reconciler.RestoreOriginalPlan(origGuid, prof.AcCpuCaps, prof.BatteryCpuCaps, out _);
        }

        return ensure;
    }

    public ReconcileResult ApplyRuntimeProfileCaps(CpuFreqCapProfile acCaps, CpuFreqCapProfile dcCaps, bool onAc, DateTime nowUtc)
    {
        PowerProfileId pid = Settings.SelectedPowerProfile;
        var updatedProfiles = new Dictionary<PowerProfileId, PowerProfileSpec>(Settings.PowerProfiles);
        if (updatedProfiles.TryGetValue(pid, out PowerProfileSpec? cur))
        {
            updatedProfiles[pid] = cur with { AcCpuCaps = acCaps, BatteryCpuCaps = dcCaps };
        }
        Settings = (Settings with { PowerProfiles = updatedProfiles }).Sanitize();
        if (!ManagePowerPlan)
            return new ReconcileResult { AuditNotes = ["Runtime CPU caps updated (plan unmanaged — will apply when managed plan is enabled)."] };

        return ApplyProfileCpuCaps(onAc, nowUtc, bothSources: true);
    }

    public ChargeWriteResult SetBatteryChargeLimit(int? stopPercent)
    {
        if (!HardwareWritesAllowed)
        {
            return new ChargeWriteResult(
                false, false,
                stopPercent.HasValue ? GigabyteWmiWriter.ChargePolicyCustomStop : GigabyteWmiWriter.ChargePolicyFull,
                stopPercent.HasValue ? (byte)Math.Clamp(stopPercent.Value, 50, 95) : GigabyteWmiWriter.FullCapacityStopArg,
                null, null,
                WriteRefusalReason);
        }
        return Reconciler.SetBatteryChargeLimit(stopPercent);
    }

    public ReconcileResult ApplyProfileCpuCaps(bool onAc, DateTime nowUtc, bool bothSources = false)
    {
        if (!HardwareWritesAllowed)
            return new ReconcileResult { CpuCapWarning = WriteRefusalReason, AuditNotes = [WriteRefusalReason] };

        PowerProfileSpec prof = Settings.GetSelectedProfile();
        FanSafetyResolution fanSafety = LastFanSafety ?? ProfileSafetyFloor.ResolveStatic(Settings.SelectedPowerProfile, Settings.SelectedFanProfile, Settings.FixedFanDuty);
        bool extTurbo = Reconciler.PreservedExternalTurbo;
        HardwareDesiredState desired = HardwareDesiredStateResolver.Resolve(
            Settings,
            onAc,
            fanSafety,
            Governor.LastEvaluation,
            IsGovernorArmed,
            ManagePowerPlan,
            extTurbo,
            FanLadder.ActiveFixedDuty);
        LastDesiredState = desired;

        if (desired.NeedsWatchdog)
        {
            Watchdog.EnsureRunningForOverrides(
                true,
                Reconciler.BuildOwnershipSnapshot(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps),
                OriginalPowerPlanGuid,
                PausedAutoPowerPlanPath,
                nowUtc,
                out _);
        }

        return bothSources
            ? Reconciler.ApplyProfileCapsBothSources(desired, Settings.BasePlanName, Settings.AutoReclaimExternalPlan, nowUtc)
            : Reconciler.OnPowerSourceChanged(desired, onAc, Settings.BasePlanName, Settings.AutoReclaimExternalPlan, nowUtc);
    }

    public CoordinatorTickResult Tick(
        DateTime nowUtc,
        EcTelemetry realEc,
        GpuTelemetry realGpu,
        HwinfoTelemetry? realHwinfo,
        EcTelemetry govEc,
        GpuTelemetry govGpu,
        HwinfoTelemetry? govHwinfo,
        bool onAc,
        bool gccRunning,
        bool doResumeResync)
    {
        // 1. Check unexpected watchdog exit or WatchdogTriggered marker
        bool wdTriggered = false;
        if (!string.IsNullOrEmpty(_watchdogStatePath) && Watchdog.IsRunning)
        {
            WatchdogState? st = WatchdogProtocol.LoadState(_watchdogStatePath);
            wdTriggered = st?.WatchdogTriggered == true;
        }

        if (Watchdog.CheckUnexpectedDeath() || (wdTriggered && (IsGovernorArmed || Reconciler.HasAnyOwnedOverride)))
        {
            PowerProfileSpec prof = Settings.GetSelectedProfile();
            ReconcileResult wdRes = Reconciler.OnWatchdogDiedUnexpectedly(prof.AcCpuCaps, prof.BatteryCpuCaps, Settings.BasePlanName);
            IsGovernorArmed = false;
            Governor.UpdateConfig(Governor.Config with { LogOnly = true });
            FanLadder.Reset();
            Watchdog.StopCleanly();

            return new CoordinatorTickResult
            {
                GovernorEval = Governor.LastEvaluation ?? new GovernorEvaluation { TimestampUtc = nowUtc, TimestampLocal = nowUtc.ToLocalTime(), State = Governor.State },
                FanSafety = LastFanSafety ?? ProfileSafetyFloor.ResolveStatic(Settings.SelectedPowerProfile, Settings.SelectedFanProfile, Settings.FixedFanDuty),
                DesiredState = LastDesiredState ?? new HardwareDesiredState(),
                ReconcileResult = wdRes,
                WatchdogDiedUnexpectedly = true
            };
        }

        if (doResumeResync)
        {
            Governor.ResetTrendBuffersOnResume();
            DynamicFloor.Reset();
            FanLadder.ResetTimersOnResume();
        }

        // 1b. Refresh passive EC baselines while idle with zero owned overrides
        Reconciler.RefreshPassiveBaselinesIfIdle(realEc);

        // 2. Dynamic thermal floor always sees real un-mocked sensors
        FanSafetyResolution fanSafety = DynamicFloor.Evaluate(
            nowUtc,
            realEc,
            realGpu,
            realHwinfo,
            Settings.SelectedPowerProfile,
            Settings.SelectedFanProfile,
            Settings.FixedFanDuty);
        LastFanSafety = fanSafety;

        // 3. Evaluate governor (may use simulated sensor inputs when Sim Input is active)
        GovernorEvaluation govEval = Governor.Evaluate(nowUtc, govEc, govGpu, onAc, govHwinfo);

        // 4. Evaluate staged fan release ladder
        bool ecShowsTurbo229 = realEc.IsAvailable &&
                               realEc.FixedFanStatus == 1 &&
                               realEc.FixedFanSpeed == HardwareDesiredStateResolver.GovernorWarningFanDuty;
        bool extTurboPreExisting = realEc.IsAvailable
            ? (!Reconciler.FixedFanOverrideOwned && ecShowsTurbo229)
            : Reconciler.PreservedExternalTurbo;

        int? activeLadderDuty = FanLadder.Evaluate(
            nowUtc,
            govEval,
            IsGovernorArmed,
            extTurboPreExisting,
            realGpu.PowerWatts,
            Settings.FanReleaseLadder,
            Governor.Config);

        // 5. Resolve single authoritative desired hardware state
        HardwareDesiredState desired = HardwareDesiredStateResolver.Resolve(
            Settings,
            onAc,
            fanSafety,
            govEval,
            IsGovernorArmed,
            ManagePowerPlan,
            extTurboPreExisting,
            activeLadderDuty);
        LastDesiredState = desired;

        // 5b. Fail-closed DMI hardware gate: keep read-only telemetry/governor evaluation running,
        //     but NEVER start the watchdog or invoke Reconciler hardware writes on unverified models.
        if (!HardwareWritesAllowed)
        {
            Watchdog.RecordLoopCompleted(nowUtc);
            return new CoordinatorTickResult
            {
                GovernorEval = govEval,
                FanSafety = fanSafety,
                DesiredState = desired,
                ReconcileResult = new ReconcileResult { AuditNotes = [WriteRefusalReason] },
                ActiveLadderFixedDuty = activeLadderDuty
            };
        }

        // 6. Ensure watchdog is live BEFORE any hardware write (even when Governor Actions are OFF!)
        bool needWd = desired.NeedsWatchdog || Reconciler.HasAnyOwnedOverride;
        string? wdError = null;
        if (needWd)
        {
            if (!Watchdog.EnsureRunningForOverrides(
                    true,
                    Reconciler.BuildOwnershipSnapshot(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps),
                    OriginalPowerPlanGuid,
                    PausedAutoPowerPlanPath,
                    nowUtc,
                    out wdError))
            {
                // Refuse unsafe hardware mutations without watchdog protection
                Watchdog.RecordLoopCompleted(nowUtc);
                return new CoordinatorTickResult
                {
                    GovernorEval = govEval,
                    FanSafety = fanSafety,
                    DesiredState = desired,
                    WatchdogStartError = wdError,
                    ActiveLadderFixedDuty = activeLadderDuty
                };
            }
        }

        // 7. Post-resume re-sync
        ReconcileResult? resumeRes = null;
        if (doResumeResync && (IsGovernorArmed || Reconciler.HasAnyOwnedOverride))
        {
            resumeRes = Reconciler.OnSystemResume(desired, realEc, onAc, Settings.BasePlanName, Settings.AutoReclaimExternalPlan, nowUtc);
        }

        // 8. Reconcile single writer
        ReconcileResult recRes = Reconciler.Reconcile(
            desired,
            realEc,
            onAc,
            Settings.BasePlanName,
            Settings.AutoReclaimExternalPlan,
            gccRunning,
            nowUtc,
            govEval);

        // 9. Update watchdog ownership or stop cleanly if no overrides remain
        if (!desired.NeedsWatchdog && !Reconciler.HasAnyOwnedOverride)
        {
            Watchdog.StopCleanly();
        }
        else if (Watchdog.IsRunning)
        {
            Watchdog.UpdateOwnership(Reconciler.BuildOwnershipSnapshot(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps));
        }

        // 10. Record fresh control-loop completion for 15 s heartbeat stall gating
        Watchdog.RecordLoopCompleted(nowUtc);

        return new CoordinatorTickResult
        {
            GovernorEval = govEval,
            FanSafety = fanSafety,
            DesiredState = desired,
            ReconcileResult = recRes,
            ResumeResult = resumeRes,
            ActiveLadderFixedDuty = activeLadderDuty
        };
    }

    public ReconcileResult ReleaseAllOverrides(bool onAc, bool skipPlanReclaim, DateTime nowUtc)
    {
        IsGovernorArmed = false;
        Governor.UpdateConfig(Governor.Config with { LogOnly = true });
        FanLadder.Reset();

        // Reset runtime session selection back to baseline (never persists over user defaults).
        Settings = (Settings with
        {
            SelectedPowerProfile = PowerProfileId.Performance,
            SelectedFanProfile = FanProfileMode.Normal,
            PerformanceDisableDynamicBoost = false
        }).Sanitize();

        PowerProfileSpec prof = Settings.GetSelectedProfile();
        ReconcileResult res = Reconciler.ReleaseAllOverrides(
            prof.AcCpuCaps,
            prof.BatteryCpuCaps,
            Settings.BasePlanName,
            skipPlanReclaim);

        bool stillNeedWatchdog = Reconciler.HasAnyOwnedOverride;
        Watchdog.EnsureRunningForOverrides(
            stillNeedWatchdog,
            Reconciler.BuildOwnershipSnapshot(prof.AcCpuCaps, prof.BatteryCpuCaps),
            OriginalPowerPlanGuid,
            PausedAutoPowerPlanPath,
            nowUtc,
            out _);

        return res;
    }

    public ReconcileResult ShutdownClean(bool onAc)
    {
        IsGovernorArmed = false;
        Governor.UpdateConfig(Governor.Config with { LogOnly = true });
        FanLadder.Reset();
        PowerProfileSpec prof = Settings.GetSelectedProfile();
        ReconcileResult res = Reconciler.ReleaseAllOverrides(
            prof.AcCpuCaps,
            prof.BatteryCpuCaps,
            Settings.BasePlanName,
            skipPlanReclaim: true);
        Watchdog.StopCleanly();
        return res;
    }

    public void Dispose()
    {
        Reconciler.Dispose();
    }
}
