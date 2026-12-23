using System.Collections.ObjectModel;
using System.Windows.Input;
using Heimdall.Core.Models;
using Heimdall.Core.Services;

namespace Heimdall.App.ViewModels;

public enum WorkstationPage
{
    Overview,
    Profiles,
    ThermalSafety,
    TelemetryLogs,
    PowerBattery
}

public sealed class SetupPresetItemViewModel : ObservableObject
{
    private string _name = string.Empty;
    private string _summaryTag = string.Empty;
    private string _tooltip = string.Empty;
    private bool _isBuiltIn;
    private bool _isActive;
    private bool _isArmedSetup;

    public string Id { get; init; } = string.Empty;
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string SummaryTag { get => _summaryTag; set => SetProperty(ref _summaryTag, value); }
    public string Tooltip { get => _tooltip; set => SetProperty(ref _tooltip, value); }
    public bool IsBuiltIn
    {
        get => _isBuiltIn;
        set
        {
            if (SetProperty(ref _isBuiltIn, value))
                OnPropertyChanged(nameof(CanDelete));
        }
    }
    public bool CanDelete => !IsBuiltIn;
    public bool IsActive { get => _isActive; set => SetProperty(ref _isActive, value); }
    public bool IsArmedSetup { get => _isArmedSetup; set => SetProperty(ref _isArmedSetup, value); }
}

/// <summary>
/// Pure view-state model for the Swiss Blueprint (HEIMDALL) shell window.
/// Holds zero hardware logic; all telemetry arrives from AppShellRuntime / AppCoordinator.
/// </summary>
public sealed class ShellViewModel : ObservableObject
{
    private WorkstationPage _activePage = WorkstationPage.Overview;
    private bool _isAdmin;
    private bool _isHardwareVerified = true;
    private bool _biosAcceptedByUser;
    private bool _requiresBiosAcceptance;
    private string _acceptBiosButtonText = "Accept BIOS Risk";
    private string _unitIdentityText = "UNIT // UNKNOWN MODEL";
    private string _unitSpecSubtitleText = "DMI pending...";
    private string _adminBadgeText = "READ-ONLY";
    private string _powerSourceBadgeText = "AC 230W";
    private string _dgpuBadgeText = "dGPU: --";
    private string _chargeStopBadgeText = "Stop: --%";
    private string _watchdogPulseText = "● WD STANDBY";
    private bool _watchdogLive;
    private string _linkEcText = "--";
    private string _linkNvmlText = "--";
    private string _linkHwinfoText = "--";
    private string _linkPlanText = "--";
    private bool _pollNvml = true;
    private int _pollIntervalMs = 1000;
    private int _trayBehaviorIndex;
    private int _eventMarkCount;
    private string _markEventButtonText = "Mark Event (Ctrl+Shift+M)";
    private bool _navAlertVisible;
    private string _navFloorBadgeText = "SAFE";
    private string _navGovBadgeText = "LOG";
    private string _navLogBadgeText = "IDLE";
    private string _navBattBadgeText = "--%";
    private bool _cutoffAlertVisible;
    private string _cutoffAlertText = string.Empty;
    private bool _cutoffFlashHigh;
    private bool _secondaryAlertVisible;
    private string _secondaryAlertText = string.Empty;
    private string _toastText = string.Empty;
    private bool _toastVisible;
    private string _liveShellSummaryText = "Waiting for first telemetry poll...";
    private string _memJuncAdvisoryText = "GPU MemJunc: -- (enable HWiNFO SHM)";
    private bool _memJuncAdvisoryHot;
    private bool _hasAnyActiveOverride;
    private bool _testSessionBannerVisible;
    private string _testSessionBannerText = string.Empty;
    private bool _isSavingSetup;
    private string _newSetupName = string.Empty;

    public ObservableCollection<SetupPresetItemViewModel> SetupPresets { get; } = new();

    public OverviewViewModel Overview { get; } = new();
    public ProfilesViewModel Profiles { get; }
    public ThermalSafetyViewModel ThermalSafety { get; }
    public TelemetryLogsViewModel TelemetryLogs { get; }
    public PowerBatteryViewModel PowerBattery { get; }

