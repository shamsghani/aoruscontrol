using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Threading;
using Heimdall.App.Services;
using Heimdall.App.ViewModels;
using Heimdall.Core.Models;

namespace Heimdall.App;

public sealed class ActiveTagConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? "Active" : "Inactive";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        System.Windows.Data.Binding.DoNothing;
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        System.Windows.Data.Binding.DoNothing;
}

/// <summary>
/// Stage 6e Swiss Blueprint (HEIMDALL) shell window.
/// Pure view over AppShellRuntime / AppCoordinator — zero direct hardware logic.
/// </summary>
public partial class SwissBlueprintWindow : Window
{
    private const int WmHotkey = 0x0312;
    private const int WmPowerBroadcast = 0x0218;
    private const int PbtApmSuspend = 0x0004;
    private const int PbtApmResumeSuspend = 0x0007;
    private const int PbtApmPowerStatusChange = 0x000A;
    private const int PbtApmResumeAutomatic = 0x0012;
    private const int PbtPowerSettingChange = 0x8013;
    private const uint FlashWStop = 0;
    private const uint FlashWAll = 3;
    private const uint FlashWTimerNoFg = 12;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashWInfo
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid powerSettingGuid, int flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashWInfo pwfi);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    private readonly AppShellRuntime? _runtime;
    private readonly ShellViewModel _vm;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly bool _isPreviewMode;
    private HwndSource? _hwndSource;
    private IntPtr _powerNotifyHandle;
    private uint _wmTaskbarCreated;
    private bool _runtimeInitialized;
    private Heimdall.Core.Services.HotkeyRegistrationManager? _hotkeyManager;
    private bool _explicitExit;
    private bool _shownMinimizeHint;
    private bool _taskbarFlashing;
    private bool _startupForensicsAlerted;
    private Heimdall.Core.Services.LogCleanupPlan? _pendingCleanupPlan;

    public SwissBlueprintWindow(bool testHarnessEnabled = false, string? testControlPath = null)
    {
        InitializeComponent();

        _runtime = new AppShellRuntime(testHarnessEnabled, testControlPath);
        _vm = new ShellViewModel(
            onMarkEvent: () => _runtime.MarkEvent("mark"),
            onResetPeaks: () =>
            {
                _runtime.ResetPeaks();
                _vm?.Overview.ClearPeaksDisplay();
            },
            onReleaseAllOverrides: () => _runtime.ReleaseAllOverrides(),
            onAckCutoff: () =>
            {
                _runtime.AcknowledgeCutoff();
                SetTaskbarFlash(false);
            },
            onMuteAlarm: () => _runtime.MuteAlarm(),
            onRelaunchAdmin: RelaunchAsAdmin,
            onSafeExit: SafeExit,
            onSelectPower: p => _runtime.SelectPowerProfile(p),
            onSelectFan: f => _runtime.SelectFanProfile(f),
            onApplyFixedDuty: d => _runtime.SetFixedFanDuty(d),
            onToggleDynBoostOff: off => _runtime.SetPerformanceDisableDynamicBoost(off),
            onRefreshCurve: () =>
            {
                _runtime.RefreshFanCurve();
                if (_runtime.LatestSnapshot != null)
                    OnTelemetryUpdated(_runtime.LatestSnapshot);
            },
            onToggleArm: () =>
            {
                if (_runtime.Coordinator.IsGovernorArmed)
                    _runtime.DisarmGovernor();
                else if (!_runtime.ArmGovernor(out string? err) && !string.IsNullOrWhiteSpace(err))
                    ShowToast($"Cannot arm: {err}");
                if (_runtime.LatestSnapshot != null)
                    OnTelemetryUpdated(_runtime.LatestSnapshot);
            },
            onApplyThresholds: (cs, cw, cc, gs, gw, gc) =>
            {
                bool ok = _runtime.ApplyGovernorThresholdsAtomic(cs, cw, cc, gs, gw, gc, out string? err);
                _vm?.ThermalSafety.SetValidationError(ok ? null : err);
            },
            onResetThresholds: () => _runtime.ResetGovernorThresholdsToDefaults(),
            onApplyClampCaps: (me, mp, mg, he, hp, hg) => _runtime.ApplyClampCaps(me, mp, mg, he, hp, hg),
            onApplyLadder: (en, r1, r2, h, sl, rt) => _runtime.ApplyLadderSettings(en, r1, r2, h, sl, rt),
            onAckFault: () => _runtime.AcknowledgeGovernorFault(),
            onActivateTestSession: p => _runtime.ActivateTestSessionMode(p),
            onDeactivateTestSession: () => _runtime.DeactivateTestSessionMode(),
            onSetSimPreset: p => _runtime.SetSimPreset(p),
            onToggleCsv: () => { _runtime.ToggleCsvLogging(); RefreshLogsHeaderNow(); },
            onToggleGov: () => { _runtime.ToggleGovLogging(); RefreshLogsHeaderNow(); },
            onOpenLogsFolder: () => _runtime.OpenLogsFolder(),
            onMarkWithTag: tag => { _runtime.MarkEvent(tag); RefreshLogsHeaderNow(); },
            onAnalyzeLastCsv: () => _ = RunAnalyzeLastCsvAsync(),
            onRefreshFolderStats: () => _ = RunScanFolderAsync(),
            onPreviewAgeCleanup: days => _ = RunPreviewAgeCleanupAsync(days),
            onPreviewSizeCleanup: mb => _ = RunPreviewSizeCleanupAsync(mb),
            onConfirmCleanup: () => _ = RunConfirmCleanupAsync(),
            onCancelCleanup: () =>
            {
                _pendingCleanupPlan = null;
                _vm?.TelemetryLogs.ApplyPendingCleanupPlan(null);
                _vm!.TelemetryLogs.CleanupStatusText = "Cleanup cancelled — no files deleted.";
            },
            onRefreshForensics: () => _ = RunRefreshForensicsAsync(),
            onAckForensics: () =>
            {
                _runtime.AcknowledgeForensics(_vm?.TelemetryLogs.LastKp41RecordId);
                _runtime.SetForensicsAlert(null);
                _ = RunRefreshForensicsAsync();
            },
            onSetChargeLimit: stop => _ = _runtime.ApplyBatteryChargeLimit(stop),
            onToggleManagedPlan: baseName => _ = _runtime.ToggleManagedPowerPlan(baseName, out _),
            onReclonePlan: baseName => _ = _runtime.RecloneManagedPowerPlan(baseName, out _),
            onSelectBasePlan: baseName => _runtime.SetBasePlanName(baseName),
            onSetAutoReclaim: enabled => _runtime.SetAutoReclaimExternalPlan(enabled),
            onApplyCpuCaps: (ae, ap, de, dp) => _runtime.ApplyRuntimeCpuCaps(ae, ap, de, dp),
            onProbeClocks: () => _ = RunClockProbeAsync(),
            onReclaimPlan: () => _runtime.ReclaimManagedPlan(),
            onEnableAutostart: () => { _runtime.EnableAutostartTask(); RefreshLogsHeaderNow(); },
            onDisableAutostart: () => { _runtime.DisableAutostartTask(); RefreshLogsHeaderNow(); },
            onSetStartMinimized: m => { _runtime.SetStartMinimized(m); RefreshLogsHeaderNow(); },
            onSetAutoArmOnLaunch: a => { _runtime.SetAutoArmOnLaunch(a); RefreshLogsHeaderNow(); },
            onResetBootLoopBreaker: () => { _runtime.ResetBootLoopBreaker(); RefreshLogsHeaderNow(); },
            onAcceptBiosRisk: () => { _runtime.AcceptCurrentBiosRisk(); RefreshLogsHeaderNow(); },
            onApplySetup: id => _runtime.ApplySetupPreset(id),
            onSaveSetup: name => _runtime.SaveCurrentAsSetup(name),
            onDeleteSetup: id => _runtime.DeleteSetupPreset(id));
        DataContext = _vm;

        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            _vm.ToastVisible = false;
        };

        _runtime.TelemetryUpdated += OnTelemetryUpdated;
        _runtime.ToastRaised += ShowToast;
        _runtime.ExitRequested += () => Dispatcher.Invoke(SafeExit);
        _runtime.PollIntervalAdjusted += ms => Dispatcher.Invoke(() => SyncPollIntervalCombo(ms));
        _runtime.AnalysisCompleted += (report, scan, err, metrics) =>
            _vm.TelemetryLogs.ApplyAnalysisResult(report, scan, err, metrics?.ElapsedMs, metrics?.PeakWsMb, metrics?.DeltaWsMb);
        _runtime.TrayManager.OpenRequested += () => Dispatcher.Invoke(RestoreFromTray);
        _runtime.TrayManager.ToggleLoggingRequested += () => Dispatcher.Invoke(() => { _runtime.ToggleCsvLogging(); RefreshLogsHeaderNow(); });
        _runtime.TrayManager.ExitRequested += () => Dispatcher.Invoke(SafeExit);

        if (System.Windows.Application.Current != null)
            System.Windows.Application.Current.SessionEnding += OnSessionEnding;

        Loaded += (_, _) => EnsureInitialized();
    }

    public void InitializeForHiddenStart() => EnsureInitialized();

    public void RestoreFromTrayPublic() => RestoreFromTray();

    private void EnsureInitialized()
    {
        if (_runtimeInitialized || _runtime == null) return;
        _runtimeInitialized = true;

        _ = new WindowInteropHelper(this).EnsureHandle();
        RegisterWindowHooks();
        TelemetryLogsPageView.HotkeyChangeRequested += ApplyNewHotkeyBinding;
        TelemetryLogsPageView.HotkeyEnabledToggled += OnHotkeyEnabledToggled;
        _vm.PowerBattery.SetBasePlanOptions(_runtime.ListBasePlanNames(), _runtime.Coordinator.Settings.BasePlanName);
        _runtime.Start();
        _ = RunRefreshForensicsAsync();
        _ = RunScanFolderAsync();
    }

    public SwissBlueprintWindow(SwissPreviewPayload preview)
    {
        InitializeComponent();
        _isPreviewMode = true;
        _vm = new ShellViewModel(
            onMarkEvent: () => { },
            onResetPeaks: () => { },
            onReleaseAllOverrides: () => { },
            onAckCutoff: () => { },
            onMuteAlarm: () => { },
            onRelaunchAdmin: () => { },
            onSafeExit: SafeExit,
            onSelectPower: _ => { },
            onSelectFan: _ => { },
            onApplyFixedDuty: _ => { },
            onToggleDynBoostOff: _ => { },
            onRefreshCurve: () => { },
            onToggleArm: () => { },
            onApplyThresholds: (_, _, _, _, _, _) => { },
            onResetThresholds: () => { },
            onApplyClampCaps: (_, _, _, _, _, _) => { },
            onApplyLadder: (_, _, _, _, _, _) => { },
            onAckFault: () => { },
            onActivateTestSession: _ => { },
            onDeactivateTestSession: () => { },
            onSetSimPreset: _ => { },
            onToggleCsv: () => { },
            onToggleGov: () => { },
            onOpenLogsFolder: () => { },
            onMarkWithTag: _ => { },
            onAnalyzeLastCsv: () => { },
            onRefreshFolderStats: () => { },
            onPreviewAgeCleanup: _ => { },
            onPreviewSizeCleanup: _ => { },
            onConfirmCleanup: () => { },
            onCancelCleanup: () => { },
            onRefreshForensics: () => { },
            onAckForensics: () => { },
            onSetChargeLimit: _ => { },
            onToggleManagedPlan: _ => { },
            onReclonePlan: _ => { },
            onSelectBasePlan: _ => { },
            onSetAutoReclaim: _ => { },
            onApplyCpuCaps: (_, _, _, _) => { },
            onProbeClocks: () => { });
        _vm.ActivePage = preview.Page;
        DataContext = _vm;

        Loaded += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(preview.ValidationError))
                _vm.ThermalSafety.SetValidationError(preview.ValidationError);
            _vm.UpdateFromPureState(
                preview.Latest,
                preview.Guard,
                preview.Settings,
                preview.DynamicFloor,
                preview.DesiredState,
                preview.Readback,
                preview.WatchdogRunning,
                preview.IsGovernorArmed,
                preview.GovernorState,
                preview.ActiveOverridesSummary,
                preview.HasOwnedOverride,
                preview.ActiveLadderDuty,
                preview.DynamicFloor.IsActive,
                preview.History.Count,
                AppShellRuntime.MaxTrendSamples,
                preview.IsAdmin,
                csvLogging: preview.CsvRows > 0,
                govLogging: preview.GovEntries > 0,
                preview.ManagingPlan,
                preview.EventMarkCount,
                lastPollAgeSec: 0.4,
                preview.CutoffLatched,
                preview.CutoffText,
                preview.CutoffFlashHigh,
                preview.SecondaryAlert,
                preview.FanCurve,
                curveError: null,
                preview.TestSessionActive,
                preview.TestSessionBanner,
                preview.SimOverride,
                forceSyncSafetyInputs: true,
                preview.CsvPath,
                preview.CsvRows,
                preview.GovPath,
                preview.GovEntries,
                preview.HotkeyRegistered,
                preview.HotkeyErrorCode,
                preview.RecentMarks,
                preview.HotkeyDisplayLabel,
                preview.HotkeyStatusMessage,
                preview.HotkeyEnabled,
                preview.PreviewHardwareCompat);
            if (!string.IsNullOrWhiteSpace(preview.ValidationError))
            {
                _vm.ThermalSafety.CpuStepDownInput = "87";
                _vm.ThermalSafety.CpuWarnInput = "87";
                _vm.ThermalSafety.SetValidationError(preview.ValidationError);
            }
            if (preview.PreviewLogStats != null)
                _vm.TelemetryLogs.ApplyFolderStats(preview.PreviewLogStats);
            if (preview.PreviewCleanupPlan != null)
                _vm.TelemetryLogs.ApplyPendingCleanupPlan(preview.PreviewCleanupPlan);
            if (preview.PreviewForensics != null)
                _vm.TelemetryLogs.ApplyForensics(preview.PreviewForensics);
            if (preview.PreviewAnalysisReport != null || preview.PreviewCutoffScan != null)
                _vm.TelemetryLogs.ApplyAnalysisResult(preview.PreviewAnalysisReport, preview.PreviewCutoffScan, null);
            if (preview.PreviewBasePlans != null)
                _vm.PowerBattery.SetBasePlanOptions(preview.PreviewBasePlans, preview.Settings.BasePlanName);
            _vm.PowerBattery.UpdateFromPureState(
                preview.Latest, preview.Settings, preview.IsAdmin && preview.IsHardwareVerified, preview.IsGovernorArmed, preview.ManagingPlan,
                preview.PreviewDrainState, preview.PreviewChargeWrite, preview.PreviewClockProbeText,
                isClockProbing: false, preview.PreviewPlanStatusText, forceSyncCapInputs: true);
            _vm.PowerBattery.UpdateStage7bState(
                preview.PreviewInstallSecure,
                preview.PreviewInstallMsg ?? "Autostart refused: portable/dev build (not inside %ProgramFiles%\\Heimdall).",
                preview.PreviewAutostartInstalled,
                preview.PreviewAutostartStatus ?? "Not registered",
                preview.PreviewStartMinimized,
                preview.PreviewAutoArmEnabled,
                preview.PreviewBootLoopTripped,
                preview.PreviewAutoArmStatus ?? "Auto-arm OFF (manual arm required each launch).",
                preview.PreviewBootRecoveryStatus ?? "No stranded Heimdall power plan found.");
            _vm.ThermalSafety.UpdateAutoArmNote(preview.PreviewAutoArmStatus);
            OverviewPageView.UpdateChart(preview.History, preview.Guard.CpuCutoffC, preview.Guard.GpuCutoffC);
        };
    }

    private void OnTelemetryUpdated(TelemetrySnapshot snap)
    {
        if (_runtime == null) return;
        _vm.UpdateFromSnapshot(
            snap,
            _runtime.ThermalGuard,
            _runtime.Coordinator,
            _runtime.History.Count,
            AppShellRuntime.MaxTrendSamples,
            _runtime.IsAdmin,
            _runtime.CsvLogger.IsLogging,
            _runtime.GovLogger.IsLogging,
            _runtime.ManagingPowerPlan,
            _runtime.EventMarkCount,
            _runtime.LastPollAgeSec,
            _runtime.CutoffLatched,
            snap.GuardMessage,
            _runtime.CutoffFlashHigh,
            _runtime.SecondaryAlertText,
            _runtime.LastReconcileResult,
            _runtime.FanCurvePoints,
            _runtime.FanCurveError,
            _runtime.IsTestSessionModeActive,
            _runtime.TestSessionBannerText,
            _runtime.SimOverride,
            _runtime.HardwareCompatibility);

        _vm.TelemetryLogs.UpdateLiveStatus(
            _runtime.IsAdmin,
            _runtime.CsvLogger.IsLogging, _runtime.CsvLogger.FilePath, _runtime.CsvLogger.RowCount,
            _runtime.GovLogger.IsLogging, _runtime.GovLogger.FilePath, _runtime.GovLogger.EntryCount,
            snap.CompanionApps,
            _runtime.HotkeyRegistered, _runtime.HotkeyErrorCode,
            _runtime.RecentEventMarks,
            _runtime.CurrentHotkeyBinding.DisplayLabel,
            _runtime.HotkeyStatusMessage,
            _runtime.CurrentHotkeyBinding.Enabled);
        _vm.MarkEventButtonText = _runtime.CurrentHotkeyBinding.Enabled
            ? $"Mark Event ({_runtime.CurrentHotkeyBinding.ChordLabel})"
            : "Mark Event";

        _vm.PowerBattery.HasExternalPlanDrift = _runtime.HasExternalPlanDrift;
        _vm.PowerBattery.UpdateFromPureState(
            snap, _runtime.Coordinator.Settings, _runtime.CanWriteHardware,
            _runtime.Coordinator.IsGovernorArmed, _runtime.ManagingPowerPlan,
            _runtime.LastAcDrainState, _runtime.LastChargeWriteResult,
            _runtime.LastClockProbeText, _runtime.IsClockProbing,
            _runtime.LastPlanStatusText);
        _vm.PowerBattery.UpdateStage7bState(
            _runtime.IsInstallPathSecure,
            _runtime.InstallSecurityMessage,
            _runtime.AutostartTaskInstalled,
            _runtime.AutostartStatusText,
            _runtime.AutostartStartMinimized,
            _runtime.AutoArmOnLaunchEnabled,
            _runtime.BootLoopBreakerTripped,
            _runtime.AutoArmStatusText,
            _runtime.BootRecoveryStatusText);
        _vm.ThermalSafety.UpdateAutoArmNote(_runtime.AutoArmStatusText);

        SetTaskbarFlash(snap.GuardState == GuardState.Cutoff);
        OverviewPageView.UpdateChart(_runtime.History, _runtime.ThermalGuard.CpuCutoffC, _runtime.ThermalGuard.GpuCutoffC);
    }

    private void ShowToast(string msg)
    {
        _vm.ToastText = msg;
        _vm.ToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void RegisterWindowHooks()
    {
        var helper = new WindowInteropHelper(this);
        if (helper.Handle == IntPtr.Zero) return;
        _hwndSource = HwndSource.FromHwnd(helper.Handle);
        if (_hwndSource != null)
        {
            _hwndSource.AddHook(WndProc);
            IntPtr hwnd = helper.Handle;
            _hotkeyManager = new Heimdall.Core.Services.HotkeyRegistrationManager(
                (id, mods, vk) =>
                {
                    bool ok = RegisterHotKey(hwnd, id, mods, vk);
                    return (ok, ok ? 0 : Marshal.GetLastWin32Error());
                },
                id => _ = UnregisterHotKey(hwnd, id));

            if (_runtime != null)
            {
                Heimdall.Core.Services.HotkeyApplyResult res = _hotkeyManager.Apply(_runtime.CurrentHotkeyBinding);
                _runtime.UpdateHotkeyStatus(res.ActiveBinding, res.Registered, res.Win32Error, res.StatusMessage);
                _vm.MarkEventButtonText = res.ActiveBinding.Enabled ? $"Mark Event ({res.ActiveBinding.ChordLabel})" : "Mark Event";
            }

            Guid acdc = Heimdall.Core.Hardware.WindowsPowerController.GuidAcDcPowerSource;
            _powerNotifyHandle = RegisterPowerSettingNotification(helper.Handle, ref acdc, 0);
            _wmTaskbarCreated = RegisterWindowMessage("TaskbarCreated");
        }
    }

    private void ApplyNewHotkeyBinding(HotkeyBindingSettings candidate)
    {
        if (_runtime == null || _hotkeyManager == null) return;
        Heimdall.Core.Services.HotkeyApplyResult res = _hotkeyManager.Apply(candidate);
        _runtime.UpdateHotkeyStatus(res.ActiveBinding, res.Registered, res.Win32Error, res.StatusMessage);
        if (res.Success)
        {
            _runtime.PersistHotkeyBindingOnly(res.ActiveBinding);
            ShowToast(res.ActiveBinding.Enabled ? $"Hotkey updated: {res.ActiveBinding.ChordLabel}" : "Global hotkey disabled.");
        }
        RefreshLogsHeaderNow();
    }

    private void OnHotkeyEnabledToggled(bool enabled)
    {
        if (_runtime == null) return;
        ApplyNewHotkeyBinding(_runtime.CurrentHotkeyBinding with { Enabled = enabled });
    }

    private void RefreshLogsHeaderNow()
    {
        if (_runtime?.LatestSnapshot != null)
            OnTelemetryUpdated(_runtime.LatestSnapshot);
    }

    private async Task RunScanFolderAsync()
    {
        if (_runtime == null) return;
        Heimdall.Core.Services.LogFolderStats stats = await _runtime.ScanLogFolderAsync();
        await Dispatcher.InvokeAsync(() => _vm.TelemetryLogs.ApplyFolderStats(stats));
    }

    private async Task RunPreviewAgeCleanupAsync(int keepDays)
    {
        if (_runtime == null) return;
        Heimdall.Core.Services.LogCleanupPlan plan = await _runtime.PreviewCleanupByAgeAsync(keepDays);
        _pendingCleanupPlan = plan.Candidates.Count > 0 ? plan : null;
        await Dispatcher.InvokeAsync(() => _vm.TelemetryLogs.ApplyPendingCleanupPlan(plan));
    }

    private async Task RunPreviewSizeCleanupAsync(double maxMb)
    {
        if (_runtime == null) return;
        Heimdall.Core.Services.LogCleanupPlan plan = await _runtime.PreviewCleanupBySizeAsync(maxMb);
        _pendingCleanupPlan = plan.Candidates.Count > 0 ? plan : null;
        await Dispatcher.InvokeAsync(() => _vm.TelemetryLogs.ApplyPendingCleanupPlan(plan));
    }

    private async Task RunConfirmCleanupAsync()
    {
        if (_runtime == null || _pendingCleanupPlan == null) return;
        Heimdall.Core.Services.LogCleanupPlan plan = _pendingCleanupPlan;
        _pendingCleanupPlan = null;
        Heimdall.Core.Services.LogCleanupResult res = await _runtime.ExecuteCleanupAsync(plan);
        await Dispatcher.InvokeAsync(() =>
        {
            _vm.TelemetryLogs.ApplyPendingCleanupPlan(null);
            if (_runtime.LastLogStats != null)
                _vm.TelemetryLogs.ApplyFolderStats(_runtime.LastLogStats);
            string verb = res.DeleteMode == Heimdall.Core.Services.LogDeleteMode.RecycleBin
                ? "Moved"
                : "Deleted";
            string dest = res.DeleteMode == Heimdall.Core.Services.LogDeleteMode.RecycleBin
                ? " to Recycle Bin"
                : "";
            _vm.TelemetryLogs.CleanupStatusText = $"{verb} {res.DeletedCount} file(s){dest}, freed {res.BytesFreed / (1024.0 * 1024.0):F2} MB (failed: {res.FailedCount}).";
        });
    }

    private async Task RunRefreshForensicsAsync()
    {
        if (_runtime == null) return;
        await Dispatcher.InvokeAsync(() => _vm.TelemetryLogs.IsScanningForensics = true);
        Heimdall.Core.Services.ForensicsSnapshot snap = await _runtime.RefreshForensicsAsync();
        await Dispatcher.InvokeAsync(() =>
        {
            _vm.TelemetryLogs.ApplyForensics(snap);
            if (snap.UncleanShutdownDetected)
            {
                _runtime.SetForensicsAlert(snap.Headline);
                if (!_startupForensicsAlerted)
                {
                    _startupForensicsAlerted = true;
                    _runtime.TrayManager.ShowWarning("Unclean Shutdown Detected", snap.Headline);
                }
            }
            else
            {
                _runtime.SetForensicsAlert(null);
            }
        });
    }

    private async Task RunClockProbeAsync()
    {
        if (_runtime == null) return;
        await Dispatcher.InvokeAsync(() =>
        {
            _vm.PowerBattery.IsClockProbing = true;
            _vm.PowerBattery.ClockProbeResultText = "Running pinned P-core & E-core clock probe in background...";
        });
        string res = await _runtime.RunClockProbeAsync();
        await Dispatcher.InvokeAsync(() =>
        {
            _vm.PowerBattery.IsClockProbing = false;
            _vm.PowerBattery.ClockProbeResultText = res;
        });
    }

    private async Task RunAnalyzeLastCsvAsync()
    {
        if (_runtime == null) return;
        await Dispatcher.InvokeAsync(() =>
        {
            _vm.TelemetryLogs.IsAnalyzingCsv = true;
            _vm.TelemetryLogs.AnalysisProgressText = "Scanning full CSV in background...";
        });
        var (report, scan, err, metrics) = await _runtime.AnalyzeLastCsvAsync();
        await Dispatcher.InvokeAsync(() =>
        {
            var uiSw = Stopwatch.StartNew();
            _vm.TelemetryLogs.ApplyAnalysisResult(report, scan, err, metrics?.ElapsedMs, metrics?.PeakWsMb, metrics?.DeltaWsMb);
            uiSw.Stop();
            if (metrics != null)
            {
                _vm.TelemetryLogs.ApplyAnalysisResult(report, scan, err, metrics.ElapsedMs, metrics.PeakWsMb, metrics.DeltaWsMb, uiSw.Elapsed.TotalMilliseconds);
            }
        });
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _hotkeyManager != null && wParam.ToInt32() == _hotkeyManager.ActiveHotkeyId)
        {
            handled = true;
            Dispatcher.BeginInvoke(() => _runtime?.MarkEvent("hotkey"));
            return IntPtr.Zero;
        }
        if (_wmTaskbarCreated != 0 && (uint)msg == _wmTaskbarCreated)
        {
            Dispatcher.BeginInvoke(() => _runtime?.TrayManager.RecreateIcon());
            return IntPtr.Zero;
        }
        if (msg == WmPowerBroadcast)
        {
            int ev = wParam.ToInt32();
            if (ev is PbtApmSuspend or PbtApmResumeSuspend or PbtApmResumeAutomatic or PbtApmPowerStatusChange or PbtPowerSettingChange)
            {
                Dispatcher.BeginInvoke(() => _runtime?.HandlePowerBroadcast(ev));
            }
        }
        return IntPtr.Zero;
    }

    private void SyncPollIntervalCombo(int ms)
    {
        for (int i = 0; i < PollIntervalCombo.Items.Count; i++)
        {
            if (PollIntervalCombo.Items[i] is ComboBoxItem ci && int.TryParse(ci.Tag?.ToString(), out int tagMs) && tagMs == ms)
            {
                PollIntervalCombo.SelectedIndex = i;
                break;
            }
        }
        _vm.PollIntervalMs = ms;
    }

    private void OnSessionEnding(object? sender, SessionEndingCancelEventArgs e)
    {
        _explicitExit = true;
        Close();
    }

    private void SetTaskbarFlash(bool active)
    {
        if (_isPreviewMode || active == _taskbarFlashing) return;
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var info = new FlashWInfo
        {
            cbSize = (uint)Marshal.SizeOf<FlashWInfo>(),
            hwnd = hwnd,
            dwFlags = active ? (FlashWAll | FlashWTimerNoFg) : FlashWStop,
            uCount = active ? uint.MaxValue : 0,
            dwTimeout = 0
        };
        FlashWindowEx(ref info);
        _taskbarFlashing = active;
    }

    private void PollIntervalCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_runtime == null || PollIntervalCombo.SelectedItem is not ComboBoxItem item) return;
        if (int.TryParse(item.Tag?.ToString(), out int ms))
        {
            _runtime.SetPollIntervalMs(ms);
            _vm.PollIntervalMs = ms;
        }
    }

    private void PollNvmlCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_runtime == null) return;
        bool on = PollNvmlCheck.IsChecked == true;
        _runtime.SetPollNvml(on);
        _vm.PollNvml = on;
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void RelaunchAsAdmin()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = exe, UseShellExecute = true, Verb = "runas" });
            SafeExit();
        }
        catch { /* user cancelled UAC */ }
    }

    private void SafeExit()
    {
        _explicitExit = true;
        Close();
        System.Windows.Application.Current?.Shutdown();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (!_isPreviewMode && WindowState == WindowState.Minimized && _vm.TrayBehaviorIndex == 0 && !_explicitExit)
        {
            Hide();
            if (!_shownMinimizeHint)
            {
                _shownMinimizeHint = true;
                _runtime?.TrayManager.ShowMinimizedNotice();
            }
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_isPreviewMode && !_explicitExit)
        {
            e.Cancel = true;
            Hide();
            if (!_shownMinimizeHint)
            {
                _shownMinimizeHint = true;
                _runtime?.TrayManager.ShowMinimizedNotice();
            }
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _toastTimer.Stop();
        SetTaskbarFlash(false);
        if (System.Windows.Application.Current != null)
            System.Windows.Application.Current.SessionEnding -= OnSessionEnding;
        if (_powerNotifyHandle != IntPtr.Zero)
        {
            _ = UnregisterPowerSettingNotification(_powerNotifyHandle);
            _powerNotifyHandle = IntPtr.Zero;
        }
        _hotkeyManager?.Unregister();
        _hwndSource?.RemoveHook(WndProc);
        _runtime?.Dispose();
        base.OnClosed(e);
    }
}
