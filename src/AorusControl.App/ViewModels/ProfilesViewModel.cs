using System.Collections.ObjectModel;
using System.Windows.Input;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.App.ViewModels;

public sealed record PowerProfileCardVm(
    PowerProfileId Id,
    string DisplayName,
    string AcCapsText,
    string BatteryCapsText,
    string GpuCapText,
    bool AcCapsProvisional,
    bool BatteryCapsProvisional,
    string ProvisionalTagText,
    string ThermalSummary,
    string BenchmarkNote,
    bool IsSelected,
    string FloorSummaryText);

public sealed record FanModeOptionVm(
    FanProfileMode Mode,
    string Label,
    string Sublabel,
    bool IsSelected);

public sealed record ProfileMatrixCellVm(
    PowerProfileId PowerProfile,
    FanProfileMode FanMode,
    bool IsSelected,
    bool IsBlocked,
    bool IsStaticFloorApplied,
    bool IsDynamicFloorApplied,
    string StatusLabel,
    string DetailLabel,
    string TooltipReason,
    string CellKind); // "Blocked" | "DynamicLift" | "StaticFloor" | "SafeDyn" | "Allowed"

public sealed record ProfileMatrixRowVm(
    PowerProfileId PowerProfile,
    string RowLabel,
    string FloorHint,
    IReadOnlyList<ProfileMatrixCellVm> Cells);

public sealed record ReadbackItemVm(
    string Channel,
    string RequestedText,
    string VerifiedText,
    string StatusText,
    string StatusKind, // "Match" | "Mismatch" | "Unavailable"
    string Detail);

/// <summary>
/// Pure view-state model for Page 02 (Profiles &amp; Curves).
/// ZERO floor/matrix re-implementation: consumes ProfileSafetyMatrixMapper and
/// ProfileReadbackVerifier directly from AorusControl.Core.
/// </summary>
public sealed class ProfilesViewModel : ObservableObject
{
    private readonly Action<PowerProfileId> _onSelectPower;
    private readonly Action<FanProfileMode> _onSelectFan;
    private readonly Action<int> _onApplyFixedDuty;
    private readonly Action<bool> _onToggleDynBoostOff;
    private readonly Action _onRefreshCurve;

    private PowerProfileId _selectedPower = PowerProfileId.Performance;
    private FanProfileMode _selectedFan = FanProfileMode.Normal;
    private int _requestedFixedDuty = AppSettingsV2.DefaultFixedFanDuty;
    private bool _dynBoostOff;
    private bool _dynamicFloorActive;
    private string _activePairText = "Performance × Normal";
    private string _effectiveSummaryText = "--";
    private string _readbackSummaryText = "Waiting for telemetry snapshot...";
    private bool _readbackHasMismatch;
    private bool _readbackHasUnavailable;
    private string _fanCurveStatusText = "Read-only EC fan curve (click Refresh when elevated)";
    private bool _isAdmin;

    public ObservableCollection<PowerProfileCardVm> PowerProfileCards { get; } = [];
    public ObservableCollection<FanModeOptionVm> FanModeOptions { get; } = [];
    public ObservableCollection<ProfileMatrixRowVm> MatrixRows { get; } = [];
    public ObservableCollection<ReadbackItemVm> ReadbackItems { get; } = [];
    public ObservableCollection<FanCurvePoint> FanCurvePoints { get; } = [];

