using System.Collections.ObjectModel;
using System.Windows.Input;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.App.ViewModels;

public sealed record ValidationStatusRowVm(
    string Feature,
    string StatusBadge,
    string StatusKind, // "RealSensors" | "UnitSimOnly" | "Provisional"
    string EvidenceNote);

/// <summary>
/// Pure view-state model for Page 03 (Thermal Safety).
/// Never auto-snaps thresholds on LostFocus and never overwrites user inputs mid-edit.
/// </summary>
public sealed class ThermalSafetyViewModel : ObservableObject
{
    private readonly Action _onToggleArm;
    private readonly Action<string, string, string, string, string, string> _onApplyThresholds;
    private readonly Action _onResetThresholds;
    private readonly Action<int, int, int, int, int, int> _onApplyClampCaps;
    private readonly Action<bool, int, int, double, double, double> _onApplyLadder;
    private readonly Action _onAckFault;
    private readonly Action<TestSessionAlarmPreset> _onActivateTestSession;
    private readonly Action _onDeactivateTestSession;
    private readonly Action<string> _onSetSimPreset;

    private bool _inputsInitialized;
    private bool _isAdmin;
    private bool _isArmed;
    private string _stateBadgeText = "LOG-ONLY (NORMAL)";
    private string _stateKind = "Ok"; // "Ok" | "Warn" | "Clamp" | "Fault"
    private string _reasonText = "Monitoring only — no hardware writes.";
    private string _actionSummaryText = "None (Log-Only)";
    private string _cpuTrendText = "filt:-- | slp:-- | p10:--";
    private string _gpuTrendText = "filt:-- | slp:-- | p10:--";
    private string _ladderStatusText = "Standby";
    private bool _canAckFault;

    // Atomic threshold editor (NO LostFocus auto-snap)
    private string _cpuStepDownInput = "80";
    private string _cpuWarnInput = "87";
    private string _cpuClampInput = "95";
    private string _gpuStepDownInput = "75";
    private string _gpuWarnInput = "80";
    private string _gpuClampInput = "85";
    private string _validationErrorText = string.Empty;
    private bool _hasValidationError;
    private string _appliedThresholdsSummary = "CPU 80 / 87 / 95 °C  ·  GPU 75 / 80 / 85 °C";

    // 2-Tier Clamp Caps
    private string _modCpuEInput = "2400";
    private string _modCpuPInput = "3000";
    private string _modGpuInput = "1800";
    private string _hardCpuEInput = "2000";
    private string _hardCpuPInput = "2400";
    private string _hardGpuInput = "1500";

    // Fan Release Ladder
    private bool _ladderEnabled = true;
    private string _rung1DutyInput = "183";
    private string _rung2DutyInput = "160";
    private string _rungHoldSecInput = "45";
    private string _maxSlopeInput = "0.05";
    private string _retriggerSecInput = "180";

    // Test-Session Mode & Cutoffs
    private bool _isTestSessionActive;
    private string _activeCutoffsText = "CPU 88/92 °C · GPU 82/85 °C · Hotspot 98 °C (persisted defaults)";

    // Sim Input
    private bool _simEnabled;
    private string _simStatusText = "OFF (live hardware sensors)";
    private string _autoArmNoteText = "OFF on every launch · Admin-only · Never persisted";

    public ObservableCollection<ValidationStatusRowVm> ValidationRows { get; } = [];

