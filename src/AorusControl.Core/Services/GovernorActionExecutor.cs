using AorusControl.Core.Hardware;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public interface IGovernorHardwareAdapter
{
    FanWriteResult SetFixedFans(int duty);
    FanWriteResult ReleaseFixedFans();
    bool GetActivePlan(out Guid guid, out string name);
    PlanEnsureResult EnsureAndActivateManagedPlan(string basePlanName, string? fallbackOriginalGuid);
    CpuCapApplyResult ApplyFrequencyCaps(Guid planGuid, bool onAc, CpuFreqCapProfile effectiveCaps);
    (CpuCapApplyResult Ac, CpuCapApplyResult Dc) ApplyProfileBothSources(Guid planGuid, CpuFreqCapProfile acProfile, CpuFreqCapProfile dcProfile);
    GpuClockActionResult LockGpuClocks(int minMHz, int maxMHz);
    GpuClockActionResult ResetGpuClocks();
    GpuClockStatus ReadGpuClockStatus();
    void UpdateWatchdogFlags(bool fanOverrideOwned, bool gpuClocksLocked);
    void UpdateWatchdogBaseline(int baselineFixedFanStatus);
}

public sealed class LiveGovernorHardwareAdapter : IGovernorHardwareAdapter
{
    private readonly GigabyteWmiReader _wmiReader;
    private readonly GigabyteWmiWriter _wmiWriter;
    private readonly WindowsPowerController _powerCtrl;
    private readonly string _gpuMarkerPath;
    private readonly Action<bool, bool> _onWatchdogFlagsChanged;
    private readonly Action<int>? _onWatchdogBaselineChanged;

    public LiveGovernorHardwareAdapter(
        GigabyteWmiReader wmiReader,
        GigabyteWmiWriter wmiWriter,
        WindowsPowerController powerCtrl,
        string gpuMarkerPath,
        Action<bool, bool> onWatchdogFlagsChanged,
        Action<int>? onWatchdogBaselineChanged = null)
    {
        _wmiReader = wmiReader;
        _wmiWriter = wmiWriter;
        _powerCtrl = powerCtrl;
        _gpuMarkerPath = gpuMarkerPath;
        _onWatchdogFlagsChanged = onWatchdogFlagsChanged;
        _onWatchdogBaselineChanged = onWatchdogBaselineChanged;
    }

    public FanWriteResult SetFixedFans(int duty) => _wmiWriter.SetFixedFans(duty, _wmiReader);
    public FanWriteResult ReleaseFixedFans() => _wmiWriter.ReleaseFixedFans(_wmiReader);
    public bool GetActivePlan(out Guid guid, out string name) => _powerCtrl.GetActivePlan(out guid, out name);

    public PlanEnsureResult EnsureAndActivateManagedPlan(string basePlanName, string? fallbackOriginalGuid) =>
        _powerCtrl.EnsureAndActivateAorusPlan(basePlanName, forceReclone: false, fallbackOriginalGuid: fallbackOriginalGuid);

    public CpuCapApplyResult ApplyFrequencyCaps(Guid planGuid, bool onAc, CpuFreqCapProfile effectiveCaps) =>
        _powerCtrl.ApplyFrequencyCaps(planGuid, onAc, effectiveCaps);

    public (CpuCapApplyResult Ac, CpuCapApplyResult Dc) ApplyProfileBothSources(Guid planGuid, CpuFreqCapProfile acProfile, CpuFreqCapProfile dcProfile) =>
        _powerCtrl.ApplyProfileBothSources(planGuid, acProfile, dcProfile);

    public GpuClockActionResult LockGpuClocks(int minMHz, int maxMHz) =>
        GpuClockController.LockGpuClocks(minMHz, maxMHz, _gpuMarkerPath);

    public GpuClockActionResult ResetGpuClocks() =>
        GpuClockController.ResetGpuClocks(_gpuMarkerPath);