    public PowerProfileId SelectedPower { get => _selectedPower; set => SetProperty(ref _selectedPower, value); }
    public FanProfileMode SelectedFan { get => _selectedFan; set => SetProperty(ref _selectedFan, value); }
    public int RequestedFixedDuty
    {
        get => _requestedFixedDuty;
        set
        {
            int clamped = Math.Clamp(value, AppSettingsV2.MinFixedFanDuty, AppSettingsV2.MaxFixedFanDuty);
            if (SetProperty(ref _requestedFixedDuty, clamped))
                OnPropertyChanged(nameof(RequestedFixedDutyText));
        }
    }
    public string RequestedFixedDutyText => $"{RequestedFixedDuty}/229 ({RequestedFixedDuty / 229.0 * 100.0:F0}%)";
    public bool IsFixedModeSelected => SelectedFan == FanProfileMode.Fixed;
    public bool DynamicBoostToggleVisible => SelectedPower == PowerProfileId.Performance;
    public bool DynBoostOff { get => _dynBoostOff; set => SetProperty(ref _dynBoostOff, value); }
    public bool DynamicFloorActive { get => _dynamicFloorActive; set => SetProperty(ref _dynamicFloorActive, value); }
    public string ActivePairText { get => _activePairText; set => SetProperty(ref _activePairText, value); }
    public string EffectiveSummaryText { get => _effectiveSummaryText; set => SetProperty(ref _effectiveSummaryText, value); }
    public string ReadbackSummaryText { get => _readbackSummaryText; set => SetProperty(ref _readbackSummaryText, value); }
    public bool ReadbackHasMismatch { get => _readbackHasMismatch; set => SetProperty(ref _readbackHasMismatch, value); }
    public bool ReadbackHasUnavailable { get => _readbackHasUnavailable; set => SetProperty(ref _readbackHasUnavailable, value); }
    public string FanCurveStatusText { get => _fanCurveStatusText; set => SetProperty(ref _fanCurveStatusText, value); }
    public bool IsAdmin { get => _isAdmin; set => SetProperty(ref _isAdmin, value); }

    public ICommand SelectPowerCommand { get; }
    public ICommand SelectFanCommand { get; }
    public ICommand SelectMatrixCellCommand { get; }
    public ICommand ApplyFixedDutyCommand { get; }
    public ICommand ToggleDynBoostOffCommand { get; }
    public ICommand RefreshCurveCommand { get; }

    public ProfilesViewModel(
        Action<PowerProfileId> onSelectPower,
        Action<FanProfileMode> onSelectFan,
        Action<int> onApplyFixedDuty,
        Action<bool> onToggleDynBoostOff,
        Action onRefreshCurve)
    {
        _onSelectPower = onSelectPower;
        _onSelectFan = onSelectFan;
        _onApplyFixedDuty = onApplyFixedDuty;
        _onToggleDynBoostOff = onToggleDynBoostOff;
        _onRefreshCurve = onRefreshCurve;

        SelectPowerCommand = new RelayCommand(p =>
        {
            if (p is PowerProfileId id) _onSelectPower(id);
            else if (p is string s && Enum.TryParse<PowerProfileId>(s, true, out PowerProfileId parsed)) _onSelectPower(parsed);
        });
        SelectFanCommand = new RelayCommand(p =>
        {
            if (p is FanProfileMode m) _onSelectFan(m);
            else if (p is string s && Enum.TryParse<FanProfileMode>(s, true, out FanProfileMode parsed)) _onSelectFan(parsed);
        });
        SelectMatrixCellCommand = new RelayCommand(p =>
        {
            if (p is ProfileMatrixCellVm cell)
            {
                _onSelectPower(cell.PowerProfile);
                _onSelectFan(cell.FanMode);
            }
        });
        ApplyFixedDutyCommand = new RelayCommand(() => _onApplyFixedDuty(RequestedFixedDuty));
        ToggleDynBoostOffCommand = new RelayCommand(() => _onToggleDynBoostOff(!DynBoostOff));
        RefreshCurveCommand = new RelayCommand(_onRefreshCurve);
    }

