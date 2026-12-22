using AorusControl.Core.Hardware;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public sealed record WatchdogOwnershipSnapshot(
    int BaselineFixedFanStatus,
    int BaselineAutoFanStatus,
    int BaselineStepFanStatus,
    int BaselineNvThermalTarget,
    int BaselineDynamicBoostStatus,
    bool FixedFanOverrideOwned,
    bool AutoFanOverrideOwned,
    bool StepFanOverrideOwned,
    bool NvThermalTargetOverrideOwned,
    bool DynamicBoostOverrideOwned,
    bool GpuClocksLocked,
    string? ManagedPlanGuid = null,
    bool CpuClampActive = false,
    CpuFreqCapProfile? NormalAcCaps = null,
    CpuFreqCapProfile? NormalDcCaps = null);

public interface IReconcilerHardwareAdapter
{
    FanWriteResult SetFixedFans(int duty);
    FanWriteResult ReleaseFixedFans();
    EcFlagWriteResult SetAutoFanStatus(bool enable);
    EcFlagWriteResult RestoreAutoFanToBaseline(byte baseline);
    EcFlagWriteResult SetStepFanStatus(bool enable);
    EcFlagWriteResult RestoreStepFanToBaseline(byte baseline);
    EcFlagWriteResult SetNvThermalTarget(byte value);
    EcFlagWriteResult RestoreNvThermalTargetToBaseline(byte baseline);
    /// <summary>
    /// Sets Dynamic Boost OFF (true -> setter 0, expected getter 1) or ON (false -> setter 1, expected getter 0).
    /// </summary>
    EcFlagWriteResult SetDynamicBoostOff(bool disable);
    /// <summary>
    /// Inverted getter-as-source-of-truth restore back to recorded baseline getter value.
    /// </summary>
    EcFlagWriteResult RestoreDynamicBoostToBaseline(byte baselineGetterValue);

    bool GetActivePlan(out Guid guid, out string name);
    PlanEnsureResult EnsureAndActivateManagedPlan(string basePlanName, string? fallbackOriginalGuid);
    PlanEnsureResult RecloneManagedPlan(string basePlanName, string? fallbackOriginalGuid);
    bool RestoreOriginalPlan(Guid originalPlanGuid, out string message);
    CpuCapApplyResult ApplyFrequencyCaps(Guid planGuid, bool onAc, CpuFreqCapProfile effectiveCaps);
    (CpuCapApplyResult Ac, CpuCapApplyResult Dc) ApplyProfileBothSources(Guid planGuid, CpuFreqCapProfile acProfile, CpuFreqCapProfile dcProfile);

    ChargeWriteResult SetBatteryChargeLimit(int? stopPercent);

    GpuClockActionResult LockGpuClocks(int minMHz, int maxMHz);
    GpuClockActionResult ResetGpuClocks();
    GpuClockStatus ReadGpuClockStatus();

    void SyncWatchdogState(WatchdogOwnershipSnapshot ownership);
}

public sealed class LiveReconcilerHardwareAdapter : IReconcilerHardwareAdapter
{
    private readonly GigabyteWmiReader _wmiReader;
    private readonly GigabyteWmiWriter _wmiWriter;
    private readonly WindowsPowerController _powerCtrl;
    private readonly string _gpuMarkerPath;
    private readonly Action<WatchdogOwnershipSnapshot> _onWatchdogSync;
    private readonly Action<string>? _afterWriteBeforeReadbackHook;

    public LiveReconcilerHardwareAdapter(
        GigabyteWmiReader wmiReader,
        GigabyteWmiWriter wmiWriter,
        WindowsPowerController powerCtrl,
        string gpuMarkerPath,
        Action<WatchdogOwnershipSnapshot> onWatchdogSync,
        Action<string>? afterWriteBeforeReadbackHook = null)
    {
        _wmiReader = wmiReader;
        _wmiWriter = wmiWriter;
        _powerCtrl = powerCtrl;
        _gpuMarkerPath = gpuMarkerPath;
        _onWatchdogSync = onWatchdogSync;
        _afterWriteBeforeReadbackHook = afterWriteBeforeReadbackHook;
    }

    public FanWriteResult SetFixedFans(int duty) => _wmiWriter.SetFixedFans(duty, _wmiReader, _afterWriteBeforeReadbackHook);
    public FanWriteResult ReleaseFixedFans() => _wmiWriter.ReleaseFixedFans(_wmiReader);
    public EcFlagWriteResult SetAutoFanStatus(bool enable) => _wmiWriter.SetAutoFanStatus(enable, _wmiReader);
    public EcFlagWriteResult RestoreAutoFanToBaseline(byte baseline) => _wmiWriter.RestoreAutoFanToBaseline(baseline, _wmiReader);
    public EcFlagWriteResult SetStepFanStatus(bool enable) => _wmiWriter.SetStepFanStatus(enable, _wmiReader);
    public EcFlagWriteResult RestoreStepFanToBaseline(byte baseline) => _wmiWriter.RestoreStepFanToBaseline(baseline, _wmiReader);
    public EcFlagWriteResult SetNvThermalTarget(byte value) => _wmiWriter.SetNvThermalTarget(value, _wmiReader);
    public EcFlagWriteResult RestoreNvThermalTargetToBaseline(byte baseline) => _wmiWriter.RestoreNvThermalTargetToBaseline(baseline, _wmiReader);
    public EcFlagWriteResult SetDynamicBoostOff(bool disable) => _wmiWriter.SetDynamicBoostStatus(disable ? (byte)0 : (byte)1, _wmiReader);
    public EcFlagWriteResult RestoreDynamicBoostToBaseline(byte baselineGetterValue) => _wmiWriter.RestoreDynamicBoostToBaseline(baselineGetterValue, _wmiReader);

    public bool GetActivePlan(out Guid guid, out string name) => _powerCtrl.GetActivePlan(out guid, out name);
    public PlanEnsureResult EnsureAndActivateManagedPlan(string basePlanName, string? fallbackOriginalGuid) =>
        _powerCtrl.EnsureAndActivateAorusPlan(basePlanName, forceReclone: false, fallbackOriginalGuid: fallbackOriginalGuid);
    public PlanEnsureResult RecloneManagedPlan(string basePlanName, string? fallbackOriginalGuid) =>
        _powerCtrl.EnsureAndActivateAorusPlan(basePlanName, forceReclone: true, fallbackOriginalGuid: fallbackOriginalGuid);
    public bool RestoreOriginalPlan(Guid originalPlanGuid, out string message) =>
        WindowsPowerController.RestorePlan(originalPlanGuid, out message);
    public CpuCapApplyResult ApplyFrequencyCaps(Guid planGuid, bool onAc, CpuFreqCapProfile effectiveCaps) =>
        _powerCtrl.ApplyFrequencyCaps(planGuid, onAc, effectiveCaps);
    public (CpuCapApplyResult Ac, CpuCapApplyResult Dc) ApplyProfileBothSources(Guid planGuid, CpuFreqCapProfile acProfile, CpuFreqCapProfile dcProfile) =>
        _powerCtrl.ApplyProfileBothSources(planGuid, acProfile, dcProfile);

