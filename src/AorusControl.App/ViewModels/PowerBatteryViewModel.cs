using System.Collections.ObjectModel;
using System.Windows.Input;
using AorusControl.Core.Hardware;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.App.ViewModels;

/// <summary>
/// Pure view-state model for Page 05 (Power &amp; Battery).
/// Contains zero hardware logic; all plan/cap/charge writes route strictly through AppCoordinator.
/// </summary>
public sealed class PowerBatteryViewModel : ObservableObject
{
    private readonly Action<int?> _onSetChargeLimit;
    private readonly Action<string?> _onToggleManagedPlan;
    private readonly Action<string?> _onReclonePlan;
    private readonly Action _onReclaimPlan;
    private readonly Action<string> _onSelectBasePlan;
    private readonly Action<bool> _onSetAutoReclaim;
    private readonly Action<int, int, int, int> _onApplyCpuCaps;
    private readonly Action _onProbeClocks;
    private readonly Action _onEnableAutostart;
    private readonly Action _onDisableAutostart;
    private readonly Action<bool> _onSetStartMinimized;
    private readonly Action<bool> _onSetAutoArmOnLaunch;
    private readonly Action _onResetBootLoopBreaker;
    private bool _suppressStage7bCallbacks;

    private bool _isAdmin;
    private bool _isGovernorArmed;
    private bool _managingPlan;
    private bool _capInputsSynced;

    // 05.1 Battery Charge Limit (EC persistent)
    private string _batteryPercentText = "--%";
    private string _powerSourceText = "AC";
    private string _batteryRateText = "0.00 W";
    private string _batteryCapacityText = "-- / -- mWh";
    private string _ecChargeModeText = "Unknown";
    private string _ecChargePolicyStopText = "Policy: -- | Stop: --%";
    private int _customStopPercent = 80;
    private bool _hasChargeWriteResult;
    private bool _chargeReadbackVerified;
    private bool _chargeReadbackMismatch;
    private string _chargeReadbackStatusText = "No charge-limit write in this session (read-back verified on every write).";

    // 05.2 Power Diagnostics & Clocks
    private string _acDrainBadgeText = "AC OK (NO DRAIN)";
    private bool _acDrainAlert;
    private bool _acDrainSuspectedFlip;
    private string _dgpuStateBadgeText = "ACTIVE";
    private bool _dgpuSleeping;
    private string _liveClocksText = "P: -- MHz | E: -- MHz";
    private string _activeCapsReadoutText = "E: -- MHz | P: -- MHz";
    private string _clockProbeResultText = "Click Probe Clocks to run pinned P/E clock test (background thread).";
    private bool _isClockProbing;
    private string _gccStatusText = "CLOSED";
    private bool _gccRunning;
    private string _autoPlanStatusText = "STOPPED";
    private string _afterburnerStatusText = "CLOSED";
    private bool _afterburnerRunning;

    // 05.3 Managed Power Plan (single writer via AppCoordinator)
    private string _activePlanDisplayText = "--";
    private string _selectedBasePlan = "Gaming (3.6GHz Cap)";
    private bool _autoReclaimEnabled = true;
    private string _acEInput = "2800";
    private string _acPInput = "3600";
    private string _dcEInput = "2200";
    private string _dcPInput = "2800";
    private string _planStatusText = "Idle (plan unmanaged — all writes route through AppCoordinator).";
    private string _planGuardNoteText = "Plan & runtime caps restore on exit. EC battery charge limit persists across reboot.";
    private string _capsValidationError = string.Empty;
    private bool _hasCapsValidationError;
    private bool _hasExternalPlanDrift;

    // 05.4 Startup, Zero-UAC Autostart & Boot Recovery (Stage 7b)
    private bool _isInstallPathSecure;
    private string _installPathBadgeText = "PORTABLE / LOCKED";
    private string _installSecurityMessage = "Checking install path ACL...";
    private bool _autostartTaskInstalled;
    private string _autostartStatusText = "Checking Task Scheduler...";
    private bool _startMinimizedChecked = true;
    private bool _autoArmOnLaunchChecked;
    private bool _bootLoopBreakerTripped;
    private string _autoArmStatusText = "Auto-arm OFF (manual arm required each launch).";
    private string _bootRecoveryStatusText = "Pending startup check...";

    public ObservableCollection<string> BasePlanOptions { get; } = [];