    public GpuClockStatus ReadGpuClockStatus() =>
        GpuClockController.ReadClockStatus(includePerfQuery: false);

    public void UpdateWatchdogFlags(bool fanOverrideOwned, bool gpuClocksLocked) =>
        _onWatchdogFlagsChanged(fanOverrideOwned, gpuClocksLocked);

    public void UpdateWatchdogBaseline(int baselineFixedFanStatus) =>
        _onWatchdogBaselineChanged?.Invoke(baselineFixedFanStatus);
}

public sealed record GovernorExecutionResult
{
    public bool ActionsAttempted { get; init; }
    public bool NotificationRequired { get; init; }
    public bool IsCriticalAlert { get; init; }
    public string NotificationTitle { get; init; } = string.Empty;
    public string NotificationMessage { get; init; } = string.Empty;
    public IReadOnlyList<string> AuditNotes { get; init; } = [];
    public string? ExternalFanWarning { get; init; }
    public string? CpuClampWarning { get; init; }
    public string? GpuLockWarning { get; init; }
}

/// <summary>
/// Executes real hardware overrides for Stage 5 Governor actions (Warning fixed max fans,
/// Clamp stateless CPU frequency caps + NVIDIA GPU clock lock), verifies every read-back
/// and active power plan, detects external fan-state drift, and guarantees failsafe release.
/// </summary>
public sealed class GovernorActionExecutor
{
    private const int FanMaxDuty = GigabyteWmiWriter.MaxOverrideFanDuty; // 229
    private static readonly TimeSpan FanReassertCooldown = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RetryCooldown = TimeSpan.FromSeconds(5);

    private readonly IGovernorHardwareAdapter _adapter;
    private DateTime _lastFanReassertUtc = DateTime.MinValue;
    private DateTime _lastFanRetryUtc = DateTime.MinValue;
    private DateTime _lastGpuRetryUtc = DateTime.MinValue;
    private DateTime _lastCpuRetryUtc = DateTime.MinValue;
    private int? _lastObservedFixedFanStatus;

    public bool IsArmed { get; private set; }
    public bool FanOverrideOwned { get; private set; }
    public bool FanVerified { get; private set; }
    public bool PreservedExternalTurbo { get; private set; }
    public bool CpuClampApplied { get; private set; }
    public bool GpuLockApplied { get; private set; }
    public bool GpuLockVerified { get; private set; }
    public Guid ManagedPlanGuid { get; private set; }
    public Guid OriginalPlanGuid { get; private set; }
    public CpuFreqCapProfile? AppliedCpuCaps { get; private set; }
    public int? AppliedGpuMaxMHz { get; private set; }
    public int ConsecutiveFanDriftCount { get; private set; }
    public string? LastExternalFanWarning { get; private set; }

    public GovernorActionExecutor(IGovernorHardwareAdapter adapter)
    {
        _adapter = adapter;
    }

    public string ActiveOverridesSummary
    {
        get
        {
            if (!IsArmed)
                return "None (Log-Only)";

            var parts = new List<string>();
            if (FanOverrideOwned) parts.Add("Fans 229/229");
            else if (PreservedExternalTurbo) parts.Add("Fans Ext-Turbo(229)");

            if (CpuClampApplied && AppliedCpuCaps != null)
                parts.Add($"CPU E{AppliedCpuCaps.ProcFreqMaxMHz}/P{AppliedCpuCaps.ProcFreqMax1MHz}");

            if (GpuLockApplied && AppliedGpuMaxMHz.HasValue)
                parts.Add($"GPU 210..{AppliedGpuMaxMHz.Value}");

            return parts.Count > 0 ? string.Join(" | ", parts) : "None";
        }
    }