    public WorkstationPage ActivePage
    {
        get => _activePage;
        set
        {
            if (SetProperty(ref _activePage, value))
            {
                OnPropertyChanged(nameof(ActivePageCode));
                OnPropertyChanged(nameof(ActivePageTitle));
                OnPropertyChanged(nameof(ActivePageSubtitle));
                OnPropertyChanged(nameof(ActivePageIncrementNote));
                OnPropertyChanged(nameof(IsOverviewActive));
                OnPropertyChanged(nameof(IsProfilesActive));
                OnPropertyChanged(nameof(IsSafetyActive));
                OnPropertyChanged(nameof(IsLogsActive));
                OnPropertyChanged(nameof(IsPowerActive));
            }
        }
    }

    public bool IsOverviewActive => ActivePage == WorkstationPage.Overview;
    public bool IsProfilesActive => ActivePage == WorkstationPage.Profiles;
    public bool IsSafetyActive => ActivePage == WorkstationPage.ThermalSafety;
    public bool IsLogsActive => ActivePage == WorkstationPage.TelemetryLogs;
    public bool IsPowerActive => ActivePage == WorkstationPage.PowerBattery;

    public string ActivePageCode => ActivePage switch
    {
        WorkstationPage.Overview => "01 // OVERVIEW & TELEMETRY",
        WorkstationPage.Profiles => "02 // PROFILES & CURVES",
        WorkstationPage.ThermalSafety => "03 // THERMAL SAFETY",
        WorkstationPage.TelemetryLogs => "04 // TELEMETRY & LOGS",
        WorkstationPage.PowerBattery => "05 // POWER & BATTERY",
        _ => "01 // OVERVIEW"
    };

    public string ActivePageTitle => ActivePage switch
    {
        WorkstationPage.Overview => "Live System Overview & Telemetry",
        WorkstationPage.Profiles => "Power Profiles, Safety Matrix & Fan Curve",
        WorkstationPage.ThermalSafety => "Temperature Governor, Ladder & Alarm Guard",
        WorkstationPage.TelemetryLogs => "Telemetry Logging, Event Marks & Forensics",
        WorkstationPage.PowerBattery => "Battery Charge Stop & Managed Power Plan",
        _ => "Overview"
    };

    public string ActivePageSubtitle => ActivePage switch
    {
        WorkstationPage.Overview => "EC WMI, NVML, HWiNFO64 SHM (including MemJunc advisory), fans, and active overrides",
        WorkstationPage.Profiles => "Performance / Balanced / Cool / Efficiency profiles, 5×4 Fan×Power interlocks, read-only EC curve",
        WorkstationPage.ThermalSafety => "2-tier clamp, staged fan release ladder, latched cutoffs, and Sim Input bar",
        WorkstationPage.TelemetryLogs => "1 Hz CSV & governor logs, Ctrl+Shift+M marks, full-CSV cutoff scan, Event 41 forensics",
        WorkstationPage.PowerBattery => "Charge stop limit (Policy=4), Heimdall AC/DC caps, dGPU sleep, companion apps",
        _ => string.Empty
    };

    public string ActivePageIncrementNote => ActivePage switch
    {
        WorkstationPage.Overview => "Increment 2: KPI cards, 120-sample trend chart, active overrides pill, and Reset Peaks.",
        WorkstationPage.Profiles => "Increment 3: 5×4 Fan×Power safety matrix, profile cards (provisional tags), Dynamic Boost toggle, read-only EC curve.",
        WorkstationPage.ThermalSafety => "Increment 4: Governor Arm/Disarm, threshold boxes (no LostFocus snap), 2-tier clamp, ladder controls, Sim Input drawer.",
        WorkstationPage.TelemetryLogs => "Increment 5: CSV/Gov log controls, mark list, full-CSV cutoff analyzer, companion-app status, crash forensics.",
        WorkstationPage.PowerBattery => "Increment 6: Charge stop slider/presets, managed plan controls, AC/DC caps readout, dGPU sleep monitor.",
        _ => string.Empty
    };