    public bool IsAdmin { get => _isAdmin; set => SetProperty(ref _isAdmin, value); }
    public bool IsArmed { get => _isArmed; set { if (SetProperty(ref _isArmed, value)) OnPropertyChanged(nameof(ArmButtonText)); } }
    public string ArmButtonText => IsArmed ? "Disarm (Return to Log-Only)" : "Arm Governor Actions (Live Writes)";
    public string StateBadgeText { get => _stateBadgeText; set => SetProperty(ref _stateBadgeText, value); }
    public string StateKind { get => _stateKind; set => SetProperty(ref _stateKind, value); }
    public string ReasonText { get => _reasonText; set => SetProperty(ref _reasonText, value); }
    public string ActionSummaryText { get => _actionSummaryText; set => SetProperty(ref _actionSummaryText, value); }
    public string CpuTrendText { get => _cpuTrendText; set => SetProperty(ref _cpuTrendText, value); }
    public string GpuTrendText { get => _gpuTrendText; set => SetProperty(ref _gpuTrendText, value); }
    public string LadderStatusText { get => _ladderStatusText; set => SetProperty(ref _ladderStatusText, value); }
    public bool CanAckFault { get => _canAckFault; set => SetProperty(ref _canAckFault, value); }

    public string CpuStepDownInput { get => _cpuStepDownInput; set => SetProperty(ref _cpuStepDownInput, value); }
    public string CpuWarnInput { get => _cpuWarnInput; set => SetProperty(ref _cpuWarnInput, value); }
    public string CpuClampInput { get => _cpuClampInput; set => SetProperty(ref _cpuClampInput, value); }
    public string GpuStepDownInput { get => _gpuStepDownInput; set => SetProperty(ref _gpuStepDownInput, value); }
    public string GpuWarnInput { get => _gpuWarnInput; set => SetProperty(ref _gpuWarnInput, value); }
    public string GpuClampInput { get => _gpuClampInput; set => SetProperty(ref _gpuClampInput, value); }
    public string ValidationErrorText { get => _validationErrorText; set => SetProperty(ref _validationErrorText, value); }
    public bool HasValidationError { get => _hasValidationError; set => SetProperty(ref _hasValidationError, value); }
    public string AppliedThresholdsSummary { get => _appliedThresholdsSummary; set => SetProperty(ref _appliedThresholdsSummary, value); }

    public string ModCpuEInput { get => _modCpuEInput; set => SetProperty(ref _modCpuEInput, value); }
    public string ModCpuPInput { get => _modCpuPInput; set => SetProperty(ref _modCpuPInput, value); }
    public string ModGpuInput { get => _modGpuInput; set => SetProperty(ref _modGpuInput, value); }
    public string HardCpuEInput { get => _hardCpuEInput; set => SetProperty(ref _hardCpuEInput, value); }
    public string HardCpuPInput { get => _hardCpuPInput; set => SetProperty(ref _hardCpuPInput, value); }
    public string HardGpuInput { get => _hardGpuInput; set => SetProperty(ref _hardGpuInput, value); }

    public bool LadderEnabled { get => _ladderEnabled; set => SetProperty(ref _ladderEnabled, value); }
    public string Rung1DutyInput { get => _rung1DutyInput; set => SetProperty(ref _rung1DutyInput, value); }
    public string Rung2DutyInput { get => _rung2DutyInput; set => SetProperty(ref _rung2DutyInput, value); }
    public string RungHoldSecInput { get => _rungHoldSecInput; set => SetProperty(ref _rungHoldSecInput, value); }
    public string MaxSlopeInput { get => _maxSlopeInput; set => SetProperty(ref _maxSlopeInput, value); }
    public string RetriggerSecInput { get => _retriggerSecInput; set => SetProperty(ref _retriggerSecInput, value); }

    public bool IsTestSessionActive { get => _isTestSessionActive; set => SetProperty(ref _isTestSessionActive, value); }
    public string ActiveCutoffsText { get => _activeCutoffsText; set => SetProperty(ref _activeCutoffsText, value); }

    public bool SimEnabled { get => _simEnabled; set => SetProperty(ref _simEnabled, value); }
    public string SimStatusText { get => _simStatusText; set => SetProperty(ref _simStatusText, value); }
    public string AutoArmNoteText { get => _autoArmNoteText; set => SetProperty(ref _autoArmNoteText, value); }