    public ChargeWriteResult SetBatteryChargeLimit(int? stopPercent) =>
        stopPercent.HasValue
            ? _wmiWriter.SetChargeLimit(stopPercent.Value, _wmiReader)
            : _wmiWriter.SetFullCapacity(_wmiReader);

    public GpuClockActionResult LockGpuClocks(int minMHz, int maxMHz) => GpuClockController.LockGpuClocks(minMHz, maxMHz, _gpuMarkerPath);
    public GpuClockActionResult ResetGpuClocks() => GpuClockController.ResetGpuClocks(_gpuMarkerPath);
    public GpuClockStatus ReadGpuClockStatus() => GpuClockController.ReadClockStatus(includePerfQuery: false);

    public void SyncWatchdogState(WatchdogOwnershipSnapshot ownership) => _onWatchdogSync(ownership);
}

public sealed record ReconcileResult
{
    public bool ActionsAttempted { get; init; }
    public bool NotificationRequired { get; init; }
    public bool IsCriticalAlert { get; init; }
    public string NotificationTitle { get; init; } = string.Empty;
    public string NotificationMessage { get; init; } = string.Empty;
    public IReadOnlyList<string> AuditNotes { get; init; } = [];
    public string? ExternalFanWarning { get; init; }
    public string? CpuCapWarning { get; init; }
    public string? GpuLockWarning { get; init; }
    public string? DynamicBoostWarning { get; init; }
}

/// <summary>
/// Single serialized hardware writer for Stage 6c-3. Reconciles an authoritative
/// HardwareDesiredState against current EC/CPU/GPU state using a cross-process mutex,
/// write-ahead watchdog ownership flags, Turbo preservation, external fan drift re-assert,
/// stateless AC/DC caps, inverted Dynamic Boost restore, and safe-order failsafe release.
/// </summary>
public sealed class HardwareReconciler : IDisposable
{
    public const string DefaultEcMutexName = EcWriteMutex.DefaultGlobalMutexName;
    private const int MutexTimeoutMs = EcWriteMutex.DefaultWriterWaitMs;
    private static readonly TimeSpan FanReassertCooldown = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan SelfFanSettleGrace = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RetryCooldown = TimeSpan.FromSeconds(5);

    private readonly IReconcilerHardwareAdapter _adapter;
    private readonly SemaphoreSlim _inProcLock = new(1, 1);
    private readonly EcWriteMutex? _ecMutex;
    private readonly Action<string>? _mutexLog;
    private readonly Action<string>? _beforeFirstHardwareWriteHook;
    private bool _disposed;

    private bool _baselinesCaptured;
    private DateTime _lastFanReassertUtc = DateTime.MinValue;
    private DateTime _lastSelfFanWriteUtc = DateTime.MinValue;
    private DateTime _lastFanRetryUtc = DateTime.MinValue;
    private DateTime _lastGpuRetryUtc = DateTime.MinValue;
    private DateTime _lastCpuRetryUtc = DateTime.MinValue;
    private DateTime _lastDynRetryUtc = DateTime.MinValue;
    private int? _lastObservedFixedFanStatus;
    private int? _previousAppliedFixedFanDuty;

    public int BaselineFixedFanStatus { get; private set; }
    public int BaselineAutoFanStatus { get; private set; }
    public int BaselineStepFanStatus { get; private set; }
    public int BaselineNvThermalTarget { get; private set; }
    public int BaselineDynamicBoostStatus { get; private set; }

    public bool FixedFanOverrideOwned { get; private set; }
    public bool AutoFanOverrideOwned { get; private set; }
    public bool StepFanOverrideOwned { get; private set; }
    public bool NvThermalTargetOverrideOwned { get; private set; }
    public bool DynamicBoostOverrideOwned { get; private set; }
    public bool PreservedExternalTurbo { get; private set; }

    public FanProfileMode AppliedFanMode { get; private set; } = FanProfileMode.Normal;
    public int? AppliedFixedFanDuty { get; private set; }
    public bool FixedFanVerified { get; private set; }
    public bool CpuClampApplied { get; private set; }
    public CpuFreqCapProfile? AppliedCpuCaps { get; private set; }
    public bool GpuLockApplied { get; private set; }
    public bool GpuLockVerified { get; private set; }
    public int? AppliedGpuMaxMHz { get; private set; }
    public bool DynamicBoostOffApplied { get; private set; }
    public Guid ManagedPlanGuid { get; set; }
    public Guid OriginalPlanGuid { get; set; }

    public int ConsecutiveFanDriftCount { get; private set; }
    public string? LastExternalFanWarning { get; private set; }

    public bool HasAnyOwnedOverride =>
        FixedFanOverrideOwned ||
        AutoFanOverrideOwned ||
        StepFanOverrideOwned ||
        NvThermalTargetOverrideOwned ||
        DynamicBoostOverrideOwned ||
        CpuClampApplied ||
        GpuLockApplied;

    public HardwareReconciler(
        IReconcilerHardwareAdapter adapter,
        string? mutexName = DefaultEcMutexName,
        Action<string>? mutexLog = null,
        Action<string>? beforeFirstHardwareWriteHook = null)
    {
        _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
        _mutexLog = mutexLog;
        _beforeFirstHardwareWriteHook = beforeFirstHardwareWriteHook;
        if (!string.IsNullOrWhiteSpace(mutexName))
        {
            _ecMutex = new EcWriteMutex(mutexName, mutexLog);
        }
    }

    public void CaptureBaselinesIfNeeded(EcTelemetry realEc)
    {
        if (_baselinesCaptured || !realEc.IsAvailable)
            return;

        BaselineFixedFanStatus = realEc.FixedFanStatus ?? 0;
        BaselineAutoFanStatus = realEc.AutoFanStatus ?? 0;
        BaselineStepFanStatus = realEc.StepFanStatus ?? 0;
        BaselineNvThermalTarget = realEc.NvThermalTarget ?? 0;
        BaselineDynamicBoostStatus = realEc.DynamicBoostStatus ?? 0;
        _lastObservedFixedFanStatus = realEc.FixedFanStatus;
        _baselinesCaptured = true;
    }