    public bool IsAdmin { get => _isAdmin; set { if (SetProperty(ref _isAdmin, value)) { OnPropertyChanged(nameof(AdminBadgeOk)); OnPropertyChanged(nameof(CanAcceptBiosRisk)); } } }
    public bool IsHardwareVerified { get => _isHardwareVerified; set { if (SetProperty(ref _isHardwareVerified, value)) OnPropertyChanged(nameof(AdminBadgeOk)); } }
    public bool BiosAcceptedByUser { get => _biosAcceptedByUser; set { if (SetProperty(ref _biosAcceptedByUser, value)) OnPropertyChanged(nameof(AdminBadgeOk)); } }
    public bool RequiresBiosAcceptance { get => _requiresBiosAcceptance; set { if (SetProperty(ref _requiresBiosAcceptance, value)) OnPropertyChanged(nameof(CanAcceptBiosRisk)); } }
    public bool CanAcceptBiosRisk => IsAdmin && RequiresBiosAcceptance;
    public string AcceptBiosButtonText { get => _acceptBiosButtonText; set => SetProperty(ref _acceptBiosButtonText, value); }
    public string UnitIdentityText { get => _unitIdentityText; set => SetProperty(ref _unitIdentityText, value); }
    public string UnitSpecSubtitleText { get => _unitSpecSubtitleText; set => SetProperty(ref _unitSpecSubtitleText, value); }
    public bool AdminBadgeOk => IsAdmin && IsHardwareVerified && !BiosAcceptedByUser;
    public string AdminBadgeText { get => _adminBadgeText; set => SetProperty(ref _adminBadgeText, value); }
    public string PowerSourceBadgeText { get => _powerSourceBadgeText; set => SetProperty(ref _powerSourceBadgeText, value); }
    public string DgpuBadgeText { get => _dgpuBadgeText; set => SetProperty(ref _dgpuBadgeText, value); }
    public string ChargeStopBadgeText { get => _chargeStopBadgeText; set => SetProperty(ref _chargeStopBadgeText, value); }
    public string WatchdogPulseText { get => _watchdogPulseText; set => SetProperty(ref _watchdogPulseText, value); }
    public bool WatchdogLive { get => _watchdogLive; set => SetProperty(ref _watchdogLive, value); }
    public string LinkEcText { get => _linkEcText; set => SetProperty(ref _linkEcText, value); }
    public string LinkNvmlText { get => _linkNvmlText; set => SetProperty(ref _linkNvmlText, value); }
    public string LinkHwinfoText { get => _linkHwinfoText; set => SetProperty(ref _linkHwinfoText, value); }
    public string LinkPlanText { get => _linkPlanText; set => SetProperty(ref _linkPlanText, value); }
    public bool PollNvml { get => _pollNvml; set => SetProperty(ref _pollNvml, value); }
    public int PollIntervalMs { get => _pollIntervalMs; set => SetProperty(ref _pollIntervalMs, value); }
    public int TrayBehaviorIndex { get => _trayBehaviorIndex; set => SetProperty(ref _trayBehaviorIndex, value); }
    public int EventMarkCount { get => _eventMarkCount; set => SetProperty(ref _eventMarkCount, value); }
    public string MarkEventButtonText { get => _markEventButtonText; set => SetProperty(ref _markEventButtonText, value); }
    public bool NavAlertVisible { get => _navAlertVisible; set => SetProperty(ref _navAlertVisible, value); }
    public string NavFloorBadgeText { get => _navFloorBadgeText; set => SetProperty(ref _navFloorBadgeText, value); }
    public string NavGovBadgeText { get => _navGovBadgeText; set => SetProperty(ref _navGovBadgeText, value); }
    public string NavLogBadgeText { get => _navLogBadgeText; set => SetProperty(ref _navLogBadgeText, value); }
    public string NavBattBadgeText { get => _navBattBadgeText; set => SetProperty(ref _navBattBadgeText, value); }
    public bool CutoffAlertVisible { get => _cutoffAlertVisible; set => SetProperty(ref _cutoffAlertVisible, value); }
    public string CutoffAlertText { get => _cutoffAlertText; set => SetProperty(ref _cutoffAlertText, value); }
    public bool CutoffFlashHigh { get => _cutoffFlashHigh; set => SetProperty(ref _cutoffFlashHigh, value); }
    public bool SecondaryAlertVisible { get => _secondaryAlertVisible; set => SetProperty(ref _secondaryAlertVisible, value); }
    public string SecondaryAlertText { get => _secondaryAlertText; set => SetProperty(ref _secondaryAlertText, value); }
    public string ToastText { get => _toastText; set => SetProperty(ref _toastText, value); }
    public bool ToastVisible { get => _toastVisible; set => SetProperty(ref _toastVisible, value); }
    public string LiveShellSummaryText { get => _liveShellSummaryText; set => SetProperty(ref _liveShellSummaryText, value); }
    public string MemJuncAdvisoryText { get => _memJuncAdvisoryText; set => SetProperty(ref _memJuncAdvisoryText, value); }
    public bool MemJuncAdvisoryHot { get => _memJuncAdvisoryHot; set => SetProperty(ref _memJuncAdvisoryHot, value); }
    public bool HasAnyActiveOverride { get => _hasAnyActiveOverride; set => SetProperty(ref _hasAnyActiveOverride, value); }
    public bool TestSessionBannerVisible { get => _testSessionBannerVisible; set => SetProperty(ref _testSessionBannerVisible, value); }
    public string TestSessionBannerText { get => _testSessionBannerText; set => SetProperty(ref _testSessionBannerText, value); }
    public bool IsSavingSetup { get => _isSavingSetup; set => SetProperty(ref _isSavingSetup, value); }
    public string NewSetupName { get => _newSetupName; set => SetProperty(ref _newSetupName, value); }