    public void Arm(Guid managedPlanGuid, Guid originalPlanGuid, EcTelemetry realEc)
    {
        IsArmed = true;
        ManagedPlanGuid = managedPlanGuid;
        OriginalPlanGuid = originalPlanGuid;
        FanOverrideOwned = false;
        FanVerified = false;
        PreservedExternalTurbo = false;
        CpuClampApplied = false;
        GpuLockApplied = false;
        GpuLockVerified = false;
        AppliedCpuCaps = null;
        AppliedGpuMaxMHz = null;
        ConsecutiveFanDriftCount = 0;
        LastExternalFanWarning = null;
        _lastFanReassertUtc = DateTime.MinValue;
        _lastFanRetryUtc = DateTime.MinValue;
        _lastGpuRetryUtc = DateTime.MinValue;
        _lastCpuRetryUtc = DateTime.MinValue;
        _lastObservedFixedFanStatus = realEc.FixedFanStatus;
        _adapter.UpdateWatchdogBaseline(realEc.FixedFanStatus ?? 0);
        _adapter.UpdateWatchdogFlags(false, false);
    }

    public GovernorExecutionResult Disarm(bool onAc, CpuCapConfig cpuCfg, bool skipPlanReclaim = false)
    {
        var notes = new List<string>();
        bool hadOverrides = FanOverrideOwned || CpuClampApplied || GpuLockApplied;

        ReleaseAllActiveOverrides(onAc, cpuCfg, notes, skipPlanReclaim);
        IsArmed = false;
        if (PreservedExternalTurbo)
            _adapter.UpdateWatchdogBaseline(0);
        PreservedExternalTurbo = false;
        ConsecutiveFanDriftCount = 0;
        LastExternalFanWarning = null;
        _adapter.UpdateWatchdogFlags(false, false);

        return new GovernorExecutionResult
        {
            ActionsAttempted = hadOverrides,
            NotificationRequired = hadOverrides,
            IsCriticalAlert = false,
            NotificationTitle = "Governor Disarmed (Log-Only)",
            NotificationMessage = hadOverrides
                ? "Governor actions disarmed; all hardware overrides released."
                : "Governor actions disarmed.",
            AuditNotes = notes
        };
    }

    public GovernorExecutionResult OnWatchdogDiedUnexpectedly(bool onAc, CpuCapConfig cpuCfg)
    {
        var notes = new List<string> { "CRITICAL: aorus-watchdog.exe exited unexpectedly while Governor Actions were armed." };
        ReleaseAllActiveOverrides(onAc, cpuCfg, notes, skipPlanReclaim: true);
        IsArmed = false;
        PreservedExternalTurbo = false;
        ConsecutiveFanDriftCount = 0;
        LastExternalFanWarning = null;
        _adapter.UpdateWatchdogFlags(false, false);

        return new GovernorExecutionResult
        {
            ActionsAttempted = true,
            NotificationRequired = true,
            IsCriticalAlert = true,
            NotificationTitle = "Watchdog Died — Failsafe Restore",
            NotificationMessage = "External safety watchdog exited unexpectedly; fans/CPU/GPU restored and Governor Actions disarmed to Log-Only.",
            AuditNotes = notes
        };
    }