    public void UpdateAutoArmNote(string? statusText)
    {
        AutoArmNoteText = string.IsNullOrWhiteSpace(statusText)
            ? "OFF on every launch · Admin-only · Never persisted"
            : statusText;
    }

    public ICommand ToggleArmCommand { get; }
    public ICommand ApplyThresholdsCommand { get; }
    public ICommand ResetThresholdsCommand { get; }
    public ICommand ApplyClampCapsCommand { get; }
    public ICommand ApplyLadderCommand { get; }
    public ICommand AckFaultCommand { get; }
    public ICommand ActivateTest8885Command { get; }
    public ICommand ActivateTest8882Command { get; }
    public ICommand DeactivateTestSessionCommand { get; }
    public ICommand SimPresetCommand { get; }

    public ThermalSafetyViewModel(
        Action onToggleArm,
        Action<string, string, string, string, string, string> onApplyThresholds,
        Action onResetThresholds,
        Action<int, int, int, int, int, int> onApplyClampCaps,
        Action<bool, int, int, double, double, double> onApplyLadder,
        Action onAckFault,
        Action<TestSessionAlarmPreset> onActivateTestSession,
        Action onDeactivateTestSession,
        Action<string> onSetSimPreset)
    {
        _onToggleArm = onToggleArm;
        _onApplyThresholds = onApplyThresholds;
        _onResetThresholds = onResetThresholds;
        _onApplyClampCaps = onApplyClampCaps;
        _onApplyLadder = onApplyLadder;
        _onAckFault = onAckFault;
        _onActivateTestSession = onActivateTestSession;
        _onDeactivateTestSession = onDeactivateTestSession;
        _onSetSimPreset = onSetSimPreset;

        ValidationRows.Add(new ValidationStatusRowVm(
            "Staged Fan Release Ladder (229→183→160→0)",
            "VALIDATED ON REAL SENSORS",
            "RealSensors",
            "Run A (15-min soak, 11 min steady on Rung1=183) + Run B release; configurable."));
        ValidationRows.Add(new ValidationStatusRowVm(
            "2-Tier Graduated Clamp (1800 / 1500 MHz)",
            "VALIDATED ON REAL SENSORS",
            "RealSensors",
            "Run B real-heat triggers (-24.8 W Mod, -40.3 W Hard) & step-downs; Mod CPU caps PROVISIONAL."));
        ValidationRows.Add(new ValidationStatusRowVm(
            "Sensor Faults (Missing / Freeze / Divergence / Fan-Duty)",
            "UNIT-TESTED & SIM ONLY",
            "UnitSimOnly",
            "Not yet validated against a real hardware fault. Timing: nominal plus up to 1 poll interval."));

        ToggleArmCommand = new RelayCommand(_onToggleArm);
        ApplyThresholdsCommand = new RelayCommand(() =>
            _onApplyThresholds(CpuStepDownInput, CpuWarnInput, CpuClampInput, GpuStepDownInput, GpuWarnInput, GpuClampInput));
        ResetThresholdsCommand = new RelayCommand(() =>
        {
            _onResetThresholds();
            SyncInputsFromThresholds(new GovernorConfig());
            ValidationErrorText = string.Empty;
            HasValidationError = false;
        });
        ApplyClampCapsCommand = new RelayCommand(() =>
        {
            if (int.TryParse(ModCpuEInput, out int me) && int.TryParse(ModCpuPInput, out int mp) &&
                int.TryParse(ModGpuInput, out int mg) && int.TryParse(HardCpuEInput, out int he) &&
                int.TryParse(HardCpuPInput, out int hp) && int.TryParse(HardGpuInput, out int hg))
            {
                _onApplyClampCaps(me, mp, mg, he, hp, hg);
            }
        });
        ApplyLadderCommand = new RelayCommand(() =>
        {
            if (int.TryParse(Rung1DutyInput, out int r1) && int.TryParse(Rung2DutyInput, out int r2) &&
                double.TryParse(RungHoldSecInput, out double h) && double.TryParse(MaxSlopeInput, out double sl) &&
                double.TryParse(RetriggerSecInput, out double rt))
            {
                _onApplyLadder(LadderEnabled, r1, r2, h, sl, rt);
            }
        });
        AckFaultCommand = new RelayCommand(_onAckFault);
        ActivateTest8885Command = new RelayCommand(() => _onActivateTestSession(TestSessionAlarmPreset.Preset88_85_98));
        ActivateTest8882Command = new RelayCommand(() => _onActivateTestSession(TestSessionAlarmPreset.Preset88_82_98));
        DeactivateTestSessionCommand = new RelayCommand(_onDeactivateTestSession);
        SimPresetCommand = new RelayCommand(p => { if (p is string s) _onSetSimPreset(s); });
    }