    public bool IsAdmin { get => _isAdmin; set { if (SetProperty(ref _isAdmin, value)) { OnPropertyChanged(nameof(CanWriteHardware)); OnPropertyChanged(nameof(CanTogglePlan)); OnPropertyChanged(nameof(CanReclonePlan)); OnPropertyChanged(nameof(CanEnableAutostart)); OnPropertyChanged(nameof(CanDisableAutostart)); } } }
    public bool CanWriteHardware => IsAdmin;
    public bool IsGovernorArmed { get => _isGovernorArmed; set { if (SetProperty(ref _isGovernorArmed, value)) { OnPropertyChanged(nameof(CanTogglePlan)); OnPropertyChanged(nameof(CanReclonePlan)); } } }
    public bool ManagingPlan { get => _managingPlan; set { if (SetProperty(ref _managingPlan, value)) OnPropertyChanged(nameof(ManagePlanButtonText)); } }
    public bool CanTogglePlan => IsAdmin && !IsGovernorArmed;
    public bool CanReclonePlan => IsAdmin && !IsGovernorArmed;
    public string ManagePlanButtonText => ManagingPlan ? "Disable & Restore Plan" : "Enable Managed Plan";

    public string BatteryPercentText { get => _batteryPercentText; set => SetProperty(ref _batteryPercentText, value); }
    public string PowerSourceText { get => _powerSourceText; set => SetProperty(ref _powerSourceText, value); }
    public string BatteryRateText { get => _batteryRateText; set => SetProperty(ref _batteryRateText, value); }
    public string BatteryCapacityText { get => _batteryCapacityText; set => SetProperty(ref _batteryCapacityText, value); }
    public string EcChargeModeText { get => _ecChargeModeText; set => SetProperty(ref _ecChargeModeText, value); }
    public string EcChargePolicyStopText { get => _ecChargePolicyStopText; set => SetProperty(ref _ecChargePolicyStopText, value); }
    public int CustomStopPercent { get => _customStopPercent; set { int c = Math.Clamp(value, 50, 95); if (SetProperty(ref _customStopPercent, c)) OnPropertyChanged(nameof(CustomStopLabel)); } }
    public string CustomStopLabel => $"{CustomStopPercent}%";
    public bool HasChargeWriteResult { get => _hasChargeWriteResult; set => SetProperty(ref _hasChargeWriteResult, value); }
    public bool ChargeReadbackVerified { get => _chargeReadbackVerified; set => SetProperty(ref _chargeReadbackVerified, value); }
    public bool ChargeReadbackMismatch { get => _chargeReadbackMismatch; set => SetProperty(ref _chargeReadbackMismatch, value); }
    public string ChargeReadbackStatusText { get => _chargeReadbackStatusText; set => SetProperty(ref _chargeReadbackStatusText, value); }

    public string AcDrainBadgeText { get => _acDrainBadgeText; set => SetProperty(ref _acDrainBadgeText, value); }
    public bool AcDrainAlert { get => _acDrainAlert; set => SetProperty(ref _acDrainAlert, value); }
    public bool AcDrainSuspectedFlip { get => _acDrainSuspectedFlip; set => SetProperty(ref _acDrainSuspectedFlip, value); }
    public string DgpuStateBadgeText { get => _dgpuStateBadgeText; set => SetProperty(ref _dgpuStateBadgeText, value); }
    public bool DgpuSleeping { get => _dgpuSleeping; set => SetProperty(ref _dgpuSleeping, value); }
    public string LiveClocksText { get => _liveClocksText; set => SetProperty(ref _liveClocksText, value); }
    public string ActiveCapsReadoutText { get => _activeCapsReadoutText; set => SetProperty(ref _activeCapsReadoutText, value); }
    public string ClockProbeResultText { get => _clockProbeResultText; set => SetProperty(ref _clockProbeResultText, value); }
    public bool IsClockProbing { get => _isClockProbing; set => SetProperty(ref _isClockProbing, value); }
    public string GccStatusText { get => _gccStatusText; set => SetProperty(ref _gccStatusText, value); }
    public bool GccRunning { get => _gccRunning; set => SetProperty(ref _gccRunning, value); }
    public string AutoPlanStatusText { get => _autoPlanStatusText; set => SetProperty(ref _autoPlanStatusText, value); }
    public string AfterburnerStatusText { get => _afterburnerStatusText; set => SetProperty(ref _afterburnerStatusText, value); }
    public bool AfterburnerRunning { get => _afterburnerRunning; set => SetProperty(ref _afterburnerRunning, value); }