    public void RefreshPassiveBaselinesIfIdle(EcTelemetry realEc)
    {
        if (!realEc.IsAvailable || HasAnyOwnedOverride || PreservedExternalTurbo)
            return;

        BaselineFixedFanStatus = realEc.FixedFanStatus ?? 0;
        BaselineAutoFanStatus = realEc.AutoFanStatus ?? 0;
        BaselineStepFanStatus = realEc.StepFanStatus ?? 0;
        BaselineNvThermalTarget = realEc.NvThermalTarget ?? 0;
        BaselineDynamicBoostStatus = realEc.DynamicBoostStatus ?? 0;
        _lastObservedFixedFanStatus = realEc.FixedFanStatus;
        _baselinesCaptured = true;
    }

    public WatchdogOwnershipSnapshot BuildOwnershipSnapshot(CpuFreqCapProfile? normalAcCaps = null, CpuFreqCapProfile? normalDcCaps = null) =>
        new(
            BaselineFixedFanStatus,
            BaselineAutoFanStatus,
            BaselineStepFanStatus,
            BaselineNvThermalTarget,
            BaselineDynamicBoostStatus,
            FixedFanOverrideOwned,
            AutoFanOverrideOwned,
            StepFanOverrideOwned,
            NvThermalTargetOverrideOwned,
            DynamicBoostOverrideOwned,
            GpuLockApplied,
            ManagedPlanGuid != Guid.Empty ? ManagedPlanGuid.ToString() : null,
            CpuClampApplied,
            normalAcCaps,
            normalDcCaps);

    public ReconcileResult Reconcile(
        HardwareDesiredState desired,
        EcTelemetry realEc,
        bool onAc,
        string basePlanName,
        bool autoReclaimExternalPlan,
        bool gccRunning,
        DateTime nowUtc,
        GovernorEvaluation? govEval = null)
    {
        ArgumentNullException.ThrowIfNull(desired);
        return RunSerialized(() =>
        {
            CaptureBaselinesIfNeeded(realEc);
            var notes = new List<string>();
            string? extFanWarn = null;
            string? cpuWarn = null;
            string? gpuWarn = null;
            string? dynWarn = null;

            if (desired.ForceFailsafeRelease)
            {
                bool hadOwned = HasAnyOwnedOverride;
                ReleaseAllOverridesCore(desired.EffectiveAcCpuCaps, desired.EffectiveDcCpuCaps, basePlanName, skipPlanReclaim: false, notes);
                return new ReconcileResult
                {
                    ActionsAttempted = hadOwned,
                    NotificationRequired = true,
                    IsCriticalAlert = true,
                    NotificationTitle = "SensorFault — Overrides Released",
                    NotificationMessage = $"{govEval?.Reason ?? "Sensor fault detected"} Overrides restored to baseline.",
                    AuditNotes = notes
                };
            }

            // 1. Detect external fan drift on any owned Fixed fan override
            extFanWarn = CheckExternalFanDrift(desired, realEc, gccRunning, nowUtc, notes);

            bool didAction = notes.Count > 0;

            // 2. Reconcile Dynamic Boost (inverted getter-as-source-of-truth)
            didAction |= ReconcileDynamicBoost(desired, nowUtc, notes, out dynWarn);

            // 3. Reconcile GPU clock ceiling (preserving prior ownership on re-lock failure)
            didAction |= ReconcileGpuClocks(desired, nowUtc, notes, out gpuWarn);

            // 4. Reconcile CPU caps (stateless min(profile, clamp); restores BOTH AC+DC on release)
            didAction |= ReconcileCpuCaps(desired, onAc, basePlanName, autoReclaimExternalPlan, nowUtc, notes, out cpuWarn);

            // 5. Reconcile Fans & EC flags (respecting external Turbo preservation)
            didAction |= ReconcileFans(desired, realEc, nowUtc, notes);

            bool notify = false;
            bool critical = false;
            string notifyTitle = string.Empty;
            string notifyMsg = string.Empty;

            if (govEval is { StateChanged: true })
            {
                notify = true;
                critical = govEval.State == GovernorState.Clamp;
                notifyTitle = govEval.State switch
                {
                    GovernorState.Warning => govEval.PreviousState == GovernorState.Clamp ? "Governor Step-Down -> Warning" : "Governor Warning — Fans Maxed",
                    GovernorState.Clamp => $"Governor CLAMP({govEval.ClampTier}) Active",
                    GovernorState.Normal => "Governor Released -> Normal",
                    _ => $"Governor -> {govEval.StateDisplayName}"
                };
                notifyMsg = $"{govEval.Reason} | {desired.Summary}";
            }
            else if (!string.IsNullOrEmpty(extFanWarn))
            {
                notify = true;
                notifyTitle = "External Fan Override Drift";
                notifyMsg = extFanWarn;
            }
            else if (!string.IsNullOrEmpty(cpuWarn) || !string.IsNullOrEmpty(gpuWarn) || !string.IsNullOrEmpty(dynWarn))
            {
                notify = true;
                critical = true;
                notifyTitle = "Hardware Verification Issue";
                notifyMsg = cpuWarn ?? gpuWarn ?? dynWarn ?? string.Empty;
            }

            return new ReconcileResult
            {
                ActionsAttempted = didAction,
                NotificationRequired = notify,
                IsCriticalAlert = critical,
                NotificationTitle = notifyTitle,
                NotificationMessage = notifyMsg,
                AuditNotes = notes,
                ExternalFanWarning = extFanWarn,
                CpuCapWarning = cpuWarn,
                GpuLockWarning = gpuWarn,
                DynamicBoostWarning = dynWarn
            };
        });
    }

    public ReconcileResult OnPowerSourceChanged(
        HardwareDesiredState desired,
        bool onAc,
        string basePlanName,
        bool autoReclaimExternalPlan,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(desired);
        return RunSerialized(() =>
        {
            if (ManagedPlanGuid == Guid.Empty && !desired.NeedsManagedPowerPlan)
                return new ReconcileResult();

            var notes = new List<string>();
            ApplyActiveCpuCapsInternal(desired, onAc, basePlanName, autoReclaimExternalPlan, nowUtc, forceWrite: true, notes, out string? cpuWarn);
            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
            return new ReconcileResult
            {
                ActionsAttempted = true,
                NotificationRequired = !string.IsNullOrEmpty(cpuWarn),
                IsCriticalAlert = !string.IsNullOrEmpty(cpuWarn),
                NotificationTitle = "CPU Cap Power-Source Sync",
                NotificationMessage = cpuWarn ?? string.Empty,
                AuditNotes = notes,
                CpuCapWarning = cpuWarn
            };
        });
    }

