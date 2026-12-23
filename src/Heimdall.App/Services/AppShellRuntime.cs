using System.Diagnostics;
using System.IO;
using System.Media;
using System.Text;
using System.Windows.Threading;
using Heimdall.Core.Hardware;
using Heimdall.Core.Models;
using Heimdall.Core.Services;

namespace Heimdall.App.Services;

public sealed record CsvAnalysisMetrics(
    long ElapsedMs,
    double StartWsMb,
    double PeakWsMb,
    double DeltaWsMb,
    double MaxPollAgeDuringScanSec,
    double UiDispatchMs = 0.0);

/// <summary>
/// Shared headless shell runtime for the Swiss Blueprint UI.
/// Keeps AppCoordinator as the single hardware writer and preserves the exact
/// 15 s poll-completion stall-gating invariant for heimdall-failsafe.exe heartbeats.
/// </summary>
public sealed class AppShellRuntime : IDisposable
{
    public const int MaxTrendSamples = 120;
    public const double MaxPollStallBeforeStopHeartbeatSec = 15.0;

    private readonly GigabyteWmiReader _wmiReader = new();
    private readonly GigabyteWmiWriter _wmiWriter = new();
    private readonly NvmlReader _nvmlReader = new();
    private readonly WindowsPowerReader _powerReader = new();
    private readonly PassiveCoreClockReader _clockReader = new();
    private readonly HwinfoSharedMemoryReader _hwinfoReader = new();
    private readonly CompanionProcessDetector _companionDetector = new();
    private readonly WindowsPowerController _powerCtrl = new();
    private readonly ThermalGuard _thermalGuard = new();
    private readonly TestSessionGuardController _testSession = new();
    private readonly AcBatteryDrainTracker _acDrainTracker = new();
    private readonly DeferredAutoArmController _autoArm;
    private bool _autoArmBootCounterIncremented;
    private bool _autoArmHealthyResetDone;
    private readonly SemaphoreSlim _clockProbeLock = new(1, 1);
    private readonly Queue<DateTime> _recentReclaimUtc = new();
    private readonly List<string> _recentEventMarks = [];
    private PowerEventListener? _powerEventListener;
    private Dispatcher? _uiDispatcher;
    private bool _hotkeyRegistered = true;
    private int _hotkeyErrorCode;
    private HotkeyBindingSettings _currentHotkeyBinding = HotkeyBindingSettings.CreateDefault();
    private string? _hotkeyStatusMessage;
    private readonly CsvTelemetryLogger _csvLogger = new();
    private readonly GovernorDecisionLogger _govLogger = new();
    private readonly TrayManager _trayManager = new();
    private readonly PowerEventDebouncer _powerDebouncer = new();
    private readonly DispatcherTimer _pollTimer = new();
    private readonly List<TelemetrySnapshot> _history = new(MaxTrendSamples);
    private readonly bool _testHarnessEnabled;
    private readonly string? _testControlPath;
    private readonly string? _testStatusPath;
    private readonly string? _testPausedPath;
    private DispatcherTimer? _testControlTimer;
    private int _testControlLineCursor;
    private string? _armedTestPausePoint;

    private System.Threading.Timer? _watchdogHeartbeatTimer;
    private volatile bool _simulateHangStopHeartbeat;
    private long _lastPollCompletedUtcTicks = DateTime.UtcNow.Ticks;
    private int _heartbeatStallLogged;
    private DateTime _lastPollUtc = DateTime.UtcNow;
    private DateTime _lastAlarmBeepUtc = DateTime.MinValue;
    private bool _pollInProgress;
    private bool _pendingResumeResync;
    private bool _explicitExit;
    private bool _guardCutoffMuted;
    private bool _cutoffFlashHigh;
    private GuardState _lastGuardState = GuardState.Ok;
    private bool _managingPowerPlan;
    private bool _planAutoEnabledByGovernor;
    private bool _preArmAutoReclaimState;
    private Guid _originalPowerPlanGuid;
    private Guid _managedPowerPlanGuid;
    private Guid _lastExternalWarnedGuid;
    private string? _pausedAutoPowerPlanPath;
    private string? _govAlertWarningText;
    private string? _startupAlertWarningText;
    private string? _forensicsAlertWarningText;
    private string? _externalPlanWarningText;
    private string? _tugOfWarWarningText;
    private DateTime _tugOfWarExpiresUtc = DateTime.MinValue;
    private bool _tugOfWarNotified;
    private bool _hasExternalPlanDrift;
    private string? _pendingEventMark;
    private int _eventMarkCount;
    private bool _pollNvml = true;
    private SimulatedSensorOverride _simOverride = new();
    private int _simTickCount;
    private bool _shutdownDone;
    private bool _disposed;

    public AppCoordinator Coordinator { get; }
    public ThermalGuard ThermalGuard => _thermalGuard;
    public TrayManager TrayManager => _trayManager;
    public CsvTelemetryLogger CsvLogger => _csvLogger;
    public GovernorDecisionLogger GovLogger => _govLogger;
    public IReadOnlyList<TelemetrySnapshot> History => _history;
    public bool IsAdmin => Program.IsAdministrator();
    public HardwareCompatibilityResult HardwareCompatibility { get; private set; }
    public bool IsHardwareVerified => HardwareCompatibility.IsVerified;
    public bool CanWriteHardware => IsAdmin && IsHardwareVerified;
    public bool PollNvml => _pollNvml;
    public int PollIntervalMs => (int)_pollTimer.Interval.TotalMilliseconds;
    public bool ManagingPowerPlan => _managingPowerPlan;
    public int EventMarkCount => _eventMarkCount;
    public string LogsDirectory => GetLogsDirectory();
    public bool HotkeyRegistered => _hotkeyRegistered;
    public int HotkeyErrorCode => _hotkeyErrorCode;
    public HotkeyBindingSettings CurrentHotkeyBinding => _currentHotkeyBinding;
    public string? HotkeyStatusMessage => _hotkeyStatusMessage;
    public EffectiveThermalGuardConfig EffectiveGuardConfig { get; private set; } = ThermalGuardTierResolver.Resolve(new ThermalGuardSettings(), armedProtectionActive: false);
    public bool ArmedProtectionActive { get; private set; }
    public bool IsInstallPathSecure { get; private set; }
    public string InstallSecurityMessage { get; private set; } = string.Empty;
    public bool AutostartTaskInstalled { get; private set; }
    public string AutostartStatusText { get; private set; } = "Checking Task Scheduler...";
    public bool AutostartStartMinimized { get; private set; } = true;
    public bool AutoArmOnLaunchEnabled { get; private set; }
    public bool BootLoopBreakerTripped { get; private set; }
    public string AutoArmStatusText => _autoArm.StatusText;
    public BootPlanRecoveryResult? LastBootRecoveryResult { get; private set; }
    public string BootRecoveryStatusText { get; private set; } = "Pending startup check...";
    public IReadOnlyList<string> RecentEventMarks => _recentEventMarks;
    public LogFolderStats? LastLogStats { get; private set; }
    public ForensicsSnapshot? LastForensics { get; private set; }
    public SessionSummaryReport? LastAnalysisReport { get; private set; }
    public FullCsvGuardCutoffScanResult? LastCutoffScan { get; private set; }
    public string? LastAnalysisError { get; private set; }
    public CsvAnalysisMetrics? LastAnalysisMetrics { get; private set; }
    public AcBatteryDrainState? LastAcDrainState { get; private set; }
    public ChargeWriteResult? LastChargeWriteResult { get; private set; }
    public string? LastClockProbeText { get; private set; }
    public bool IsClockProbing { get; private set; }
    public string? LastPlanStatusText { get; private set; }
    private string? _lastBgAnalysisLine;
    public bool CutoffLatched => LatestSnapshot?.GuardState == GuardState.Cutoff;
    public bool CutoffFlashHigh => _cutoffFlashHigh;
    public bool IsTestSessionModeActive => _testSession.IsActive;
    public string? TestSessionBannerText => _testSession.IsActive && _testSession.ActivePreset != null
        ? $"TEST-SESSION MODE ACTIVE (NON-PERSISTED — EXPIRES ON EXIT): {_testSession.ActivePreset.Name}  |  Alarms: CPU {_thermalGuard.CpuCutoffC}°C / GPU {_thermalGuard.GpuCutoffC}°C / Hotspot {_thermalGuard.GpuHotspotCutoffC ?? 98}°C"
        : null;
    public SimulatedSensorOverride SimOverride => _simOverride;
    public bool HasExternalPlanDrift => _hasExternalPlanDrift;
    public string? SecondaryAlertText
    {
        get
        {
            var parts = new List<string>();
            if (!IsHardwareVerified) parts.Add(HardwareCompatibility.StatusReason);
            if (_simOverride.Enabled) parts.Add("SIMULATION ACTIVE — GOVERNOR BLIND TO REAL TEMPS (ALARMS STAY REAL)");
            if (!string.IsNullOrWhiteSpace(_startupAlertWarningText)) parts.Add(_startupAlertWarningText);
            if (!string.IsNullOrWhiteSpace(_forensicsAlertWarningText)) parts.Add(_forensicsAlertWarningText);
            if (!string.IsNullOrWhiteSpace(_tugOfWarWarningText)) parts.Add(_tugOfWarWarningText);
            if (!string.IsNullOrWhiteSpace(_externalPlanWarningText)) parts.Add(_externalPlanWarningText);
            if (!string.IsNullOrWhiteSpace(_govAlertWarningText)) parts.Add(_govAlertWarningText);
            return parts.Count > 0 ? string.Join("  |  ", parts) : null;
        }
    }
    public TelemetrySnapshot? LatestSnapshot { get; private set; }
    public ReconcileResult? LastReconcileResult { get; private set; }
    public IReadOnlyList<FanCurvePoint> FanCurvePoints { get; private set; } = [];
    public string? FanCurveError { get; private set; }
    public bool HasAnyActiveOverride =>
        Coordinator.Reconciler.HasAnyOwnedOverride ||
        Coordinator.IsGovernorArmed ||
        Coordinator.Settings.SelectedPowerProfile != PowerProfileId.Performance ||
        Coordinator.Settings.SelectedFanProfile != FanProfileMode.Normal ||
        Coordinator.Settings.PerformanceDisableDynamicBoost;
    public double LastPollAgeSec => (DateTime.UtcNow - new DateTime(Interlocked.Read(ref _lastPollCompletedUtcTicks), DateTimeKind.Utc)).TotalSeconds;

    public event Action<TelemetrySnapshot>? TelemetryUpdated;
    public event Action<string>? ToastRaised;
    public event Action? ExitRequested;
    public event Action<int>? PollIntervalAdjusted;
    public event Action<SessionSummaryReport?, FullCsvGuardCutoffScanResult?, string?, CsvAnalysisMetrics?>? AnalysisCompleted;