    public void SetValidationError(string? error)
    {
        ValidationErrorText = error ?? string.Empty;
        HasValidationError = !string.IsNullOrWhiteSpace(error);
    }

    public void SyncInputsFromSettings(AppSettingsV2 settings, bool force = false)
    {
        if (_inputsInitialized && !force) return;
        _inputsInitialized = true;
        SyncInputsFromThresholds(settings.GovernorThresholds);
        ModCpuEInput = settings.GovernorClamp.ModerateCpuCaps.ProcFreqMaxMHz.ToString();
        ModCpuPInput = settings.GovernorClamp.ModerateCpuCaps.ProcFreqMax1MHz.ToString();
        ModGpuInput = settings.GovernorClamp.ModerateGpuMaxMHz.ToString();
        HardCpuEInput = settings.GovernorClamp.HardCpuCaps.ProcFreqMaxMHz.ToString();
        HardCpuPInput = settings.GovernorClamp.HardCpuCaps.ProcFreqMax1MHz.ToString();
        HardGpuInput = settings.GovernorClamp.HardGpuMaxMHz.ToString();
        LadderEnabled = settings.FanReleaseLadder.Enabled;
        Rung1DutyInput = settings.FanReleaseLadder.Rung1FixedDuty.ToString();
        Rung2DutyInput = settings.FanReleaseLadder.Rung2FixedDuty.ToString();
        RungHoldSecInput = settings.FanReleaseLadder.RungHoldSec.ToString("F0");
        MaxSlopeInput = settings.FanReleaseLadder.MaxStepDownSlopeCPerSec.ToString("F2");
        RetriggerSecInput = settings.FanReleaseLadder.RetriggerWindowSec.ToString("F0");
    }

    private void SyncInputsFromThresholds(GovernorConfig cfg)
    {
        CpuStepDownInput = cfg.CpuStepDownC.ToString();
        CpuWarnInput = cfg.CpuWarnC.ToString();
        CpuClampInput = cfg.CpuClampC.ToString();
        GpuStepDownInput = cfg.GpuStepDownC.ToString();
        GpuWarnInput = cfg.GpuWarnC.ToString();
        GpuClampInput = cfg.GpuClampC.ToString();
    }