    public ReconcileResult ApplyProfileCapsBothSources(
        HardwareDesiredState desired,
        string basePlanName,
        bool autoReclaimExternalPlan,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(desired);
        return RunSerialized(() =>
        {
            var notes = new List<string>();
            string? cpuWarn = null;

            if (ManagedPlanGuid == Guid.Empty || !_adapter.GetActivePlan(out Guid curGuid, out _) || curGuid != ManagedPlanGuid)
            {
                if (!autoReclaimExternalPlan && ManagedPlanGuid != Guid.Empty && !desired.NeedsManagedPowerPlan)
                {
                    cpuWarn = $"'{WindowsPowerController.ManagedPlanName}' plan not active and auto-reclaim disabled.";
                    notes.Add(cpuWarn);
                    return new ReconcileResult
                    {
                        ActionsAttempted = true,
                        NotificationRequired = true,
                        IsCriticalAlert = true,
                        NotificationTitle = "CPU Cap Profile Sync",
                        NotificationMessage = cpuWarn,
                        AuditNotes = notes,
                        CpuCapWarning = cpuWarn
                    };
                }

                PlanEnsureResult ensure = _adapter.EnsureAndActivateManagedPlan(
                    basePlanName,
                    OriginalPlanGuid != Guid.Empty ? OriginalPlanGuid.ToString() : null);
                if (!ensure.Success || ensure.ManagedPlanGuid == Guid.Empty)
                {
                    cpuWarn = $"Cannot apply CPU caps: '{WindowsPowerController.ManagedPlanName}' plan not active ({ensure.Message})";
                    notes.Add($"CPU cap FAILED: {cpuWarn}");
                    return new ReconcileResult
                    {
                        ActionsAttempted = true,
                        NotificationRequired = true,
                        IsCriticalAlert = true,
                        NotificationTitle = "CPU Cap Profile Sync",
                        NotificationMessage = cpuWarn,
                        AuditNotes = notes,
                        CpuCapWarning = cpuWarn
                    };
                }
                ManagedPlanGuid = ensure.ManagedPlanGuid;
                notes.Add($"Activated '{WindowsPowerController.ManagedPlanName}' plan ({ManagedPlanGuid}) prior to AC+DC profile write.");
            }

            var (acRes, dcRes) = _adapter.ApplyProfileBothSources(ManagedPlanGuid, desired.EffectiveAcCpuCaps, desired.EffectiveDcCpuCaps);
            notes.Add($"CPU caps (PROFILE AC+DC): AC={acRes.Message} | DC={dcRes.Message}");
            if (!(acRes.Success && acRes.Verified && dcRes.Success && dcRes.Verified))
                cpuWarn = $"CPU profile cap verification incomplete: AC={acRes.Message} | DC={dcRes.Message}";

            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
            return new ReconcileResult
            {
                ActionsAttempted = true,
                NotificationRequired = !string.IsNullOrEmpty(cpuWarn),
                IsCriticalAlert = !string.IsNullOrEmpty(cpuWarn),
                NotificationTitle = "CPU Cap Profile Sync",
                NotificationMessage = cpuWarn ?? string.Empty,
                AuditNotes = notes,
                CpuCapWarning = cpuWarn
            };
        });
    }

    public ReconcileResult OnSystemResume(
        HardwareDesiredState desired,
        EcTelemetry realEc,
        bool onAc,
        string basePlanName,
        bool autoReclaimExternalPlan,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(desired);
        return RunSerialized(() =>
        {
            var notes = new List<string> { $"Post-resume re-sync: {desired.Summary}" };
            string? cpuWarn = null;
            string? gpuWarn = null;
            string? dynWarn = null;

            if (FixedFanOverrideOwned && desired.DesiredFanMode == FanProfileMode.Fixed && desired.DesiredFixedFanDuty.HasValue)
            {
                int targetDuty = desired.DesiredFixedFanDuty.Value;
                if (!realEc.IsAvailable || realEc.FixedFanStatus != 1 || realEc.FixedFanSpeed != targetDuty)
                {
                    FanWriteResult res = _adapter.SetFixedFans(targetDuty);
                    FixedFanVerified = res.Success && res.Verified;
                    notes.Add($"Resume fixed fan re-assert ({targetDuty}): {res.Message}");
                }
            }
            else if (AutoFanOverrideOwned && desired.DesiredFanMode == FanProfileMode.Auto)
            {
                EcFlagWriteResult res = _adapter.SetAutoFanStatus(true);
                notes.Add($"Resume AutoFan re-assert: {res.Message}");
            }
            else if (StepFanOverrideOwned && desired.DesiredFanMode == FanProfileMode.Step)
            {
                EcFlagWriteResult res = _adapter.SetStepFanStatus(true);
                notes.Add($"Resume StepFan re-assert: {res.Message}");
            }
            else if (NvThermalTargetOverrideOwned && desired.DesiredFanMode == FanProfileMode.Quiet)
            {
                EcFlagWriteResult res = _adapter.SetNvThermalTarget(1);
                notes.Add($"Resume Quiet (NvThermalTarget=1) re-assert: {res.Message}");
            }

            if (desired.NeedsManagedPowerPlan || CpuClampApplied)
            {
                ApplyActiveCpuCapsInternal(desired, onAc, basePlanName, autoReclaimExternalPlan, nowUtc, forceWrite: true, notes, out cpuWarn);
            }

            if (desired.DesiredGpuMaxClockMHz.HasValue)
            {
                GpuClockStatus st = _adapter.ReadGpuClockStatus();
                int targetMax = desired.DesiredGpuMaxClockMHz.Value;
                if (!st.Success || !st.CurrentSmMHz.HasValue || st.CurrentSmMHz.Value > targetMax + 45 || GpuLockApplied)
                {
                    ApplyGpuLockInternal(targetMax, nowUtc, forceReapply: true, notes, out gpuWarn);
                }
            }

            if (desired.DesiredDisableDynamicBoost)
            {
                EcFlagWriteResult dynRes = _adapter.SetDynamicBoostOff(true);
                notes.Add($"Resume DynamicBoost OFF re-assert: {dynRes.Message}");
                if (!(dynRes.Success && dynRes.Verified))
                    dynWarn = dynRes.Message;
            }

            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
            return new ReconcileResult
            {
                ActionsAttempted = true,
                NotificationRequired = !string.IsNullOrEmpty(cpuWarn) || !string.IsNullOrEmpty(gpuWarn) || !string.IsNullOrEmpty(dynWarn),
                IsCriticalAlert = !string.IsNullOrEmpty(cpuWarn) || !string.IsNullOrEmpty(gpuWarn) || !string.IsNullOrEmpty(dynWarn),
                NotificationTitle = "Post-Resume Override Sync",
                NotificationMessage = cpuWarn ?? gpuWarn ?? dynWarn ?? string.Empty,
                AuditNotes = notes,
                CpuCapWarning = cpuWarn,
                GpuLockWarning = gpuWarn,
                DynamicBoostWarning = dynWarn
            };
        });
    }