    public AppShellRuntime(bool testHarnessEnabled = false, string? testControlPath = null)
    {
        _testHarnessEnabled = testHarnessEnabled && !string.IsNullOrWhiteSpace(testControlPath);
        if (_testHarnessEnabled)
        {
            _testControlPath = Path.GetFullPath(testControlPath!);
            _testStatusPath = _testControlPath + ".status.txt";
            _testPausedPath = _testControlPath + ".paused.txt";
        }

        string logsDir = GetLogsDirectory();
        try
        {
            Directory.CreateDirectory(logsDir);
        }
        catch (UnauthorizedAccessException)
        {
            /* non-admin read-only ProgramFiles launch */
        }
        int pid = Environment.ProcessId;
        string runId = Guid.NewGuid().ToString("N");
        string wdStatePath = Path.Combine(logsDir, $"watchdog-state-app-{pid}-{runId}.json");
        string wdHbPath = Path.Combine(logsDir, $"watchdog-hb-app-{pid}-{runId}.txt");
        string wdExe = ResolveWatchdogExePath() ?? Path.Combine(AppContext.BaseDirectory, "heimdall-failsafe.exe");
        DateTime parentStartUtc = DateTime.UtcNow;
        try
        {
            using Process cur = Process.GetCurrentProcess();
            parentStartUtc = cur.StartTime.ToUniversalTime();
        }
        catch { /* ignore */ }

        var watchdog = new WatchdogSupervisor(
            new LiveWatchdogProcessController(),
            wdStatePath,
            wdHbPath,
            wdExe,
            pid,
            parentStartUtc,
            timeoutMs: 10000,
            maxLoopStallSec: MaxPollStallBeforeStopHeartbeatSec);

        Action<string>? testBeforeWriteHook = _testHarnessEnabled
            ? target => TriggerTestHarnessPause("before-write", target)
            : null;
        Action<string>? testAfterWriteHook = _testHarnessEnabled
            ? target => TriggerTestHarnessPause("after-write-before-readback", target)
            : null;

        var recAdapter = new LiveReconcilerHardwareAdapter(
            _wmiReader,
            _wmiWriter,
            _powerCtrl,
            GpuClockController.GetDefaultMarkerPath(AppContext.BaseDirectory),
            own => watchdog.UpdateOwnership(own),
            testAfterWriteHook);
        var reconciler = new HardwareReconciler(
            recAdapter,
            EcWriteMutex.DefaultGlobalMutexName,
            msg => _govLogger.WriteExecutionNote(msg),
            testBeforeWriteHook);

        AppSettingsV2 settings = AppSettingsStore.LoadV2();
        _currentHotkeyBinding = settings.MarkEventHotkey;
        Stage7BootRecoverySettings s7 = (settings.Stage7 ?? new Stage7BootRecoverySettings()).Sanitize();
        AutostartStartMinimized = s7.StartMinimizedToTray;
        AutoArmOnLaunchEnabled = s7.AutoArmGovernorOnLaunch;
        BootLoopBreakerTripped = s7.BootLoopBreakerTripped || s7.ConsecutiveUncleanAutoArmBoots >= 2;
        if (!string.IsNullOrWhiteSpace(s7.LastBootRecoverySummary))
            BootRecoveryStatusText = s7.LastBootRecoverySummary!;

        string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Heimdall.App.exe");
        IsInstallPathSecure = InstallSecurityValidator.TryValidateElevatedInstallPath(
            exePath, requireProgramFilesPrefix: true, out string secErr);
        InstallSecurityMessage = IsInstallPathSecure
            ? $"Secure %ProgramFiles% install verified ({Path.GetDirectoryName(exePath)})."
            : secErr;

        HardwareCompatibility = HardwareCompatibilityGate.EvaluateLive(acceptedBiosVersion: s7.AcceptedBiosVersion);
        if (!HardwareCompatibility.IsVerified)
            _govLogger.WriteExecutionNote($"[HW_GATE] {HardwareCompatibility.StatusReason}");
        else if (HardwareCompatibility.BiosAcceptedByUser || HardwareCompatibility.BiosDiffersFromTested)
            _startupAlertWarningText = HardwareCompatibility.StatusReason;

        _autoArm = new DeferredAutoArmController(
            enabled: AutoArmOnLaunchEnabled,
            isAdmin: CanWriteHardware,
            bootLoopBreakerTripped: BootLoopBreakerTripped);

        Coordinator = new AppCoordinator(
            settings,
            reconciler,
            watchdog,
            wdStatePath,
            hardwareWritesAllowed: HardwareCompatibility.IsVerified,
            hardwareCompatibility: HardwareCompatibility);
        SyncThermalGuardTier();
        _watchdogHeartbeatTimer = new System.Threading.Timer(_ => TouchWatchdogHeartbeat(), null, 500, 500);

        _pollTimer.Interval = TimeSpan.FromMilliseconds(1000);
        _pollTimer.Tick += (_, _) => PollOnce();
    }

    public void Start()
    {
        _uiDispatcher = Dispatcher.CurrentDispatcher;
        RegisterPowerEventListener();
        RunBootPlanRecoveryOnStartup();
        CheckStaleWatchdogStateOnStartup();
        CheckStaleGpuLockOnStartup();
        _ = QueryAutostartStatusAsync();
        if (IsAdmin)
            RefreshFanCurve();
        _pollTimer.Start();
        PollOnce();

        if (_testHarnessEnabled && _testControlPath != null)
        {
            _testControlTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _testControlTimer.Tick += (_, _) => ProcessTestControlCommands();
            _testControlTimer.Start();
        }
    }

    private void RegisterPowerEventListener()
    {
        if (_powerEventListener != null) return;
        _powerEventListener = new PowerEventListener();
        _powerEventListener.PowerSourceChanged += (onAc, src) =>
            _uiDispatcher?.BeginInvoke(() => EvaluateManagedPowerPlan($"PowerListener:{src}->{(onAc ? "AC" : "DC")}", PowerEventKind.AcDcChange));
        _powerEventListener.SystemResumed += src =>
            _uiDispatcher?.BeginInvoke(() =>
            {
                Coordinator.Governor.ResetTrendBuffersOnResume();
                _pendingResumeResync = true;
                EvaluateManagedPowerPlan($"PowerListener_Resume:{src}", PowerEventKind.WakeResume);
            });
        _powerEventListener.SystemSuspended += src =>
            _uiDispatcher?.BeginInvoke(() => _govLogger.WriteExecutionNote($"SUSPEND detected via {src}"));
    }

    public void HandlePowerBroadcast(int eventCode)
    {
        switch (eventCode)
        {
            case 0x0004: // PBT_APMSUSPEND
                _govLogger.WriteExecutionNote("SUSPEND detected via WM_POWERBROADCAST(0x4)");
                break;
            case 0x0007: // PBT_APMRESUMESUSPEND
            case 0x0012: // PBT_APMRESUMEAUTOMATIC
                Coordinator.Governor.ResetTrendBuffersOnResume();
                _pendingResumeResync = true;
                EvaluateManagedPowerPlan($"WM_POWERBROADCAST(0x{eventCode:X})", PowerEventKind.WakeResume);
                break;
            case 0x000A: // PBT_APMPOWERSTATUSCHANGE
            case 0x8013: // PBT_POWERSETTINGCHANGE
                EvaluateManagedPowerPlan($"WM_POWERBROADCAST(0x{eventCode:X})", PowerEventKind.PowerStatusChange);
                break;
        }
    }

    public void SetForensicsAlert(string? alertText) => _forensicsAlertWarningText = alertText;

    public void AcceptCurrentBiosRisk()
    {
        if (!IsAdmin)
        {
            ToastRaised?.Invoke("Run as Administrator to accept BIOS risk.");
            return;
        }
        if (!HardwareCompatibility.RequiresBiosAcceptance)
            return;

        string bios = HardwareCompatibility.Identity.BiosVersion?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(bios))
        {
            ToastRaised?.Invoke("Cannot accept BIOS risk: BIOS version could not be read.");
            return;
        }