    public ICommand ExitTestSessionCommand { get; }
    public ICommand ApplySetupCommand { get; }
    public ICommand ToggleSaveSetupCommand { get; }
    public ICommand ConfirmSaveSetupCommand { get; }
    public ICommand CancelSaveSetupCommand { get; }
    public ICommand DeleteSetupCommand { get; }

    public ICommand SelectPageCommand { get; }
    public ICommand MarkEventCommand { get; }
    public ICommand ResetPeaksCommand { get; }
    public ICommand ReleaseAllOverridesCommand { get; }
    public ICommand AckCutoffCommand { get; }
    public ICommand MuteAlarmCommand { get; }
    public ICommand RelaunchAdminCommand { get; }
    public ICommand SafeExitCommand { get; }
    public ICommand AcceptBiosRiskCommand { get; }

    public ShellViewModel(
        Action onMarkEvent,
        Action onResetPeaks,
        Action onReleaseAllOverrides,
        Action onAckCutoff,
        Action onMuteAlarm,
        Action onRelaunchAdmin,
        Action onSafeExit,
        Action<PowerProfileId> onSelectPower,
        Action<FanProfileMode> onSelectFan,
        Action<int> onApplyFixedDuty,
        Action<bool> onToggleDynBoostOff,
        Action onRefreshCurve,
        Action onToggleArm,
        Action<string, string, string, string, string, string> onApplyThresholds,
        Action onResetThresholds,
        Action<int, int, int, int, int, int> onApplyClampCaps,
        Action<bool, int, int, double, double, double> onApplyLadder,
        Action onAckFault,
        Action<TestSessionAlarmPreset> onActivateTestSession,
        Action onDeactivateTestSession,
        Action<string> onSetSimPreset,
        Action onToggleCsv,
        Action onToggleGov,
        Action onOpenLogsFolder,
        Action<string> onMarkWithTag,
        Action onAnalyzeLastCsv,
        Action onRefreshFolderStats,
        Action<int> onPreviewAgeCleanup,
        Action<double> onPreviewSizeCleanup,
        Action onConfirmCleanup,
        Action onCancelCleanup,
        Action onRefreshForensics,
        Action onAckForensics,
        Action<int?> onSetChargeLimit,
        Action<string?> onToggleManagedPlan,
        Action<string?> onReclonePlan,
        Action<string> onSelectBasePlan,
        Action<bool> onSetAutoReclaim,
        Action<int, int, int, int> onApplyCpuCaps,
        Action onProbeClocks,
        Action? onReclaimPlan = null,
        Action? onEnableAutostart = null,
        Action? onDisableAutostart = null,
        Action<bool>? onSetStartMinimized = null,
        Action<bool>? onSetAutoArmOnLaunch = null,
        Action? onResetBootLoopBreaker = null,
        Action? onAcceptBiosRisk = null,
        Action<string>? onApplySetup = null,
        Action<string>? onSaveSetup = null,
        Action<string>? onDeleteSetup = null)
    {
        Profiles = new ProfilesViewModel(onSelectPower, onSelectFan, onApplyFixedDuty, onToggleDynBoostOff, onRefreshCurve);
        ThermalSafety = new ThermalSafetyViewModel(
            onToggleArm, onApplyThresholds, onResetThresholds, onApplyClampCaps,
            onApplyLadder, onAckFault, onActivateTestSession, onDeactivateTestSession, onSetSimPreset);
        TelemetryLogs = new TelemetryLogsViewModel(
            onToggleCsv, onToggleGov, onOpenLogsFolder, onMarkWithTag, onAnalyzeLastCsv,
            onRefreshFolderStats, onPreviewAgeCleanup, onPreviewSizeCleanup,
            onConfirmCleanup, onCancelCleanup, onRefreshForensics, onAckForensics);
        PowerBattery = new PowerBatteryViewModel(
            onSetChargeLimit, onToggleManagedPlan, onReclonePlan,
            onSelectBasePlan, onSetAutoReclaim, onApplyCpuCaps, onProbeClocks, onReclaimPlan,
            onEnableAutostart, onDisableAutostart, onSetStartMinimized, onSetAutoArmOnLaunch, onResetBootLoopBreaker);
        ExitTestSessionCommand = new RelayCommand(onDeactivateTestSession);
        SelectPageCommand = new RelayCommand(p =>
        {
            if (p is WorkstationPage page)
                ActivePage = page;
            else if (p is string s && Enum.TryParse<WorkstationPage>(s, ignoreCase: true, out WorkstationPage parsed))
                ActivePage = parsed;
        });
        MarkEventCommand = new RelayCommand(onMarkEvent);
        ResetPeaksCommand = new RelayCommand(onResetPeaks);
        ReleaseAllOverridesCommand = new RelayCommand(onReleaseAllOverrides);
        AckCutoffCommand = new RelayCommand(onAckCutoff);
        MuteAlarmCommand = new RelayCommand(onMuteAlarm);
        RelaunchAdminCommand = new RelayCommand(onRelaunchAdmin);
        SafeExitCommand = new RelayCommand(onSafeExit);
        AcceptBiosRiskCommand = new RelayCommand(onAcceptBiosRisk ?? (() => { }));
        ApplySetupCommand = new RelayCommand(p =>
        {
            if (p is string id && !string.IsNullOrWhiteSpace(id))
                onApplySetup?.Invoke(id);
        });
        ToggleSaveSetupCommand = new RelayCommand(() =>
        {
            IsSavingSetup = !IsSavingSetup;
            if (IsSavingSetup)
                NewSetupName = string.Empty;
        });
        ConfirmSaveSetupCommand = new RelayCommand(() =>
        {
            string name = (NewSetupName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
                return;
            IsSavingSetup = false;
            NewSetupName = string.Empty;
            onSaveSetup?.Invoke(name);
        });
        CancelSaveSetupCommand = new RelayCommand(() =>
        {
            IsSavingSetup = false;
            NewSetupName = string.Empty;
        });
        DeleteSetupCommand = new RelayCommand(p =>
        {
            if (p is string id && !string.IsNullOrWhiteSpace(id))
                onDeleteSetup?.Invoke(id);
        });
    }

    public void UpdateFromSnapshot(
        TelemetrySnapshot snap,
        ThermalGuard guard,
        AppCoordinator coordinator,
        int historyCount,
        int maxHistory,
        bool isAdmin,
        bool csvLogging,
        bool govLogging,
        bool managingPlan,
        int eventMarkCount,
        double lastPollAgeSec,
        bool cutoffLatched,
        string cutoffText,
        bool cutoffFlashHigh,
        string? secondaryAlert,
        ReconcileResult? lastReconcile = null,
        IReadOnlyList<FanCurvePoint>? curvePoints = null,
        string? curveError = null,
        bool testSessionActive = false,
        string? testSessionBanner = null,
        SimulatedSensorOverride? simOverride = null,
        HardwareCompatibilityResult? hardwareCompat = null)
    {
        ProfileReadbackReport report = ProfileReadbackVerifier.Verify(
            coordinator.Settings,
            coordinator.LastDesiredState,
            snap,
            coordinator.Reconciler,
            managingPlan,
            lastReconcile);

        UpdateFromPureState(
            snap,
            guard,
            coordinator.Settings,
            coordinator.DynamicFloor,
            coordinator.LastDesiredState,
            report,
            coordinator.Watchdog.IsRunning,
            coordinator.IsGovernorArmed,
            coordinator.Governor.State,
            coordinator.ActiveOverridesSummary,
            coordinator.Reconciler.HasAnyOwnedOverride,
            coordinator.FanLadder.ActiveFixedDuty,
            coordinator.LastFanSafety?.DynamicFloorActive == true,
            historyCount,
            maxHistory,
            isAdmin,
            csvLogging,
            govLogging,
            managingPlan,
            eventMarkCount,
            lastPollAgeSec,
            cutoffLatched,
            cutoffText,
            cutoffFlashHigh,
            secondaryAlert,
            curvePoints,
            curveError,
            testSessionActive,
            testSessionBanner,
            simOverride,
            hardwareCompat: hardwareCompat);
    }

    public void UpdateFromPureState(
        TelemetrySnapshot snap,
        ThermalGuard guard,
        AppSettingsV2 settings,
        DynamicThermalFloorTracker dynamicFloor,
        HardwareDesiredState? desired,
        ProfileReadbackReport readback,
        bool watchdogRunning,
        bool isGovernorArmed,
        GovernorState governorState,
        string activeOverridesSummary,
        bool hasOwnedOverride,
        int? activeLadderDuty,
        bool dynamicFloorActive,
        int historyCount,
        int maxHistory,
        bool isAdmin,
        bool csvLogging,
        bool govLogging,
        bool managingPlan,
        int eventMarkCount,
        double lastPollAgeSec,
        bool cutoffLatched,
        string cutoffText,
        bool cutoffFlashHigh,
        string? secondaryAlert,
        IReadOnlyList<FanCurvePoint>? curvePoints = null,
        string? curveError = null,
        bool testSessionActive = false,
        string? testSessionBanner = null,
        SimulatedSensorOverride? simOverride = null,
        bool forceSyncSafetyInputs = false,
        string? csvPath = null,
        int csvRows = 0,
        string? govPath = null,
        int govEntries = 0,
        bool hotkeyRegistered = true,
        int hotkeyErrorCode = 0,
        IReadOnlyList<string>? recentMarks = null,
        string? hotkeyDisplayLabel = null,
        string? hotkeyStatusMessage = null,
        bool hotkeyEnabled = true,
        HardwareCompatibilityResult? hardwareCompat = null)
    {
        bool isHardwareVerified = hardwareCompat?.IsVerified ?? true;
        bool biosAccepted = hardwareCompat?.BiosAcceptedByUser ?? false;
        bool requiresBiosAccept = hardwareCompat?.RequiresBiosAcceptance ?? false;
        bool canWriteHardware = isAdmin && isHardwareVerified;

        IsAdmin = isAdmin;
        IsHardwareVerified = isHardwareVerified;
        BiosAcceptedByUser = biosAccepted;
        RequiresBiosAcceptance = requiresBiosAccept;

        if (hardwareCompat != null)
        {
            string model = string.IsNullOrWhiteSpace(hardwareCompat.Identity.Model) ? "UNKNOWN MODEL" : hardwareCompat.Identity.Model.Trim();
            string mfr = string.IsNullOrWhiteSpace(hardwareCompat.Identity.Manufacturer) ? "Unknown" : hardwareCompat.Identity.Manufacturer.Trim();
            string sku = string.IsNullOrWhiteSpace(hardwareCompat.Identity.Sku) ? "Unknown" : hardwareCompat.Identity.Sku.Trim();
            string bios = string.IsNullOrWhiteSpace(hardwareCompat.Identity.BiosVersion) ? "Unknown" : hardwareCompat.Identity.BiosVersion.Trim();
            UnitIdentityText = $"UNIT // {model}";
            UnitSpecSubtitleText = $"{mfr} · {sku} · BIOS {bios}";
            AcceptBiosButtonText = $"Accept BIOS {bios} Risk";
        }

        AdminBadgeText = !isAdmin
            ? "READ-ONLY"
            : (isHardwareVerified
                ? (biosAccepted ? HardwareCompatibilityGate.BiosAcceptedBadgeText : "ADMIN")
                : (hardwareCompat?.BadgeText ?? HardwareCompatibilityGate.UnverifiedBadgeText));
        PowerSourceBadgeText = snap.Power.OnAcPower == false ? "BATT" : "AC 230W";

        if (snap.Ec.GpuTempSleeping)
            DgpuBadgeText = "dGPU: SLEEP";
        else if (snap.Gpu.IsAvailable && snap.Gpu.TempC.HasValue)
            DgpuBadgeText = $"dGPU: {snap.Gpu.TempC}°C";
        else if (snap.Ec.GpuTempC.HasValue)
            DgpuBadgeText = $"dGPU: {snap.Ec.GpuTempC}°C";
        else
            DgpuBadgeText = "dGPU: --";

        ChargeStopBadgeText = snap.Ec.ChargeStop.HasValue ? $"Stop: {snap.Ec.ChargeStop}%" : "Stop: --%";
        NavBattBadgeText = snap.Power.BatteryPercent.HasValue ? $"{snap.Power.BatteryPercent}%" : "--%";

        LinkEcText = snap.Ec.IsAvailable ? "OK" : "NOADMIN";
        LinkNvmlText = snap.Ec.GpuTempSleeping ? "SLEEP" : (snap.Gpu.IsAvailable ? "OK" : "OFF");
        LinkHwinfoText = snap.Hwinfo.IsAvailable ? "SHM" : "OFF";
        LinkPlanText = managingPlan ? "OWNED" : "EXT";

        WatchdogLive = watchdogRunning;
        WatchdogPulseText = WatchdogLive
            ? $"● WD LIVE ({lastPollAgeSec:F1}s)"
            : "○ WD STANDBY";

        NavGovBadgeText = isGovernorArmed
            ? (governorState == GovernorState.Normal ? "ARMED" : (snap.Governor?.StateDisplayName ?? governorState.ToString()).ToUpperInvariant())
            : "LOG";
        NavLogBadgeText = (csvLogging || govLogging) ? "REC" : "IDLE";
        NavFloorBadgeText = dynamicFloorActive ? "LIFT" : "SAFE";
        EventMarkCount = eventMarkCount;

        CutoffAlertVisible = cutoffLatched;
        CutoffAlertText = cutoffText;
        CutoffFlashHigh = cutoffFlashHigh;
        SecondaryAlertVisible = !string.IsNullOrWhiteSpace(secondaryAlert);
        SecondaryAlertText = secondaryAlert ?? string.Empty;
        NavAlertVisible = cutoffLatched || SecondaryAlertVisible;

        if (snap.Hwinfo.IsAvailable && snap.Hwinfo.GpuMemoryJunctionTempC.HasValue)
        {
            double mj = snap.Hwinfo.GpuMemoryJunctionTempC.Value;
            MemJuncAdvisoryHot = mj >= 92.0;
            MemJuncAdvisoryText = MemJuncAdvisoryHot
                ? $"GPU MemJunc: {mj:F1}°C [MEM >=92C ADVISORY]"
                : $"GPU MemJunc: {mj:F1}°C (display/log only)";
        }
        else
        {
            MemJuncAdvisoryHot = false;
            MemJuncAdvisoryText = "GPU MemJunc: -- (enable HWiNFO SHM)";
        }

        string cpuStr = snap.Ec.CpuTempC.HasValue ? $"{snap.Ec.CpuTempC}°C" : "--";
        string gpuStr = (snap.Gpu.TempC ?? snap.Ec.GpuTempC) is int g ? $"{g}°C" : (snap.Ec.GpuTempSleeping ? "Sleep" : "--");
        string hsStr = snap.Hwinfo.GpuHotspotTempC.HasValue ? $"{snap.Hwinfo.GpuHotspotTempC:F1}°C" : "--";
        string fanStr = $"{snap.Ec.Fan1Rpm?.ToString() ?? "--"}/{snap.Ec.Fan2Rpm?.ToString() ?? "--"} RPM";
        LiveShellSummaryText =
            $"[{snap.TimestampLocal:HH:mm:ss}]  CPU {cpuStr}  |  GPU {gpuStr} (HS {hsStr})  |  Fans {fanStr}  |  Plan: {snap.Power.ActivePlanName ?? "--"}  |  Overrides: {activeOverridesSummary}";

        Overview.UpdateFromPureState(
            snap, guard, settings.SelectedPowerProfile, settings.SelectedFanProfile,
            isGovernorArmed, governorState, activeOverridesSummary, hasOwnedOverride,
            activeLadderDuty, dynamicFloorActive, historyCount, maxHistory);
        Profiles.UpdateFromPureState(settings, dynamicFloor, desired, readback, canWriteHardware, curvePoints ?? [], curveError);
        ThermalSafety.UpdateFromPureState(
            settings,
            guard,
            snap.Governor,
            governorState,
            isGovernorArmed,
            canWriteHardware,
            testSessionActive,
            activeLadderDuty,
            simOverride ?? new SimulatedSensorOverride(),
            forceSyncSafetyInputs);
        TestSessionBannerVisible = testSessionActive && !string.IsNullOrWhiteSpace(testSessionBanner);
        TestSessionBannerText = testSessionBanner ?? string.Empty;
        TelemetryLogs.UpdateLiveStatus(
            isAdmin,
            csvLogging, csvPath, csvRows,
            govLogging, govPath, govEntries,
            snap.CompanionApps,
            hotkeyRegistered, hotkeyErrorCode,
            recentMarks ?? [],
            hotkeyDisplayLabel,
            hotkeyStatusMessage,
            hotkeyEnabled);
        MarkEventButtonText = hotkeyEnabled
            ? $"Mark Event ({(string.IsNullOrWhiteSpace(hotkeyDisplayLabel) ? "Ctrl+Shift+M" : hotkeyDisplayLabel)})"
            : "Mark Event";
        PowerBattery.UpdateFromPureState(
            snap, settings, canWriteHardware, isGovernorArmed, managingPlan,
            forceSyncCapInputs: forceSyncSafetyInputs);
        HasAnyActiveOverride =
            hasOwnedOverride ||
            isGovernorArmed ||
            settings.SelectedPowerProfile != PowerProfileId.Performance ||
            settings.SelectedFanProfile != FanProfileMode.Normal ||
            settings.PerformanceDisableDynamicBoost;

        SyncSetupPresets(settings, isGovernorArmed, csvLogging, govLogging);
    }

    private void SyncSetupPresets(AppSettingsV2 settings, bool isGovernorArmed, bool csvLogging, bool govLogging)
    {
        List<SetupPreset> list = SetupPresetCatalog.SanitizeList(settings.Setups);
        string? activeId = SetupPresetCatalog.FindMatchingSetupId(
            list,
            settings.SelectedPowerProfile,
            settings.SelectedFanProfile,
            settings.FixedFanDuty,
            settings.PerformanceDisableDynamicBoost,
            isGovernorArmed,
            settings.FanReleaseLadder.Enabled,
            csvLogging,
            govLogging);

        bool idsMatch = SetupPresets.Count == list.Count;
        if (idsMatch)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (!string.Equals(SetupPresets[i].Id, list[i].Id, StringComparison.OrdinalIgnoreCase))
                {
                    idsMatch = false;
                    break;
                }
            }
        }

        if (!idsMatch)
        {
            SetupPresets.Clear();
            foreach (SetupPreset s in list)
            {
                SetupPresets.Add(new SetupPresetItemViewModel
                {
                    Id = s.Id,
                    Name = s.Name,
                    SummaryTag = s.SummaryTag,
                    Tooltip = s.TooltipSummary,
                    IsBuiltIn = s.IsBuiltIn,
                    IsArmedSetup = s.ArmGovernor,
                    IsActive = activeId != null && string.Equals(s.Id, activeId, StringComparison.OrdinalIgnoreCase)
                });
            }
            return;
        }

        for (int i = 0; i < list.Count; i++)
        {
            SetupPreset s = list[i];
            SetupPresetItemViewModel vm = SetupPresets[i];
            vm.Name = s.Name;
            vm.SummaryTag = s.SummaryTag;
            vm.Tooltip = s.TooltipSummary;
            vm.IsBuiltIn = s.IsBuiltIn;
            vm.IsArmedSetup = s.ArmGovernor;
            vm.IsActive = activeId != null && string.Equals(s.Id, activeId, StringComparison.OrdinalIgnoreCase);
        }
    }
}