    public ReconcileResult ReleaseAllOverrides(
        CpuFreqCapProfile normalAcCaps,
        CpuFreqCapProfile normalDcCaps,
        string basePlanName,
        bool skipPlanReclaim = false)
    {
        return RunSerialized(() =>
        {
            var notes = new List<string>();
            bool hadOwned = HasAnyOwnedOverride;
            ReleaseAllOverridesCore(normalAcCaps, normalDcCaps, basePlanName, skipPlanReclaim, notes);
            return new ReconcileResult
            {
                ActionsAttempted = hadOwned,
                AuditNotes = notes
            };
        });
    }

    public ReconcileResult OnWatchdogDiedUnexpectedly(
        CpuFreqCapProfile normalAcCaps,
        CpuFreqCapProfile normalDcCaps,
        string basePlanName)
    {
        return RunSerialized(() =>
        {
            var notes = new List<string> { "CRITICAL: aorus-watchdog.exe exited unexpectedly while overrides were active." };
            ReleaseAllOverridesCore(normalAcCaps, normalDcCaps, basePlanName, skipPlanReclaim: true, notes);
            return new ReconcileResult
            {
                ActionsAttempted = true,
                NotificationRequired = true,
                IsCriticalAlert = true,
                NotificationTitle = "Watchdog Died — Failsafe Restore",
                NotificationMessage = "External safety watchdog exited unexpectedly; owned hardware overrides restored to baseline.",
                AuditNotes = notes
            };
        });
    }

    private void ReleaseAllOverridesCore(
        CpuFreqCapProfile normalAcCaps,
        CpuFreqCapProfile normalDcCaps,
        string basePlanName,
        bool skipPlanReclaim,
        List<string> notes)
    {
        // Safe restore order: 1) GPU reset -> 2) CPU AC+DC caps -> 3) Fixed fans -> 4) Step/Auto/NvTgt -> 5) DynamicBoost (inverted)
        if (GpuLockApplied)
            ReleaseGpuLockInternal(notes);

        if (CpuClampApplied)
            RestoreBothCpuCapsInternal(normalAcCaps, normalDcCaps, basePlanName, skipPlanReclaim, notes, out _);

        if (FixedFanOverrideOwned)
            ReleaseFixedFansInternal(notes);

        if (StepFanOverrideOwned)
        {
            EcFlagWriteResult res = _adapter.RestoreStepFanToBaseline((byte)Math.Clamp(BaselineStepFanStatus, 0, 1));
            notes.Add($"Restore StepFan({BaselineStepFanStatus}): {res.Message}");
            StepFanOverrideOwned = false;
        }

        if (AutoFanOverrideOwned)
        {
            EcFlagWriteResult res = _adapter.RestoreAutoFanToBaseline((byte)Math.Clamp(BaselineAutoFanStatus, 0, 1));
            notes.Add($"Restore AutoFan({BaselineAutoFanStatus}): {res.Message}");
            AutoFanOverrideOwned = false;
        }

        if (NvThermalTargetOverrideOwned)
        {
            EcFlagWriteResult res = _adapter.RestoreNvThermalTargetToBaseline((byte)Math.Clamp(BaselineNvThermalTarget, 0, 1));
            notes.Add($"Restore NvThermalTarget({BaselineNvThermalTarget}): {res.Message}");
            NvThermalTargetOverrideOwned = false;
        }

        if (DynamicBoostOverrideOwned)
        {
            EcFlagWriteResult res = _adapter.RestoreDynamicBoostToBaseline((byte)Math.Clamp(BaselineDynamicBoostStatus, 0, 1));
            notes.Add($"Restore DynamicBoost(baseline getter={BaselineDynamicBoostStatus}): {res.Message}");
            DynamicBoostOverrideOwned = false;
            DynamicBoostOffApplied = false;
        }

        if (PreservedExternalTurbo)
            PreservedExternalTurbo = false;

        AppliedFanMode = FanProfileMode.Normal;
        AppliedFixedFanDuty = null;
        _previousAppliedFixedFanDuty = null;
        ConsecutiveFanDriftCount = 0;
        LastExternalFanWarning = null;
        SyncWatchdog(normalAcCaps, normalDcCaps);
    }

    private string? CheckExternalFanDrift(
        HardwareDesiredState desired,
        EcTelemetry realEc,
        bool gccRunning,
        DateTime nowUtc,
        List<string> notes)
    {
        if (!realEc.IsAvailable)
            return null;

        string? warning = null;
        if (FixedFanOverrideOwned && AppliedFixedFanDuty.HasValue && desired.DesiredFanMode == FanProfileMode.Fixed && desired.DesiredFixedFanDuty.HasValue)
        {
            int targetDuty = desired.DesiredFixedFanDuty.Value;
            int appliedDuty = AppliedFixedFanDuty.Value;
            if (targetDuty != appliedDuty)
            {
                // Self-initiated duty transition (e.g. ladder 229 -> 183 -> 160 or user Fixed change) about to be written.
                ConsecutiveFanDriftCount = 0;
                LastExternalFanWarning = null;
            }
            else if ((nowUtc - _lastSelfFanWriteUtc) < SelfFanSettleGrace &&
                     realEc.FixedFanStatus == 1 &&
                     _previousAppliedFixedFanDuty.HasValue &&
                     realEc.FixedFanSpeed == _previousAppliedFixedFanDuty.Value)
            {
                // EC telemetry still reports our own previous duty inside the settle window right after our write.
                ConsecutiveFanDriftCount = 0;
                LastExternalFanWarning = null;
            }
            else
            {
                bool drifted = realEc.FixedFanStatus != 1 || realEc.FixedFanSpeed != appliedDuty;
                if (drifted)
                {
                    ConsecutiveFanDriftCount++;
                    string srcHint = gccRunning ? "GCC/external controller" : "external software/EC";
                    warning = $"Fan override altered externally by {srcHint} (Fixed={realEc.FixedFanStatus}, Speed={realEc.FixedFanSpeed}); re-asserting {appliedDuty}/229"
                              + (ConsecutiveFanDriftCount >= 3 ? $" [repeated {ConsecutiveFanDriftCount}x]" : "");
                    LastExternalFanWarning = warning;

                    if ((nowUtc - _lastFanReassertUtc) >= FanReassertCooldown)
                    {
                        _lastFanReassertUtc = nowUtc;
                        FanWriteResult res = _adapter.SetFixedFans(appliedDuty);
                        FixedFanVerified = res.Success && res.Verified;
                        notes.Add($"EXTERNAL FAN DRIFT ({ConsecutiveFanDriftCount}): observed Fixed={realEc.FixedFanStatus}, Speed={realEc.FixedFanSpeed} -> re-asserted {appliedDuty}: {res.Message}");
                    }
                }
                else
                {
                    ConsecutiveFanDriftCount = 0;
                    LastExternalFanWarning = null;
                }
            }
        }
        else if (_lastObservedFixedFanStatus.HasValue && realEc.FixedFanStatus.HasValue && realEc.FixedFanStatus != _lastObservedFixedFanStatus)
        {
            notes.Add($"EC fan state changed externally: FixedFanStatus {_lastObservedFixedFanStatus} -> {realEc.FixedFanStatus} (Speed={realEc.FixedFanSpeed}, Mode={realEc.InferredFanMode})");
        }

        _lastObservedFixedFanStatus = realEc.FixedFanStatus;
        return warning;
    }