        AppSettingsStore.SaveStage7SettingsOnly(s => s with { AcceptedBiosVersion = bios });
        HardwareCompatibility = HardwareCompatibilityGate.Evaluate(
            HardwareCompatibility.Identity,
            HardwareCompatibilityGate.VerifiedModels,
            acceptedBiosVersion: bios);
        Coordinator.UpdateHardwareCompatibility(HardwareCompatibility);
        _startupAlertWarningText = HardwareCompatibility.StatusReason;
        _govLogger.WriteExecutionNote($"[HW_GATE] User explicitly accepted risk for BIOS '{bios}'.");
        ToastRaised?.Invoke($"Accepted risk for BIOS '{bios}' (remembered for this version only).");
        if (LatestSnapshot != null)
            TelemetryUpdated?.Invoke(LatestSnapshot);
    }

    public void ReclaimManagedPlan()
    {
        if (!CanWriteHardware || !_managingPowerPlan) return;
        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        PlanEnsureResult ensure = Coordinator.EnableManagedPlan(
            Coordinator.Settings.BasePlanName, onAc, DateTime.UtcNow, out ReconcileResult capRes);
        LogAuditNotes(capRes);
        if (ensure.Success)
        {
            _managedPowerPlanGuid = ensure.ManagedPlanGuid;
            _hasExternalPlanDrift = false;
            _externalPlanWarningText = null;
            _lastExternalWarnedGuid = Guid.Empty;
            _powerDebouncer.RecordApplied(onAc, DateTime.UtcNow);
            LastPlanStatusText = $"Reclaimed managed plan '{ensure.BasePlanName}'.";
            ToastRaised?.Invoke("Managed power plan reclaimed.");
        }
        else
        {
            LastPlanStatusText = $"Reclaim failed: {ensure.Message}";
            ToastRaised?.Invoke(LastPlanStatusText);
        }
        PollOnce();
    }

    public void NotifyPowerResume() => _pendingResumeResync = true;

    public void SetPollNvml(bool enabled) => _pollNvml = enabled;

    public void SetPollIntervalMs(int ms)
    {
        int clamped = Math.Clamp(ms, 500, 10000);
        if (Coordinator.IsGovernorArmed && clamped > 2000)
        {
            clamped = 2000;
            _govAlertWarningText = "Poll interval capped at 2s while Governor Actions are armed.";
            ToastRaised?.Invoke(_govAlertWarningText);
            PollIntervalAdjusted?.Invoke(clamped);
        }
        _pollTimer.Interval = TimeSpan.FromMilliseconds(clamped);
    }

    public void MarkEvent(string? tag = null)
    {
        string clean = string.IsNullOrWhiteSpace(tag) ? "mark" : tag.Trim();
        _pendingEventMark = clean;
        _eventMarkCount++;
        string cpuStr = LatestSnapshot?.Ec.CpuTempC?.ToString() ?? "--";
        string gpuStr = (LatestSnapshot?.Gpu.TempC ?? LatestSnapshot?.Ec.GpuTempC)?.ToString() ?? "--";
        _recentEventMarks.Insert(0, $"[{DateTime.Now:HH:mm:ss}] #{_eventMarkCount} {clean} (CPU {cpuStr}°C / GPU {gpuStr}°C)");
        if (_recentEventMarks.Count > 25)
            _recentEventMarks.RemoveAt(_recentEventMarks.Count - 1);
        ToastRaised?.Invoke($"Marked event #{_eventMarkCount}: {clean}");
    }

    public void UpdateHotkeyStatus(HotkeyBindingSettings binding, bool registered, int win32Error, string statusMessage)
    {
        _currentHotkeyBinding = binding;
        _hotkeyRegistered = registered;
        _hotkeyErrorCode = win32Error;
        _hotkeyStatusMessage = statusMessage;
        if (binding.Enabled && !registered)
            ToastRaised?.Invoke(statusMessage);
    }

    public void PersistHotkeyBindingOnly(HotkeyBindingSettings binding)
    {
        AppSettingsStore.SaveMarkEventHotkeyOnly(binding);
        Coordinator.UpdateSettings(Coordinator.Settings with { MarkEventHotkey = binding }, persist: false);
        _currentHotkeyBinding = binding;
        _govLogger.WriteExecutionNote($"[HOTKEY] Persisted MarkEventHotkey -> {binding.DisplayLabel} (isolated disk save)");
    }

    public void SyncThermalGuardTier(GovernorState? evalState = null, bool watchdogDied = false, string? watchdogStartErr = null)
    {
        GovernorState effState = evalState ?? Coordinator.Governor.State;
        ArmedProtectionActive = Coordinator.IsGovernorArmed &&
                                effState != GovernorState.SensorFault &&
                                !watchdogDied &&
                                string.IsNullOrEmpty(watchdogStartErr);
        EffectiveGuardConfig = ThermalGuardTierResolver.Resolve(
            Coordinator.Settings.ThermalGuard,
            ArmedProtectionActive,
            _testSession.IsActive ? _testSession.ActivePreset : null);
        _thermalGuard.ApplyEffectiveConfig(EffectiveGuardConfig);
    }

    public void SetHotkeyRegistrationStatus(bool registered, int win32Error)
    {
        _hotkeyRegistered = registered;
        _hotkeyErrorCode = win32Error;
        _hotkeyStatusMessage = Win32HotkeyErrorDecoder.FormatFailure(_currentHotkeyBinding.ChordLabel, registered ? 0 : win32Error);
        if (!registered)
            ToastRaised?.Invoke(_hotkeyStatusMessage);
    }

    public void ToggleCsvLogging()
    {
        if (_csvLogger.IsLogging)
        {
            _csvLogger.Stop();
            ToastRaised?.Invoke("CSV telemetry log stopped.");
        }
        else
        {
            string path = Path.Combine(GetLogsDirectory(), $"telemetry-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            _csvLogger.Start(path);
            ToastRaised?.Invoke($"CSV logging started: {Path.GetFileName(path)}");
        }
    }

    public void ToggleGovLogging()
    {
        if (_govLogger.IsLogging)
        {
            _govLogger.Stop();
            ToastRaised?.Invoke("Governor decision log stopped.");
        }
        else
        {
            string path = Path.Combine(GetLogsDirectory(), $"governor-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            _govLogger.Start(path, Coordinator.Governor.Config);
            ToastRaised?.Invoke($"Governor log started: {Path.GetFileName(path)}");
        }
    }

    public void OpenLogsFolder()
    {
        try
        {
            string dir = GetLogsDirectory();
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ToastRaised?.Invoke($"Cannot open logs folder: {ex.Message}");
        }
    }

    private HashSet<string> GetActiveLogPaths()
    {
        var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(_csvLogger.FilePath) && _csvLogger.IsLogging)
            active.Add(_csvLogger.FilePath);
        if (!string.IsNullOrWhiteSpace(_govLogger.FilePath) && _govLogger.IsLogging)
            active.Add(_govLogger.FilePath);
        return active;
    }

    public async Task<LogFolderStats> ScanLogFolderAsync()
    {
        string dir = GetLogsDirectory();
        LogFolderStats stats = await Task.Run(() => LogHygieneService.ScanFolder(dir)).ConfigureAwait(false);
        LastLogStats = stats;
        return stats;
    }

    public Task<LogCleanupPlan> PreviewCleanupByAgeAsync(int keepDays)
    {
        string dir = GetLogsDirectory();
        HashSet<string> active = GetActiveLogPaths();
        return Task.Run(() => LogHygieneService.PlanCleanupByAge(dir, keepDays, active));
    }

    public Task<LogCleanupPlan> PreviewCleanupBySizeAsync(double maxTotalMb)
    {
        string dir = GetLogsDirectory();
        HashSet<string> active = GetActiveLogPaths();
        return Task.Run(() => LogHygieneService.PlanCleanupByMaxSizeMb(dir, maxTotalMb, active));
    }

    public async Task<LogCleanupResult> ExecuteCleanupAsync(LogCleanupPlan plan)
    {
        LogCleanupResult res = await Task.Run(() => LogHygieneService.ExecuteCleanup(plan)).ConfigureAwait(false);
        LastLogStats = await ScanLogFolderAsync().ConfigureAwait(false);
        return res;
    }

    public async Task<ForensicsSnapshot> RefreshForensicsAsync()
    {
        string dir = GetLogsDirectory();
        int pid = Environment.ProcessId;
        bool admin = IsAdmin;
        ForensicsSnapshot snap = await Task.Run(() => CrashRecoveryInspector.InspectForensics(dir, pid, admin, tailRows: 5)).ConfigureAwait(false);
        LastForensics = snap;
        return snap;
    }

    public void AcknowledgeForensics(long? kp41RecordId)
    {
        CrashRecoveryInspector.Acknowledge(GetLogsDirectory(), kp41RecordId);
        ToastRaised?.Invoke("Forensics alert acknowledged.");
    }

    public async Task<(SessionSummaryReport? Report, FullCsvGuardCutoffScanResult? CutoffScan, string? Error, CsvAnalysisMetrics? Metrics)> AnalyzeLastCsvAsync(string? explicitCsvPath = null)
    {
        string? target = explicitCsvPath;
        if (string.IsNullOrWhiteSpace(target))
        {
            target = _csvLogger.IsLogging && !string.IsNullOrWhiteSpace(_csvLogger.FilePath)
                ? _csvLogger.FilePath
                : await Task.Run(() =>
                {
                    string dir = GetLogsDirectory();
                    if (!Directory.Exists(dir)) return null;
                    return new DirectoryInfo(dir)
                        .GetFiles("telemetry-*.csv")
                        .OrderByDescending(f => f.LastWriteTime)
                        .Select(f => f.FullName)
                        .FirstOrDefault();
                }).ConfigureAwait(false);
        }

        if (string.IsNullOrWhiteSpace(target) || !File.Exists(target))
        {
            LastAnalysisError = "No telemetry-*.csv file found in logs folder.";
            return (null, null, LastAnalysisError, null);
        }

        GovernorConfig cfg = Coordinator.Governor.Config;
        try
        {
            double startWsMb = 0;
            using (Process p0 = Process.GetCurrentProcess())
                startWsMb = p0.WorkingSet64 / (1024.0 * 1024.0);

            double peakWsMb = startWsMb;
            double maxPollAge = LastPollAgeSec;
            using var cts = new CancellationTokenSource();
            Task sampler = Task.Run(async () =>
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    try
                    {
                        using Process p = Process.GetCurrentProcess();
                        double ws = p.WorkingSet64 / (1024.0 * 1024.0);
                        if (ws > peakWsMb) peakWsMb = ws;
                        double age = LastPollAgeSec;
                        if (age > maxPollAge) maxPollAge = age;
                        await Task.Delay(50, cts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { break; }
                    catch { /* best-effort sampler */ }
                }
            });

            var sw = Stopwatch.StartNew();
            SessionSummaryReport summary = await Task.Run(() =>
                SessionAnalyzer.AnalyzeCsv(target, cfg, replayGovernor: false)).ConfigureAwait(false);
            sw.Stop();
            cts.Cancel();
            try { await sampler.ConfigureAwait(false); } catch { /* ignore */ }

            using (Process pEnd = Process.GetCurrentProcess())
            {
                double endWs = pEnd.WorkingSet64 / (1024.0 * 1024.0);
                if (endWs > peakWsMb) peakWsMb = endWs;
            }
            double finalAge = LastPollAgeSec;
            if (finalAge > maxPollAge) maxPollAge = finalAge;

            // Single-pass result directly from AnalyzeCsv — avoids scanning the CSV file twice.
            var cutScan = new FullCsvGuardCutoffScanResult
            {
                CsvPath = target,
                TotalRows = summary.RowCount,
                CutoffRowCount = summary.RecordedGuardCutoffRowCount,
                FirstCutoffLocal = summary.FirstRecordedGuardCutoffLocal,
                FirstCutoffMessage = summary.FirstRecordedGuardCutoffMessage,
                LastCutoffLocal = summary.FirstRecordedGuardCutoffLocal
            };

            var metrics = new CsvAnalysisMetrics(
                sw.ElapsedMilliseconds,
                Math.Round(startWsMb, 2),
                Math.Round(peakWsMb, 2),
                Math.Round(Math.Max(0.0, peakWsMb - startWsMb), 2),
                Math.Round(maxPollAge, 2));

            LastAnalysisReport = summary;
            LastCutoffScan = cutScan;
            LastAnalysisMetrics = metrics;
            LastAnalysisError = null;
            return (summary, cutScan, null, metrics);
        }
        catch (Exception ex)
        {
            LastAnalysisError = ex.Message;
            return (null, null, ex.Message, null);
        }
    }

    public IReadOnlyList<string> ListBasePlanNames()
    {
        var list = new List<string>();
        foreach (PowerSchemeInfo s in _powerCtrl.ListSchemes())
        {
            if (string.Equals(s.Name, WindowsPowerController.ManagedPlanName, StringComparison.OrdinalIgnoreCase))
                continue;
            list.Add(s.Name);
        }
        return list;
    }

    public ChargeWriteResult ApplyBatteryChargeLimit(int? stopPercent)
    {
        if (!CanWriteHardware)
        {
            string reason = !IsHardwareVerified
                ? HardwareCompatibility.StatusReason
                : "Run as Administrator to change battery charge limit.";
            var denied = new ChargeWriteResult(
                false, false,
                stopPercent.HasValue ? GigabyteWmiWriter.ChargePolicyCustomStop : GigabyteWmiWriter.ChargePolicyFull,
                stopPercent.HasValue ? (byte)Math.Clamp(stopPercent.Value, 50, 95) : GigabyteWmiWriter.FullCapacityStopArg,
                null, null,
                reason);
            LastChargeWriteResult = denied;
            ToastRaised?.Invoke(denied.Message);
            return denied;
        }

        ChargeWriteResult res = Coordinator.SetBatteryChargeLimit(stopPercent);
        LastChargeWriteResult = res;
        _govLogger.WriteExecutionNote($"[UI] Battery charge limit {(stopPercent.HasValue ? $"{stopPercent}%" : "Full (100%)")} -> Success={res.Success} Verified={res.Verified} | {res.Message}");
        PollOnce();
        ToastRaised?.Invoke(res.Message);
        return res;
    }

    public bool ToggleManagedPowerPlan(string? basePlanName, out string? error)
    {
        error = null;
        if (!CanWriteHardware)
        {
            error = !IsHardwareVerified ? HardwareCompatibility.StatusReason : "Run as Administrator to manage power plan.";
            LastPlanStatusText = error;
            ToastRaised?.Invoke(error);
            return false;
        }

        if (_managingPowerPlan)
        {
            if (Coordinator.IsGovernorArmed)
            {
                error = "Disarm Governor (or click Release All Overrides) before disabling managed plan.";
                LastPlanStatusText = error;
                ToastRaised?.Invoke(error);
                return false;
            }
            RestoreManagedPowerPlan();
            RestorePausedAutoPowerPlan();
            PollOnce();
            ToastRaised?.Invoke("Managed plan disabled — original plan restored.");
            return true;
        }

        string selectedBase = !string.IsNullOrWhiteSpace(basePlanName) ? basePlanName! : Coordinator.Settings.BasePlanName;
        Coordinator.UpdateSettings(Coordinator.Settings with { BasePlanName = selectedBase }, persist: false);

        if (CompanionProcessDetector.StopAutoPowerPlan(out string? pausedPath, out string stopMsg))
        {
            _pausedAutoPowerPlanPath = pausedPath;
            Coordinator.PausedAutoPowerPlanPath = pausedPath;
            _govLogger.WriteExecutionNote(stopMsg);
        }

        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        PlanEnsureResult ensure = Coordinator.EnableManagedPlan(selectedBase, onAc, DateTime.UtcNow, out ReconcileResult capRes);
        LogAuditNotes(capRes);
        if (!ensure.Success)
        {
            error = ensure.Message;
            LastPlanStatusText = error;
            RestorePausedAutoPowerPlan();
            ToastRaised?.Invoke($"Managed plan failed: {error}");
            return false;
        }

        _originalPowerPlanGuid = ensure.OriginalPlanGuid;
        _managedPowerPlanGuid = ensure.ManagedPlanGuid;
        _managingPowerPlan = true;
        PersistManagedPlanStage7(ensure.ManagedPlanGuid);
        LastPlanStatusText = $"Managed plan ACTIVE (base '{ensure.BasePlanName}') — caps applied via AppCoordinator.";
        _govLogger.WriteExecutionNote($"[UI] Managed plan ENABLED via AppCoordinator: {ensure.Message}");
        PollOnce();
        ToastRaised?.Invoke($"Managed plan enabled (base: {ensure.BasePlanName}).");
        return true;
    }

    public bool RecloneManagedPowerPlan(string? basePlanName, out string? summary)
    {
        summary = null;
        if (!CanWriteHardware)
        {
            summary = !IsHardwareVerified ? HardwareCompatibility.StatusReason : "Run as Administrator to re-clone power plan.";
            LastPlanStatusText = summary;
            ToastRaised?.Invoke(summary);
            return false;
        }
        if (Coordinator.IsGovernorArmed)
        {
            summary = "Disarm Governor before re-cloning power plan.";
            LastPlanStatusText = summary;
            ToastRaised?.Invoke(summary);
            return false;
        }

        string selectedBase = !string.IsNullOrWhiteSpace(basePlanName) ? basePlanName! : Coordinator.Settings.BasePlanName;
        Coordinator.UpdateSettings(Coordinator.Settings with { BasePlanName = selectedBase }, persist: false);
        bool onAc = _powerCtrl.IsOnAcPower() ?? true;

        PlanEnsureResult ensure = Coordinator.RecloneManagedPlan(selectedBase, onAc, DateTime.UtcNow, out ReconcileResult? capRes);
        if (capRes != null) LogAuditNotes(capRes);
        if (!ensure.Success)
        {
            summary = ensure.Message;
            LastPlanStatusText = summary;
            ToastRaised?.Invoke($"Re-clone failed: {summary}");
            return false;
        }

        _managedPowerPlanGuid = ensure.ManagedPlanGuid;
        if (!_managingPowerPlan && ensure.OriginalPlanGuid != Guid.Empty)
            _originalPowerPlanGuid = ensure.OriginalPlanGuid;

        IReadOnlyList<PowerSettingDiff> diffs = WindowsPowerController.DiffNonFrequencySettings(ensure.BasePlanGuid, ensure.ManagedPlanGuid, out string? diffErr);
        string diffNote = diffErr != null ? $"diff error: {diffErr}" : $"{diffs.Count} non-freq diffs vs '{ensure.BasePlanName}'";
        summary = $"Re-cloned from '{ensure.BasePlanName}' ({diffNote}) via AppCoordinator.";
        LastPlanStatusText = summary;
        _govLogger.WriteExecutionNote($"[UI] {summary}");
        PollOnce();
        ToastRaised?.Invoke(summary);
        return true;
    }

    public void SetBasePlanName(string basePlanName)
    {
        if (string.IsNullOrWhiteSpace(basePlanName)) return;
        Coordinator.UpdateSettings(Coordinator.Settings with { BasePlanName = basePlanName.Trim() }, persist: false);
    }

    public void SetAutoReclaimExternalPlan(bool enabled)
    {
        Coordinator.UpdateSettings(Coordinator.Settings with { AutoReclaimExternalPlan = enabled }, persist: false);
    }

    public void ApplyRuntimeCpuCaps(int acE, int acP, int dcE, int dcP)
    {
        if (!CanWriteHardware)
        {
            ToastRaised?.Invoke(!IsHardwareVerified ? HardwareCompatibility.StatusReason : "Run as Administrator to apply CPU frequency caps.");
            return;
        }
        var acCaps = new CpuFreqCapProfile(Math.Max(0, acE), Math.Max(0, acP));
        var dcCaps = new CpuFreqCapProfile(Math.Max(0, dcE), Math.Max(0, dcP));
        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        ReconcileResult res = Coordinator.ApplyRuntimeProfileCaps(acCaps, dcCaps, onAc, DateTime.UtcNow);
        LogAuditNotes(res);
        LastPlanStatusText = Coordinator.ManagePowerPlan
            ? $"Applied runtime caps AC(E{acCaps.ProcFreqMaxMHz}/P{acCaps.ProcFreqMax1MHz}) · DC(E{dcCaps.ProcFreqMaxMHz}/P{dcCaps.ProcFreqMax1MHz}) via AppCoordinator."
            : $"Saved runtime caps AC(E{acCaps.ProcFreqMaxMHz}/P{acCaps.ProcFreqMax1MHz}) · DC(E{dcCaps.ProcFreqMaxMHz}/P{dcCaps.ProcFreqMax1MHz}) (enable managed plan to apply).";
        PollOnce();
        ToastRaised?.Invoke(LastPlanStatusText);
    }

    public async Task<string> RunClockProbeAsync()
    {
        if (IsClockProbing) return LastClockProbeText ?? "Clock probe already running...";
        IsClockProbing = true;
        LastClockProbeText = "Running pinned P-core & E-core clock probe in background...";
        try
        {
            string result = await Task.Run(async () =>
            {
                await _clockProbeLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    CoreClockSampleReport pRep = PerCoreClockProbe.RunPinnedProbe(PerCoreClockProbe.PcoreAffinityMask, 1000);
                    CoreClockSampleReport eRep = PerCoreClockProbe.RunPinnedProbe(PerCoreClockProbe.EcoreAffinityMask, 1000);
                    bool? onAc = _powerCtrl.IsOnAcPower();
                    string src = onAc.HasValue ? (onAc.Value ? "AC" : "Battery") : "?";
                    return $"[{DateTime.Now:HH:mm:ss} | {src}] P-pin peak/avg={pRep.PcorePeakMHz}/{pRep.PcoreAvgActiveMHz} MHz · E-pin peak/avg={eRep.EcorePeakMHz}/{eRep.EcoreAvgActiveMHz} MHz";
                }
                finally
                {
                    _clockProbeLock.Release();
                }
            }).ConfigureAwait(false);
            LastClockProbeText = result;
            _govLogger.WriteExecutionNote($"[CLOCK_PROBE] {result}");
            return result;
        }
        catch (Exception ex)
        {
            LastClockProbeText = $"Clock probe error: {ex.Message}";
            return LastClockProbeText;
        }
        finally
        {
            IsClockProbing = false;
        }
    }

    public void ResetPeaks()
    {
        _thermalGuard.ResetPeaks();
        ToastRaised?.Invoke("Peak temperatures and RPM reset.");
    }

    public void RefreshFanCurve()
    {
        if (!IsAdmin)
        {
            FanCurvePoints = [];
            FanCurveError = "Run as Administrator to read EC fan curve.";
            return;
        }

        IReadOnlyList<FanCurvePoint> pts = _wmiReader.ReadFanCurve(out string? err);
        FanCurvePoints = pts;
        FanCurveError = err;
        if (pts.Count > 0)
            ToastRaised?.Invoke($"Loaded {pts.Count}-point EC fan curve (read-only).");
        else if (!string.IsNullOrWhiteSpace(err))
            ToastRaised?.Invoke($"EC fan curve read failed: {err}");
    }

    public void SelectPowerProfile(PowerProfileId profile)
    {
        if (!RequireAdminForProfileWrite($"Power profile '{profile}'")) return;
        Coordinator.UpdateSettings(Coordinator.Settings with
        {
            SelectedPowerProfile = profile,
            PerformanceDisableDynamicBoost = profile == PowerProfileId.Performance && Coordinator.Settings.PerformanceDisableDynamicBoost
        }, persist: false);
        _govLogger.WriteExecutionNote($"[UI] Session power profile -> {profile} (runtime-only; restored on exit)");
        PollOnce();
        ToastRaised?.Invoke($"Profile -> {profile} (runtime-only; restored on exit).");
    }

    public void SelectFanProfile(FanProfileMode mode)
    {
        if (!RequireAdminForProfileWrite($"Fan mode '{mode}'")) return;
        Coordinator.UpdateSettings(Coordinator.Settings with { SelectedFanProfile = mode }, persist: false);
        _govLogger.WriteExecutionNote($"[UI] Session fan mode -> {mode} (runtime-only; restored on exit)");
        PollOnce();
        ToastRaised?.Invoke($"Fan mode -> {mode} (runtime-only; restored on exit).");
    }

    public void SetFixedFanDuty(int duty)
    {
        int clamped = Math.Clamp(duty, AppSettingsV2.MinFixedFanDuty, AppSettingsV2.MaxFixedFanDuty);
        if (!RequireAdminForProfileWrite($"Fixed fan duty {clamped}/229")) return;
        Coordinator.UpdateSettings(Coordinator.Settings with { FixedFanDuty = clamped }, persist: false);
        PollOnce();
        ToastRaised?.Invoke($"Fixed duty target -> {clamped}/229.");
    }

    public void SetPerformanceDisableDynamicBoost(bool disable)
    {
        if (!RequireAdminForProfileWrite("Dynamic Boost toggle")) return;
        Coordinator.UpdateSettings(Coordinator.Settings with { PerformanceDisableDynamicBoost = disable }, persist: false);
        _govLogger.WriteExecutionNote($"[UI] Performance Dynamic Boost OFF -> {disable} (runtime-only; restored on exit)");
        PollOnce();
        ToastRaised?.Invoke(disable ? "Dynamic Boost OFF (95 W cap requested)." : "Dynamic Boost ON (default requested).");
    }

    public void ReleaseAllOverrides()
    {
        if (!IsAdmin && !Coordinator.Reconciler.HasAnyOwnedOverride)
        {
            ToastRaised?.Invoke("Read-only mode — no active hardware overrides to release.");
            return;
        }

        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        ReconcileResult res = Coordinator.ReleaseAllOverrides(onAc, skipPlanReclaim: true, DateTime.UtcNow);
        LastReconcileResult = res;
        LogAuditNotes(res);
        _govLogger.WriteModeChange(armed: false);
        _govAlertWarningText = null;
        RestoreManagedPowerPlan();
        RestorePausedAutoPowerPlan();
        SyncThermalGuardTier();
        PollOnce();
        ToastRaised?.Invoke("All overrides released — restored baseline state.");
    }

    public void ApplySetupPreset(string setupId)
    {
        if (string.IsNullOrWhiteSpace(setupId)) return;
        SetupPreset? preset = Coordinator.Settings.Setups.FirstOrDefault(
            s => string.Equals(s.Id, setupId, StringComparison.OrdinalIgnoreCase));
        if (preset == null)
        {
            ToastRaised?.Invoke($"Setup '{setupId}' not found.");
            return;
        }

        if (!RequireAdminForProfileWrite($"Setup '{preset.Name}'")) return;

        // Clean transition order: disarm first if target setup is Log-Only
        if (!preset.ArmGovernor && Coordinator.IsGovernorArmed)
            DisarmGovernor();

        if (!Coordinator.ApplySetupBundle(preset, out string? bundleErr))
        {
            ToastRaised?.Invoke($"Setup '{preset.Name}' failed: {bundleErr}");
            return;
        }

        if (preset.ArmGovernor && !Coordinator.IsGovernorArmed)
        {
            if (!ArmGovernor(out string? armErr))
            {
                PollOnce();
                ToastRaised?.Invoke($"Setup '{preset.Name}': profile applied, but Governor failed to arm ({armErr}).");
                return;
            }
        }

        if (preset.EnableCsvLogging != _csvLogger.IsLogging)
            ToggleCsvLogging();
        if (preset.EnableGovernorLogging != _govLogger.IsLogging)
            ToggleGovLogging();

        _govLogger.WriteExecutionNote($"[UI] Applied setup '{preset.Name}' ({preset.SummaryTag})");
        PollOnce();
        ToastRaised?.Invoke($"Setup '{preset.Name}' applied ({preset.SummaryTag}).");
    }

    public void SaveCurrentAsSetup(string rawName)
    {
        string cleanName = (rawName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            ToastRaised?.Invoke("Enter a name before saving a setup.");
            return;
        }
        if (cleanName.Length > SetupPreset.MaxNameLength)
            cleanName = cleanName[..SetupPreset.MaxNameLength].Trim();

        List<SetupPreset> existing = SetupPresetCatalog.SanitizeList(Coordinator.Settings.Setups);
        SetupPreset? conflict = existing.FirstOrDefault(
            s => string.Equals(s.Name, cleanName, StringComparison.OrdinalIgnoreCase));
        if (conflict != null && conflict.IsBuiltIn)
        {
            ToastRaised?.Invoke($"Built-in name '{conflict.Name}' is reserved — choose a different name.");
            return;
        }
        if (conflict == null && existing.Count >= SetupPresetCatalog.MaxSetups)
        {
            ToastRaised?.Invoke($"Maximum of {SetupPresetCatalog.MaxSetups} setups reached — delete a custom setup first.");
            return;
        }

        AppSettingsV2 cur = Coordinator.Settings;
        var created = new SetupPreset
        {
            Id = conflict?.Id ?? SetupPresetCatalog.CreateCustomId(cleanName, existing),
            Name = cleanName,
            PowerProfile = cur.SelectedPowerProfile,
            FanProfile = cur.SelectedFanProfile,
            FixedFanDuty = cur.FixedFanDuty,
            PerformanceDisableDynamicBoost = cur.SelectedPowerProfile == PowerProfileId.Performance && cur.PerformanceDisableDynamicBoost,
            ArmGovernor = Coordinator.IsGovernorArmed,
            FanReleaseLadderEnabled = cur.FanReleaseLadder.Enabled,
            EnableCsvLogging = _csvLogger.IsLogging,
            EnableGovernorLogging = _govLogger.IsLogging,
            IsBuiltIn = false
        }.Sanitize();

        List<SetupPreset> updated = AppSettingsStore.SaveSetupsOnly(list =>
        {
            var next = new List<SetupPreset>(list);
            int idx = next.FindIndex(s => string.Equals(s.Id, created.Id, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) next[idx] = created;
            else next.Add(created);
            return next;
        });

        Coordinator.UpdateSettings(Coordinator.Settings with { Setups = updated }, persist: false);
        PollOnce();
        ToastRaised?.Invoke($"Saved setup '{created.Name}' ({created.SummaryTag}).");
    }

    public void DeleteSetupPreset(string setupId)
    {
        if (string.IsNullOrWhiteSpace(setupId)) return;
        SetupPreset? target = Coordinator.Settings.Setups.FirstOrDefault(
            s => string.Equals(s.Id, setupId, StringComparison.OrdinalIgnoreCase));
        if (target == null) return;
        if (target.IsBuiltIn)
        {
            ToastRaised?.Invoke($"Built-in setup '{target.Name}' cannot be deleted.");
            return;
        }

        List<SetupPreset> updated = AppSettingsStore.SaveSetupsOnly(list =>
            list.Where(s => !string.Equals(s.Id, target.Id, StringComparison.OrdinalIgnoreCase)).ToList());

        Coordinator.UpdateSettings(Coordinator.Settings with { Setups = updated }, persist: false);
        PollOnce();
        ToastRaised?.Invoke($"Deleted setup '{target.Name}'.");
    }

    private bool RequireAdminForProfileWrite(string actionLabel)
    {
        if (!IsHardwareVerified)
        {
            ToastRaised?.Invoke($"{actionLabel} refused — {HardwareCompatibility.StatusReason}");
            return false;
        }
        if (IsAdmin) return true;
        ToastRaised?.Invoke($"Run as Administrator to change {actionLabel}.");
        return false;
    }

    public void AcknowledgeCutoff()
    {
        _thermalGuard.ResetCutoff();
        _guardCutoffMuted = false;
        _cutoffFlashHigh = false;
        ToastRaised?.Invoke("Cutoff alarm acknowledged.");
    }

    public void MuteAlarm()
    {
        _guardCutoffMuted = true;
        ToastRaised?.Invoke("Alarm audio muted (flashing continues until acknowledged).");
    }

    public void ActivateTestSessionMode(TestSessionAlarmPreset preset)
    {
        _testSession.Activate(_thermalGuard, Coordinator.Settings.ThermalGuard, preset);
        SyncThermalGuardTier();
        _govLogger.WriteExecutionNote($"[TEST_SESSION_MODE] Activated non-persisted preset {preset.Name} (expires on exit)");
        PollOnce();
        ToastRaised?.Invoke($"Test-Session Mode ON: {preset.Name} (non-persisted; expires on exit).");
    }

    public void DeactivateTestSessionMode()
    {
        if (!_testSession.IsActive) return;
        _testSession.Deactivate(_thermalGuard);
        SyncThermalGuardTier();
        _govLogger.WriteExecutionNote("[TEST_SESSION_MODE] Expired — restored tiered baseline cutoffs.");
        PollOnce();
        ToastRaised?.Invoke("Test-Session Mode ended — tiered cutoffs restored.");
    }

    public bool ApplyGovernorThresholdsAtomic(
        string? cpuStep, string? cpuWarn, string? cpuClamp,
        string? gpuStep, string? gpuWarn, string? gpuClamp,
        out string? error)
    {
        GovernorThresholdValidationResult check = GovernorThresholdValidator.TryValidateSet(
            cpuStep, cpuWarn, cpuClamp, gpuStep, gpuWarn, gpuClamp);
        if (!check.IsValid)
        {
            error = check.ErrorMessage;
            ToastRaised?.Invoke("Thresholds rejected (no partial changes applied).");
            return false;
        }

        error = null;
        Coordinator.UpdateGovernorThresholds(Coordinator.Settings.GovernorThresholds with
        {
            CpuStepDownC = check.CpuStepDownC,
            CpuWarnC = check.CpuWarnC,
            CpuClampC = check.CpuClampC,
            GpuStepDownC = check.GpuStepDownC,
            GpuWarnC = check.GpuWarnC,
            GpuClampC = check.GpuClampC
        });
        _govLogger.WriteExecutionNote($"[UI] Atomic thresholds applied: CPU {check.CpuStepDownC}/{check.CpuWarnC}/{check.CpuClampC}°C | GPU {check.GpuStepDownC}/{check.GpuWarnC}/{check.GpuClampC}°C");
        PollOnce();
        ToastRaised?.Invoke($"Thresholds applied: CPU {check.CpuStepDownC}/{check.CpuWarnC}/{check.CpuClampC} · GPU {check.GpuStepDownC}/{check.GpuWarnC}/{check.GpuClampC}");
        return true;
    }

    public void ResetGovernorThresholdsToDefaults()
    {
        var def = new GovernorConfig();
        Coordinator.UpdateGovernorThresholds(Coordinator.Settings.GovernorThresholds with
        {
            CpuStepDownC = def.CpuStepDownC,
            CpuWarnC = def.CpuWarnC,
            CpuClampC = def.CpuClampC,
            GpuStepDownC = def.GpuStepDownC,
            GpuWarnC = def.GpuWarnC,
            GpuClampC = def.GpuClampC
        });
        PollOnce();
        ToastRaised?.Invoke("Governor thresholds reset to defaults (80/87/95 · 75/80/85).");
    }

    public void ApplyClampCaps(int modE, int modP, int modGpu, int hardE, int hardP, int hardGpu)
    {
        if (!RequireAdminForProfileWrite("Clamp caps")) return;
        GraduatedClampSettings updated = (Coordinator.Settings.GovernorClamp with
        {
            ModerateCpuCaps = new CpuFreqCapProfile(modE, modP),
            ModerateGpuMaxMHz = modGpu,
            HardCpuCaps = new CpuFreqCapProfile(hardE, hardP),
            HardGpuMaxMHz = hardGpu
        }).Sanitize();
        Coordinator.UpdateSettings(Coordinator.Settings with { GovernorClamp = updated }, persist: false);
        _govLogger.WriteExecutionNote($"[UI] Clamp tiers updated (runtime-only): Mod=E{updated.ModerateCpuCaps.ProcFreqMaxMHz}/P{updated.ModerateCpuCaps.ProcFreqMax1MHz}+{updated.ModerateGpuMaxMHz} | Hard=E{updated.HardCpuCaps.ProcFreqMaxMHz}/P{updated.HardCpuCaps.ProcFreqMax1MHz}+{updated.HardGpuMaxMHz}");
        PollOnce();
        ToastRaised?.Invoke("2-tier clamp caps updated (floors enforced, runtime-only).");
    }

    public void ApplyLadderSettings(bool enabled, int rung1, int rung2, double holdSec, double maxSlope, double retriggerSec)
    {
        FanReleaseLadderSettings updated = (Coordinator.Settings.FanReleaseLadder with
        {
            Enabled = enabled,
            Rung1FixedDuty = rung1,
            Rung2FixedDuty = rung2,
            RungHoldSec = holdSec,
            MaxStepDownSlopeCPerSec = maxSlope,
            RetriggerWindowSec = retriggerSec
        }).Sanitize();
        Coordinator.UpdateSettings(Coordinator.Settings with { FanReleaseLadder = updated }, persist: false);
        PollOnce();
        ToastRaised?.Invoke(updated.Enabled ? $"Ladder ON ({updated.Rung1FixedDuty}→{updated.Rung2FixedDuty}, {updated.RungHoldSec:F0}s)" : "Ladder OFF (direct release to profile)");
    }

    public void AcknowledgeGovernorFault()
    {
        Coordinator.Governor.AcknowledgeFault();
        PollOnce();
        ToastRaised?.Invoke("Governor SensorFault acknowledged.");
    }

    public void SetSimPreset(string presetName)
    {
        _simTickCount = 0;
        switch (presetName.ToLowerInvariant())
        {
            case "normal": _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = 65, GpuTempC = 58 }; break;
            case "warn": _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = 89, GpuTempC = 74 }; break;
            case "clamp-mod": _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = 96, GpuTempC = 86 }; break;
            case "clamp-hard": _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = 99, GpuTempC = 89 }; break;
            case "cool": _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = 68, GpuTempC = 60 }; break;
            case "missing": _simOverride = new SimulatedSensorOverride { Enabled = true, SimulateMissingCpu = true }; break;
            case "freeze": _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = 76, GpuTempC = 76, SimulateFreeze = true }; break;
            default: _simOverride = new SimulatedSensorOverride(); break;
        }
        PollOnce();
        ToastRaised?.Invoke(_simOverride.Enabled ? $"Sim Input: {presetName} (Alarms stay REAL)" : "Sim Input cleared (live sensors).");
    }

    public bool ArmGovernor(out string? error, bool isAutoArm = false)
    {
        error = null;
        if (!CanWriteHardware)
        {
            error = !IsHardwareVerified
                ? HardwareCompatibility.StatusReason
                : "Run Heimdall as Administrator to enable Governor Actions.";
            _govAlertWarningText = error;
            return false;
        }

        if (_pollTimer.Interval.TotalMilliseconds > 2000)
        {
            _pollTimer.Interval = TimeSpan.FromMilliseconds(1000);
            _govLogger.WriteExecutionNote("Poll interval reset from >2s to 1s on Governor Arm.");
            PollIntervalAdjusted?.Invoke(1000);
        }

        CompanionAppsStatus apps = _companionDetector.GetSnapshot(DateTime.UtcNow);
        if (CompanionProcessDetector.StopAutoPowerPlan(out string? pausedPath, out string stopMsg))
        {
            _pausedAutoPowerPlanPath = pausedPath;
            _govLogger.WriteExecutionNote(stopMsg);
        }
        else if (apps.AutoPowerPlanRunning)
        {
            _govLogger.WriteExecutionNote($"WARNING: AutoPowerPlan running but stop failed: {stopMsg}");
        }

        _preArmAutoReclaimState = Coordinator.Settings.AutoReclaimExternalPlan;
        if (!_preArmAutoReclaimState)
        {
            Coordinator.UpdateSettings(Coordinator.Settings with { AutoReclaimExternalPlan = true }, persist: false);
            _govLogger.WriteExecutionNote("Enabled Auto-reclaim on Heimdall plan for Governor Actions.");
        }

        bool wasManagingPlan = _managingPowerPlan;
        if (!_managingPowerPlan)
        {
            PlanEnsureResult ensure = Coordinator.EnableManagedPlan(
                Coordinator.Settings.BasePlanName,
                _powerCtrl.IsOnAcPower() ?? true,
                DateTime.UtcNow,
                out ReconcileResult capRes);
            LogAuditNotes(capRes);
            if (!ensure.Success)
            {
                error = ensure.Message;
                _govAlertWarningText = error;
                Coordinator.UpdateSettings(Coordinator.Settings with { AutoReclaimExternalPlan = _preArmAutoReclaimState }, persist: false);
                RestorePausedAutoPowerPlan();
                return false;
            }
            _originalPowerPlanGuid = ensure.OriginalPlanGuid;
            _managedPowerPlanGuid = ensure.ManagedPlanGuid;
            _managingPowerPlan = true;
            PersistManagedPlanStage7(ensure.ManagedPlanGuid);
            LastPlanStatusText = $"Managed plan ACTIVE (base '{ensure.BasePlanName}') — owned by Governor.";
        }

        _planAutoEnabledByGovernor = !wasManagingPlan;
        Coordinator.PausedAutoPowerPlanPath = _pausedAutoPowerPlanPath;
        _recentReclaimUtc.Clear();
        _tugOfWarWarningText = null;
        _tugOfWarNotified = false;
        _simulateHangStopHeartbeat = false;
        Interlocked.Exchange(ref _lastPollCompletedUtcTicks, DateTime.UtcNow.Ticks);
        Interlocked.Exchange(ref _heartbeatStallLogged, 0);

        EcTelemetry ecNow = _wmiReader.ReadSnapshot();
        if (!Coordinator.ArmGovernor(_managedPowerPlanGuid, _originalPowerPlanGuid, ecNow, DateTime.UtcNow, out error))
        {
            Coordinator.UpdateSettings(Coordinator.Settings with { AutoReclaimExternalPlan = _preArmAutoReclaimState }, persist: false);
            if (!wasManagingPlan)
                RestoreManagedPowerPlan();
            _planAutoEnabledByGovernor = false;
            RestorePausedAutoPowerPlan();
            _govAlertWarningText = $"Cannot arm Governor Actions: {error}";
            return false;
        }

        _govAlertWarningText = null;
        SyncThermalGuardTier();
        if (!isAutoArm && (BootLoopBreakerTripped || Coordinator.Settings.Stage7.ConsecutiveUncleanAutoArmBoots > 0))
        {
            BootLoopBreakerTripped = false;
            AppSettingsStore.SaveStage7SettingsOnly(s => s with { BootLoopBreakerTripped = false, ConsecutiveUncleanAutoArmBoots = 0 });
        }
        _govLogger.WriteModeChange(armed: true);
        _govLogger.WriteExecutionNote($"Governor Actions ARMED (Watchdog PID={Coordinator.Watchdog.ProcessId} live, ManagedPlan={_managedPowerPlanGuid}, GuardTier={EffectiveGuardConfig.TierLabel})");
        return true;
    }

    public void DisarmGovernor()
    {
        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        ReconcileResult res = Coordinator.DisarmGovernor(onAc, skipPlanReclaim: _planAutoEnabledByGovernor, DateTime.UtcNow);
        LogAuditNotes(res);
        _govLogger.WriteModeChange(armed: false);
        _govAlertWarningText = null;
        SyncThermalGuardTier();

        if (!_preArmAutoReclaimState && Coordinator.Settings.AutoReclaimExternalPlan)
            Coordinator.UpdateSettings(Coordinator.Settings with { AutoReclaimExternalPlan = false }, persist: false);

        if (_planAutoEnabledByGovernor)
        {
            _planAutoEnabledByGovernor = false;
            RestoreManagedPowerPlan();
            RestorePausedAutoPowerPlan();
        }
    }

    public void PollOnce()
    {
        if (_pollInProgress || _disposed) return;
        _pollInProgress = true;
        try
        {
            DateTime nowUtc = DateTime.UtcNow;
            double gapSec = (nowUtc - _lastPollUtc).TotalSeconds;
            _lastPollUtc = nowUtc;
            bool wakeGap = gapSec > Math.Max(5.0, _pollTimer.Interval.TotalSeconds * 3.0);
            bool doResumeResync = wakeGap || _pendingResumeResync;
            _pendingResumeResync = false;

            if (_managingPowerPlan)
            {
                PowerEventKind pollKind = doResumeResync ? PowerEventKind.WakeResume : PowerEventKind.Poll;
                string pollReason = doResumeResync ? $"WakeResume(gap={gapSec:F1}s)" : "poll";
                EvaluateManagedPowerPlan(pollReason, pollKind);
            }
            if (!string.IsNullOrEmpty(_tugOfWarWarningText) && nowUtc >= _tugOfWarExpiresUtc)
            {
                _tugOfWarWarningText = null;
                _tugOfWarNotified = false;
            }

            EcTelemetry ec = _wmiReader.ReadSnapshot();
            GpuTelemetry gpu = _pollNvml
                ? _nvmlReader.ReadSnapshot()
                : new GpuTelemetry { IsAvailable = false, Error = "NVML polling paused" };
            PowerPlanTelemetry power = _powerReader.ReadSnapshot();
            CpuClockTelemetry clocks = _clockReader.ReadSnapshot();
            HwinfoTelemetry hwinfo = _hwinfoReader.ReadSnapshot();
            CompanionAppsStatus apps = _companionDetector.GetSnapshot(nowUtc);
            bool onAc = power.OnAcPower ?? true;
            LastAcDrainState = _acDrainTracker.Update(nowUtc, power.OnAcPower, power.BatteryRateWatts, power.BatteryRemainingMWh);

            var (govEc, govGpu, govHwinfo) = _simOverride.ApplyForGovernor(ec, gpu, hwinfo, _simOverride.Enabled ? _simTickCount++ : 0);

            if (!Coordinator.IsGovernorArmed && _autoArm.State == DeferredAutoArmState.WaitingForSensors)
            {
                DeferredAutoArmStep autoStep = _autoArm.EvaluateTick(nowUtc, ec.IsAvailable, ec.CpuTempC, gpu.TempC ?? ec.GpuTempC, ec.GpuTempSleeping);
                if (autoStep.ShouldArmNow)
                {
                    if (ArmGovernor(out string? autoErr, isAutoArm: true))
                    {
                        _autoArm.MarkArmed(nowUtc);
                        _autoArmBootCounterIncremented = true;
                        bool tripped = false;
                        AppSettingsStore.SaveStage7SettingsOnly(s =>
                        {
                            int nextCount = s.ConsecutiveUncleanAutoArmBoots + 1;
                            tripped = nextCount >= 2;
                            return s with
                            {
                                ConsecutiveUncleanAutoArmBoots = nextCount,
                                BootLoopBreakerTripped = tripped
                            };
                        });
                        if (tripped)
                            BootLoopBreakerTripped = true;
                        ToastRaised?.Invoke("Governor auto-armed after valid EC sensor readiness.");
                    }
                    else
                    {
                        _autoArm.MarkFailed(autoErr ?? "ArmGovernor returned false");
                        ToastRaised?.Invoke($"Auto-arm failed: {autoErr}");
                    }
                }
            }

            CoordinatorTickResult tickRes = Coordinator.Tick(
                nowUtc, ec, gpu, hwinfo, govEc, govGpu, govHwinfo, onAc, apps.GccRunning, doResumeResync);

            if (_autoArmBootCounterIncremented && !_autoArmHealthyResetDone &&
                _autoArm.ShouldClearBootLoopCounter(nowUtc, Coordinator.IsGovernorArmed, tickRes.GovernorEval.State == GovernorState.SensorFault))
            {
                _autoArmHealthyResetDone = true;
                AppSettingsStore.SaveStage7SettingsOnly(s => s with { ConsecutiveUncleanAutoArmBoots = 0, BootLoopBreakerTripped = false });
                _govLogger.WriteExecutionNote("[STAGE7B] Auto-arm held healthy >=120s — boot-loop counter reset.");
            }

            // Evaluate ThermalGuard AFTER Coordinator.Tick so SensorFault / Watchdog death
            // falls back to UNARMED cutoffs on the SAME tick (zero 1-tick lag).
            SyncThermalGuardTier(tickRes.GovernorEval.State, tickRes.WatchdogDiedUnexpectedly, tickRes.WatchdogStartError);
            var (guardState, guardMsg) = _thermalGuard.Evaluate(ec, gpu, hwinfo);

            if (tickRes.ResumeResult != null) LogAuditNotes(tickRes.ResumeResult);
            LastReconcileResult = tickRes.ReconcileResult;
            LogAuditNotes(tickRes.ReconcileResult);
            if (tickRes.WatchdogDiedUnexpectedly)
            {
                _govLogger.WriteModeChange(armed: false);
                _govAlertWarningText = "Watchdog exited unexpectedly — owned hardware overrides restored.";
                _planAutoEnabledByGovernor = false;
                RestoreManagedPowerPlan();
                RestorePausedAutoPowerPlan();
                _trayManager.ShowError("Watchdog Died — Failsafe Restore", _govAlertWarningText);
                try { SystemSounds.Exclamation.Play(); } catch { /* ignore */ }
            }
            else if (!string.IsNullOrEmpty(tickRes.WatchdogStartError))
            {
                _govAlertWarningText = $"Watchdog unavailable — hardware writes blocked: {tickRes.WatchdogStartError}";
            }
            else
            {
                ReconcileResult rr = tickRes.ReconcileResult;
                if (!string.IsNullOrEmpty(rr.ExternalFanWarning))
                    _govAlertWarningText = rr.ExternalFanWarning;
                else if (!string.IsNullOrEmpty(rr.CpuCapWarning))
                    _govAlertWarningText = rr.CpuCapWarning;
                else if (!string.IsNullOrEmpty(rr.GpuLockWarning))
                    _govAlertWarningText = rr.GpuLockWarning;
                else if (!string.IsNullOrEmpty(rr.DynamicBoostWarning))
                    _govAlertWarningText = rr.DynamicBoostWarning;
                else if (tickRes.GovernorEval.State != GovernorState.SensorFault)
                    _govAlertWarningText = null;
            }

            if (tickRes.ReconcileResult.NotificationRequired)
            {
                if (tickRes.ReconcileResult.IsCriticalAlert)
                {
                    _trayManager.ShowError(tickRes.ReconcileResult.NotificationTitle, tickRes.ReconcileResult.NotificationMessage);
                    try { SystemSounds.Exclamation.Play(); } catch { /* ignore */ }
                }
                else
                {
                    _trayManager.ShowInfo(tickRes.ReconcileResult.NotificationTitle, tickRes.ReconcileResult.NotificationMessage);
                }
            }

            if (guardState == GuardState.Cutoff && _lastGuardState != GuardState.Cutoff)
                _guardCutoffMuted = false;
            _lastGuardState = guardState;

            if (guardState == GuardState.Cutoff)
            {
                _cutoffFlashHigh = !_cutoffFlashHigh;
                if (!_guardCutoffMuted && (nowUtc - _lastAlarmBeepUtc).TotalSeconds >= 2.0)
                {
                    _lastAlarmBeepUtc = nowUtc;
                    try { SystemSounds.Hand.Play(); } catch { /* ignore */ }
                }
            }
            else
            {
                _cutoffFlashHigh = false;
                if (Coordinator.IsGovernorArmed && tickRes.GovernorEval.State is GovernorState.Clamp or GovernorState.SensorFault &&
                    (nowUtc - _lastAlarmBeepUtc).TotalSeconds >= 5.0)
                {
                    _lastAlarmBeepUtc = nowUtc;
                    try { SystemSounds.Exclamation.Play(); } catch { /* ignore */ }
                }
            }

            string? mark = _pendingEventMark;
            _pendingEventMark = null;

            var snap = new TelemetrySnapshot
            {
                TimestampUtc = nowUtc,
                TimestampLocal = DateTime.Now,
                Ec = ec,
                Gpu = gpu,
                Power = power,
                CpuClocks = clocks,
                Hwinfo = hwinfo,
                CompanionApps = apps,
                GuardState = guardState,
                GuardMessage = guardMsg,
                GovernorArmed = Coordinator.IsGovernorArmed,
                GuardTier = EffectiveGuardConfig.Tier.ToString(),
                Governor = tickRes.GovernorEval,
                EventMark = mark
            };
            LatestSnapshot = snap;

            _history.Add(snap);
            if (_history.Count > MaxTrendSamples)
                _history.RemoveAt(0);

            _csvLogger.Write(snap);
            _govLogger.WriteIfRelevant(tickRes.GovernorEval, ec, gpu);
            _trayManager.UpdateTelemetry(snap, _csvLogger.IsLogging);

            // Real poll-loop completion stamp gating the watchdog heartbeat timer (15 s stall window).
            Interlocked.Exchange(ref _lastPollCompletedUtcTicks, nowUtc.Ticks);
            Interlocked.Exchange(ref _heartbeatStallLogged, 0);
            TouchWatchdogHeartbeat();

            if (_testHarnessEnabled)
                WriteTestControlStatus(snap);

            TelemetryUpdated?.Invoke(snap);
        }
        finally
        {
            _pollInProgress = false;
        }
    }

    public void ShutdownClean()
    {
        if (_shutdownDone) return;
        _shutdownDone = true;
        _explicitExit = true;
        _pollTimer.Stop();
        _testControlTimer?.Stop();
        _watchdogHeartbeatTimer?.Dispose();
        _watchdogHeartbeatTimer = null;

        ReconcileResult exitRes = Coordinator.ShutdownClean(_powerCtrl.IsOnAcPower() ?? true);
        LogAuditNotes(exitRes);
        _testSession.Deactivate(_thermalGuard);
        RestoreManagedPowerPlan();
        RestorePausedAutoPowerPlan();

        if (_autoArmBootCounterIncremented && !_autoArmHealthyResetDone)
        {
            _autoArmHealthyResetDone = true;
            try
            {
                AppSettingsStore.SaveStage7SettingsOnly(s => s with { ConsecutiveUncleanAutoArmBoots = 0, BootLoopBreakerTripped = false });
            }
            catch { /* best-effort */ }
        }

        string markerPath = GpuClockController.GetDefaultMarkerPath(AppContext.BaseDirectory);
        if (File.Exists(markerPath))
            _ = GpuClockController.ResetGpuClocks(markerPath);

        _csvLogger.Dispose();
        _govLogger.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        ShutdownClean();
        _disposed = true;
        _powerEventListener?.Dispose();
        _powerEventListener = null;
        _clockReader.Dispose();
        Coordinator.Dispose();
        _trayManager.Dispose();
        _wmiWriter.Dispose();
        _wmiReader.Dispose();
        _nvmlReader.Dispose();
        _hwinfoReader.Dispose();
    }

    private void TouchWatchdogHeartbeat()
    {
        if ((_testHarnessEnabled && _simulateHangStopHeartbeat) || _explicitExit)
            return;
        if (!Coordinator.Watchdog.IsRunning)
            return;

        DateTime nowUtc = DateTime.UtcNow;
        if (!Coordinator.Watchdog.TryPulseHeartbeat(nowUtc))
        {
            if (Interlocked.Exchange(ref _heartbeatStallLogged, 1) == 0)
            {
                double ageSec = LastPollAgeSec;
                _govLogger.WriteExecutionNote($"[WATCHDOG_HEARTBEAT_HALTED] UI/coordinator loop stalled for {ageSec:F1}s (limit {MaxPollStallBeforeStopHeartbeatSec:F0}s); withholding heartbeat.");
            }
        }
    }

    private void EvaluateManagedPowerPlan(string reason, PowerEventKind kind)
    {
        if (!_managingPowerPlan || _managedPowerPlanGuid == Guid.Empty) return;

        if (_powerCtrl.CheckExternalPlanChange(_managedPowerPlanGuid, out Guid extGuid, out string extName))
        {
            if (Coordinator.Settings.AutoReclaimExternalPlan)
            {
                DateTime nowUtc = DateTime.UtcNow;
                _recentReclaimUtc.Enqueue(nowUtc);
                while (_recentReclaimUtc.Count > 0 && (nowUtc - _recentReclaimUtc.Peek()).TotalSeconds > 15.0)
                    _recentReclaimUtc.Dequeue();

                bool curOnAc = _powerCtrl.IsOnAcPower() ?? true;
                PlanEnsureResult ensure = Coordinator.EnableManagedPlan(
                    Coordinator.Settings.BasePlanName, curOnAc, nowUtc, out ReconcileResult capRes);
                LogAuditNotes(capRes);
                if (ensure.Success)
                {
                    _managedPowerPlanGuid = ensure.ManagedPlanGuid;
                    _lastExternalWarnedGuid = Guid.Empty;
                    _externalPlanWarningText = null;
                    _hasExternalPlanDrift = false;
                    _powerDebouncer.RecordApplied(curOnAc, nowUtc);
                    if (_recentReclaimUtc.Count >= 3)
                    {
                        _tugOfWarWarningText = $"WARNING: Power plan tug-of-war detected — reclaimed '{extName}' {_recentReclaimUtc.Count}x in 15s (check AutoPowerPlan).";
                        _tugOfWarExpiresUtc = nowUtc.AddSeconds(15);
                        if (!_tugOfWarNotified)
                        {
                            _tugOfWarNotified = true;
                            _trayManager.ShowWarning("Power Plan Tug-of-War", _tugOfWarWarningText);
                            _govLogger.WriteExecutionNote(_tugOfWarWarningText);
                        }
                    }
                    _govLogger.WriteExecutionNote($"AUTO-RECLAIM[{reason}] reclaimed from '{extName}' ({extGuid})");
                }
            }
            else
            {
                _hasExternalPlanDrift = true;
                _externalPlanWarningText = $"WARNING: Active power plan changed externally to '{extName}' ({extGuid}). Click Reclaim Plan on Page 05 or enable Auto-reclaim.";
                LastPlanStatusText = $"External change: '{extName}' ({extGuid})";
                if (_lastExternalWarnedGuid != extGuid)
                {
                    _lastExternalWarnedGuid = extGuid;
                    _trayManager.ShowWarning("Power Plan Changed Externally", $"Active plan switched to '{extName}'. Click Reclaim Plan or enable Auto-reclaim.");
                    _govLogger.WriteExecutionNote($"EXTERNAL_CHANGE_WARN[{reason}] Active plan is now '{extName}' ({extGuid})");
                }
            }
            return;
        }

        if (_lastExternalWarnedGuid != Guid.Empty || !string.IsNullOrEmpty(_externalPlanWarningText) || _hasExternalPlanDrift)
        {
            _lastExternalWarnedGuid = Guid.Empty;
            _externalPlanWarningText = null;
            _hasExternalPlanDrift = false;
            _govLogger.WriteExecutionNote($"EXTERNAL_CHANGE_CLEARED[{reason}] Active plan is Heimdall ({_managedPowerPlanGuid}) again.");
        }

        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        PowerEventDecision dec = _powerDebouncer.Evaluate(kind, onAc, DateTime.UtcNow);
        if (!dec.ShouldApply)
            return;

        ReconcileResult acdcRes = Coordinator.ApplyProfileCpuCaps(onAc, DateTime.UtcNow);
        LogAuditNotes(acdcRes);
        _powerDebouncer.RecordApplied(onAc, DateTime.UtcNow);
        LastPlanStatusText = string.IsNullOrEmpty(acdcRes.CpuCapWarning)
            ? $"[{reason}] Synced {(onAc ? "AC" : "DC")} caps via AppCoordinator."
            : acdcRes.CpuCapWarning;
    }

    private void RestoreManagedPowerPlan()
    {
        if (!_managingPowerPlan) return;
        _managingPowerPlan = false;
        _powerDebouncer.Reset();
        _lastExternalWarnedGuid = Guid.Empty;
        _externalPlanWarningText = null;
        _tugOfWarWarningText = null;
        _tugOfWarNotified = false;
        _hasExternalPlanDrift = false;
        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        bool ok = Coordinator.DisableManagedPlan(onAc, DateTime.UtcNow, out string msg);
        LastPlanStatusText = ok ? msg : $"Restore plan warning: {msg}";
        _govLogger.WriteExecutionNote($"[PLAN] RestoreManagedPowerPlan Ok={ok}: {msg}");
    }

    private void RestorePausedAutoPowerPlan()
    {
        if (string.IsNullOrWhiteSpace(_pausedAutoPowerPlanPath)) return;
        string path = _pausedAutoPowerPlanPath;
        _pausedAutoPowerPlanPath = null;
        Coordinator.PausedAutoPowerPlanPath = null;
        if (Coordinator.Watchdog.IsRunning)
            Coordinator.Watchdog.ClearPausedAutoPowerPlanPath();
        if (CompanionProcessDetector.TryRelaunchAutoPowerPlan(path, out string msg))
            _govLogger.WriteExecutionNote(msg);
    }

    private void LogAuditNotes(ReconcileResult res)
    {
        foreach (string note in res.AuditNotes)
            _govLogger.WriteExecutionNote(note);
    }

    private void CheckStaleWatchdogStateOnStartup()
    {
        var stale = WatchdogProtocol.FindStaleUnrecoveredStates(GetLogsDirectory(), Environment.ProcessId);
        if (stale.Count == 0) return;

        if (!IsAdmin)
        {
            _startupAlertWarningText = $"Found {stale.Count} crash-orphaned watchdog state(s) — relaunch as Administrator to restore hardware.";
            _govLogger.WriteExecutionNote($"STARTUP_CRASH_RECOVERY_NEEDS_ADMIN: {_startupAlertWarningText}");
            _trayManager.ShowWarning("Crash Recovery Requires Admin", _startupAlertWarningText);
            return;
        }

        using var mutex = new EcWriteMutex(EcWriteMutex.DefaultGlobalMutexName, msg => _govLogger.WriteExecutionNote(msg));
        var recoveredNotes = new List<string>();
        int incompleteCount = 0;

        foreach (var (statePath, state) in stale)
        {
            bool mustRelease = false;
            try
            {
                (_, mustRelease) = mutex.AcquireForWrite(EcWriteMutex.DefaultWriterWaitMs, msg => _govLogger.WriteExecutionNote(msg));
                var ops = new LiveFailsafeHardwareOps(_wmiReader, _wmiWriter);
                FailsafeRestoreResult res = HardwareFailsafeRestorer.Restore(state, statePath, ops, msg => _govLogger.WriteExecutionNote(msg));
                recoveredNotes.Add(Path.GetFileName(statePath));
                if (res.AllSucceeded)
                {
                    string hbFn = WatchdogProtocol.ResolveHeartbeatFileName(Path.GetFileName(statePath));
                    WatchdogProtocol.CleanupWatchdogFiles(statePath, Path.Combine(GetLogsDirectory(), hbFn));
                }
                else
                {
                    incompleteCount++;
                    WatchdogProtocol.SaveState(statePath, state with { RecoveryCompleted = false });
                }
            }
            finally
            {
                mutex.ReleaseSafe(mustRelease);
            }
        }

        string summary = incompleteCount == 0
            ? $"Recovered {stale.Count} crash-orphaned watchdog state(s): {string.Join(", ", recoveredNotes)}"
            : $"Partially recovered {stale.Count} crash-orphaned watchdog state(s) ({incompleteCount} incomplete): {string.Join(", ", recoveredNotes)}";
        _startupAlertWarningText = incompleteCount > 0 ? summary : null;
        _govLogger.WriteExecutionNote($"STARTUP_CRASH_RECOVERY: {summary}");
        _trayManager.ShowWarning(
            incompleteCount == 0 ? "Recovered Crash-Orphaned Hardware State" : "Incomplete Crash Recovery",
            summary);
    }

    private void CheckStaleGpuLockOnStartup()
    {
        if (!IsAdmin) return;
        string markerPath = GpuClockController.GetDefaultMarkerPath(AppContext.BaseDirectory);
        if (GpuClockController.TryRecoverStaleLockOnStartup(markerPath, out string msg))
        {
            _govLogger.WriteExecutionNote($"STARTUP_GPU_LOCK_RECOVERY: {msg}");
            _trayManager.ShowWarning("Recovered Stale GPU Clock Lock", msg);
        }
    }

    private void ProcessTestControlCommands()
    {
        if (!_testHarnessEnabled || string.IsNullOrEmpty(_testControlPath) || !File.Exists(_testControlPath))
            return;

        List<string> lines;
        try
        {
            using var fs = new FileStream(_testControlPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            lines = [];
            while (sr.ReadLine() is { } line) lines.Add(line);
        }
        catch { return; }

        if (lines.Count < _testControlLineCursor)
            _testControlLineCursor = 0;

        while (_testControlLineCursor < lines.Count)
        {
            string cmd = lines[_testControlLineCursor++].Trim();
            if (string.IsNullOrWhiteSpace(cmd) || cmd.StartsWith('#')) continue;

            switch (cmd.ToLowerInvariant())
            {
                case "start-gov-log":
                    if (!_govLogger.IsLogging)
                        _govLogger.Start(Path.Combine(GetLogsDirectory(), $"governor-{DateTime.Now:yyyyMMdd-HHmmss}.log"), Coordinator.Governor.Config);
                    break;
                case "stop-gov-log":
                    if (_govLogger.IsLogging) _govLogger.Stop();
                    break;
                case "arm":
                    _ = ArmGovernor(out _);
                    break;
                case "disarm":
                    DisarmGovernor();
                    break;
                case "normal": SetSimTemps(65, 58); break;
                case "warn": SetSimTemps(89, 74); break;
                case "clamp": SetSimTemps(96, 86); break;
                case "clamp-hard": SetSimTemps(99, 89); break;
                case "cool": SetSimTemps(68, 60); break;
                case "missing":
                    _simTickCount = 0;
                    _simOverride = new SimulatedSensorOverride { Enabled = true, SimulateMissingCpu = true };
                    PollOnce();
                    break;
                case "freeze":
                    _simTickCount = 0;
                    _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = 76, GpuTempC = 76, SimulateFreeze = true };
                    PollOnce();
                    break;
                case "clear-sim":
                    _simOverride = new SimulatedSensorOverride();
                    _simTickCount = 0;
                    PollOnce();
                    break;
                case "ack-fault":
                    Coordinator.Governor.AcknowledgeFault();
                    PollOnce();
                    break;
                case string ac when ac.StartsWith("analyze-csv ", StringComparison.Ordinal):
                    string csvPath = cmd["analyze-csv ".Length..].Trim().Trim('"');
                    _lastBgAnalysisLine = null;
                    _govLogger.WriteExecutionNote($"[BG_ANALYSIS_START] path={csvPath} pollAge={LastPollAgeSec:F2}s");
                    _ = Task.Run(async () =>
                    {
                        var (report, scan, err, metrics) = await AnalyzeLastCsvAsync(csvPath).ConfigureAwait(false);
                        double uiDispatchMs = 0.0;
                        var disp = System.Windows.Application.Current?.Dispatcher;
                        if (disp != null)
                        {
                            await disp.InvokeAsync(() =>
                            {
                                var uiSw = Stopwatch.StartNew();
                                AnalysisCompleted?.Invoke(report, scan, err, metrics);
                                uiSw.Stop();
                                uiDispatchMs = uiSw.Elapsed.TotalMilliseconds;
                            });
                        }
                        if (err == null && metrics != null)
                        {
                            string doneLine = $"[BG_ANALYSIS_DONE] rows={scan?.TotalRows ?? 0} cutoffs={scan?.CutoffRowCount ?? 0} elapsedMs={metrics.ElapsedMs} uiDispatchMs={uiDispatchMs:F2} startWsMb={metrics.StartWsMb:F2} peakWsMb={metrics.PeakWsMb:F2} deltaWsMb={metrics.DeltaWsMb:F2} pollAge={LastPollAgeSec:F2}s maxPollAgeDuringScan={metrics.MaxPollAgeDuringScanSec:F2}s wdAlive={Coordinator.Watchdog.IsRunning}";
                            _lastBgAnalysisLine = doneLine;
                            _govLogger.WriteExecutionNote(doneLine);
                        }
                        else
                        {
                            string errLine = $"[BG_ANALYSIS_ERROR] err={err}";
                            _lastBgAnalysisLine = errLine;
                            _govLogger.WriteExecutionNote(errLine);
                        }
                    });
                    break;
                case string p when p.StartsWith("profile ", StringComparison.Ordinal):
                    if (Enum.TryParse<PowerProfileId>(p["profile ".Length..].Trim(), true, out PowerProfileId pid))
                    {
                        Coordinator.UpdateSettings(Coordinator.Settings with { SelectedPowerProfile = pid }, persist: false);
                        PollOnce();
                    }
                    break;
                case string fm when fm.StartsWith("fan ", StringComparison.Ordinal):
                    string[] fp = fm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (fp.Length >= 2 && Enum.TryParse<FanProfileMode>(fp[1], true, out FanProfileMode fmode))
                    {
                        int duty = fp.Length >= 3 && int.TryParse(fp[2], out int dv)
                            ? Math.Clamp(dv, AppSettingsV2.MinFixedFanDuty, AppSettingsV2.MaxFixedFanDuty)
                            : Coordinator.Settings.FixedFanDuty;
                        Coordinator.UpdateSettings(Coordinator.Settings with { SelectedFanProfile = fmode, FixedFanDuty = duty }, persist: false);
                        PollOnce();
                    }
                    break;
                case "ladder-on":
                    Coordinator.UpdateSettings(Coordinator.Settings with { FanReleaseLadder = Coordinator.Settings.FanReleaseLadder with { Enabled = true } }, persist: false);
                    break;
                case "ladder-off":
                    Coordinator.UpdateSettings(Coordinator.Settings with { FanReleaseLadder = Coordinator.Settings.FanReleaseLadder with { Enabled = false } }, persist: false);
                    break;
                case "dynboost-off":
                    SetPerformanceDisableDynamicBoost(true);
                    break;
                case "dynboost-on":
                    SetPerformanceDisableDynamicBoost(false);
                    break;
                case "manage-plan-on":
                    if (!_managingPowerPlan) _ = ToggleManagedPowerPlan(Coordinator.Settings.BasePlanName, out _);
                    break;
                case "manage-plan-off":
                    if (_managingPowerPlan) _ = ToggleManagedPowerPlan(Coordinator.Settings.BasePlanName, out _);
                    break;
                case "release-all":
                    ReleaseAllOverrides();
                    break;
                case "hang": _simulateHangStopHeartbeat = true; break;
                case "unhang": _simulateHangStopHeartbeat = false; break;
                case string s when s == "hang-ui" || s.StartsWith("hang-ui ", StringComparison.Ordinal):
                    int hangSec = 40;
                    string[] hp = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (hp.Length >= 2 && int.TryParse(hp[1], out int parsedSec))
                        hangSec = Math.Clamp(parsedSec, 1, 120);
                    _govLogger.WriteExecutionNote($"[TEST_CONTROL] Blocking UI thread for {hangSec}s");
                    Thread.Sleep(hangSec * 1000);
                    break;
                case "pause-before-write":
                    Volatile.Write(ref _armedTestPausePoint, "before-write");
                    TryDeleteFile(_testPausedPath);
                    break;
                case "pause-after-write-before-readback":
                    Volatile.Write(ref _armedTestPausePoint, "after-write-before-readback");
                    TryDeleteFile(_testPausedPath);
                    break;
                case "pause-clear":
                    Volatile.Write(ref _armedTestPausePoint, null);
                    TryDeleteFile(_testPausedPath);
                    break;
                case "exit":
                    ExitRequested?.Invoke();
                    return;
            }
        }
    }

    private void SetSimTemps(int cpu, int gpu)
    {
        _simTickCount = 0;
        _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = cpu, GpuTempC = gpu };
        PollOnce();
    }

    private void TriggerTestHarnessPause(string pausePoint, string target)
    {
        if (!_testHarnessEnabled || string.IsNullOrEmpty(_testPausedPath)) return;
        if (!string.Equals(Volatile.Read(ref _armedTestPausePoint), pausePoint, StringComparison.Ordinal)) return;
        if (Interlocked.CompareExchange(ref _armedTestPausePoint, null, pausePoint) != pausePoint) return;

        try
        {
            string tmp = _testPausedPath + ".tmp";
            string payload = string.Join(Environment.NewLine,
                $"PausePoint={pausePoint}",
                $"Target={target}",
                $"Pid={Environment.ProcessId}",
                $"WatchdogAlive={Coordinator.Watchdog.IsRunning}",
                $"WatchdogPid={Coordinator.Watchdog.ProcessId?.ToString() ?? ""}",
                $"WatchdogStatePath={Coordinator.Watchdog.StatePath}",
                $"TimestampLocal={DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}") + Environment.NewLine;
            File.WriteAllText(tmp, payload, new UTF8Encoding(false));
            File.Move(tmp, _testPausedPath, overwrite: true);
        }
        catch { /* ignore */ }

        Thread.Sleep(60_000);
    }

    private void WriteTestControlStatus(TelemetrySnapshot s)
    {
        if (!_testHarnessEnabled || string.IsNullOrEmpty(_testStatusPath)) return;
        try
        {
            string content = string.Join(Environment.NewLine,
                $"TimestampLocal={s.TimestampLocal:yyyy-MM-dd HH:mm:ss.fff}",
                $"Pid={Environment.ProcessId}",
                $"Ui=SwissBlueprint",
                $"IsAdmin={IsAdmin}",
                $"Armed={Coordinator.IsGovernorArmed}",
                $"WatchdogPid={Coordinator.Watchdog.ProcessId?.ToString() ?? ""}",
                $"WatchdogAlive={Coordinator.Watchdog.IsRunning}",
                $"LastPollAgeSec={LastPollAgeSec:F2}",
                $"WatchdogStatePath={Coordinator.Watchdog.StatePath}",
                $"FanOverrideOwned={Coordinator.Reconciler.FixedFanOverrideOwned}",
                $"PreservedExternalTurbo={Coordinator.Reconciler.PreservedExternalTurbo}",
                $"GpuLockApplied={Coordinator.Reconciler.GpuLockApplied}",
                $"HasAnyOwnedOverride={Coordinator.Reconciler.HasAnyOwnedOverride}",
                $"Profile={Coordinator.Settings.SelectedPowerProfile}",
                $"FanMode={Coordinator.Settings.SelectedFanProfile}",
                $"LadderRung={Coordinator.FanLadder.CurrentRung}",
                $"LadderDuty={Coordinator.FanLadder.ActiveFixedDuty?.ToString() ?? ""}",
                $"ClampTier={Coordinator.Governor.ClampTier}",
                $"GovState={s.Governor?.StateDisplayName ?? ""}",
                $"Plan={s.Power.ActivePlanName ?? ""}",
                $"OnAc={s.Power.OnAcPower?.ToString() ?? ""}",
                $"FixedFan={s.Ec.FixedFanStatus?.ToString() ?? "--"}/{s.Ec.FixedFanSpeed?.ToString() ?? "--"}",
                $"DynamicBoostOff={Coordinator.Reconciler.DynamicBoostOffApplied}",
                $"AutoPowerPlanRunning={s.CompanionApps?.AutoPowerPlanRunning ?? false}",
                $"TugOfWarAlert={_tugOfWarWarningText ?? ""}",
                $"GovLogPath={_govLogger.FilePath ?? ""}",
                $"LastBgAnalysis={_lastBgAnalysisLine ?? ""}",
                $"Alert={SecondaryAlertText ?? ""}") + Environment.NewLine;

            using var fs = new FileStream(_testStatusPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            using var sw = new StreamWriter(fs, new UTF8Encoding(false));
            sw.Write(content);
        }
        catch { /* best-effort */ }
    }

    private static string GetLogsDirectory() => AppPaths.ResolveLogsDirectory();

    private void RunBootPlanRecoveryOnStartup()
    {
        BootPlanRecoveryResult res = BootPlanRecoveryService.RecoverIfNeeded(
            Coordinator.Settings, CanWriteHardware, new LiveBootPlanRecoveryOps(_powerCtrl));
        LastBootRecoveryResult = res;
        BootRecoveryStatusText = res.Summary;
        foreach (string n in res.Notes)
            _govLogger.WriteExecutionNote($"[BOOT_RECOVERY] {n}");

        if (res.RecoveredCaps || res.RestoredActivePlan || res.HadFailure)
        {
            try
            {
                AppSettingsStore.SaveStage7SettingsOnly(s => s with { LastBootRecoverySummary = res.Summary });
            }
            catch { /* best-effort */ }
            ToastRaised?.Invoke(res.Summary);
        }
    }

    private void PersistManagedPlanStage7(Guid managedGuid)
    {
        PowerProfileSpec spec = Coordinator.Settings.GetSelectedProfile();
        try
        {
            AppSettingsStore.SaveStage7SettingsOnly(s => s with
            {
                ManagedPlanGuid = managedGuid.ToString(),
                LastKnownNormalAcCaps = spec.AcCpuCaps,
                LastKnownNormalDcCaps = spec.BatteryCpuCaps
            });
        }
        catch { /* best-effort */ }
    }

    private async Task QueryAutostartStatusAsync()
    {
        AutostartTaskQueryResult q = await Task.Run(() => AutostartTaskService.QueryStatus(new LiveSchtasksRunner()));
        AutostartTaskInstalled = q.IsInstalled;
        AutostartStatusText = q.StatusText;
        if (q.IsInstalled)
            AutostartStartMinimized = q.StartMinimized;
        if (LatestSnapshot != null)
            _uiDispatcher?.BeginInvoke(() => TelemetryUpdated?.Invoke(LatestSnapshot));
    }

    public void EnableAutostartTask()
    {
        if (!IsHardwareVerified)
        {
            AutostartStatusText = HardwareCompatibility.StatusReason;
            ToastRaised?.Invoke(HardwareCompatibility.StatusReason);
            return;
        }
        string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "Heimdall.App.exe");
        AutostartTaskOpResult res = AutostartTaskService.Register(
            exePath, AutostartStartMinimized, IsAdmin, new LiveSchtasksRunner(), requireProgramFilesPrefix: true);
        if (res.Success)
        {
            AutostartTaskInstalled = true;
            AutostartStatusText = AutostartStartMinimized
                ? "Registered (elevated, start minimized)"
                : "Registered (elevated, show window)";
            AppSettingsStore.SaveStage7SettingsOnly(s => s with
            {
                AutostartDecisionPending = false,
                AutostartEnabled = true,
                StartMinimizedToTray = AutostartStartMinimized
            });
        }
        else
        {
            AutostartStatusText = res.Message;
        }
        ToastRaised?.Invoke(res.Message);
    }

    public void DisableAutostartTask()
    {
        AutostartTaskOpResult res = AutostartTaskService.Unregister(IsAdmin, new LiveSchtasksRunner());
        if (res.Success)
        {
            AutostartTaskInstalled = false;
            AutostartStatusText = "Not registered";
            AppSettingsStore.SaveStage7SettingsOnly(s => s with
            {
                AutostartDecisionPending = false,
                AutostartEnabled = false
            });
        }
        else
        {
            AutostartStatusText = res.Message;
        }
        ToastRaised?.Invoke(res.Message);
    }

    public void SetStartMinimized(bool startMinimized)
    {
        AutostartStartMinimized = startMinimized;
        AppSettingsStore.SaveStage7SettingsOnly(s => s with { StartMinimizedToTray = startMinimized });
        if (AutostartTaskInstalled && IsAdmin && IsInstallPathSecure)
            EnableAutostartTask();
    }

    public void SetAutoArmOnLaunch(bool enabled)
    {
        if (enabled && !IsHardwareVerified)
        {
            ToastRaised?.Invoke(HardwareCompatibility.StatusReason);
            return;
        }
        AutoArmOnLaunchEnabled = enabled;
        AppSettingsStore.SaveStage7SettingsOnly(s => s with { AutoArmGovernorOnLaunch = enabled });
        if (!enabled)
            _autoArm.CancelByUser();
        ToastRaised?.Invoke(enabled
            ? "Auto-arm on launch ENABLED (takes effect next launch after 3 valid EC ticks)."
            : "Auto-arm on launch DISABLED (manual arm required each launch).");
    }

    public void ResetBootLoopBreaker()
    {
        BootLoopBreakerTripped = false;
        _autoArm.ResetBreaker();
        AppSettingsStore.SaveStage7SettingsOnly(s => s with
        {
            BootLoopBreakerTripped = false,
            ConsecutiveUncleanAutoArmBoots = 0
        });
        ToastRaised?.Invoke("Boot-loop breaker reset.");
    }

    private static void TryDeleteFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }

    private static string? ResolveWatchdogExePath() =>
        AppPaths.ResolveWatchdogExePath(
            AppContext.BaseDirectory,
#if DEBUG
            allowDevTreeFallback: true);
#else
            allowDevTreeFallback: false);
#endif
}