    public GovernorExecutionResult Execute(
        GovernorEvaluation eval,
        EcTelemetry realEc,
        bool onAc,
        CpuCapConfig cpuCfg,
        int gpuClampMaxMHz,
        bool gccRunning,
        DateTime nowUtc)
    {
        var notes = new List<string>();
        string? extFanWarn = CheckExternalFanDrift(eval.State, realEc, gccRunning, nowUtc, notes);

        if (!IsArmed)
        {
            return new GovernorExecutionResult
            {
                ActionsAttempted = false,
                AuditNotes = notes,
                ExternalFanWarning = extFanWarn
            };
        }

        string? cpuWarn = null;
        string? gpuWarn = null;
        bool attempted = notes.Count > 0;
        bool notify = false;
        bool critical = false;
        string notifyTitle = string.Empty;
        string notifyMsg = string.Empty;

        switch (eval.State)
        {
            case GovernorState.SensorFault:
            {
                bool hadOverrides = FanOverrideOwned || CpuClampApplied || GpuLockApplied;
                ReleaseAllActiveOverrides(onAc, cpuCfg, notes);
                if (PreservedExternalTurbo)
                {
                    _adapter.UpdateWatchdogBaseline(0);
                    PreservedExternalTurbo = false;
                }
                attempted |= hadOverrides;
                if (eval.StateChanged || hadOverrides)
                {
                    notify = true;
                    critical = true;
                    notifyTitle = "Governor SensorFault — Overrides Released";
                    notifyMsg = $"{eval.Reason} Overrides released back to firmware/profile.";
                }
                break;
            }

            case GovernorState.Normal:
            {
                bool releasedAny = false;
                if (GpuLockApplied)
                {
                    ReleaseGpuLock(notes);
                    releasedAny = true;
                    attempted = true;
                }
                if (CpuClampApplied)
                {
                    ApplyCpuCapsInternal(onAc, cpuCfg, clampActive: false, nowUtc, notes, out cpuWarn);
                    releasedAny = true;
                    attempted = true;
                }
                if (FanOverrideOwned)
                {
                    ReleaseFansInternal(notes);
                    releasedAny = true;
                    attempted = true;
                }
                if (PreservedExternalTurbo)
                {
                    _adapter.UpdateWatchdogBaseline(0);
                    PreservedExternalTurbo = false;
                }

                if (eval.StateChanged && releasedAny)
                {
                    notify = true;
                    notifyTitle = "Governor Released -> Normal";
                    notifyMsg = $"Temps cooled ({eval.Reason}); fans, CPU caps, and GPU clocks restored.";
                }
                break;
            }

            case GovernorState.Warning:
            {
                bool didAction = EnsureWarningFans(realEc, nowUtc, notes);
                if (GpuLockApplied)
                {
                    ReleaseGpuLock(notes);
                    didAction = true;
                }
                if (CpuClampApplied)
                {
                    ApplyCpuCapsInternal(onAc, cpuCfg, clampActive: false, nowUtc, notes, out cpuWarn);
                    didAction = true;
                }
                attempted |= didAction;

                if (eval.StateChanged)
                {
                    notify = true;
                    notifyTitle = eval.PreviousState == GovernorState.Clamp
                        ? "Governor Step-Down -> Warning"
                        : "Governor Warning — Fans Maxed";
                    notifyMsg = eval.PreviousState == GovernorState.Clamp
                        ? $"Released CPU/GPU clamps; holding fans at 229/229 ({eval.Reason})."
                        : $"Warning ({eval.Reason}); {ActiveOverridesSummary}.";
                }
                break;
            }

            case GovernorState.Clamp:
            {
                bool didAction = EnsureWarningFans(realEc, nowUtc, notes);
                CpuFreqCapProfile desiredEff = WindowsPowerController.ComputeEffectiveCaps(cpuCfg, onAc, governorClampActive: true);
                bool planMismatch = CpuClampApplied && ManagedPlanGuid != Guid.Empty
                    && (!_adapter.GetActivePlan(out Guid activeGuid, out _) || activeGuid != ManagedPlanGuid);
                if (!CpuClampApplied || AppliedCpuCaps != desiredEff || planMismatch)
                {
                    ApplyCpuCapsInternal(onAc, cpuCfg, clampActive: true, nowUtc, notes, out cpuWarn);
                    didAction = true;
                }
                int safeGpuMax = GpuClockController.SanitizeGovernorClampMaxMHz(gpuClampMaxMHz);
                if (!GpuLockApplied || AppliedGpuMaxMHz != safeGpuMax)
                {
                    ApplyGpuLockInternal(gpuClampMaxMHz, nowUtc, notes, out gpuWarn);
                    didAction = true;
                }
                attempted |= didAction;

                if (eval.StateChanged)
                {
                    notify = true;
                    critical = true;
                    notifyTitle = "Governor CLAMP Active";
                    notifyMsg = $"Clamped ({eval.Reason}); active: {ActiveOverridesSummary}.";
                }
                break;
            }
        }

        if (!string.IsNullOrEmpty(extFanWarn) && !notify)
        {
            notify = true;
            notifyTitle = "External Fan Override Drift";
            notifyMsg = extFanWarn;
        }
        else if ((!string.IsNullOrEmpty(cpuWarn) || !string.IsNullOrEmpty(gpuWarn)) && !notify)
        {
            notify = true;
            critical = true;
            notifyTitle = "Governor Clamp Verification Issue";
            notifyMsg = cpuWarn ?? gpuWarn ?? string.Empty;
        }

        return new GovernorExecutionResult
        {
            ActionsAttempted = attempted,
            NotificationRequired = notify,
            IsCriticalAlert = critical,
            NotificationTitle = notifyTitle,
            NotificationMessage = notifyMsg,
            AuditNotes = notes,
            ExternalFanWarning = extFanWarn,
            CpuClampWarning = cpuWarn,
            GpuLockWarning = gpuWarn
        };
    }