    public string ActivePlanDisplayText { get => _activePlanDisplayText; set => SetProperty(ref _activePlanDisplayText, value); }
    public string SelectedBasePlan
    {
        get => _selectedBasePlan;
        set
        {
            if (SetProperty(ref _selectedBasePlan, value) && !string.IsNullOrWhiteSpace(value))
                _onSelectBasePlan(value);
        }
    }
    public bool AutoReclaimEnabled
    {
        get => _autoReclaimEnabled;
        set
        {
            if (SetProperty(ref _autoReclaimEnabled, value))
                _onSetAutoReclaim(value);
        }
    }
    public string AcEInput { get => _acEInput; set => SetProperty(ref _acEInput, value); }
    public string AcPInput { get => _acPInput; set => SetProperty(ref _acPInput, value); }
    public string DcEInput { get => _dcEInput; set => SetProperty(ref _dcEInput, value); }
    public string DcPInput { get => _dcPInput; set => SetProperty(ref _dcPInput, value); }
    public string PlanStatusText { get => _planStatusText; set => SetProperty(ref _planStatusText, value); }
    public string PlanGuardNoteText { get => _planGuardNoteText; set => SetProperty(ref _planGuardNoteText, value); }
    public string CapsValidationError { get => _capsValidationError; set => SetProperty(ref _capsValidationError, value); }
    public bool HasCapsValidationError { get => _hasCapsValidationError; set => SetProperty(ref _hasCapsValidationError, value); }
    public bool HasExternalPlanDrift { get => _hasExternalPlanDrift; set => SetProperty(ref _hasExternalPlanDrift, value); }

    public bool IsInstallPathSecure { get => _isInstallPathSecure; set { if (SetProperty(ref _isInstallPathSecure, value)) OnPropertyChanged(nameof(CanEnableAutostart)); } }
    public bool CanEnableAutostart => IsAdmin && IsInstallPathSecure;
    public bool CanDisableAutostart => IsAdmin;
    public string InstallPathBadgeText { get => _installPathBadgeText; set => SetProperty(ref _installPathBadgeText, value); }
    public string InstallSecurityMessage { get => _installSecurityMessage; set => SetProperty(ref _installSecurityMessage, value); }
    public bool AutostartTaskInstalled { get => _autostartTaskInstalled; set => SetProperty(ref _autostartTaskInstalled, value); }
    public string AutostartStatusText { get => _autostartStatusText; set => SetProperty(ref _autostartStatusText, value); }
    public bool StartMinimizedChecked
    {
        get => _startMinimizedChecked;
        set
        {
            if (SetProperty(ref _startMinimizedChecked, value) && !_suppressStage7bCallbacks)
                _onSetStartMinimized(value);
        }
    }
    public bool AutoArmOnLaunchChecked
    {
        get => _autoArmOnLaunchChecked;
        set
        {
            if (SetProperty(ref _autoArmOnLaunchChecked, value) && !_suppressStage7bCallbacks)
                _onSetAutoArmOnLaunch(value);
        }
    }
    public bool BootLoopBreakerTripped { get => _bootLoopBreakerTripped; set => SetProperty(ref _bootLoopBreakerTripped, value); }
    public string AutoArmStatusText { get => _autoArmStatusText; set => SetProperty(ref _autoArmStatusText, value); }
    public string BootRecoveryStatusText { get => _bootRecoveryStatusText; set => SetProperty(ref _bootRecoveryStatusText, value); }

    public ICommand EnableAutostartCommand { get; }
    public ICommand DisableAutostartCommand { get; }
    public ICommand ResetBootLoopBreakerCommand { get; }

    public ICommand SetHealth60Command { get; }
    public ICommand SetBalanced80Command { get; }
    public ICommand SetFull100Command { get; }
    public ICommand ApplyCustomStopCommand { get; }
    public ICommand ToggleManagedPlanCommand { get; }
    public ICommand ReclonePlanCommand { get; }
    public ICommand ReclaimPlanCommand { get; }
    public ICommand ApplyCapsCommand { get; }
    public ICommand ProbeClocksCommand { get; }