    private bool ReconcileDynamicBoost(HardwareDesiredState desired, DateTime nowUtc, List<string> notes, out string? warning)
    {
        warning = null;
        if (desired.DesiredDisableDynamicBoost)
        {
            if (DynamicBoostOffApplied)
                return false;
            if ((nowUtc - _lastDynRetryUtc) < RetryCooldown)
                return false;
            _lastDynRetryUtc = nowUtc;

            // Write-ahead watchdog ownership before touching EC
            DynamicBoostOverrideOwned = true;
            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);

            EcFlagWriteResult res = _adapter.SetDynamicBoostOff(true);
            notes.Add($"DynamicBoost OFF: {res.Message}");
            if (res.Success)
            {
                DynamicBoostOffApplied = true;
                if (!res.Verified)
                    warning = $"DynamicBoost OFF write unverified (ownership retained): {res.Message}";
            }
            else
            {
                DynamicBoostOverrideOwned = false;
                DynamicBoostOffApplied = false;
                SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
                warning = $"DynamicBoost OFF failed: {res.Message}";
            }
            return true;
        }

        if (DynamicBoostOverrideOwned)
        {
            EcFlagWriteResult res = _adapter.RestoreDynamicBoostToBaseline((byte)Math.Clamp(BaselineDynamicBoostStatus, 0, 1));
            notes.Add($"DynamicBoost restore (baseline getter={BaselineDynamicBoostStatus}): {res.Message}");
            DynamicBoostOverrideOwned = false;
            DynamicBoostOffApplied = false;
            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
            if (!(res.Success && res.Verified))
                warning = $"DynamicBoost restore unverified: {res.Message}";
            return true;
        }