    public GovernorExecutionResult OnPowerSourceChanged(bool onAc, CpuCapConfig cpuCfg, GovernorState currentState)
    {
        if (!IsArmed || ManagedPlanGuid == Guid.Empty)
            return new GovernorExecutionResult();

        var notes = new List<string>();
        bool clampActive = currentState == GovernorState.Clamp;
        ApplyCpuCapsInternal(onAc, cpuCfg, clampActive, DateTime.UtcNow, notes, out string? cpuWarn);
        return new GovernorExecutionResult
        {
            ActionsAttempted = true,
            NotificationRequired = !string.IsNullOrEmpty(cpuWarn),
            IsCriticalAlert = !string.IsNullOrEmpty(cpuWarn),
            NotificationTitle = "CPU Cap Power-Source Sync",
            NotificationMessage = cpuWarn ?? string.Empty,
            AuditNotes = notes,
            CpuClampWarning = cpuWarn
        };
    }

    public GovernorExecutionResult OnSystemResume(
        bool onAc,
        CpuCapConfig cpuCfg,
        int gpuClampMaxMHz,
        EcTelemetry realEc,
        GovernorState currentState)
    {
        if (!IsArmed)
            return new GovernorExecutionResult();

        DateTime nowUtc = DateTime.UtcNow;
        var notes = new List<string> { $"Post-resume re-sync for governor state={currentState}" };
        string? cpuWarn = null;
        string? gpuWarn = null;

        if (currentState is GovernorState.Warning or GovernorState.Clamp && FanOverrideOwned)
        {
            if (!realEc.IsAvailable || realEc.FixedFanStatus != 1 || realEc.FixedFanSpeed != FanMaxDuty)
            {
                FanWriteResult res = _adapter.SetFixedFans(FanMaxDuty);
                notes.Add($"Resume fan re-assert: {res.Message}");
                FanVerified = res.Success && res.Verified;
            }
        }

        bool clampActive = currentState == GovernorState.Clamp;
        ApplyCpuCapsInternal(onAc, cpuCfg, clampActive, nowUtc, notes, out cpuWarn);

        if (clampActive)
        {
            int safeMax = GpuClockController.SanitizeGovernorClampMaxMHz(gpuClampMaxMHz);
            GpuClockStatus st = _adapter.ReadGpuClockStatus();
            if (!st.Success || !st.CurrentSmMHz.HasValue || st.CurrentSmMHz.Value > safeMax + 45 || GpuLockApplied)
            {
                ApplyGpuLockInternal(gpuClampMaxMHz, nowUtc, notes, out gpuWarn, forceReapply: true);
            }
            else
            {
                notes.Add("Resume GPU lock check: lock still active.");
            }
        }

        return new GovernorExecutionResult
        {
            ActionsAttempted = true,
            NotificationRequired = !string.IsNullOrEmpty(cpuWarn) || !string.IsNullOrEmpty(gpuWarn),
            IsCriticalAlert = !string.IsNullOrEmpty(cpuWarn) || !string.IsNullOrEmpty(gpuWarn),
            NotificationTitle = "Post-Resume Override Sync",
            NotificationMessage = cpuWarn ?? gpuWarn ?? string.Empty,
            AuditNotes = notes,
            CpuClampWarning = cpuWarn,
            GpuLockWarning = gpuWarn
        };
    }