    public PowerBatteryViewModel(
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
        Action? onResetBootLoopBreaker = null)
    {
        _onSetChargeLimit = onSetChargeLimit;
        _onToggleManagedPlan = onToggleManagedPlan;
        _onReclonePlan = onReclonePlan;
        _onReclaimPlan = onReclaimPlan ?? (() => { });
        _onSelectBasePlan = onSelectBasePlan;
        _onSetAutoReclaim = onSetAutoReclaim;
        _onApplyCpuCaps = onApplyCpuCaps;
        _onProbeClocks = onProbeClocks;
        _onEnableAutostart = onEnableAutostart ?? (() => { });
        _onDisableAutostart = onDisableAutostart ?? (() => { });
        _onSetStartMinimized = onSetStartMinimized ?? (_ => { });
        _onSetAutoArmOnLaunch = onSetAutoArmOnLaunch ?? (_ => { });
        _onResetBootLoopBreaker = onResetBootLoopBreaker ?? (() => { });

        SetHealth60Command = new RelayCommand(() => _onSetChargeLimit(60));
        SetBalanced80Command = new RelayCommand(() => _onSetChargeLimit(80));
        SetFull100Command = new RelayCommand(() => _onSetChargeLimit(null));
        ApplyCustomStopCommand = new RelayCommand(() => _onSetChargeLimit(CustomStopPercent));
        ToggleManagedPlanCommand = new RelayCommand(() => _onToggleManagedPlan(SelectedBasePlan));
        ReclonePlanCommand = new RelayCommand(() => _onReclonePlan(SelectedBasePlan));
        ReclaimPlanCommand = new RelayCommand(_onReclaimPlan);
        ApplyCapsCommand = new RelayCommand(SubmitCapsFromUi);
        ProbeClocksCommand = new RelayCommand(_onProbeClocks);
        EnableAutostartCommand = new RelayCommand(_onEnableAutostart);
        DisableAutostartCommand = new RelayCommand(_onDisableAutostart);
        ResetBootLoopBreakerCommand = new RelayCommand(_onResetBootLoopBreaker);
    }

    public void UpdateStage7bState(
        bool isInstallPathSecure,
        string installSecurityMessage,
        bool autostartInstalled,
        string autostartStatusText,
        bool startMinimized,
        bool autoArmOnLaunch,
        bool bootLoopBreakerTripped,
        string autoArmStatusText,
        string bootRecoveryStatusText)
    {
        _suppressStage7bCallbacks = true;
        try
        {
            IsInstallPathSecure = isInstallPathSecure;
            InstallPathBadgeText = isInstallPathSecure ? "SECURE %PROGRAMFILES%" : "PORTABLE / LOCKED";
            InstallSecurityMessage = installSecurityMessage;
            AutostartTaskInstalled = autostartInstalled;
            AutostartStatusText = autostartStatusText;
            StartMinimizedChecked = startMinimized;
            AutoArmOnLaunchChecked = autoArmOnLaunch;
            BootLoopBreakerTripped = bootLoopBreakerTripped;
            AutoArmStatusText = autoArmStatusText;
            BootRecoveryStatusText = bootRecoveryStatusText;
        }
        finally
        {
            _suppressStage7bCallbacks = false;
        }
    }

    public void SetBasePlanOptions(IReadOnlyList<string> names, string preferred)
    {
        BasePlanOptions.Clear();
        foreach (string n in names) BasePlanOptions.Add(n);
        if (!string.IsNullOrWhiteSpace(preferred) && BasePlanOptions.Contains(preferred))
            _selectedBasePlan = preferred;
        else if (BasePlanOptions.Count > 0 && string.IsNullOrWhiteSpace(_selectedBasePlan))
            _selectedBasePlan = BasePlanOptions[0];
        OnPropertyChanged(nameof(SelectedBasePlan));
    }