    public void UpdateFromPureState(
        AppSettingsV2 settings,
        ThermalGuard guard,
        GovernorEvaluation? eval,
        GovernorState state,
        bool isArmed,
        bool isAdmin,
        bool isTestSessionActive,
        int? activeLadderDuty,
        SimulatedSensorOverride simOverride,
        bool forceSyncInputs = false)
    {
        IsAdmin = isAdmin;
        IsArmed = isArmed;
        SyncInputsFromSettings(settings, forceSyncInputs);

        GovernorConfig t = settings.GovernorThresholds;
        AppliedThresholdsSummary = $"CPU {t.CpuStepDownC} / {t.CpuWarnC} / {t.CpuClampC} °C  ·  GPU {t.GpuStepDownC} / {t.GpuWarnC} / {t.GpuClampC} °C";

        string prefix = isArmed ? "ARMED" : "LOG-ONLY";
        string label = eval?.StateDisplayName ?? state.ToString();
        StateBadgeText = $"{prefix} · {label.ToUpperInvariant()}";
        StateKind = state switch
        {
            GovernorState.SensorFault => "Fault",
            GovernorState.Clamp => "Clamp",
            GovernorState.Warning => "Warn",
            _ => "Ok"
        };
        CanAckFault = state == GovernorState.SensorFault;
        ReasonText = eval?.Reason ?? (isArmed ? "Monitoring armed." : "Log-only mode — zero hardware writes.");
        ActionSummaryText = eval?.ActionSummary ?? "None";
        CpuTrendText = eval?.Cpu is { } c
            ? $"filt:{FmtD(c.FilteredTempC)} | slp:{FmtS(c.SlopeCPerSec)} | p10:{FmtD(c.ProjectedTempC)}"
            : "filt:-- | slp:-- | p10:--";
        GpuTrendText = eval?.Gpu is { } g
            ? $"filt:{FmtD(g.FilteredTempC)} | slp:{FmtS(g.SlopeCPerSec)} | p10:{FmtD(g.ProjectedTempC)}"
            : "filt:-- | slp:-- | p10:--";

        LadderStatusText = activeLadderDuty.HasValue
            ? $"ACTIVE — Holding Fixed {activeLadderDuty.Value}/229"
            : (settings.FanReleaseLadder.Enabled ? "STANDBY (Enabled)" : "DISABLED");

        IsTestSessionActive = isTestSessionActive;
        if (isTestSessionActive)
        {
            ActiveCutoffsText = $"TEST-SESSION: CPU {guard.CpuWarnC}/{guard.CpuCutoffC}°C · GPU {guard.GpuWarnC}/{guard.GpuCutoffC}°C · HS {guard.GpuHotspotCutoffC ?? 98}°C (non-persisted, overrides Armed & Unarmed)";
        }
        else if (guard.ActiveTier == ThermalGuardTier.Armed)
        {
            ActiveCutoffsText = $"ARMED: CPU {guard.CpuCutoffC}°C · GPU {guard.GpuCutoffC}°C · HS {guard.GpuHotspotCutoffC ?? 100}°C (PROVISIONAL) · Adv {guard.CpuWarnC}/{guard.GpuWarnC}°C";
        }
        else if (isArmed && state == GovernorState.SensorFault)
        {
            ActiveCutoffsText = $"ARMED → UNARMED FALLBACK (SensorFault): CPU {guard.CpuCutoffC}°C · GPU {guard.GpuCutoffC}°C · HS {guard.GpuHotspotCutoffC ?? 98}°C · Adv {guard.CpuWarnC}/{guard.GpuWarnC}°C";
        }
        else
        {
            ActiveCutoffsText = $"UNARMED: CPU {guard.CpuCutoffC}°C · GPU {guard.GpuCutoffC}°C · HS {guard.GpuHotspotCutoffC ?? 98}°C · Adv {guard.CpuWarnC}/{guard.GpuWarnC}°C";
        }

        SimEnabled = simOverride.Enabled;
        if (!simOverride.Enabled)
            SimStatusText = "OFF — live hardware sensors";
        else if (simOverride.SimulateMissingCpu)
            SimStatusText = "ACTIVE: Fault (Missing CPU) — real ThermalGuard alarms still live";
        else if (simOverride.SimulateFreeze)
            SimStatusText = "ACTIVE: Fault (Freeze 76°C) — real ThermalGuard alarms still live";
        else
            SimStatusText = $"ACTIVE: CPU={simOverride.CpuTempC?.ToString() ?? "live"}°C / GPU={simOverride.GpuTempC?.ToString() ?? "live"}°C — real ThermalGuard alarms still live";
    }

    private static string FmtD(double? v) => v.HasValue ? $"{v.Value:F1}°C" : "--";
    private static string FmtS(double? v) => v.HasValue ? $"{v.Value:+0.00;-0.00;0.00}°C/s" : "--";
}