    private string? CheckExternalFanDrift(
        GovernorState state,
        EcTelemetry realEc,
        bool gccRunning,
        DateTime nowUtc,
        List<string> notes)
    {
        if (!realEc.IsAvailable)
            return null;

        string? warning = null;
        if (IsArmed && FanOverrideOwned && state is GovernorState.Warning or GovernorState.Clamp)
        {
            bool drifted = realEc.FixedFanStatus != 1 || realEc.FixedFanSpeed != FanMaxDuty;
            if (drifted)
            {
                ConsecutiveFanDriftCount++;
                string srcHint = gccRunning ? "GCC/external controller" : "external software/EC";
                warning = $"Fan override altered externally by {srcHint} (Fixed={realEc.FixedFanStatus}, Speed={realEc.FixedFanSpeed}); re-asserting 229/229"
                          + (ConsecutiveFanDriftCount >= 3 ? $" [repeated {ConsecutiveFanDriftCount}x]" : "");
                LastExternalFanWarning = warning;

                if ((nowUtc - _lastFanReassertUtc) >= FanReassertCooldown)
                {
                    _lastFanReassertUtc = nowUtc;
                    FanWriteResult res = _adapter.SetFixedFans(FanMaxDuty);
                    notes.Add($"EXTERNAL FAN DRIFT ({ConsecutiveFanDriftCount}): observed Fixed={realEc.FixedFanStatus}, Speed={realEc.FixedFanSpeed} -> re-asserted 229: {res.Message}");
                }
            }
            else
            {
                ConsecutiveFanDriftCount = 0;
                LastExternalFanWarning = null;
            }
        }
        else if (_lastObservedFixedFanStatus.HasValue && realEc.FixedFanStatus.HasValue && realEc.FixedFanStatus != _lastObservedFixedFanStatus)
        {
            notes.Add($"EC fan state changed externally: FixedFanStatus {_lastObservedFixedFanStatus} -> {realEc.FixedFanStatus} (Speed={realEc.FixedFanSpeed}, Mode={realEc.InferredFanMode})");
        }

        _lastObservedFixedFanStatus = realEc.FixedFanStatus;
        return warning;
    }

    private bool EnsureWarningFans(EcTelemetry realEc, DateTime nowUtc, List<string> notes)
    {
        if (FanOverrideOwned)
            return false;

        if (realEc.IsAvailable && realEc.FixedFanStatus == 1 && realEc.FixedFanSpeed == FanMaxDuty)
        {
            if (!PreservedExternalTurbo)
            {
                PreservedExternalTurbo = true;
                _adapter.UpdateWatchdogBaseline(1);
                notes.Add("Warning fans: existing FixedFan=1 Speed=229 (Turbo) already active; preserving external baseline without claiming fan ownership.");
            }
            return false;
        }

        if (PreservedExternalTurbo)
        {
            PreservedExternalTurbo = false;
            _adapter.UpdateWatchdogBaseline(0);
        }

        if ((nowUtc - _lastFanRetryUtc) < RetryCooldown)
            return false;
        _lastFanRetryUtc = nowUtc;

        _adapter.UpdateWatchdogFlags(fanOverrideOwned: true, gpuClocksLocked: GpuLockApplied);
        FanWriteResult res = _adapter.SetFixedFans(FanMaxDuty);
        notes.Add($"Warning fans: {res.Message}");
        if (res.Success)
        {
            FanOverrideOwned = true;
            FanVerified = res.Verified;
            _lastFanReassertUtc = nowUtc;
            _lastObservedFixedFanStatus = 1;
            if (!res.Verified)
                notes.Add("Warning fans: write succeeded, read-back unverified (ownership retained for safety cleanup).");
        }
        else
        {
            FanOverrideOwned = false;
            FanVerified = false;
            _adapter.UpdateWatchdogFlags(fanOverrideOwned: false, gpuClocksLocked: GpuLockApplied);
        }
        return true;
    }