    public void UpdateFromPureState(
        TelemetrySnapshot snap,
        AppSettingsV2 settings,
        bool isAdmin,
        bool isGovernorArmed,
        bool managingPlan,
        AcBatteryDrainState? drainState = null,
        ChargeWriteResult? lastChargeWrite = null,
        string? clockProbeText = null,
        bool isClockProbing = false,
        string? planStatusText = null,
        bool forceSyncCapInputs = false)
    {
        IsAdmin = isAdmin;
        IsGovernorArmed = isGovernorArmed;
        ManagingPlan = managingPlan;

        BatteryPercentText = snap.Power.BatteryPercent.HasValue ? $"{snap.Power.BatteryPercent}%" : "--%";
        PowerSourceText = snap.Power.OnAcPower switch
        {
            true => "AC POWER (230W)",
            false => "ON BATTERY (DC)",
            _ => "UNKNOWN"
        };
        BatteryRateText = snap.Power.BatteryRateWatts.HasValue
            ? $"{snap.Power.BatteryRateWatts.Value:+0.00;-0.00;0.00} W"
            : "-- W";
        BatteryCapacityText = snap.Power.BatteryRemainingMWh.HasValue && snap.Power.BatteryFullChargeMWh.HasValue
            ? $"{snap.Power.BatteryRemainingMWh:N0} / {snap.Power.BatteryFullChargeMWh:N0} mWh"
            : "-- / -- mWh";

        EcChargeModeText = FormatChargeModeLabel(snap.Ec.ChargePolicy, snap.Ec.ChargeStop);
        EcChargePolicyStopText = $"Policy: {snap.Ec.ChargePolicy?.ToString() ?? "--"} | Stop: {snap.Ec.ChargeStop?.ToString() ?? "--"}%";

        if (!isAdmin)
        {
            HasChargeWriteResult = lastChargeWrite != null;
            ChargeReadbackVerified = false;
            ChargeReadbackMismatch = lastChargeWrite is { Success: true, Verified: false };
            ChargeReadbackStatusText = lastChargeWrite != null
                ? lastChargeWrite.Message
                : "READ-ONLY: Run as Administrator to write EC battery charge limit or manage power plan.";
        }
        else if (lastChargeWrite != null)
        {
            ApplyChargeReadback(lastChargeWrite, snap.Ec.ChargePolicy, snap.Ec.ChargeStop);
        }

        // AC Drain Diagnostics
        if (drainState?.IsConfirmedDrain == true)
        {
            AcDrainAlert = true;
            AcDrainSuspectedFlip = false;
            AcDrainBadgeText = $"AC DRAIN CONFIRMED (-{drainState.DroppedMWh} mWh over {drainState.ElapsedSec:F0}s)";
        }
        else if (drainState?.IsSuspectedSignFlip == true)
        {
            AcDrainAlert = false;
            AcDrainSuspectedFlip = true;
            AcDrainBadgeText = $"SUSPECTED EC SIGN-FLIP ({drainState.ElapsedSec:F0}s, dropped {drainState.DroppedMWh} mWh)";
        }
        else if (snap.Power.OnAcPower == false)
        {
            AcDrainAlert = false;
            AcDrainSuspectedFlip = false;
            AcDrainBadgeText = "RUNNING ON BATTERY (DC)";
        }
        else
        {
            AcDrainAlert = false;
            AcDrainSuspectedFlip = false;
            AcDrainBadgeText = "AC OK (NO DRAIN)";
        }

        DgpuSleeping = snap.Ec.GpuTempSleeping;
        DgpuStateBadgeText = DgpuSleeping
            ? "SLEEPING (D3cold)"
            : (snap.Gpu.IsAvailable ? $"ACTIVE ({snap.Gpu.TempC?.ToString() ?? "--"}°C / P{snap.Gpu.PState?.ToString() ?? "?"})" : "OFFLINE");

        LiveClocksText = snap.CpuClocks.IsAvailable
            ? $"P max/avg: {snap.CpuClocks.PcoreMaxMHz?.ToString() ?? "--"}/{snap.CpuClocks.PcoreAvgMHz?.ToString() ?? "--"} MHz · E max/avg: {snap.CpuClocks.EcoreMaxMHz?.ToString() ?? "--"}/{snap.CpuClocks.EcoreAvgMHz?.ToString() ?? "--"} MHz"
            : "Live clocks unavailable";
        ActiveCapsReadoutText = $"Active plan caps — E: {snap.Power.EcoreMaxFreqMHz?.ToString() ?? "--"} MHz | P: {snap.Power.PcoreMaxFreqMHz?.ToString() ?? "--"} MHz";

        IsClockProbing = isClockProbing;
        if (!string.IsNullOrWhiteSpace(clockProbeText))
            ClockProbeResultText = clockProbeText;

        GccRunning = snap.CompanionApps?.GccRunning == true;
        GccStatusText = GccRunning ? "RUNNING" : "CLOSED";
        AutoPlanStatusText = snap.CompanionApps?.AutoPowerPlanRunning == true ? "RUNNING" : "STOPPED";
        AfterburnerRunning = snap.CompanionApps?.AfterburnerRunning == true;
        AfterburnerStatusText = AfterburnerRunning ? "RUNNING" : "CLOSED";

        ActivePlanDisplayText = !string.IsNullOrWhiteSpace(snap.Power.ActivePlanName)
            ? $"{snap.Power.ActivePlanName}{(managingPlan ? " [MANAGED]" : "")}"
            : "--";

        _autoReclaimEnabled = settings.AutoReclaimExternalPlan;
        OnPropertyChanged(nameof(AutoReclaimEnabled));

        if (!string.IsNullOrWhiteSpace(settings.BasePlanName))
        {
            if (!BasePlanOptions.Contains(settings.BasePlanName))
                BasePlanOptions.Add(settings.BasePlanName);
            _selectedBasePlan = settings.BasePlanName;
            OnPropertyChanged(nameof(SelectedBasePlan));
        }

        if (!_capInputsSynced || forceSyncCapInputs)
        {
            PowerProfileSpec prof = settings.GetSelectedProfile();
            AcEInput = prof.AcCpuCaps.ProcFreqMaxMHz.ToString();
            AcPInput = prof.AcCpuCaps.ProcFreqMax1MHz.ToString();
            DcEInput = prof.BatteryCpuCaps.ProcFreqMaxMHz.ToString();
            DcPInput = prof.BatteryCpuCaps.ProcFreqMax1MHz.ToString();
            _capInputsSynced = true;
        }

        if (!string.IsNullOrWhiteSpace(planStatusText))
            PlanStatusText = planStatusText;
        else if (isGovernorArmed)
            PlanStatusText = "Managed plan locked while Governor Actions are armed (disarm or Release All Overrides to unlock).";

        PlanGuardNoteText = isGovernorArmed
            ? "Governor armed: single writer active via AppCoordinator. Disable/Re-clone locked until disarmed."
            : "Single writer: all plan & cap changes route through AppCoordinator. Plan restores on exit; EC charge limit persists across reboot.";
    }