    public void UpdateFromRuntime(
        AppCoordinator coordinator,
        TelemetrySnapshot snap,
        ReconcileResult? lastReconcile,
        bool managingPlan,
        bool isAdmin,
        IReadOnlyList<FanCurvePoint> curvePoints,
        string? curveError)
    {
        ProfileReadbackReport report = ProfileReadbackVerifier.Verify(
            coordinator.Settings,
            coordinator.LastDesiredState,
            snap,
            coordinator.Reconciler,
            managingPlan,
            lastReconcile);
        UpdateFromPureState(
            coordinator.Settings,
            coordinator.DynamicFloor,
            coordinator.LastDesiredState,
            report,
            isAdmin,
            curvePoints,
            curveError);
    }

    public void UpdateFromPureState(
        AppSettingsV2 settings,
        DynamicThermalFloorTracker dynamicFloor,
        HardwareDesiredState? desired,
        ProfileReadbackReport report,
        bool isAdmin,
        IReadOnlyList<FanCurvePoint> curvePoints,
        string? curveError)
    {
        IsAdmin = isAdmin;
        SelectedPower = settings.SelectedPowerProfile;
        SelectedFan = settings.SelectedFanProfile;
        DynBoostOff = settings.PerformanceDisableDynamicBoost;
        OnPropertyChanged(nameof(IsFixedModeSelected));
        OnPropertyChanged(nameof(DynamicBoostToggleVisible));

        if (!IsFixedModeSelected)
            RequestedFixedDuty = settings.FixedFanDuty;

        ActivePairText = $"{SelectedPower} × {SelectedFan}";
        EffectiveSummaryText = desired?.Summary ?? "Pending first reconcile";

        // 1. Power Profile Cards (straight from AppSettingsV2 / ProfileCatalog / ProfileSafetyFloor)
        PowerProfileCards.Clear();
        foreach (PowerProfileId id in ProfileSafetyMatrixMapper.PowerOrder)
        {
            PowerProfileSpec spec = settings.GetProfile(id);
            StaticFanFloorRule rule = ProfileSafetyFloor.GetRule(id);
            string provTag = (spec.AcCpuCapsProvisional, spec.BatteryCapsProvisional) switch
            {
                (true, true) => "PROVISIONAL (AC + BATT CPU)",
                (false, true) => "BATT CPU PROVISIONAL",
                (true, false) => "AC CPU PROVISIONAL",
                _ => "MEASURED"
            };
            string gpuCap = spec.GpuMaxClockMHz.HasValue ? $"{spec.GpuMaxClockMHz.Value} MHz max" : "Unlocked (DynBoost opt.)";
            string floorSummary = rule.AllowQuiet
                ? $"Quiet OK (+Dyn ≥78/72°C) · Min Fixed {rule.MinFixedFanDuty}/229 (~{rule.ApproxMinRpm:N0} RPM)"
                : $"Quiet BLOCKED · Min Fixed {rule.MinFixedFanDuty}/229 (~{rule.ApproxMinRpm:N0} RPM)";

            PowerProfileCards.Add(new PowerProfileCardVm(
                Id: id,
                DisplayName: spec.DisplayName,
                AcCapsText: $"E{spec.AcCpuCaps.ProcFreqMaxMHz} / P{spec.AcCpuCaps.ProcFreqMax1MHz} MHz",
                BatteryCapsText: $"E{spec.BatteryCpuCaps.ProcFreqMaxMHz} / P{spec.BatteryCpuCaps.ProcFreqMax1MHz} MHz",
                GpuCapText: gpuCap,
                AcCapsProvisional: spec.AcCpuCapsProvisional,
                BatteryCapsProvisional: spec.BatteryCapsProvisional,
                ProvisionalTagText: provTag,
                ThermalSummary: spec.ThermalSummary,
                BenchmarkNote: spec.BenchmarkReferenceNote ?? string.Empty,
                IsSelected: id == SelectedPower,
                FloorSummaryText: floorSummary));
        }

        // 2. Fan Mode Options
        FanModeOptions.Clear();
        FanModeOptions.Add(new FanModeOptionVm(FanProfileMode.Normal, "Normal", "Firmware default", SelectedFan == FanProfileMode.Normal));
        FanModeOptions.Add(new FanModeOptionVm(FanProfileMode.Auto, "Auto", "EC AutoFan=1", SelectedFan == FanProfileMode.Auto));
        FanModeOptions.Add(new FanModeOptionVm(FanProfileMode.Step, "Step", "EC StepFan=1", SelectedFan == FanProfileMode.Step));
        FanModeOptions.Add(new FanModeOptionVm(FanProfileMode.Quiet, "Quiet", "0 RPM idle (NvTgt=1)", SelectedFan == FanProfileMode.Quiet));
        FanModeOptions.Add(new FanModeOptionVm(FanProfileMode.Fixed, "Fixed", "Manual duty /229", SelectedFan == FanProfileMode.Fixed));

        // 3. 5×4 Fan×Power Safety Matrix (straight from Core ProfileSafetyMatrixMapper)
        ProfileSafetyMatrixSnapshot matrix = ProfileSafetyMatrixMapper.Build(
            dynamicFloor,
            settings.FixedFanDuty,
            SelectedPower,
            SelectedFan);
        DynamicFloorActive = matrix.DynamicFloorActive;

        MatrixRows.Clear();
        foreach (PowerProfileId power in ProfileSafetyMatrixMapper.PowerOrder)
        {
            StaticFanFloorRule rule = ProfileSafetyFloor.GetRule(power);
            var rowCells = matrix.Cells
                .Where(c => c.PowerProfile == power)
                .Select(c =>
                {
                    string kind = c.IsBlocked
                        ? "Blocked"
                        : (c.IsDynamicFloorApplied
                            ? "DynamicLift"
                            : (c.IsStaticFloorApplied
                                ? "StaticFloor"
                                : (c.FanMode == FanProfileMode.Quiet ? "SafeDyn" : "Allowed")));
                    return new ProfileMatrixCellVm(
                        c.PowerProfile,
                        c.FanMode,
                        c.IsSelected,
                        c.IsBlocked,
                        c.IsStaticFloorApplied,
                        c.IsDynamicFloorApplied,
                        c.StatusLabel,
                        c.DetailLabel,
                        c.TooltipReason,
                        kind);
                })
                .ToList();
            MatrixRows.Add(new ProfileMatrixRowVm(power, power.ToString().ToUpperInvariant(), $"Min Fixed {rule.MinFixedFanDuty}", rowCells));
        }

        // 4. Requested vs Verified (Read-Back) Report (straight from Core ProfileReadbackVerifier)
        ReadbackSummaryText = report.SummaryBannerText;
        ReadbackHasMismatch = report.HasAnyMismatch;
        ReadbackHasUnavailable = report.Items.Any(i => i.IsUnavailable && !i.IsMatch);

        ReadbackItems.Clear();
        foreach (ProfileReadbackItem item in report.Items)
        {
            string kind = item.IsUnavailable
                ? "Unavailable"
                : (item.IsMatch ? "Match" : "Mismatch");
            string status = item.IsUnavailable
                ? (item.IsMatch ? "UNMANAGED" : "N/A")
                : (item.IsMatch ? "MATCH" : "MISMATCH");
            ReadbackItems.Add(new ReadbackItemVm(
                item.Channel,
                item.RequestedText,
                item.VerifiedText,
                status,
                kind,
                item.Detail));
        }

        // 5. Read-Only 15-pt EC Fan Curve
        FanCurvePoints.Clear();
        foreach (FanCurvePoint pt in curvePoints)
            FanCurvePoints.Add(pt);

        if (curvePoints.Count > 0)
            FanCurveStatusText = $"{curvePoints.Count} points loaded (read-only; curve writes deferred)";
        else if (!string.IsNullOrWhiteSpace(curveError))
            FanCurveStatusText = curveError;
        else
            FanCurveStatusText = isAdmin ? "Click Refresh to read EC fan curve (read-only)" : "Run as Admin to read EC fan curve (read-only)";
    }
}