    private void ReleaseFansInternal(List<string> notes)
    {
        if (!FanOverrideOwned)
            return;

        FanWriteResult res = _adapter.ReleaseFixedFans();
        notes.Add($"Release fans: {res.Message}");
        FanOverrideOwned = false;
        FanVerified = false;
        ConsecutiveFanDriftCount = 0;
        LastExternalFanWarning = null;
        _lastObservedFixedFanStatus = res.FixedFanStatus ?? 0;
        _adapter.UpdateWatchdogFlags(FanOverrideOwned, GpuLockApplied);
    }

    private void ApplyCpuCapsInternal(
        bool onAc,
        CpuCapConfig cpuCfg,
        bool clampActive,
        DateTime nowUtc,
        List<string> notes,
        out string? warning,
        bool skipPlanReclaim = false)
    {
        warning = null;
        if (!clampActive)
        {
            if (skipPlanReclaim)
            {
                if (ManagedPlanGuid == Guid.Empty ||
                    !_adapter.GetActivePlan(out Guid ag, out _) ||
                    ag != ManagedPlanGuid)
                {
                    CpuClampApplied = false;
                    AppliedCpuCaps = null;
                    notes.Add("CPU caps (TEARDOWN): skipped reclaiming managed plan because original scheme is already active.");
                    return;
                }
            }
            else if (ManagedPlanGuid == Guid.Empty ||
                     !_adapter.GetActivePlan(out Guid activeGuid, out _) ||
                     activeGuid != ManagedPlanGuid)
            {
                PlanEnsureResult ensure = _adapter.EnsureAndActivateManagedPlan(
                    cpuCfg.BasePlanName,
                    OriginalPlanGuid != Guid.Empty ? OriginalPlanGuid.ToString() : null);
                if (!ensure.Success || ensure.ManagedPlanGuid == Guid.Empty)
                {
                    CpuClampApplied = false;
                    AppliedCpuCaps = null;
                    warning = $"Cannot restore CPU caps: '{WindowsPowerController.ManagedPlanName}' plan not active ({ensure.Message})";
                    notes.Add($"CPU cap restore FAILED: {warning}");
                    return;
                }
                ManagedPlanGuid = ensure.ManagedPlanGuid;
            }

            CpuFreqCapProfile acProf = WindowsPowerController.ComputeEffectiveCaps(cpuCfg, onAc: true, governorClampActive: false);
            CpuFreqCapProfile dcProf = WindowsPowerController.ComputeEffectiveCaps(cpuCfg, onAc: false, governorClampActive: false);
            var (acRes, dcRes) = _adapter.ApplyProfileBothSources(ManagedPlanGuid, acProf, dcProf);
            notes.Add($"CPU caps (PROFILE AC+DC): AC={acRes.Message} | DC={dcRes.Message}");
            CpuClampApplied = false;
            AppliedCpuCaps = null;
            if (!(acRes.Success && acRes.Verified && dcRes.Success && dcRes.Verified))
                warning = $"CPU profile restore verification incomplete: AC={acRes.Message} | DC={dcRes.Message}";
            return;
        }

        if (!CpuClampApplied && (nowUtc - _lastCpuRetryUtc) < TimeSpan.FromSeconds(2))
            return;
        _lastCpuRetryUtc = nowUtc;

        if (ManagedPlanGuid == Guid.Empty ||
            !_adapter.GetActivePlan(out Guid curActiveGuid, out _) ||
            curActiveGuid != ManagedPlanGuid)
        {
            PlanEnsureResult ensure = _adapter.EnsureAndActivateManagedPlan(
                cpuCfg.BasePlanName,
                OriginalPlanGuid != Guid.Empty ? OriginalPlanGuid.ToString() : null);

            if (!ensure.Success || ensure.ManagedPlanGuid == Guid.Empty)
            {
                CpuClampApplied = false;
                AppliedCpuCaps = null;
                warning = $"Cannot apply CPU caps: '{WindowsPowerController.ManagedPlanName}' plan not active ({ensure.Message})";
                notes.Add($"CPU cap FAILED: {warning}");
                return;
            }

            ManagedPlanGuid = ensure.ManagedPlanGuid;
            notes.Add($"Reclaimed active '{WindowsPowerController.ManagedPlanName}' plan ({ManagedPlanGuid}) prior to cap write.");
        }

        CpuFreqCapProfile eff = WindowsPowerController.ComputeEffectiveCaps(cpuCfg, onAc, governorClampActive: true);
        CpuCapApplyResult res = _adapter.ApplyFrequencyCaps(ManagedPlanGuid, onAc, eff);
        notes.Add($"CPU caps (CLAMP): {res.Message}");

        if (res.Success && res.Verified)
        {
            CpuClampApplied = true;
            AppliedCpuCaps = new CpuFreqCapProfile(res.RequestedFreqMaxMHz, res.RequestedFreqMax1MHz);
        }
        else
        {
            CpuClampApplied = false;
            AppliedCpuCaps = null;
            warning = $"CPU clamp NOT applied (plan/read-back verification failed): {res.Message}";
        }
    }