        return false;
    }

    private bool ReconcileGpuClocks(HardwareDesiredState desired, DateTime nowUtc, List<string> notes, out string? warning)
    {
        warning = null;
        if (desired.DesiredGpuMaxClockMHz.HasValue)
        {
            int targetMax = desired.DesiredGpuMaxClockMHz.Value;
            if (GpuLockApplied && AppliedGpuMaxMHz == targetMax)
                return false;

            ApplyGpuLockInternal(targetMax, nowUtc, forceReapply: false, notes, out warning);
            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
            return true;
        }

        if (GpuLockApplied)
        {
            ReleaseGpuLockInternal(notes);
            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
            return true;
        }

        return false;
    }

    private void ApplyGpuLockInternal(int maxMHz, DateTime nowUtc, bool forceReapply, List<string> notes, out string? warning)
    {
        warning = null;
        bool hadPriorLock = GpuLockApplied;
        int? priorMax = AppliedGpuMaxMHz;
        bool priorVerified = GpuLockVerified;

        if (!forceReapply && !hadPriorLock && (nowUtc - _lastGpuRetryUtc) < RetryCooldown)
            return;
        _lastGpuRetryUtc = nowUtc;

        // Write-ahead watchdog flag
        GpuLockApplied = true;
        SyncWatchdog(null, null);
        _beforeFirstHardwareWriteHook?.Invoke("LockGpuClocks");

        GpuClockActionResult res = _adapter.LockGpuClocks(GpuClockController.MinSupportedClockMHz, maxMHz);
        notes.Add($"GPU clock lock ({maxMHz} MHz): {res.Message}");
        if (res.Success)
        {
            GpuLockApplied = true;
            GpuLockVerified = res.Verified;
            AppliedGpuMaxMHz = maxMHz;
            if (!res.Verified)
                warning = $"GPU clock lock unverified (ownership retained): {res.Message}";
        }
        else if (hadPriorLock)
        {
            // Preserve prior lock ownership & ceiling when a re-lock fails!
            GpuLockApplied = true;
            GpuLockVerified = priorVerified;
            AppliedGpuMaxMHz = priorMax;
            warning = $"GPU re-lock to {maxMHz} MHz failed (retaining prior lock at {priorMax} MHz): {res.Message}";
        }
        else
        {
            GpuLockApplied = false;
            GpuLockVerified = false;
            AppliedGpuMaxMHz = null;
            warning = $"GPU clock lock failed: {res.Message}";
        }
    }

    private void ReleaseGpuLockInternal(List<string> notes)
    {
        GpuClockActionResult res = _adapter.ResetGpuClocks();
        notes.Add($"GPU clock reset: {res.Message}");
        GpuLockApplied = false;
        GpuLockVerified = false;
        AppliedGpuMaxMHz = null;
    }

    private bool ReconcileCpuCaps(
        HardwareDesiredState desired,
        bool onAc,
        string basePlanName,
        bool autoReclaimExternalPlan,
        DateTime nowUtc,
        List<string> notes,
        out string? warning)
    {
        warning = null;
        if (!desired.CpuClampActive)
        {
            if (CpuClampApplied)
            {
                RestoreBothCpuCapsInternal(desired.EffectiveAcCpuCaps, desired.EffectiveDcCpuCaps, basePlanName, skipPlanReclaim: false, notes, out warning);
                SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
                return true;
            }
            return false;
        }

        bool planMismatch = CpuClampApplied && ManagedPlanGuid != Guid.Empty &&
                            (!_adapter.GetActivePlan(out Guid ag, out _) || ag != ManagedPlanGuid);
        if (CpuClampApplied && AppliedCpuCaps == desired.ActiveSourceCpuCaps && !planMismatch)
            return false;

        ApplyActiveCpuCapsInternal(desired, onAc, basePlanName, autoReclaimExternalPlan, nowUtc, forceWrite: planMismatch, notes, out warning);
        SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
        return true;
    }

    private void ApplyActiveCpuCapsInternal(
        HardwareDesiredState desired,
        bool onAc,
        string basePlanName,
        bool autoReclaimExternalPlan,
        DateTime nowUtc,
        bool forceWrite,
        List<string> notes,
        out string? warning)
    {
        warning = null;
        if (!forceWrite && !CpuClampApplied && (nowUtc - _lastCpuRetryUtc) < TimeSpan.FromSeconds(2))
            return;
        _lastCpuRetryUtc = nowUtc;

        if (ManagedPlanGuid == Guid.Empty || !_adapter.GetActivePlan(out Guid curGuid, out _) || curGuid != ManagedPlanGuid)
        {
            if (!autoReclaimExternalPlan && ManagedPlanGuid != Guid.Empty && desired.NeedsManagedPowerPlan == false)
            {
                warning = $"'{WindowsPowerController.ManagedPlanName}' plan not active and auto-reclaim disabled.";
                notes.Add(warning);
                return;
            }

            PlanEnsureResult ensure = _adapter.EnsureAndActivateManagedPlan(
                basePlanName,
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
            notes.Add($"Activated '{WindowsPowerController.ManagedPlanName}' plan ({ManagedPlanGuid}) prior to cap write.");
        }

        if (desired.CpuClampActive)
        {
            // Write-ahead watchdog ownership for crash-time restoration of normal AC+DC caps on ManagedPlanGuid
            CpuClampApplied = true;
            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
        }

        CpuCapApplyResult res = _adapter.ApplyFrequencyCaps(ManagedPlanGuid, onAc, desired.ActiveSourceCpuCaps);
        notes.Add($"CPU caps ({(desired.CpuClampActive ? $"CLAMP/{desired.ActiveClampTier}" : "PROFILE")}): {res.Message}");
        if (res.Success && res.Verified)
        {
            CpuClampApplied = desired.CpuClampActive;
            AppliedCpuCaps = new CpuFreqCapProfile(res.RequestedFreqMaxMHz, res.RequestedFreqMax1MHz);
        }
        else
        {
            CpuClampApplied = false;
            AppliedCpuCaps = null;
            warning = $"CPU cap verification failed: {res.Message}";
        }
    }

    private void RestoreBothCpuCapsInternal(
        CpuFreqCapProfile acCaps,
        CpuFreqCapProfile dcCaps,
        string basePlanName,
        bool skipPlanReclaim,
        List<string> notes,
        out string? warning)
    {
        warning = null;
        if (skipPlanReclaim)
        {
            if (ManagedPlanGuid == Guid.Empty || !_adapter.GetActivePlan(out Guid ag, out _) || ag != ManagedPlanGuid)
            {
                CpuClampApplied = false;
                AppliedCpuCaps = null;
                notes.Add("CPU caps (TEARDOWN): skipped reclaiming managed plan because original scheme is active.");
                return;
            }
        }
        else if (ManagedPlanGuid == Guid.Empty || !_adapter.GetActivePlan(out Guid activeGuid, out _) || activeGuid != ManagedPlanGuid)
        {
            PlanEnsureResult ensure = _adapter.EnsureAndActivateManagedPlan(
                basePlanName,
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

        var (acRes, dcRes) = _adapter.ApplyProfileBothSources(ManagedPlanGuid, acCaps, dcCaps);
        notes.Add($"CPU caps (PROFILE AC+DC): AC={acRes.Message} | DC={dcRes.Message}");
        CpuClampApplied = false;
        AppliedCpuCaps = null;
        if (!(acRes.Success && acRes.Verified && dcRes.Success && dcRes.Verified))
            warning = $"CPU profile restore verification incomplete: AC={acRes.Message} | DC={dcRes.Message}";
    }

    private bool ReconcileFans(HardwareDesiredState desired, EcTelemetry realEc, DateTime nowUtc, List<string> notes)
    {
        // External Turbo preservation (pre-existing FixedFan=1, Speed=229)
        if (desired.PreserveExternalTurbo && desired.DesiredFanMode == FanProfileMode.Fixed && !FixedFanOverrideOwned)
        {
            if (!PreservedExternalTurbo)
            {
                PreservedExternalTurbo = true;
                BaselineFixedFanStatus = 1;
                SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
                notes.Add("Fans: preserving pre-existing external FixedFan=1 Speed=229 (Turbo) without claiming fan ownership.");
            }
            return false;
        }

        if (PreservedExternalTurbo && (!desired.PreserveExternalTurbo || desired.DesiredFanMode != FanProfileMode.Fixed))
        {
            PreservedExternalTurbo = false;
            BaselineFixedFanStatus = realEc.FixedFanStatus ?? 0;
            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
        }

        bool didAction = false;

        // Release Fixed fans if moving away from Fixed
        if (desired.DesiredFanMode != FanProfileMode.Fixed && FixedFanOverrideOwned)
        {
            ReleaseFixedFansInternal(notes);
            didAction = true;
        }

        // Restore non-target EC mode flags when switching modes
        if (desired.DesiredFanMode != FanProfileMode.Auto && AutoFanOverrideOwned)
        {
            EcFlagWriteResult r = _adapter.RestoreAutoFanToBaseline((byte)Math.Clamp(BaselineAutoFanStatus, 0, 1));
            notes.Add($"Restore AutoFan({BaselineAutoFanStatus}): {r.Message}");
            AutoFanOverrideOwned = false;
            didAction = true;
        }
        if (desired.DesiredFanMode != FanProfileMode.Step && StepFanOverrideOwned)
        {
            EcFlagWriteResult r = _adapter.RestoreStepFanToBaseline((byte)Math.Clamp(BaselineStepFanStatus, 0, 1));
            notes.Add($"Restore StepFan({BaselineStepFanStatus}): {r.Message}");
            StepFanOverrideOwned = false;
            didAction = true;
        }
        if (desired.DesiredFanMode != FanProfileMode.Quiet && NvThermalTargetOverrideOwned)
        {
            EcFlagWriteResult r = _adapter.RestoreNvThermalTargetToBaseline((byte)Math.Clamp(BaselineNvThermalTarget, 0, 1));
            notes.Add($"Restore NvThermalTarget({BaselineNvThermalTarget}): {r.Message}");
            NvThermalTargetOverrideOwned = false;
            didAction = true;
        }

        // Apply target fan mode
        switch (desired.DesiredFanMode)
        {
            case FanProfileMode.Fixed when desired.DesiredFixedFanDuty.HasValue && desired.ClaimFixedFanOwnership:
            {
                int targetDuty = desired.DesiredFixedFanDuty.Value;
                bool hadPriorFixed = FixedFanOverrideOwned;
                int? priorDuty = AppliedFixedFanDuty;
                bool priorVerified = FixedFanVerified;

                if (hadPriorFixed && priorDuty == targetDuty)
                    break;
                if (!hadPriorFixed && (nowUtc - _lastFanRetryUtc) < RetryCooldown)
                    break;
                _lastFanRetryUtc = nowUtc;

                FixedFanOverrideOwned = true;
                SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
                _beforeFirstHardwareWriteHook?.Invoke("SetFixedFans");
                FanWriteResult res = _adapter.SetFixedFans(targetDuty);
                notes.Add($"Fixed fans ({targetDuty}): {res.Message}");
                if (res.Success)
                {
                    FixedFanOverrideOwned = true;
                    FixedFanVerified = res.Verified;
                    _previousAppliedFixedFanDuty = priorDuty;
                    _lastSelfFanWriteUtc = nowUtc;
                    AppliedFixedFanDuty = targetDuty;
                    AppliedFanMode = FanProfileMode.Fixed;
                    _lastFanReassertUtc = nowUtc;
                    _lastObservedFixedFanStatus = 1;
                    ConsecutiveFanDriftCount = 0;
                    LastExternalFanWarning = null;
                }
                else if (hadPriorFixed)
                {
                    // Preserve prior Fixed ownership & duty when a duty change write fails.
                    FixedFanOverrideOwned = true;
                    FixedFanVerified = priorVerified;
                    AppliedFixedFanDuty = priorDuty;
                }
                else
                {
                    FixedFanOverrideOwned = false;
                    FixedFanVerified = false;
                    AppliedFixedFanDuty = null;
                }
                didAction = true;
                break;
            }
            case FanProfileMode.Auto when !AutoFanOverrideOwned:
            {
                AutoFanOverrideOwned = true;
                SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
                EcFlagWriteResult res = _adapter.SetAutoFanStatus(true);
                notes.Add($"AutoFan=1: {res.Message}");
                if (res.Success) AppliedFanMode = FanProfileMode.Auto;
                else AutoFanOverrideOwned = false;
                didAction = true;
                break;
            }
            case FanProfileMode.Step when !StepFanOverrideOwned:
            {
                StepFanOverrideOwned = true;
                SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
                EcFlagWriteResult res = _adapter.SetStepFanStatus(true);
                notes.Add($"StepFan=1: {res.Message}");
                if (res.Success) AppliedFanMode = FanProfileMode.Step;
                else StepFanOverrideOwned = false;
                didAction = true;
                break;
            }
            case FanProfileMode.Quiet when !NvThermalTargetOverrideOwned:
            {
                NvThermalTargetOverrideOwned = true;
                SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
                EcFlagWriteResult res = _adapter.SetNvThermalTarget(1);
                notes.Add($"Quiet (NvThermalTarget=1): {res.Message}");
                if (res.Success) AppliedFanMode = FanProfileMode.Quiet;
                else NvThermalTargetOverrideOwned = false;
                didAction = true;
                break;
            }
            case FanProfileMode.Normal:
                AppliedFanMode = FanProfileMode.Normal;
                break;
        }

        if (didAction)
            SyncWatchdog(desired.NormalAcCpuCaps, desired.NormalDcCpuCaps);
        return didAction;
    }

    private void ReleaseFixedFansInternal(List<string> notes)
    {
        FanWriteResult res = _adapter.ReleaseFixedFans();
        notes.Add($"Release fixed fans: {res.Message}");
        FixedFanOverrideOwned = false;
        FixedFanVerified = false;
        AppliedFixedFanDuty = null;
        _previousAppliedFixedFanDuty = null;
        ConsecutiveFanDriftCount = 0;
        LastExternalFanWarning = null;
        _lastObservedFixedFanStatus = res.FixedFanStatus ?? 0;
    }

    private void SyncWatchdog(CpuFreqCapProfile? normalAcCaps, CpuFreqCapProfile? normalDcCaps)
    {
        _adapter.SyncWatchdogState(BuildOwnershipSnapshot(normalAcCaps, normalDcCaps));
    }

    public PlanEnsureResult EnsureAndActivateManagedPlan(string basePlanName, string? fallbackOriginalGuid) =>
        RunSerialized(() =>
        {
            PlanEnsureResult res = _adapter.EnsureAndActivateManagedPlan(basePlanName, fallbackOriginalGuid);
            if (res.Success && res.ManagedPlanGuid != Guid.Empty)
            {
                ManagedPlanGuid = res.ManagedPlanGuid;
                if (OriginalPlanGuid == Guid.Empty && res.OriginalPlanGuid != Guid.Empty)
                    OriginalPlanGuid = res.OriginalPlanGuid;
            }
            return res;
        });

    public PlanEnsureResult RecloneManagedPlan(string basePlanName, string? fallbackOriginalGuid) =>
        RunSerialized(() =>
        {
            PlanEnsureResult res = _adapter.RecloneManagedPlan(basePlanName, fallbackOriginalGuid);
            if (res.Success && res.ManagedPlanGuid != Guid.Empty)
            {
                ManagedPlanGuid = res.ManagedPlanGuid;
                if (OriginalPlanGuid == Guid.Empty && res.OriginalPlanGuid != Guid.Empty)
                    OriginalPlanGuid = res.OriginalPlanGuid;
            }
            return res;
        });

    public bool RestoreOriginalPlan(Guid originalPlanGuid, CpuFreqCapProfile normalAcCaps, CpuFreqCapProfile normalDcCaps, out string message)
    {
        var (ok, msg) = RunSerialized(() =>
        {
            if (ManagedPlanGuid != Guid.Empty)
            {
                _ = _adapter.ApplyProfileBothSources(ManagedPlanGuid, normalAcCaps, normalDcCaps);
            }
            CpuClampApplied = false;
            AppliedCpuCaps = null;

            if (originalPlanGuid == Guid.Empty)
                return (true, "Original plan GUID not set — restored to unmanaged mode.");

            bool restored = _adapter.RestoreOriginalPlan(originalPlanGuid, out string m);
            return (restored, m);
        });
        message = msg;
        return ok;
    }

    public ChargeWriteResult SetBatteryChargeLimit(int? stopPercent) =>
        RunSerialized(() => _adapter.SetBatteryChargeLimit(stopPercent));

    private T RunSerialized<T>(Func<T> action)
    {
        _inProcLock.Wait();
        bool mustRelease = false;
        try
        {
            if (_ecMutex != null)
            {
                (_, mustRelease) = _ecMutex.AcquireForWrite(MutexTimeoutMs, _mutexLog);
            }
            return action();
        }
        finally
        {
            _ecMutex?.ReleaseSafe(mustRelease);
            _inProcLock.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _ecMutex?.Dispose();
        _inProcLock.Dispose();
    }
}