    public void ApplyChargeReadback(ChargeWriteResult res, int? liveEcPolicy, int? liveEcStop)
    {
        HasChargeWriteResult = true;
        bool liveMatches = liveEcPolicy.HasValue && liveEcStop.HasValue &&
            ((res.RequestedPolicy == 4 && liveEcPolicy == 4 && liveEcStop == res.RequestedStop) ||
             (res.RequestedPolicy == 0 && liveEcPolicy == 0 && liveEcStop is >= 95 and <= 100));

        if (res.Success && res.Verified && liveMatches)
        {
            ChargeReadbackVerified = true;
            ChargeReadbackMismatch = false;
            ChargeReadbackStatusText = $"VERIFIED READ-BACK: Policy={liveEcPolicy}, Stop={liveEcStop}% ({FormatChargeModeLabel(liveEcPolicy, liveEcStop)})";
        }
        else if (!res.Success)
        {
            ChargeReadbackVerified = false;
            ChargeReadbackMismatch = true;
            ChargeReadbackStatusText = $"WRITE FAILED: {res.Message}";
        }
        else
        {
            ChargeReadbackVerified = false;
            ChargeReadbackMismatch = true;
            ChargeReadbackStatusText =
                $"READ-BACK MISMATCH: Requested Policy={res.RequestedPolicy}/Stop={res.RequestedStop}%, " +
                $"actual getter Policy={liveEcPolicy?.ToString() ?? "--"}/Stop={liveEcStop?.ToString() ?? "--"}%.";
        }
    }

    private void SubmitCapsFromUi()
    {
        if (!int.TryParse(AcEInput, out int acE) || !int.TryParse(AcPInput, out int acP) ||
            !int.TryParse(DcEInput, out int dcE) || !int.TryParse(DcPInput, out int dcP) ||
            acE < 0 || acP < 0 || dcE < 0 || dcP < 0)
        {
            HasCapsValidationError = true;
            CapsValidationError = "All AC/DC frequency caps must be non-negative integers in MHz (0 = uncapped).";
            return;
        }
        HasCapsValidationError = false;
        CapsValidationError = string.Empty;
        _onApplyCpuCaps(acE, acP, dcE, dcP);
    }

    public static string FormatChargeModeLabel(int? policy, int? stop)
    {
        if (!policy.HasValue) return "Unknown";
        if (policy.Value == 0) return "Full Capacity (100%)";
        if (policy.Value == 4)
        {
            return stop switch
            {
                60 => "Health (60%)",
                80 => "Balanced (80%)",
                { } s => $"Custom ({s}%)",
                _ => "Custom"
            };
        }
        return $"Policy {policy.Value} ({stop?.ToString() ?? "--"}%)";
    }
}