    private void ApplyGpuLockInternal(int requestedMaxMHz, DateTime nowUtc, List<string> notes, out string? warning, bool forceReapply = false)
    {
        warning = null;
        int safeMax = GpuClockController.SanitizeGovernorClampMaxMHz(requestedMaxMHz);
        if (!forceReapply && !GpuLockApplied && (nowUtc - _lastGpuRetryUtc) < RetryCooldown)
            return;
        _lastGpuRetryUtc = nowUtc;

        _adapter.UpdateWatchdogFlags(FanOverrideOwned, gpuClocksLocked: true);

        GpuClockActionResult res = _adapter.LockGpuClocks(GpuClockController.MinSupportedClockMHz, safeMax);
        notes.Add($"GPU clamp lock: {res.Message}");
        if (res.Success)
        {
            GpuLockApplied = true;
            GpuLockVerified = res.Verified;
            AppliedGpuMaxMHz = safeMax;
            if (!res.Verified)
                warning = $"GPU clock lock write succeeded, read-back unverified (ownership retained): {res.Message}";
        }
        else
        {
            GpuLockApplied = false;
            GpuLockVerified = false;
            AppliedGpuMaxMHz = null;
            _adapter.UpdateWatchdogFlags(FanOverrideOwned, gpuClocksLocked: false);
            warning = $"GPU clock lock failed: {res.Message}";
        }
    }

    private void ReleaseGpuLock(List<string> notes)
    {
        GpuClockActionResult res = _adapter.ResetGpuClocks();
        notes.Add($"GPU clamp reset: {res.Message}");
        GpuLockApplied = false;
        GpuLockVerified = false;
        AppliedGpuMaxMHz = null;
        _adapter.UpdateWatchdogFlags(FanOverrideOwned, gpuClocksLocked: false);
    }

    private void ReleaseAllActiveOverrides(bool onAc, CpuCapConfig cpuCfg, List<string> notes, bool skipPlanReclaim = false)
    {
        if (GpuLockApplied)
            ReleaseGpuLock(notes);

        if (CpuClampApplied)
            ApplyCpuCapsInternal(onAc, cpuCfg, clampActive: false, DateTime.UtcNow, notes, out _, skipPlanReclaim);

        if (FanOverrideOwned)
            ReleaseFansInternal(notes);
    }
}
